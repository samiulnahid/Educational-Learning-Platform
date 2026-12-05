import { readFile } from "node:fs/promises";

import { expect, test, type Browser, type BrowserContext, type Page } from "@playwright/test";

import { catalogs, trackBrowserErrors } from "./support/i18n";
import { injectFault, type Language, newWorld, setRolePermissions, signInAs } from "./support/stub";

/**
 * OB-61 part 3: the files of a content version in the browser, against the TEST-ONLY stub API (stub-content.mjs
 * mirrors the asset contract). Upload (with progress, the CSRF header and a client-side check that never sends a
 * refused file), the list (name, type, size, time), download (an attachment, straight to disk), delete after
 * confirmation, what an independent reviewer is offered (Download only), a refusal from the API, and Bangla.
 */

const en = catalogs.en.content;
const bn = catalogs.bn.content;
const CLASS_6 = "00000000-0000-7000-8000-000000001006";
const CONTENT = ["content.author", "content.review", "content.withdraw"];
const ITEM_URL = /\/admin\/content\/items\/([0-9a-f-]{36})$/;
const ASSETS_PATH = /\/versions\/[0-9a-f-]{36}\/assets$/;

const PDF = Buffer.concat([Buffer.from("%PDF-1.7\n"), Buffer.alloc(2000, 0x20)]);

type Actor = { context: BrowserContext; page: Page; errors: string[] };
const open: Actor[] = [];

async function actor(browser: Browser, world: string, language: Language = "en"): Promise<Actor> {
  const context = await browser.newContext();
  const page = await context.newPage();
  const errors = trackBrowserErrors(page, { allowFailedResources: true });
  const created = { context, page, errors };
  open.push(created);
  await signInAs(context, "AcademicAdmin", { language, world });
  return created;
}

async function close(...actors: Actor[]) {
  for (const closing of actors) {
    expect(closing.errors).toEqual([]);
    const index = open.indexOf(closing);
    if (index >= 0) open.splice(index, 1);
    await closing.context.close();
  }
}

async function team(browser: Browser, language: Language = "en") {
  const world = newWorld();
  await setRolePermissions(world, "AcademicAdmin", CONTENT);
  return {
    world,
    author: await actor(browser, world, language),
    reviewer: await actor(browser, world, language),
  };
}

const prefix = (language: Language) => (language === "en" ? "" : `/${language}`);

/** The author creates a Bangla TextNote on Class 6 and lands on its item page; returns the item id. */
async function createNote(page: Page, language: Language = "en") {
  const texts = language === "en" ? en : bn;
  await page.goto(`${prefix(language)}/admin/content/class/${CLASS_6}`);
  await page.getByRole("button", { name: texts.anchor.newNote }).click();
  await page.locator("#new-note-bn-title").fill("ফাইলসহ নোট");
  await page.locator("#new-note-bn-body").fill("লেখা");
  await page.getByRole("button", { name: texts.anchor.createDraft }).click();
  await expect(page).toHaveURL(ITEM_URL, { timeout: 15_000 });
  return ITEM_URL.exec(page.url())![1]!;
}

const card = (page: Page, label = "Version 1") =>
  page.getByRole("article", { name: label, exact: true });
const status = (page: Page) => page.getByRole("status").filter({ hasNotText: "%" });
const fileInput = (page: Page) => card(page).locator('input[type="file"]');
/** The upload path of version 1 (its card's heading id is `version-<id>-heading`). */
async function assetsPathOf(page: Page, itemId: string) {
  const versionId = await card(page).evaluate((element) =>
    element.getAttribute("aria-labelledby")!.replace(/^version-|-heading$/g, ""),
  );
  return `/api/v1/content/items/${itemId}/versions/${versionId}/assets`;
}

const fill = (text: string, values: Record<string, string>) =>
  text.replace(/\{(\w+)\}/g, (_, key: string) => values[key] ?? `{${key}}`);

test.describe("content files (OB-61)", () => {
  test.slow(); // browser contexts against a production build

  test.afterEach(async ({}, testInfo) => {
    for (const { context, errors } of open.splice(0)) {
      if (testInfo.status !== testInfo.expectedStatus && errors.length > 0) {
        await testInfo.attach("browser-errors", {
          body: errors.join("\n"),
          contentType: "text/plain",
        });
      }
      await context.close().catch(() => undefined);
    }
  });

  test("the author uploads, lists, downloads and removes a file; a refused file is never sent", async ({
    browser,
  }) => {
    const { world, author, reviewer } = await team(browser);
    const page = author.page;
    const itemId = await createNote(page);
    await expect(
      card(page).getByText(fill(en.files.heading, { count: "0", max: "20" })),
    ).toBeVisible();
    await expect(card(page).getByText(en.files.empty)).toBeVisible();

    // A client-side check explains the problem early and sends nothing.
    const posts: string[] = [];
    page.on("request", (request) => {
      if (request.method() === "POST" && ASSETS_PATH.test(new URL(request.url()).pathname))
        posts.push(request.headers()["x-csrf-token"] ?? "");
    });
    await fileInput(page).setInputFiles({
      name: "notes.txt",
      mimeType: "text/plain",
      buffer: Buffer.from("hi"),
    });
    await expect(
      card(page).getByText(fill(en.files.problems.unsupportedType, { name: "notes.txt" })),
    ).toBeVisible();
    await fileInput(page).setInputFiles({
      name: "fake.pdf",
      mimeType: "application/pdf",
      buffer: Buffer.from("not a pdf"),
    });
    await expect(
      card(page).getByText(fill(en.files.problems.typeMismatch, { name: "fake.pdf" })),
    ).toBeVisible();
    expect(posts).toEqual([]);

    // A slow upload shows its progress, then the file is listed with its type, size and time.
    const path = await assetsPathOf(page, itemId);
    await injectFault(world, { method: "POST", path, action: "delay", delayMs: 1500 });
    await fileInput(page).setInputFiles({
      name: "notes.pdf",
      mimeType: "application/pdf",
      buffer: PDF,
    });
    await expect(card(page).getByRole("progressbar")).toBeVisible();
    await expect(fileInput(page)).toBeDisabled();
    await expect(status(page)).toHaveText(fill(en.files.uploaded, { name: "notes.pdf" }));
    expect(posts).toHaveLength(1);
    expect(posts[0]).not.toBe(""); // the CSRF header
    const row = card(page).getByRole("listitem").filter({ hasText: "notes.pdf" });
    await expect(row).toContainText(`${en.files.kinds.Pdf} · 2 KB · added `);
    await expect(
      card(page).getByText(fill(en.files.heading, { count: "1", max: "20" })),
    ).toBeVisible();
    await expect(fileInput(page)).toBeEnabled();

    // Download: an attachment with the original name and bytes, straight from the API.
    const [download] = await Promise.all([
      page.waitForEvent("download"),
      row
        .getByRole("button", { name: fill(en.files.downloadNamed, { name: "notes.pdf" }) })
        .click(),
    ]);
    expect(download.suggestedFilename()).toBe("notes.pdf");
    expect(Buffer.compare(await readFile(await download.path()), PDF)).toBe(0);
    await expect(page).toHaveURL(ITEM_URL); // the page stays

    // Remove after confirmation.
    await row.getByRole("button", { name: en.files.delete, exact: true }).click();
    await page
      .getByRole("alertdialog")
      .getByRole("button", { name: en.files.delete, exact: true })
      .click();
    await expect(status(page)).toHaveText(fill(en.files.deleted, { name: "notes.pdf" }));
    await expect(card(page).getByText(en.files.empty)).toBeVisible();
    await close(author, reviewer);
  });

  test("a reviewer and a submitted version offer Download only; the API's refusal is explained", async ({
    browser,
  }) => {
    const { world, author, reviewer } = await team(browser);
    const itemId = await createNote(author.page);

    // A refusal from the API (storage unavailable) is shown; nothing is listed.
    await injectFault(world, {
      method: "POST",
      path: await assetsPathOf(author.page, itemId),
      action: "respond",
      status: 503,
      code: "content.asset.storage_unavailable",
    });
    await fileInput(author.page).setInputFiles({
      name: "notes.pdf",
      mimeType: "application/pdf",
      buffer: PDF,
    });
    await expect(author.page.locator('[data-slot="alert"][role="alert"]')).toContainText(
      en.errors.content_asset_storage_unavailable,
    );
    await expect(card(author.page).getByText(en.files.empty)).toBeVisible();

    // The next attempt succeeds; then the author submits.
    await fileInput(author.page).setInputFiles({
      name: "notes.pdf",
      mimeType: "application/pdf",
      buffer: PDF,
    });
    await expect(status(author.page)).toHaveText(fill(en.files.uploaded, { name: "notes.pdf" }));
    await card(author.page).getByRole("button", { name: en.actions.submit }).click();
    await expect(status(author.page)).toHaveText(en.done.submit);
    await expect(fileInput(author.page)).toHaveCount(0); // not a Draft any more
    await expect(
      card(author.page).getByRole("button", { name: en.files.delete, exact: true }),
    ).toHaveCount(0);

    // The reviewer sees the file and may download it, but is offered neither Add nor Remove.
    await reviewer.page.goto(`/admin/content/items/${itemId}`);
    const row = card(reviewer.page).getByRole("listitem").filter({ hasText: "notes.pdf" });
    await expect(row).toBeVisible();
    await expect(fileInput(reviewer.page)).toHaveCount(0);
    await expect(row.getByRole("button", { name: en.files.delete, exact: true })).toHaveCount(0);
    const [download] = await Promise.all([
      reviewer.page.waitForEvent("download"),
      row
        .getByRole("button", { name: fill(en.files.downloadNamed, { name: "notes.pdf" }) })
        .click(),
    ]);
    expect(download.suggestedFilename()).toBe("notes.pdf");
    await close(author, reviewer);
  });

  test("Bangla: the files section, an upload and its messages are in Bangla with Western digits", async ({
    browser,
  }) => {
    const { author, reviewer } = await team(browser, "bn");
    const page = author.page;
    await createNote(page, "bn");
    const versionLabel = await page.getByRole("article").first().getAttribute("aria-labelledby");
    const article = page.locator(`article[aria-labelledby="${versionLabel}"]`);
    await expect(
      article.getByText(fill(bn.files.heading, { count: "0", max: "20" })),
    ).toBeVisible();
    await expect(article.getByText(bn.files.empty)).toBeVisible();
    await expect(article.getByText(bn.files.add, { exact: true })).toBeVisible();

    await article
      .locator('input[type="file"]')
      .setInputFiles({
        name: "চিত্র.png",
        mimeType: "image/png",
        buffer: Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 1, 2, 3]),
      });
    await expect(status(page)).toHaveText(fill(bn.files.uploaded, { name: "চিত্র.png" }));
    const row = article.getByRole("listitem").filter({ hasText: "চিত্র.png" });
    await expect(row).toContainText(
      `${bn.files.kinds.Png} · ${fill(bn.files.sizeKb, { size: "1" })}`,
    );
    await expect(
      row.getByRole("button", { name: fill(bn.files.downloadNamed, { name: "চিত্র.png" }) }),
    ).toBeVisible();
    await expect(
      article.getByText(fill(bn.files.heading, { count: "1", max: "20" })),
    ).toBeVisible();
    await expect(article).not.toContainText(/[০-৯]/); // Western digits only
    await close(author, reviewer);
  });
});
