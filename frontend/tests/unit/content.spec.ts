import { expect, test } from "@playwright/test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";

import { CONTENT_ERROR_CODES, CONTENT_PATHS } from "@/features/content/api";
import {
  ALLOWED_ELEMENTS,
  MarkdownPreview,
  safeUrl,
} from "@/features/content/components/markdown-preview";
import {
  anchorContentHref,
  anchorKindOfSegment,
  contentErrorMessage,
  contentMessageKey,
  itemHref,
} from "@/features/content/labels";
import { contentKeys } from "@/features/content/queries";
import {
  createDecisionTextSchema,
  createTextNoteSchema,
  parseItemDetail,
  toTranslationInputs,
} from "@/features/content/schemas";
import { ApiError, CLIENT_ERROR_CODES } from "@/lib/api/errors";
import { CONTENT_PERMISSIONS, hasAnyContentPermission } from "@/lib/auth/permissions";

import bnAudit from "../../messages/bn/audit.json";
import enAudit from "../../messages/en/audit.json";
import bnContent from "../../messages/bn/content.json";
import enContent from "../../messages/en/content.json";
import bnRoles from "../../messages/bn/roles.json";
import enRoles from "../../messages/en/roles.json";

/** C0 content governance in the browser: the safe Markdown renderer, the schemas, labels and messages. */

const render = (markdown: string) =>
  renderToStaticMarkup(createElement(MarkdownPreview, { markdown, lang: "bn" }));

// ---------------------------------------------------------------- Markdown: hostile input

const HOSTILE: Array<[string, string]> = [
  ["script tag", "<script>alert(1)</script>"],
  ["inline event handler", '<img src="x" onerror="alert(1)">'],
  ["iframe", '<iframe src="https://evil.example"></iframe>'],
  ["style tag", "<style>body{display:none}</style>"],
  ["svg with script", "<svg><script>alert(1)</script></svg>"],
  ["javascript link", "[click](javascript:alert(1))"],
  ["obfuscated javascript link", "[click](JaVaScRiPt:alert(1))"],
  ["javascript with entities", "[click](&#106;avascript:alert(1))"],
  ["javascript with tab", "[click](java\tscript:alert(1))"],
  ["data link", "[click](data:text/html;base64,PHNjcmlwdD5hbGVydCgxKTwvc2NyaXB0Pg==)"],
  ["vbscript link", "[click](vbscript:msgbox(1))"],
  ["markdown image", "![x](https://evil.example/pixel.png)"],
  ["image with javascript", "![x](javascript:alert(1))"],
  ["reference link", "[click][r]\n\n[r]: javascript:alert(1)"],
  ["autolink", "<javascript:alert(1)>"],
  ["html link", '<a href="javascript:alert(1)">click</a>'],
  ["form", '<form action="https://evil.example"><input name="p"></form>'],
];

for (const [name, markdown] of HOSTILE) {
  test(`Markdown preview neutralizes ${name}`, () => {
    const html = render(markdown).toLowerCase();
    for (const forbidden of [
      "<script",
      "<img",
      "<iframe",
      "<style",
      "<svg",
      "<form",
      "<input",
      "onerror",
      "src=",
    ]) {
      expect(html, `${name}: ${forbidden}`).not.toContain(forbidden);
    }
    // Every remaining URL attribute is an absolute http, https or mailto URL (dangerous text stays inert text).
    for (const [, url] of html.matchAll(/(?:href|src|action|formaction)="([^"]*)"/g)) {
      expect(url, name).toMatch(/^(https?:|mailto:)/);
    }
    // Only allowed elements (plus the wrapper div and the link fallback span) are ever rendered.
    for (const [, tag] of html.matchAll(/<([a-z0-9]+)/g)) {
      expect([...ALLOWED_ELEMENTS, "div", "span"]).toContain(tag);
    }
  });
}

test("Markdown preview renders the allowed elements as React elements", () => {
  const html = render(
    "# Title\n\n## Sub\n\nSome **bold** and *em* text  \nnext\n\n- one\n- two\n\n1. first\n\n> quote\n\n`code`\n\n```\nblock\n```\n\n---",
  );
  for (const tag of [
    '<h4 class="font-semibold">',
    '<h5 class="font-semibold">',
    "<strong>",
    "<em>",
    "<ul>",
    "<ol>",
    "<li>",
    "<blockquote>",
    "<code>",
    "<pre>",
    "<hr/>",
    "<br/>",
  ]) {
    expect(html).toContain(tag);
  }
  expect(html).toContain('lang="bn"');
  // Author headings never compete with the page outline.
  expect(html).not.toMatch(/<h[123][ >]/);
});

test("Markdown links: only absolute http, https and mailto, with rel and no target", () => {
  const html = render(
    "[a](https://example.org/x) [b](mailto:t@example.org) [c](/relative) [d](#frag)",
  );
  expect(html).toContain('href="https://example.org/x"');
  expect(html).toContain('href="mailto:t@example.org"');
  expect(html).not.toContain('href="/relative"');
  expect(html).not.toContain('href="#frag"');
  expect(html.match(/rel="noopener noreferrer nofollow"/g)).toHaveLength(2);
  expect(html).not.toContain("target=");
  // The text of a dropped link stays as plain text.
  expect(html).toContain("<span>c</span>");
});

test("Markdown text is escaped, never interpreted as HTML", () => {
  const html = render('5 < 6 & "quotes" <b>not bold</b>');
  expect(html).not.toContain("<b>");
  expect(html).toContain("5 &lt; 6 &amp;");
});

test("safeUrl allows only absolute http, https and mailto", () => {
  expect(safeUrl("https://example.org")).toBe("https://example.org/");
  expect(safeUrl(" http://example.org/a ")).toBe("http://example.org/a");
  expect(safeUrl("mailto:a@example.org")).toBe("mailto:a@example.org");
  for (const url of [
    "javascript:alert(1)",
    "data:text/html,x",
    "vbscript:x",
    "file:///etc/passwd",
    "/rel",
    "rel",
    "#x",
    "//evil.example",
    "",
  ]) {
    expect(safeUrl(url), url).toBeNull();
  }
});

test("The renderer source never uses dangerouslySetInnerHTML, raw HTML or GFM", async () => {
  const { readFile } = await import("node:fs/promises");
  const source = await readFile("src/features/content/components/markdown-preview.tsx", "utf8");
  expect(source).not.toContain("dangerouslySetInnerHTML");
  expect(source).not.toContain("rehype-raw");
  expect(source).not.toContain("remark-gfm");
  expect(source).toContain("skipHtml");
  const pkg = JSON.parse(await readFile("package.json", "utf8"));
  expect(pkg.dependencies["react-markdown"]).toBe("10.1.0");
  expect(pkg.dependencies["rehype-raw"]).toBeUndefined();
  expect(pkg.dependencies["remark-gfm"]).toBeUndefined();
});

// ---------------------------------------------------------------- schemas and forms

const t = (key: string) => key;

test("The editor requires the default language and complete other languages", () => {
  const schema = createTextNoteSchema(t, ["bn", "en"], "bn");
  expect(
    schema.safeParse({
      translations: { bn: { title: "T", body: "B" }, en: { title: "", body: "" } },
    }).success,
  ).toBe(true);
  const missingDefault = schema.safeParse({
    translations: { bn: { title: "", body: "" }, en: { title: "T", body: "B" } },
  });
  expect(missingDefault.success).toBe(false);
  expect(missingDefault.error?.issues.map((issue) => issue.message)).toContain(
    "defaultLanguageRequired",
  );
  expect(
    schema.safeParse({
      translations: { bn: { title: "T", body: "B" }, en: { title: "Only title", body: " " } },
    }).success,
  ).toBe(false);
  expect(
    schema.safeParse({ translations: { bn: { title: "x".repeat(201), body: "B" } } }).success,
  ).toBe(false);
  expect(
    schema.safeParse({ translations: { bn: { title: "T", body: "x".repeat(50_001) } } }).success,
  ).toBe(false);
});

test("toTranslationInputs sends complete languages only, trimmed and NFC-normalized", () => {
  expect(
    toTranslationInputs(
      { translations: { bn: { title: "  Café ", body: "\n# B\n" }, en: { title: "", body: "" } } },
      ["bn", "en"],
    ),
  ).toEqual([{ languageCode: "bn", title: "Café", body: "# B" }]);
});

test("Decision texts are 1 to 2,000 characters after normalization", () => {
  const schema = createDecisionTextSchema(t);
  expect(schema.safeParse("  Fix it. ").data).toBe("Fix it.");
  expect(schema.safeParse(" \n ").success).toBe(false);
  expect(schema.safeParse("x".repeat(2001)).success).toBe(false);
});

test("An answer of the wrong shape is client.invalid_response", () => {
  expect(() => parseItemDetail({ item: { id: "x" }, versions: [] })).toThrow(ApiError);
  try {
    parseItemDetail({ nope: true });
  } catch (error) {
    expect((error as ApiError).code).toBe(CLIENT_ERROR_CODES.invalidResponse);
  }
});

// ---------------------------------------------------------------- labels, keys, permissions, messages

test("Hrefs, segments, keys and paths", () => {
  expect(anchorContentHref("Subtopic", "id")).toBe("/admin/content/subtopic/id");
  expect(itemHref("i")).toBe("/admin/content/items/i");
  expect(anchorKindOfSegment("chapter")).toBe("Chapter");
  expect(anchorKindOfSegment("Chapter")).toBeUndefined();
  expect(anchorKindOfSegment("__proto__")).toBeUndefined();
  expect(contentKeys.item("a")[0]).toBe(contentKeys.all[0]);
  expect(CONTENT_PATHS.items).toBe("/api/v1/content/items");
});

test("Any one of the three content permissions opens the content views", () => {
  expect(CONTENT_PERMISSIONS).toEqual(["content.author", "content.review", "content.withdraw"]);
  expect(hasAnyContentPermission({ permissions: ["academic.manage"] })).toBe(false);
  for (const code of CONTENT_PERMISSIONS)
    expect(hasAnyContentPermission({ permissions: [code] })).toBe(true);
  expect(hasAnyContentPermission(null)).toBe(false);
});

test("Every content error code has its own text in Bangla and English", () => {
  for (const catalog of [enContent, bnContent]) {
    for (const code of CONTENT_ERROR_CODES) {
      const text = (catalog.errors as Record<string, string>)[contentMessageKey(code)];
      expect(text, code).toBeTruthy();
    }
  }
  const tr = (key: string) => key;
  const message = contentErrorMessage(
    new ApiError({ status: 422, code: "content.review.self_review_forbidden", title: "x" }),
    tr,
    () => "generic",
  );
  expect(message).toBe("errors.content_review_self_review_forbidden");
});

test("Permission and audit labels exist in Bangla and English", () => {
  for (const roles of [enRoles, bnRoles]) {
    expect(roles.groups.content).toBeTruthy();
    for (const key of ["content_author", "content_review", "content_withdraw"]) {
      expect((roles.permissions as Record<string, { label: string }>)[key]?.label).toBeTruthy();
    }
  }
  const actions = [
    "content_item_created",
    "content_version_created",
    "content_draft_updated",
    "content_version_submitted",
    "content_version_retracted",
    "content_revision_requested",
    "content_version_published",
    "content_version_withdrawn",
    "content_version_restored",
    "content_version_archived",
    "content_item_archived",
  ];
  for (const audit of [enAudit, bnAudit]) {
    for (const action of actions)
      expect((audit.actions as Record<string, string>)[action], action).toBeTruthy();
  }
  expect(bnContent.states.Draft).not.toBe(enContent.states.Draft);
});
