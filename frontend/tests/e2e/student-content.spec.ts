import { expect, test, type Page } from "@playwright/test";

import { catalogs, format, LOCALES, trackBrowserErrors, type Locale } from "./support/i18n";
import {
  newWorld,
  seedAcademicTree,
  seedContentItem,
  setClassAccess,
  setRolePermissions,
  signInAs,
} from "./support/stub";

/**
 * C.2: Student lessons and free previews against the TEST-ONLY stub API (stub-content.mjs mirrors the contract).
 * The lessons of every academic level open on demand; a free preview opens its published text; a locked lesson shows
 * its title and a lock but never its text, and its reader is the "needs a subscription" state (403
 * content.subscription_required); a lesson outside the Student's classes is not available (404); the text is in the
 * interface language or marked as a fallback. The admin sets and clears the preview designation. Both languages; no
 * console or CSP errors.
 */

const CLASS = (grade: number) =>
  `00000000-0000-7000-8000-00000000${String(1000 + grade).padStart(4, "0")}`;

const both = (title: string, body: string) => [
  { languageCode: "bn", title: `${title} (বাংলা)`, body: `${body} বাংলা` },
  { languageCode: "en", title, body },
];

/** A Student with Class 6 approved, one subject › chapter › topic › subtopic, and lessons on the chapter. */
async function studentWithLessons(page: Page, locale: Locale) {
  const world = newWorld();
  const { user } = await signInAs(page.context(), "Student", { language: locale, world });
  await setClassAccess(world, user.id, { approved: [CLASS(6)] });
  const tree = await seedAcademicTree(world, [
    {
      classId: CLASS(6),
      names: { bn: "গণিত", en: "Mathematics" },
      chapters: [
        {
          names: { bn: "বীজগণিত", en: "Algebra" },
          topics: [
            {
              names: { bn: "সমীকরণ", en: "Equations" },
              subtopics: [{ names: { bn: "রৈখিক", en: "Linear" } }],
            },
          ],
        },
      ],
    },
  ]);
  const subject = tree.subjects[0]!;
  const chapter = subject.chapters[0]!;
  const preview = await seedContentItem(world, {
    anchorKind: "Chapter",
    anchorId: chapter.id,
    classId: CLASS(6),
    translations: both("Free lesson", "## Lesson heading\n\nPreview **text**."),
    isPreview: true,
  });
  const locked = await seedContentItem(world, {
    anchorKind: "Chapter",
    anchorId: chapter.id,
    classId: CLASS(6),
    translations: both("Paid lesson", "SECRET-LOCKED-BODY"),
  });
  return { world, user, subject, chapter, preview: preview.id, locked: locked.id };
}

const t = (locale: Locale) => catalogs[locale].studentAcademic;

test.describe("lessons of an academic item", () => {
  for (const locale of LOCALES) {
    test(`a preview opens its text, a locked lesson shows only its title and a lock (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      const { subject } = await studentWithLessons(page, locale);
      const text = t(locale);
      const chapterName = locale === "en" ? "Algebra" : "বীজগণিত";
      const title = (en: string) => (locale === "en" ? en : `${en} (বাংলা)`);

      await page.goto(`/student/subjects/${subject.id}`);
      await page.getByRole("button", { name: chapterName }).first().click();
      const toggle = page.getByRole("button", {
        name: format(text.content.showFor, { name: chapterName }),
      });
      await expect(toggle).toHaveAttribute("aria-expanded", "false");
      await toggle.click();

      const list = page.getByRole("list", {
        name: format(text.content.listLabel, { name: chapterName }),
      });
      await expect(list.getByRole("listitem")).toHaveCount(2);
      // Oldest first: the preview, then the locked lesson.
      await expect(list.getByTestId("student-lesson").first()).toHaveAttribute(
        "data-access",
        "Preview",
      );
      await expect(list.getByTestId("student-lesson").nth(1)).toHaveAttribute(
        "data-access",
        "Locked",
      );
      await expect(list.getByText(text.content.access.Preview)).toBeVisible();
      await expect(list.getByText(text.content.access.Locked)).toBeVisible();
      // A locked lesson has no link and never its text.
      await expect(list.getByRole("link", { name: title("Paid lesson") })).toHaveCount(0);
      await expect(list.getByText(title("Paid lesson"))).toBeVisible();
      await expect(page.getByText(text.content.lockedNote)).toBeVisible();
      await expect(page.getByText(/SECRET-LOCKED-BODY/)).toHaveCount(0);

      await list.getByRole("link", { name: title("Free lesson") }).click();
      await expect(
        page.getByRole("heading", { level: 1, name: title("Free lesson") }),
      ).toBeVisible();
      await expect(page.getByTestId("markdown-preview").getByRole("heading")).toHaveText(
        "Lesson heading",
      );
      await expect(page.getByText(text.content.previewNote)).toBeVisible();
      await expect(page.getByTestId("fallback-note")).toHaveCount(0);
      expect(errors).toEqual([]);
    });
  }

  test("the reader of a locked lesson is the needs-a-subscription state, without its text", async ({
    page,
  }) => {
    const errors = trackBrowserErrors(page);
    const { locked } = await studentWithLessons(page, "en");
    const text = t("en");

    await page.goto(`/student/content/${locked}`);

    await expect(
      page.getByRole("heading", { level: 1, name: text.content.lockedTitle }),
    ).toBeVisible();
    await expect(page.getByText(text.content.lockedDescription)).toBeVisible();
    await expect(page.getByText(/SECRET-LOCKED-BODY/)).toHaveCount(0);
    await page.getByRole("link", { name: text.states.backToClasses }).click();
    await expect(page).toHaveURL(/\/student\/classes$/);
    // The API's 403 is the expected answer (the browser logs the failed request), never a page error.
    expect(errors.filter((error) => !error.startsWith("Failed to load resource"))).toEqual([]);
  });

  test("a lesson of a class the Student does not have is not available", async ({ page }) => {
    const { world } = await studentWithLessons(page, "en");
    const other = await seedContentItem(world, {
      anchorKind: "Class",
      anchorId: CLASS(9),
      classId: CLASS(9),
      translations: both("Class 9 lesson", "Body"),
      isPreview: true,
    });

    await page.goto(`/student/content/${other.id}`);

    await expect(
      page.getByRole("heading", { level: 1, name: t("en").states.notFoundTitle }),
    ).toBeVisible();
    await expect(page.getByText("Class 9 lesson")).toHaveCount(0);
  });

  test("a lesson without the interface language is shown in the platform default and says so", async ({
    page,
  }) => {
    const { world } = await studentWithLessons(page, "en");
    const bnOnly = await seedContentItem(world, {
      anchorKind: "Class",
      anchorId: CLASS(6),
      classId: CLASS(6),
      translations: [{ languageCode: "bn", title: "শুধু বাংলা পাঠ", body: "বাংলা লেখা" }],
      isPreview: true,
    });
    const fallback = format(t("en").fallback, { language: catalogs.en.academic.languages.bn });

    await page.goto(`/student/classes/${CLASS(6)}`);
    await page
      .getByRole("button", {
        name: format(t("en").content.showFor, { name: catalogs.en.academic.classes.grade6 }),
      })
      .click();
    const entry = page.getByTestId("student-lesson");
    await expect(entry.getByRole("link", { name: "শুধু বাংলা পাঠ" })).toBeVisible();
    await expect(entry.locator('[lang="bn"]')).toHaveText("শুধু বাংলা পাঠ");
    await expect(entry.getByTestId("fallback-note")).toContainText(fallback);

    await page.goto(`/student/content/${bnOnly.id}`);
    await expect(page.getByRole("heading", { level: 1, name: "শুধু বাংলা পাঠ" })).toBeVisible();
    await expect(page.getByTestId("markdown-preview")).toHaveAttribute("lang", "bn");
    await expect(page.getByTestId("fallback-note")).toContainText(fallback);
  });

  test("topics and subtopics open their own lessons; an item without lessons says so", async ({
    page,
  }) => {
    const { subject } = await studentWithLessons(page, "en");
    const text = t("en");

    await page.goto(`/student/subjects/${subject.id}`);
    await page.getByRole("button", { name: "Algebra" }).first().click();
    for (const name of ["Equations", "Linear"]) {
      await page.getByRole("button", { name: format(text.content.showFor, { name }) }).click();
      await expect(page.getByText(text.content.empty)).toHaveCount(name === "Equations" ? 1 : 2);
    }
    // Hiding collapses the list again.
    await page
      .getByRole("button", { name: format(text.content.hideFor, { name: "Linear" }) })
      .click();
    await expect(page.getByText(text.content.empty)).toHaveCount(1);
  });
});

test.describe("admin preview designation", () => {
  for (const locale of LOCALES) {
    test(`an Academic Admin with content.preview makes a published item a free preview and clears it (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      const world = newWorld();
      await setRolePermissions(world, "AcademicAdmin", ["content.review", "content.preview"]);
      await signInAs(page.context(), "AcademicAdmin", { language: locale, world });
      const item = await seedContentItem(world, {
        anchorKind: "Class",
        anchorId: CLASS(6),
        classId: CLASS(6),
        translations: both("Published lesson", "Body"),
      });
      const c = catalogs[locale].content;

      await page.goto(`/admin/content/items/${item.id}`);
      const status = page.getByRole("group", { name: c.item.stateLabel });
      await expect(status.getByText(c.itemStatus.Preview)).toHaveCount(0);
      await expect(page.getByText(c.preview.help)).toBeVisible();

      await page.getByRole("button", { name: c.actions.setPreview }).click();
      await expect(page.getByRole("status").filter({ hasText: c.done.previewSet })).toBeVisible();
      await expect(status.getByText(c.itemStatus.Preview)).toBeVisible();
      await expect(page.getByText(c.preview.isPreview)).toBeVisible();

      await page.getByRole("button", { name: c.actions.clearPreview }).click();
      await expect(
        page.getByRole("status").filter({ hasText: c.done.previewCleared }),
      ).toBeVisible();
      await expect(status.getByText(c.itemStatus.Preview)).toHaveCount(0);
      expect(errors).toEqual([]);
    });
  }

  test("without content.preview no preview control is offered", async ({ page }) => {
    const world = newWorld();
    await setRolePermissions(world, "AcademicAdmin", ["content.review"]);
    await signInAs(page.context(), "AcademicAdmin", { language: "en", world });
    const item = await seedContentItem(world, {
      anchorKind: "Class",
      anchorId: CLASS(6),
      classId: CLASS(6),
      translations: both("Published lesson", "Body"),
    });

    await page.goto(`/admin/content/items/${item.id}`);

    await expect(page.getByRole("heading", { level: 1, name: /Published lesson/ })).toBeVisible();
    await expect(
      page.getByRole("button", { name: catalogs.en.content.actions.setPreview }),
    ).toHaveCount(0);
  });

  test("an item without a published version cannot be made a preview: the API explains why", async ({
    page,
  }) => {
    const world = newWorld();
    await setRolePermissions(world, "AcademicAdmin", ["content.author", "content.preview"]);
    await signInAs(page.context(), "AcademicAdmin", { language: "en", world });
    const c = catalogs.en.content;

    await page.goto(`/admin/content/class/${CLASS(6)}`);
    await page.getByRole("button", { name: c.anchor.newNote }).click();
    await page.locator("#new-note-bn-title").fill("শুধু খসড়া");
    await page.locator("#new-note-bn-body").fill("লেখা");
    await page.getByRole("button", { name: c.anchor.createDraft }).click();
    await expect(page).toHaveURL(/\/admin\/content\/items\//);

    await expect(page.getByText(c.preview.needsPublished)).toBeVisible();
    await expect(page.getByRole("button", { name: c.actions.setPreview })).toBeDisabled();
  });
});
