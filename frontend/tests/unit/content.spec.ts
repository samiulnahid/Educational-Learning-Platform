import { expect, test } from "@playwright/test";
import { createElement } from "react";
import { renderToStaticMarkup } from "react-dom/server";

import {
  archiveItem,
  CONTENT_ERROR_CODES,
  CONTENT_PATHS,
  createTextNote,
  createVersion,
  getVersion,
  requestRevision,
  restoreVersion,
  runVersionOperation,
  saveDraft,
  setPreview,
  withdrawVersion,
} from "@/features/content/api";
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
import type { ApiClient } from "@/lib/api/client";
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

const ITEM = "55555555-5555-7555-8555-555555555555";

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

test("OB-61: a version's file metadata is parsed, defaults to none, and is checked", () => {
  const item = {
    id: "i1",
    contentType: "TextNote",
    anchorKind: "Class",
    anchorId: "c1",
    classId: "c1",
    status: "Active",
    isPreview: false,
    createdAt: "2026-12-06T00:00:00Z",
    version: "AAAA",
  };
  const version = {
    id: "v1",
    number: 1,
    state: "Draft",
    authorId: "u1",
    createdAt: "2026-12-06T00:00:00Z",
    languages: [],
    translations: [],
    decisions: [],
    version: "AAAA",
  };
  const asset = {
    id: "a1",
    versionId: "v1",
    kind: "Pdf",
    fileName: "notes.pdf",
    sizeBytes: 10,
    sha256: "a".repeat(64),
    createdBy: "u1",
    createdAt: "2026-12-06T00:00:00Z",
  };
  expect(parseItemDetail({ item, versions: [version] }).versions[0]?.assets).toEqual([]);
  const parsed = parseItemDetail({
    item,
    versions: [{ ...version, assets: [{ ...asset, storageKey: "x" }] }],
  });
  expect(parsed.versions[0]?.assets).toEqual([asset]);
  expect(() =>
    parseItemDetail({ item, versions: [{ ...version, assets: [{ ...asset, kind: "Svg" }] }] }),
  ).toThrow(ApiError);
});

test("C0 read path: a version without its text in the item detail parses; getVersion loads one version's full text", async () => {
  const item = {
    id: "i1",
    contentType: "TextNote",
    anchorKind: "Class",
    anchorId: "c1",
    classId: "c1",
    status: "Active",
    isPreview: false,
    createdAt: "2026-12-06T00:00:00Z",
    version: "AAAA",
  };
  const superseded = {
    id: "v1",
    number: 1,
    state: "Superseded",
    authorId: "u1",
    createdAt: "2026-12-06T00:00:00Z",
    languages: ["bn", "en"],
    translations: null,
    decisions: [],
    version: "AAAA",
  };
  const parsed = parseItemDetail({ item, versions: [superseded] });
  expect(parsed.versions[0]?.translations).toBeNull();
  expect(parsed.versions[0]?.languages).toEqual(["bn", "en"]);
  // `languages` is always present; `translations` is present or null, never omitted.
  for (const missing of ["languages", "translations"]) {
    const version = Object.fromEntries(
      Object.entries(superseded).filter(([key]) => key !== missing),
    );
    expect(() => parseItemDetail({ item, versions: [version] }), missing).toThrow(ApiError);
  }

  const requested: string[] = [];
  const text = [{ languageCode: "bn", title: "প্রথম সংস্করণ", body: "লেখা" }];
  const client = {
    get: async (path: string) => {
      requested.push(path);
      return { ...superseded, languages: ["bn"], translations: text };
    },
  } as unknown as Pick<ApiClient, "get">;
  const version = await getVersion(client, ITEM_ID, VERSION_ID);
  expect(requested).toEqual([`/api/v1/content/items/${ITEM_ID}/versions/${VERSION_ID}`]);
  expect(version.translations).toEqual(text);
  expect(contentKeys.version(ITEM_ID, VERSION_ID).slice(0, 3)).toEqual(contentKeys.item(ITEM_ID));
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
  expect(CONTENT_PATHS.preview).toBe("/api/v1/content/items/{itemId}/preview");
});

test("C.2: the preview texts exist in both languages, and an item summary carries isPreview", () => {
  for (const catalog of [enContent, bnContent]) {
    expect(catalog.itemStatus.Preview).toBeTruthy();
    for (const key of ["title", "isPreview", "help", "needsPublished"] as const)
      expect(catalog.preview[key], key).toBeTruthy();
    expect(catalog.actions.setPreview).toBeTruthy();
    expect(catalog.actions.clearPreview).toBeTruthy();
    expect(catalog.done.previewSet).toBeTruthy();
    expect(catalog.done.previewCleared).toBeTruthy();
  }
  expect(bnContent.preview.title).not.toBe(enContent.preview.title);
  expect(CONTENT_ERROR_CODES).toContain("content.preview.not_published");
  // isPreview is required: an answer without it is client.invalid_response.
  const item = {
    id: ITEM,
    contentType: "TextNote",
    anchorKind: "Class",
    anchorId: ITEM,
    classId: ITEM,
    status: "Active",
    publishedVersionId: null,
    title: null,
    titleLanguage: null,
    createdAt: "2026-12-14T00:00:00Z",
    version: "1",
  };
  expect(parseItemDetail({ item: { ...item, isPreview: true }, versions: [] }).item.isPreview).toBe(
    true,
  );
  expect(() => parseItemDetail({ item, versions: [] })).toThrow(ApiError);
});

test("Any one of the four content permissions opens the content views", () => {
  expect(CONTENT_PERMISSIONS).toEqual([
    "content.author",
    "content.review",
    "content.withdraw",
    "content.preview",
  ]);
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
    for (const key of ["content_author", "content_review", "content_withdraw", "content_preview"]) {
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
    "content_asset_uploaded",
    "content_asset_deleted",
    "content_item_preview_set",
    "content_item_preview_cleared",
  ];
  for (const audit of [enAudit, bnAudit]) {
    for (const action of actions)
      expect((audit.actions as Record<string, string>)[action], action).toBeTruthy();
  }
  expect(bnContent.states.Draft).not.toBe(enContent.states.Draft);
});

// ---------------------------------------------------------------- request bodies (C0 Defect B)

// Distinct values, so every id in a body can be told apart: the route ids must never appear in one; the anchor and
// source-version ids are legitimate body fields of their contracts.
const ITEM_ID = "11111111-1111-7111-8111-111111111111";
const VERSION_ID = "22222222-2222-7222-8222-222222222222";
const ANCHOR_ID = "33333333-3333-7333-8333-333333333333";
const SOURCE_VERSION_ID = "44444444-4444-7444-8444-444444444444";
const FOREIGN_ID = "99999999-9999-7999-8999-999999999999";
const TOKEN = "token-AAEC-7f3a";

/** Records the method, path and body of the one request a call sends, then stops it (no response is parsed). */
function recordingClient() {
  const sent: { method: string; path: string; body: unknown }[] = [];
  const stop = new Error("recorded");
  const record = (method: string) => async (path: string, body?: unknown) => {
    sent.push({ method, path, body });
    throw stop;
  };
  const client = { post: record("POST"), put: record("PUT") } as unknown as ApiClient;
  return { client, sent, stop };
}

/**
 * Each mutation is called with its input plus fields that must never be sent (the route ids, a foreign id and an
 * unknown field), smuggled past the types the way a caller spreading its mutation variables would. The body must
 * hold exactly the contract's fields (ContentContracts.cs) with their values unchanged (the token, the texts, the
 * category, every translation in order), and the route ids must appear in the path only.
 */
test("Defect B: every content request body holds exactly its contract's fields and values; ids stay in the path", async () => {
  const extra = { itemId: ITEM_ID, versionId: VERSION_ID, id: FOREIGN_ID, unknown: FOREIGN_ID };
  // Two languages, Markdown and surrounding spaces: values must pass through exactly as given (the API normalizes).
  const translations = [
    { languageCode: "bn", title: "শিরোনাম", body: "## লেখা\n\n- এক\n- দুই", ...extra },
    { languageCode: "en", title: " Title ", body: "Text with *emphasis*.", ...extra },
  ];
  const sentTranslations = [
    { languageCode: "bn", title: "শিরোনাম", body: "## লেখা\n\n- এক\n- দুই" },
    { languageCode: "en", title: " Title ", body: "Text with *emphasis*." },
  ];
  const versionPath = `/api/v1/content/items/${ITEM_ID}/versions/${VERSION_ID}`;
  const cases: Array<{
    name: string;
    call: (client: ApiClient) => Promise<unknown>;
    method: string;
    path: string;
    body: Record<string, unknown>;
  }> = [
    {
      name: "create a TextNote",
      call: (client) =>
        createTextNote(client, {
          anchorKind: "Subtopic",
          anchorId: ANCHOR_ID,
          translations,
          ...extra,
        } as never),
      method: "POST",
      path: "/api/v1/content/items",
      body: { anchorKind: "Subtopic", anchorId: ANCHOR_ID, translations: sentTranslations },
    },
    {
      name: "create a version",
      call: (client) =>
        createVersion(client, ITEM_ID, {
          sourceVersionId: SOURCE_VERSION_ID,
          version: TOKEN,
          ...extra,
        } as never),
      method: "POST",
      path: `/api/v1/content/items/${ITEM_ID}/versions`,
      body: { sourceVersionId: SOURCE_VERSION_ID, version: TOKEN },
    },
    {
      name: "save a draft",
      call: (client) =>
        saveDraft(client, ITEM_ID, VERSION_ID, { version: TOKEN, translations, ...extra } as never),
      method: "PUT",
      path: versionPath,
      body: { version: TOKEN, translations: sentTranslations },
    },
    {
      name: "submit",
      call: (client) => runVersionOperation(client, ITEM_ID, VERSION_ID, "submit", TOKEN),
      method: "POST",
      path: `${versionPath}/submit`,
      body: { version: TOKEN },
    },
    {
      name: "request revision",
      call: (client) =>
        requestRevision(client, ITEM_ID, VERSION_ID, {
          version: TOKEN,
          comment: "উদাহরণ যোগ করুন।",
          ...extra,
        } as never),
      method: "POST",
      path: `${versionPath}/request-revision`,
      body: { version: TOKEN, comment: "উদাহরণ যোগ করুন।" },
    },
    {
      name: "withdraw",
      call: (client) =>
        withdrawVersion(client, ITEM_ID, VERSION_ID, {
          version: TOKEN,
          category: "FactualError",
          reason: "দ্বিতীয় অনুচ্ছেদে ভুল তারিখ।",
          ...extra,
        } as never),
      method: "POST",
      path: `${versionPath}/withdraw`,
      body: { version: TOKEN, category: "FactualError", reason: "দ্বিতীয় অনুচ্ছেদে ভুল তারিখ।" },
    },
    {
      name: "restore",
      call: (client) =>
        restoreVersion(client, ITEM_ID, VERSION_ID, {
          version: TOKEN,
          reason: "সংস্করণ ১ সঠিক ছিল।",
          ...extra,
        } as never),
      method: "POST",
      path: `${versionPath}/restore`,
      body: { version: TOKEN, reason: "সংস্করণ ১ সঠিক ছিল।" },
    },
    {
      name: "archive the item",
      call: (client) => archiveItem(client, ITEM_ID, TOKEN),
      method: "POST",
      path: `/api/v1/content/items/${ITEM_ID}/archive`,
      body: { version: TOKEN },
    },
    {
      name: "make the item a free preview (C.2)",
      call: (client) =>
        setPreview(client, ITEM_ID, { preview: true, version: TOKEN, ...extra } as never),
      method: "PUT",
      path: `/api/v1/content/items/${ITEM_ID}/preview`,
      body: { preview: true, version: TOKEN },
    },
    {
      name: "clear the free preview (C.2)",
      call: (client) =>
        setPreview(client, ITEM_ID, { preview: false, version: TOKEN, ...extra } as never),
      method: "PUT",
      path: `/api/v1/content/items/${ITEM_ID}/preview`,
      body: { preview: false, version: TOKEN },
    },
  ];

  for (const { name, call, method, path, body: expected } of cases) {
    const { client, sent, stop } = recordingClient();
    await expect(call(client), name).rejects.toBe(stop);
    expect(sent, name).toHaveLength(1);
    const [request] = sent;
    if (!request) throw new Error(`${name}: no request was sent`);
    expect(request.method, name).toBe(method);
    expect(request.path, name).toBe(path);
    const body = request.body as Record<string, unknown>;
    // Exactly the contract's keys, then exactly its values (deep, in order, nothing added or changed).
    expect(Object.keys(body).sort(), name).toEqual(Object.keys(expected).sort());
    expect(body, name).toStrictEqual(expected);
    // The route ids, the foreign id and the unknown field never reach a body (also not nested in a translation).
    const serialized = JSON.stringify(body);
    for (const id of [ITEM_ID, VERSION_ID, FOREIGN_ID]) expect(serialized, name).not.toContain(id);
    if ("translations" in body) {
      for (const translation of body.translations as Record<string, unknown>[])
        expect(Object.keys(translation).sort(), name).toEqual(["body", "languageCode", "title"]);
    }
  }
});

// ---------------------------------------------------------------- editor messages (C0 Defect A, L2 and L3)

test("Defect A L2: the conflict message does not blame another person; it names the next step in both languages", () => {
  // The conflict can come from the same user in another tab, so the text says "elsewhere", not "someone else".
  expect(enContent.editor.conflict).toContain("changed elsewhere");
  expect(enContent.editor.conflict).not.toMatch(/someone else/i);
  expect(enContent.editor.conflict).toContain("open the editor again");
  expect(bnContent.editor.conflict).toContain("অন্য কোথাও");
  expect(bnContent.editor.conflict).not.toContain("অন্য কেউ");
  expect(bnContent.editor.conflict).toContain("আবার সম্পাদনা খুলুন");
});

test("Defect A L3: the left-draft notice and its dismiss action exist in both languages", () => {
  for (const content of [enContent, bnContent]) {
    expect(content.editor.leftDraft).toBeTruthy();
    expect(content.actions.dismiss).toBeTruthy();
  }
  expect(bnContent.editor.leftDraft).not.toBe(enContent.editor.leftDraft);
  expect(bnContent.actions.dismiss).not.toBe(enContent.actions.dismiss);
});
