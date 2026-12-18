import { readFile } from "node:fs/promises";

import { expect, test, type Page } from "@playwright/test";

import { catalogs, format, LOCALES, trackBrowserErrors } from "./support/i18n";
import {
  newWorld,
  seedAcademicTree,
  seedContentItem,
  setClassAccess,
  setRolePermissions,
  signInAs,
} from "./support/stub";

/**
 * L2.1 against the TEST-ONLY stub API (stub-content.mjs mirrors the contract): an author chooses a lesson's kind, the
 * anchor page shows and filters kinds, and an author reorders the lessons (a stale order is refused and explained);
 * without content.author the order is read-only. Students see lessons grouped by kind in the authors' order; a
 * subscriber sees and downloads the published files, a free preview never shows files. Both languages; no console or
 * CSP errors.
 */

const CLASS_6 = "00000000-0000-7000-8000-000000001006";
const ITEM_URL = /\/admin\/content\/items\/([0-9a-f-]{36})$/;

const both = (title: string, body = "Body") => [
  { languageCode: "bn", title: `${title} (বাংলা)`, body: `${body} বাংলা` },
  { languageCode: "en", title, body },
];

/** Opens a page and waits for its first heading (a fresh browser context's first page can take ~40 s here). */
async function open(page: Page, url: string) {
  await page.goto(url);
  await expect(page.getByRole("heading", { level: 1 }).first()).toBeVisible({ timeout: 120_000 });
}

const orderList = (page: Page, locale: "bn" | "en") =>
  page.getByRole("list", { name: catalogs[locale].content.order.listLabel });

test.describe("lesson kinds and order (admin)", () => {
  test.describe.configure({ timeout: 300_000 });

  for (const locale of LOCALES) {
    test(`an author creates a Formula lesson, filters by kind and reorders the lessons (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      const c = catalogs[locale].content;
      const world = newWorld();
      await setRolePermissions(world, "AcademicAdmin", ["content.author", "content.review"]);
      await signInAs(page.context(), "AcademicAdmin", { language: locale, world });
      for (const title of ["First", "Second"])
        await seedContentItem(world, {
          anchorKind: "Class",
          anchorId: CLASS_6,
          classId: CLASS_6,
          translations: both(title),
        });
      const prefix = locale === "en" ? "" : "/bn";

      // A new lesson of kind Formula.
      await open(page, `${prefix}/admin/content/class/${CLASS_6}`);
      await page.getByRole("button", { name: c.anchor.newNote }).click();
      await page.locator("#new-note-kind").selectOption("Formula");
      await page.locator("#new-note-bn-title").fill("সূত্র পাঠ");
      await page.locator("#new-note-bn-body").fill("a = b");
      await page.getByRole("button", { name: c.anchor.createDraft }).click();
      await expect(page).toHaveURL(ITEM_URL, { timeout: 15_000 });
      await expect(
        page.getByRole("group", { name: c.item.stateLabel }).getByText(c.kinds.Formula),
      ).toBeVisible();

      // The anchor list shows kinds; the filter keeps only the Formula lesson.
      await open(page, `${prefix}/admin/content/class/${CLASS_6}`);
      await expect(page.getByRole("link", { name: "সূত্র পাঠ" })).toBeVisible();
      await expect(page.getByLabel(c.anchor.kindFilter)).toHaveCount(1);
      await page.locator("#content-kind-filter").selectOption("Formula");
      await expect(page.getByRole("link", { name: /First/ })).toHaveCount(0);
      await expect(page.getByRole("link", { name: "সূত্র পাঠ" })).toBeVisible();

      // The order: First, Second, then the new Draft (visible to its author). Move Second up and save.
      const list = orderList(page, locale);
      // Admin lists show the platform default language's title (bn).
      const firstTitle = "First (বাংলা)";
      const secondTitle = "Second (বাংলা)";
      await expect(list.getByRole("listitem")).toHaveCount(3);
      await expect(list.getByRole("listitem").first()).toContainText(firstTitle);
      await list
        .getByRole("button", { name: format(c.order.moveUpLabel, { title: secondTitle }) })
        .click();
      await expect(page.getByText(c.order.unsaved)).toBeVisible();
      await page.getByRole("button", { name: c.order.save }).click();
      await expect(page.getByRole("status").filter({ hasText: c.order.saved })).toBeVisible();
      await expect(list.getByRole("listitem").first()).toContainText(secondTitle);
      await expect(list.getByRole("listitem").nth(1)).toContainText(firstTitle);

      // Undo drops an unsaved arrangement.
      await list
        .getByRole("button", { name: format(c.order.moveDownLabel, { title: secondTitle }) })
        .click();
      await page.getByRole("button", { name: c.order.reset }).click();
      await expect(list.getByRole("listitem").first()).toContainText(secondTitle);
      expect(errors).toEqual([]);
    });
  }

  test("a stale order is refused with the conflict message and the list is reloaded", async ({
    page,
    browser,
  }) => {
    const c = catalogs.en.content;
    const world = newWorld();
    await setRolePermissions(world, "AcademicAdmin", ["content.author"]);
    await signInAs(page.context(), "AcademicAdmin", { language: "en", world });
    for (const title of ["One", "Two"])
      await seedContentItem(world, {
        anchorKind: "Class",
        anchorId: CLASS_6,
        classId: CLASS_6,
        translations: both(title),
      });
    await open(page, `/admin/content/class/${CLASS_6}`);
    const list = orderList(page, "en");
    await expect(list.getByRole("listitem")).toHaveCount(2);

    // Another author reorders first (in their own browser).
    const other = await browser.newContext();
    await signInAs(other, "AcademicAdmin", { language: "en", world });
    const otherPage = await other.newPage();
    await open(otherPage, `/admin/content/class/${CLASS_6}`);
    await orderList(otherPage, "en")
      .getByRole("button", { name: format(c.order.moveUpLabel, { title: "Two (বাংলা)" }) })
      .click();
    await otherPage.getByRole("button", { name: c.order.save }).click();
    await expect(otherPage.getByRole("status").filter({ hasText: c.order.saved })).toBeVisible();
    await other.close();

    await list
      .getByRole("button", { name: format(c.order.moveDownLabel, { title: "One (বাংলা)" }) })
      .click();
    await page.getByRole("button", { name: c.order.save }).click();
    await expect(
      page.getByRole("alert").filter({ hasText: c.errors.content_order_conflict }),
    ).toBeVisible();
    // The reloaded list shows the other author's order.
    await expect(list.getByRole("listitem").first()).toContainText("Two");
  });

  test("without content.author the order is shown read-only", async ({ page }) => {
    const c = catalogs.en.content;
    const world = newWorld();
    await setRolePermissions(world, "AcademicAdmin", ["content.review"]);
    await signInAs(page.context(), "AcademicAdmin", { language: "en", world });
    await seedContentItem(world, {
      anchorKind: "Class",
      anchorId: CLASS_6,
      classId: CLASS_6,
      translations: both("Only", "Body"),
      kind: "Definition",
    });
    await open(page, `/admin/content/class/${CLASS_6}`);
    const list = orderList(page, "en");
    await expect(list.getByRole("listitem")).toHaveCount(1);
    await expect(list.getByText(c.kinds.Definition)).toBeVisible();
    await expect(page.getByText(c.order.readOnly)).toBeVisible();
    await expect(page.getByRole("button", { name: c.order.moveUp })).toHaveCount(0);
  });

  /** Seeds `count` published lessons on Class 6 (in batches; the stub keeps them in seeding order). */
  async function seedLessons(world: string, count: number) {
    for (let start = 0; start < count; start += 25) {
      const batch = Array.from(
        { length: Math.min(25, count - start) },
        (_, offset) => start + offset + 1,
      );
      await Promise.all(
        batch.map((number) =>
          seedContentItem(world, {
            anchorKind: "Class",
            anchorId: CLASS_6,
            classId: CLASS_6,
            translations: both(`Lesson ${String(number).padStart(3, "0")}`),
          }),
        ),
      );
    }
  }

  /** The over-limit message with its numbers (the integer format prints Western digits in both languages). */
  const tooMany = (locale: "bn" | "en", count: number) =>
    catalogs[locale].content.order.tooMany.replace(
      /\{(\w+), number, integer\}/g,
      (_, name: string) => String(name === "count" ? count : 200),
    );

  test("an order of exactly 200 lessons is saved", async ({ page }) => {
    const c = catalogs.en.content;
    const world = newWorld();
    await setRolePermissions(world, "AcademicAdmin", ["content.author"]);
    await signInAs(page.context(), "AcademicAdmin", { language: "en", world });
    await seedLessons(world, 200);

    await open(page, `/admin/content/class/${CLASS_6}`);
    const list = orderList(page, "en");
    await expect(list.getByRole("listitem")).toHaveCount(200, { timeout: 30_000 });
    await expect(page.getByTestId("lesson-order-too-many")).toHaveCount(0);
    // The last lesson one place up, then saved.
    await list.getByRole("listitem").last().getByRole("button").first().click();
    const save = page.getByRole("button", { name: c.order.save });
    await expect(save).toBeEnabled();
    const saved = page.waitForResponse(
      (response) =>
        response.request().method() === "PUT" && response.url().includes("/lessons/order"),
    );
    await save.click();
    expect((await saved).status()).toBe(200);
    await expect(page.getByText(c.order.saved)).toBeVisible();
  });

  for (const locale of LOCALES) {
    test(`an order of 201 lessons cannot be saved and says why (${locale})`, async ({ page }) => {
      const errors = trackBrowserErrors(page);
      const c = catalogs[locale].content;
      const world = newWorld();
      await setRolePermissions(world, "AcademicAdmin", ["content.author"]);
      await signInAs(page.context(), "AcademicAdmin", { language: locale, world });
      await seedLessons(world, 201);
      const reorders: string[] = [];
      page.on("request", (request) => {
        if (request.method() === "PUT" && request.url().includes("/lessons/order"))
          reorders.push(request.url());
      });

      await open(page, `${locale === "en" ? "" : "/bn"}/admin/content/class/${CLASS_6}`);
      const list = orderList(page, locale);
      // Every lesson is listed (nothing is cut short) and the reason is shown.
      await expect(list.getByRole("listitem")).toHaveCount(201, { timeout: 30_000 });
      await expect(page.getByTestId("lesson-order-too-many")).toHaveText(tooMany(locale, 201));
      // A change can be made but not saved, and no request is sent.
      await list.getByRole("listitem").last().getByRole("button").first().click();
      await expect(page.getByText(c.order.unsaved)).toBeVisible();
      const save = page.getByRole("button", { name: c.order.save });
      await expect(save).toBeDisabled();
      await save.click({ force: true });
      await expect(page.getByText(c.order.saved)).toHaveCount(0);
      expect(reorders).toEqual([]);
      expect(errors).toEqual([]);
    });
  }
});

test.describe("lesson kinds and files (Student)", () => {
  test.describe.configure({ timeout: 300_000 });

  async function student(page: Page, locale: "bn" | "en") {
    const world = newWorld();
    const { user } = await signInAs(page.context(), "Student", { language: locale, world });
    await setClassAccess(world, user.id, { approved: [CLASS_6] });
    await seedAcademicTree(world, []);
    const seed = (title: string, extra: Record<string, unknown>) =>
      seedContentItem(world, {
        anchorKind: "Class",
        anchorId: CLASS_6,
        classId: CLASS_6,
        translations: both(title),
        ...extra,
      });
    const overview = await seed("Overview lesson", { kind: "Overview", isPreview: true });
    const formula = await seed("Formula lesson", {
      kind: "Formula",
      entitled: true,
      files: [{ fileName: "formulas.pdf", content: "%PDF-1.7 formulas" }],
    });
    const preview = await seed("Second overview", {
      kind: "Overview",
      isPreview: true,
      files: [{ fileName: "hidden.pdf" }],
    });
    return { world, overview: overview.id, formula: formula.id, preview: preview.id };
  }

  for (const locale of LOCALES) {
    test(`lessons are grouped by kind in the authors' order (${locale})`, async ({ page }) => {
      const errors = trackBrowserErrors(page);
      await student(page, locale);
      const s = catalogs[locale].studentAcademic;
      const className = catalogs[locale].academic.classes.grade6;
      await open(page, `${locale === "en" ? "" : "/bn"}/student/classes/${CLASS_6}`);
      await page
        .getByRole("button", { name: format(s.content.showFor, { name: className }) })
        .click();

      const groups = page.getByTestId("student-lesson-group");
      await expect(groups).toHaveCount(2);
      await expect(groups.first().getByRole("heading")).toHaveText(s.content.kinds.Overview);
      await expect(groups.first().getByTestId("student-lesson")).toHaveCount(2);
      await expect(groups.nth(1).getByRole("heading")).toHaveText(s.content.kinds.Formula);
      expect(errors).toEqual([]);
    });
  }

  test("a subscriber sees and downloads the published files; a free preview shows none", async ({
    page,
  }) => {
    const errors = trackBrowserErrors(page);
    const { formula, preview } = await student(page, "en");
    const s = catalogs.en.studentAcademic;

    await open(page, `/student/content/${formula}`);
    await expect(page.getByRole("heading", { level: 1, name: "Formula lesson" })).toBeVisible();
    await expect(page.getByText(s.content.kinds.Formula, { exact: true })).toBeVisible();
    const file = page.getByTestId("student-lesson-file");
    await expect(file).toHaveCount(1);
    const [download] = await Promise.all([
      page.waitForEvent("download"),
      file
        .getByRole("button", { name: format(s.content.download, { name: "formulas.pdf" }) })
        .click(),
    ]);
    expect(download.suggestedFilename()).toBe("formulas.pdf");
    expect((await readFile(await download.path())).toString()).toBe("%PDF-1.7 formulas");

    await open(page, `/student/content/${preview}`);
    await expect(page.getByRole("heading", { level: 1, name: "Second overview" })).toBeVisible();
    await expect(page.getByText(s.content.previewNote)).toBeVisible();
    await expect(page.getByTestId("student-lesson-file")).toHaveCount(0);
    await expect(page.getByText("hidden.pdf")).toHaveCount(0);
    expect(errors).toEqual([]);
  });
});
