import { expect, test, type Page } from "@playwright/test";

import { catalogs, format, trackBrowserErrors } from "./support/i18n";
import { newWorld, setRolePermissions, signInAs } from "./support/stub";

/**
 * C0: Admin › Learning content against the TEST-ONLY stub API (stub-content.mjs mirrors the contract).
 * The server-side permission check (404 without a content permission), the way in from an academic
 * class page, the TextNote workflow (draft, preview, submit, approve and publish by another reviewer),
 * reviewer ≠ author, and hostile Markdown in the real browser DOM: no script runs, no image, no unsafe
 * link, no raw HTML. Both languages; no console or CSP errors.
 */

const en = catalogs.en.content;
const CLASS_6 = "00000000-0000-7000-8000-000000001006";
const CONTENT = ["content.author", "content.review", "content.withdraw"];

const HOSTILE = [
  "# Heading",
  "<script>window.__pwned = 1</script>",
  '<img src="x" onerror="window.__pwned = 2">',
  "[bad](javascript:window.__pwned=3)",
  "![pixel](https://evil.example/pixel.png)",
  "[good](https://example.org/page)",
  '<a href="javascript:window.__pwned=4">raw</a>',
].join("\n\n");

async function expectSafePreview(page: Page) {
  const preview = page.getByTestId("markdown-preview").first();
  await expect(preview.getByRole("heading", { name: "Heading" })).toBeVisible();
  const report = await preview.evaluate((root) => ({
    scripts: root.querySelectorAll("script, img, iframe, style, svg, form").length,
    handlers: [...root.querySelectorAll("*")].filter((element) =>
      [...element.attributes].some((attribute) => attribute.name.startsWith("on")),
    ).length,
    hrefs: [...root.querySelectorAll("a")].map((anchor) => [
      anchor.getAttribute("href"),
      anchor.rel,
      anchor.target,
    ]),
  }));
  expect(report.scripts).toBe(0);
  expect(report.handlers).toBe(0);
  expect(report.hrefs).toEqual([["https://example.org/page", "noopener noreferrer nofollow", ""]]);
  expect(
    await page.evaluate(() => (window as unknown as { __pwned?: number }).__pwned),
  ).toBeUndefined();
}

test.describe("permissions", () => {
  test("without a content permission the content page is the 404 page and no entry is shown", async ({
    page,
  }) => {
    const world = newWorld();
    await setRolePermissions(world, "AcademicAdmin", ["academic.manage"]);
    await signInAs(page.context(), "AcademicAdmin", { language: "en", world });

    await page.goto(`/admin/content/class/${CLASS_6}`);
    await expect(
      page.getByRole("heading", { name: catalogs.en.common.notFound.title }),
    ).toBeVisible();
    await page.goto(`/admin/academic/classes/${CLASS_6}`);
    await expect(page.getByRole("link", { name: en.entry.link })).toHaveCount(0);

    await setRolePermissions(world, "AcademicAdmin", ["academic.manage", "content.review"]);
    await page.goto(`/admin/academic/classes/${CLASS_6}`);
    await page.getByRole("link", { name: en.entry.link }).click();
    await expect(page.getByRole("heading", { level: 1 })).toHaveText(
      format(en.anchor.title, { kind: en.anchorKinds.Class }),
    );
    // Reviewing only: no authoring offered.
    await expect(page.getByRole("button", { name: en.anchor.newNote })).toHaveCount(0);
  });
});

test.describe("workflow", () => {
  test("an author drafts with a safe preview and submits; another reviewer approves and publishes", async ({
    page,
    browser,
  }) => {
    test.slow(); // two browser contexts against a production build
    const errors = trackBrowserErrors(page);
    const world = newWorld();
    await setRolePermissions(world, "AcademicAdmin", CONTENT);
    await signInAs(page.context(), "AcademicAdmin", { language: "en", world });

    await page.goto(`/admin/content/class/${CLASS_6}`);
    await page.getByRole("button", { name: en.anchor.newNote }).click();
    // The default language is required.
    await page.getByRole("button", { name: en.anchor.createDraft }).click();
    await expect(page.getByText(en.validation.defaultLanguageRequired)).toBeVisible();

    await page.locator("#new-note-bn-title").fill("নিরাপদ নোট");
    await page.locator("#new-note-bn-body").fill(HOSTILE);
    await expectSafePreview(page);
    await page.getByRole("button", { name: en.anchor.createDraft }).click();

    await expect(page).toHaveURL(/\/admin\/content\/items\//);
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("নিরাপদ নোট");
    await expectSafePreview(page);
    await page.getByRole("button", { name: en.actions.submit }).click();
    await expect(page.getByRole("status")).toHaveText(en.done.submit);
    // The author is not offered reviewing their own submission.
    await expect(page.getByRole("button", { name: en.actions.approveAndPublish })).toHaveCount(0);
    await expect(page.getByText(en.version.ownSubmission)).toBeVisible();
    const itemUrl = page.url();

    const reviewerContext = await browser.newContext();
    const reviewer = await reviewerContext.newPage();
    await signInAs(reviewerContext, "AcademicAdmin", { language: "en", world });
    await reviewer.goto(itemUrl);
    await reviewer.getByRole("button", { name: en.actions.approveAndPublish }).click();
    await reviewer
      .getByRole("alertdialog")
      .getByRole("button", { name: en.actions.approveAndPublish })
      .click();
    await expect(reviewer.getByRole("status")).toHaveText(en.done.publish);
    await expect(
      reviewer.getByText(en.itemStatus.Published, { exact: true }).first(),
    ).toBeVisible();
    await reviewerContext.close();

    expect(errors).toEqual([]);
  });

  test("a draft is not visible to another admin; the interface is in Bangla", async ({
    page,
    browser,
  }) => {
    test.slow(); // two browser contexts against a production build
    const bn = catalogs.bn.content;
    const world = newWorld();
    await setRolePermissions(world, "AcademicAdmin", CONTENT);
    await signInAs(page.context(), "AcademicAdmin", { language: "bn", world });
    await page.goto(`/admin/content/class/${CLASS_6}`);
    await expect(page.getByRole("heading", { level: 1 })).toHaveText(
      format(bn.anchor.title, { kind: bn.anchorKinds.Class }),
    );
    await page.getByRole("button", { name: bn.anchor.newNote }).click();
    await page.locator("#new-note-bn-title").fill("খসড়া নোট");
    await page.locator("#new-note-bn-body").fill("লেখা");
    await page.getByRole("button", { name: bn.anchor.createDraft }).click();
    await expect(page).toHaveURL(/\/admin\/content\/items\//, { timeout: 15_000 });
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("খসড়া নোট");
    await expect(page.getByText(bn.states.Draft, { exact: true })).toBeVisible();

    const otherContext = await browser.newContext();
    const other = await otherContext.newPage();
    await signInAs(otherContext, "AcademicAdmin", { language: "bn", world });
    await other.goto(page.url());
    await expect(other.getByRole("heading", { level: 1 })).toHaveText(bn.view.notFoundTitle);
    await other.goto(`/admin/content/class/${CLASS_6}`);
    await expect(other.getByText(bn.anchor.emptyTitle)).toBeVisible();
    await otherContext.close();
  });
});
