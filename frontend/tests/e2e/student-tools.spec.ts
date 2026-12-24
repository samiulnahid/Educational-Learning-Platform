import { expect, test, type Page } from "@playwright/test";

import { catalogs, format, LOCALES, trackBrowserErrors, type Locale } from "./support/i18n";
import {
  changeNoteElsewhere,
  injectFault,
  newWorld,
  seedAcademicTree,
  seedContentItem,
  seedMistakes,
  seedQuiz,
  seedStudentTools,
  setClassAccess,
  setToolTargetState,
  signInAs,
} from "./support/stub";

/**
 * L9a: Student tools and the learning dashboard against the TEST-ONLY stub API (stub-student-tools.mjs mirrors the
 * contract; the targets' states and the upcoming tests are seeded, the real visibility, access and window rules are
 * integration-tested). Bookmarks of lessons, practice quizzes and tests (a Locked one too; an Unavailable one stays
 * listed without its title), plain-text notes on lessons with version conflicts, the dashboard's upcoming tests, mistakes
 * summary and recent bookmarks and notes; loading, empty and error states. Both languages, desktop and mobile; no console
 * errors.
 */

const CLASS = (grade: number) =>
  `00000000-0000-7000-8000-0000000010${String(grade).padStart(2, "0")}`;
const UNAVAILABLE_ID = "00000000-0000-7000-8000-00000000c009";
const SECRET_TITLE = "SECRET-WITHDRAWN-TITLE";

const tt = (locale: Locale) => catalogs[locale].studentTools;
const both = (title: string, body: string) => [
  { languageCode: "bn", title, body },
  { languageCode: "en", title, body },
];

function upcomingTest(
  id: string,
  classId: string,
  title: string,
  opensInHours: number,
  access = "Subscribed",
) {
  const opensAt = new Date(Date.now() + opensInHours * 3_600_000).toISOString();
  return {
    id,
    anchorKind: "Class",
    anchorId: classId,
    classId,
    access,
    title,
    description: null,
    language: "en",
    isFallback: false,
    questionCount: 5,
    durationMinutes: 20,
    opensAt,
    closesAt: new Date(Date.now() + (opensInHours + 48) * 3_600_000).toISOString(),
    maxAttempts: 1,
    attemptsUsed: 0,
    state: opensInHours <= 0 ? "Open" : "Upcoming",
    resultsReleased: false,
    inProgressAttemptId: null,
    lastResult: null,
    serverNow: new Date().toISOString(),
    hasCqQuestions: false,
  };
}

/** `count` lessons of Class 6 as tool targets, oldest first (`Paged lesson 00` is the oldest). */
function pagedLessons(count: number) {
  return Array.from({ length: count }, (_, index) => ({
    id: `00000000-0000-7000-8000-${(0xe000 + index).toString(16).padStart(12, "0")}`,
    title: `Paged lesson ${String(index).padStart(2, "0")}`,
    at: new Date(Date.UTC(2026, 10, 1, 0, index)).toISOString(),
  }));
}

/** A Student with Classes 6 and 9 approved, a subject with a free lesson, a locked lesson and a quiz in Class 6. */
async function studentWithTools(page: Page, locale: Locale) {
  const world = newWorld();
  const { user } = await signInAs(page.context(), "Student", { language: locale, world });
  await setClassAccess(world, user.id, { approved: [CLASS(6), CLASS(9)] });
  const tree = await seedAcademicTree(world, [
    { classId: CLASS(6), names: { bn: "গণিত", en: "Mathematics" }, chapters: [] },
  ]);
  const subject = tree.subjects[0]!;
  const free = await seedContentItem(world, {
    anchorKind: "Subject",
    anchorId: subject.id,
    classId: CLASS(6),
    translations: both("Fractions", "Fraction **basics**."),
    isPreview: true,
  });
  const locked = await seedContentItem(world, {
    anchorKind: "Subject",
    anchorId: subject.id,
    classId: CLASS(6),
    translations: both("Decimals", "SECRET-LOCKED-BODY"),
  });
  const quiz = await seedQuiz(world, {
    anchorKind: "Subject",
    anchorId: subject.id,
    classId: CLASS(6),
    translations: [
      { languageCode: "bn", title: "ভগ্নাংশ কুইজ" },
      { languageCode: "en", title: "Fractions quiz" },
    ],
    rules: [{ questionCount: 1 }],
  });
  const testId = "00000000-0000-7000-8000-00000000d001";
  const quizTitle = locale === "en" ? "Fractions quiz" : "ভগ্নাংশ কুইজ";
  await seedStudentTools(world, {
    targets: [
      {
        kind: "Lesson",
        id: free.id,
        classId: CLASS(6),
        state: "Available",
        title: "Fractions",
        subjectId: subject.id,
      },
      {
        kind: "Lesson",
        id: locked.id,
        classId: CLASS(6),
        state: "Locked",
        title: "Decimals",
        subjectId: subject.id,
      },
      {
        kind: "Quiz",
        id: quiz.id,
        classId: CLASS(6),
        state: "Locked",
        title: quizTitle,
        language: locale,
        subjectId: subject.id,
      },
      {
        kind: "Test",
        id: testId,
        classId: CLASS(9),
        state: "Available",
        title: "Algebra test",
        subjectId: null,
      },
      {
        kind: "Lesson",
        id: UNAVAILABLE_ID,
        classId: CLASS(6),
        state: "Available",
        title: SECRET_TITLE,
        subjectId: subject.id,
      },
    ],
  });
  return {
    world,
    user,
    subject,
    free: free.id,
    locked: locked.id,
    quiz: quiz.id,
    testId,
    quizTitle,
  };
}

test.describe("bookmarks and notes on a lesson", () => {
  for (const locale of LOCALES) {
    test(`a lesson is bookmarked and noted, a stale note is a conflict, and both are listed (${locale})`, async ({
      page,
    }) => {
      test.slow(); // a lesson, a second window's edit and both list pages against a production build
      // The stale save answers 409, an expected response.
      const errors = trackBrowserErrors(page, { allowFailedResources: true });
      const setup = await studentWithTools(page, locale);
      const t = tt(locale);

      await page.goto(`/student/content/${setup.free}`);
      const toggle = page.getByTestId("bookmark-toggle").getByRole("button");
      await expect(toggle).toHaveAttribute("aria-pressed", "false");
      await toggle.click();
      await expect(toggle).toHaveAttribute("aria-pressed", "true");
      await expect(toggle).toHaveText(t.bookmark.bookmarked);

      // A note: plain text (markup is not rendered), saved, then changed elsewhere: the conflict keeps both texts safe.
      const panel = page.getByTestId("lesson-note-panel");
      await expect(panel.getByRole("heading", { name: t.notePanel.title })).toBeVisible();
      const box = panel.getByRole("textbox", { name: t.notePanel.label });
      await box.fill("  **Remember** the <b>numerator</b>  ");
      await panel.getByRole("button", { name: t.notePanel.create }).click();
      await expect(panel.getByTestId("note-saved")).toHaveText(t.notePanel.saved);
      await expect(box).toHaveValue("**Remember** the <b>numerator</b>");

      await changeNoteElsewhere(
        setup.world,
        setup.user.id,
        setup.free,
        "Changed in another window",
      );
      await box.fill("My newer text");
      await panel.getByRole("button", { name: t.notePanel.save }).click();
      await expect(panel.getByRole("alert")).toContainText(
        t.errors.student_tools_note_version_conflict,
      );
      // Loading the latest version keeps the unsaved text in the box, with the latest saved text beside it.
      await panel.getByRole("button", { name: t.notePanel.reload }).click();
      await expect(panel.getByTestId("note-kept")).toContainText(t.notePanel.keptConflict);
      await expect(panel.getByTestId("note-latest")).toHaveText("Changed in another window");
      await expect(box).toHaveValue("My newer text");
      await panel.getByRole("button", { name: t.notePanel.save }).click();
      await expect(panel.getByTestId("note-saved")).toBeVisible();
      await expect(panel.getByTestId("note-kept")).toHaveCount(0);
      await expect(box).toHaveValue("My newer text");
      await box.fill("Final text");
      await panel.getByRole("button", { name: t.notePanel.save }).click();
      await expect(panel.getByTestId("note-saved")).toBeVisible();

      // Validation mirrors the API: an empty note and one over 5,000 characters are refused before sending.
      await box.fill("   ");
      await panel.getByRole("button", { name: t.notePanel.save }).click();
      await expect(panel.getByText(t.validation.required)).toBeVisible();
      await box.fill("x".repeat(5001));
      await panel.getByRole("button", { name: t.notePanel.save }).click();
      await expect(panel.getByText(format(t.validation.tooLong, { max: "5,000" }))).toBeVisible();

      // The lists: the bookmark and the note, with their links.
      await page.goto("/student/bookmarks");
      await expect(page.getByRole("heading", { level: 1, name: t.bookmarks.title })).toBeVisible();
      const bookmark = page.getByTestId("bookmark");
      await expect(bookmark).toHaveCount(1);
      await expect(bookmark.getByRole("link", { name: "Fractions" })).toHaveAttribute(
        "href",
        new RegExp(`/student/content/${setup.free}$`),
      );
      await page.goto("/student/notes");
      const note = page.getByTestId("note");
      await expect(note).toHaveCount(1);
      await expect(note.getByTestId("note-body")).toHaveText("Final text");
      expect(errors).toEqual([]);
    });
  }

  test("a locked lesson can still be bookmarked and noted, without its text", async ({ page }) => {
    test.slow(); // a locked lesson and both list pages against a production build
    const errors = trackBrowserErrors(page);
    const setup = await studentWithTools(page, "en");
    const t = tt("en");

    await page.goto(`/student/content/${setup.locked}`);
    await expect(
      page.getByRole("heading", {
        level: 1,
        name: catalogs.en.studentAcademic.content.lockedTitle,
      }),
    ).toBeVisible();
    await expect(page.getByText("SECRET-LOCKED-BODY")).toHaveCount(0);
    await page.getByTestId("bookmark-toggle").getByRole("button").click();
    await expect(page.getByTestId("bookmark-toggle").getByRole("button")).toHaveAttribute(
      "aria-pressed",
      "true",
    );
    const panel = page.getByTestId("lesson-note-panel");
    await panel.getByRole("textbox", { name: t.notePanel.label }).fill("Ask about decimals");
    await panel.getByRole("button", { name: t.notePanel.create }).click();
    await expect(panel.getByTestId("note-saved")).toBeVisible();

    await page.goto("/student/bookmarks");
    await expect(page.getByTestId("bookmark")).toHaveAttribute("data-state", "Locked");
    await expect(page.getByTestId("bookmark")).toContainText(t.bookmarks.lockedNote);
    // The API's 403 for the locked lesson is the expected answer (the browser logs the failed request), never a page
    // error.
    expect(errors.filter((error) => !error.startsWith("Failed to load resource"))).toEqual([]);
  });

  test("a note deleted in another window keeps the unsaved text, to discard or save as a new note", async ({
    page,
  }) => {
    test.slow(); // several saves on a lesson against a production build
    // Saving the deleted note answers 404 student_tools.note.not_found, an expected response.
    const errors = trackBrowserErrors(page, { allowFailedResources: true });
    const setup = await studentWithTools(page, "en");
    const t = tt("en");
    await seedStudentTools(
      setup.world,
      { notes: [{ itemId: setup.free, body: "Original" }] },
      setup.user.id,
    );

    await page.goto(`/student/content/${setup.free}`);
    const panel = page.getByTestId("lesson-note-panel");
    const box = panel.getByRole("textbox", { name: t.notePanel.label });
    await expect(box).toHaveValue("Original");
    await seedStudentTools(setup.world, { notes: [] }, setup.user.id); // deleted in another window
    await box.fill("Draft text");
    await panel.getByRole("button", { name: t.notePanel.save }).click();
    await expect(panel.getByRole("alert")).toContainText(t.errors.student_tools_note_not_found);

    // Kept as a new note: the text stays; discarding it empties the box; the note is created again.
    await panel.getByRole("button", { name: t.notePanel.keepAsNew }).click();
    await expect(panel.getByTestId("note-kept")).toContainText(t.notePanel.keptDeleted);
    await expect(box).toHaveValue("Draft text");
    await panel.getByRole("button", { name: t.notePanel.discardKept }).click();
    await expect(panel.getByTestId("note-kept")).toHaveCount(0);
    await expect(box).toHaveValue("");
    await box.fill("Draft text");
    await panel.getByRole("button", { name: t.notePanel.create }).click();
    await expect(panel.getByTestId("note-saved")).toBeVisible();

    await page.goto("/student/notes");
    await expect(page.getByTestId("note").getByTestId("note-body")).toHaveText("Draft text");
    expect(errors.filter((error) => !error.startsWith("Failed to load resource"))).toEqual([]);
  });

  test("deleting a note asks first and removes it for good", async ({ page }) => {
    const setup = await studentWithTools(page, "en");
    const t = tt("en");
    await seedStudentTools(
      setup.world,
      { notes: [{ itemId: setup.free, body: "Delete me" }] },
      setup.user.id,
    );

    await page.goto("/student/notes");
    await page.getByRole("button", { name: t.notePanel.delete }).click();
    await page
      .getByRole("alertdialog")
      .getByRole("button", { name: t.notePanel.deleteConfirm })
      .click();
    await expect(page.getByRole("heading", { name: t.notes.emptyTitle })).toBeVisible();
  });

  for (const locale of LOCALES) {
    test(`a note of a class no longer approved is a bare placeholder that can be deleted (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      const setup = await studentWithTools(page, locale);
      const t = tt(locale);
      const revokedLesson = "00000000-0000-7000-8000-00000000c012";
      await seedStudentTools(setup.world, {
        targets: [
          {
            kind: "Lesson",
            id: revokedLesson,
            classId: CLASS(11),
            state: "Available",
            title: "SECRET-REVOKED-LESSON",
            subjectId: null,
          },
        ],
      });
      await seedStudentTools(
        setup.world,
        {
          notes: [
            { itemId: revokedLesson, body: "SECRET-NOTE-TEXT", updatedAt: "2026-12-20T10:00:00Z" },
            { itemId: setup.free, body: "Kept note", updatedAt: "2026-12-21T10:00:00Z" },
          ],
        },
        setup.user.id,
      );

      await page.goto("/student/notes");
      const rows = page.getByTestId("note");
      await expect(rows).toHaveCount(2);
      const placeholder = rows.nth(1);
      await expect(placeholder).toHaveAttribute("data-state", "Unavailable");
      await expect(placeholder).toContainText(t.notes.unavailableTitle);
      await expect(placeholder).toContainText(t.notes.placeholderNote);
      await expect(placeholder.getByRole("link")).toHaveCount(0);
      await expect(placeholder.getByTestId("note-body")).toHaveCount(0);
      // Nothing of the note's text, its lesson or its class.
      await expect(page.getByText("SECRET-NOTE-TEXT")).toHaveCount(0);
      await expect(page.getByText("SECRET-REVOKED-LESSON")).toHaveCount(0);
      await expect(placeholder).not.toContainText(catalogs[locale].academic.classes.grade11);

      await placeholder.getByRole("button", { name: t.notePanel.delete }).click();
      await page
        .getByRole("alertdialog")
        .getByRole("button", { name: t.notePanel.deleteConfirm })
        .click();
      await expect(rows).toHaveCount(1);
      await expect(rows.nth(0)).toContainText("Kept note");
      expect(errors).toEqual([]);
    });
  }
});

test.describe("notes list paging", () => {
  for (const locale of LOCALES) {
    test(`deleting the only note of a later page shows the last page with notes, keeping the class filter (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      const setup = await studentWithTools(page, locale);
      const t = tt(locale);
      const tList = catalogs[locale].academic.list;
      const lessons = pagedLessons(22);
      const otherClassLesson = "00000000-0000-7000-8000-00000000c109";
      await seedStudentTools(setup.world, {
        targets: [
          ...lessons.map((lesson) => ({
            kind: "Lesson" as const,
            id: lesson.id,
            classId: CLASS(6),
            state: "Available" as const,
            title: lesson.title,
            subjectId: setup.subject.id,
          })),
          {
            kind: "Lesson",
            id: otherClassLesson,
            classId: CLASS(9),
            state: "Available",
            title: "Class 9 lesson",
            subjectId: null,
          },
        ],
      });
      await seedStudentTools(
        setup.world,
        {
          notes: [
            ...lessons.map((lesson) => ({
              itemId: lesson.id,
              body: `Note on ${lesson.title}`,
              updatedAt: lesson.at,
            })),
            { itemId: otherClassLesson, body: "Class 9 note", updatedAt: "2026-12-22T10:00:00Z" },
          ],
        },
        setup.user.id,
      );
      const deleteRow = async (index: number) => {
        await rows.nth(index).getByRole("button", { name: t.notePanel.delete }).click();
        await page
          .getByRole("alertdialog")
          .getByRole("button", { name: t.notePanel.deleteConfirm })
          .click();
      };

      await page.goto("/student/notes");
      const rows = page.getByTestId("note");
      await expect(rows).toHaveCount(20);
      const classFilter = page.locator("#note-class");
      await classFilter.selectOption(CLASS(6));
      const paging = page.getByRole("navigation", { name: tList.pagination, exact: true });
      const previous = paging.getByRole("button", { name: tList.previous });
      await paging.getByRole("button", { name: tList.next }).click();
      await expect(rows).toHaveCount(2);
      await expect(rows.nth(1)).toContainText("Note on Paged lesson 00");

      // A note deleted while another is left on the page: the page stays.
      await deleteRow(1);
      await expect(rows).toHaveCount(1);
      await expect(rows.nth(0)).toContainText("Note on Paged lesson 01");
      await expect(previous).toBeEnabled();

      // The page's only note deleted: the last page with notes (here the only one), the class filter kept.
      await deleteRow(0);
      await expect(rows).toHaveCount(20);
      await expect(rows.nth(0)).toContainText("Note on Paged lesson 21");
      await expect(paging).toHaveCount(0); // a single page: the total only
      await expect(classFilter).toHaveValue(CLASS(6));
      await expect(page.getByText("Class 9 note")).toHaveCount(0);
      await expect(page.getByRole("heading", { name: t.notes.emptyFilteredTitle })).toHaveCount(0);

      // Page 1 keeps its own empty state: the other notes deleted in another window, then this one here.
      await seedStudentTools(setup.world, { notes: [] }, setup.user.id);
      await deleteRow(0);
      await expect(page.getByRole("heading", { name: t.notes.emptyFilteredTitle })).toBeVisible();
      await expect(rows).toHaveCount(0);
      await expect(classFilter).toHaveValue(CLASS(6));
      expect(errors).toEqual([]);
    });
  }
});

test.describe("bookmarks list", () => {
  for (const locale of LOCALES) {
    test(`kinds are filtered, an unavailable item shows no title, and a bookmark is removed (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      const setup = await studentWithTools(page, locale);
      const t = tt(locale);
      await seedStudentTools(
        setup.world,
        {
          bookmarks: [
            { kind: "Lesson", targetId: UNAVAILABLE_ID, createdAt: "2026-12-20T10:00:00Z" },
            { kind: "Quiz", targetId: setup.quiz, createdAt: "2026-12-21T10:00:00Z" },
            { kind: "Test", targetId: setup.testId, createdAt: "2026-12-22T10:00:00Z" },
          ],
        },
        setup.user.id,
      );
      await setToolTargetState(setup.world, "Lesson", UNAVAILABLE_ID, "Unavailable");

      await page.goto("/student/bookmarks");
      const rows = page.getByTestId("bookmark");
      await expect(rows).toHaveCount(3);
      await expect(rows.nth(0)).toHaveAttribute("data-kind", "Test");
      // The test sits on its class: it opens the class page.
      await expect(rows.nth(0).getByRole("link")).toHaveAttribute(
        "href",
        new RegExp(`/student/classes/${CLASS(9)}$`),
      );
      await expect(rows.nth(1).getByRole("link")).toHaveAttribute(
        "href",
        new RegExp(`/student/subjects/${setup.subject.id}$`),
      );
      await expect(rows.nth(2)).toHaveAttribute("data-state", "Unavailable");
      await expect(rows.nth(2)).toContainText(t.bookmarks.unavailableTitle);
      await expect(rows.nth(2).getByRole("link")).toHaveCount(0);
      await expect(page.getByText(SECRET_TITLE)).toHaveCount(0);

      const kinds = page.getByRole("group", { name: t.filters.kind });
      await kinds.getByRole("button", { name: t.filters.kinds.Quiz, exact: true }).click();
      await expect(rows).toHaveCount(1);
      await expect(rows.nth(0)).toContainText(setup.quizTitle);
      await kinds.getByRole("button", { name: t.filters.kinds.all, exact: true }).click();
      await expect(rows).toHaveCount(3);

      await rows
        .nth(2)
        .getByRole("button", {
          name: format(t.bookmarks.removeNamed, { name: t.bookmarks.unavailableTitle }),
        })
        .click();
      await expect(rows).toHaveCount(2);
      expect(errors).toEqual([]);
    });
  }

  for (const locale of LOCALES) {
    test(`a bookmark of a class no longer approved is a bare placeholder that can be removed (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      const setup = await studentWithTools(page, locale);
      const t = tt(locale);
      const revokedLesson = "00000000-0000-7000-8000-00000000c011";
      await seedStudentTools(setup.world, {
        targets: [
          {
            kind: "Lesson",
            id: revokedLesson,
            classId: CLASS(11),
            state: "Available",
            title: "SECRET-REVOKED-TITLE",
            subjectId: null,
          },
        ],
      });
      await seedStudentTools(
        setup.world,
        {
          bookmarks: [
            { kind: "Lesson", targetId: revokedLesson, createdAt: "2026-12-20T10:00:00Z" },
            { kind: "Lesson", targetId: setup.free, createdAt: "2026-12-21T10:00:00Z" },
          ],
        },
        setup.user.id,
      );

      await page.goto("/student/bookmarks");
      const rows = page.getByTestId("bookmark");
      await expect(rows).toHaveCount(2);
      const placeholder = rows.nth(1);
      await expect(placeholder).toHaveAttribute("data-state", "Unavailable");
      await expect(placeholder).toContainText(t.bookmarks.unavailableTitle);
      await expect(placeholder).toContainText(t.bookmarks.placeholderNote);
      await expect(placeholder.getByRole("link")).toHaveCount(0);
      // Nothing of the target or its class: no title and no class label.
      await expect(page.getByText("SECRET-REVOKED-TITLE")).toHaveCount(0);
      await expect(placeholder).not.toContainText(catalogs[locale].academic.classes.grade11);

      await placeholder
        .getByRole("button", {
          name: format(t.bookmarks.removeNamed, { name: t.bookmarks.unavailableTitle }),
        })
        .click();
      await expect(rows).toHaveCount(1);
      await expect(rows.nth(0)).toContainText("Fractions");
      expect(errors).toEqual([]);
    });
  }

  for (const locale of LOCALES) {
    test(`deleting the only bookmark of a later page shows the last page with bookmarks, keeping the kind filter (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      const setup = await studentWithTools(page, locale);
      const t = tt(locale);
      const tList = catalogs[locale].academic.list;
      const lessons = pagedLessons(41);
      await seedStudentTools(setup.world, {
        targets: lessons.map((lesson) => ({
          kind: "Lesson" as const,
          id: lesson.id,
          classId: CLASS(6),
          state: "Available" as const,
          title: lesson.title,
          subjectId: setup.subject.id,
        })),
      });
      await seedStudentTools(
        setup.world,
        {
          bookmarks: [
            ...lessons.map((lesson) => ({
              kind: "Lesson" as const,
              targetId: lesson.id,
              createdAt: lesson.at,
            })),
            { kind: "Quiz", targetId: setup.quiz, createdAt: "2026-12-22T10:00:00Z" },
          ],
        },
        setup.user.id,
      );
      const remove = (index: number, title: string) =>
        rows
          .nth(index)
          .getByRole("button", { name: format(t.bookmarks.removeNamed, { name: title }) })
          .click();

      await page.goto("/student/bookmarks");
      const rows = page.getByTestId("bookmark");
      await expect(rows).toHaveCount(20);
      const lessonsOnly = page
        .getByRole("group", { name: t.filters.kind })
        .getByRole("button", { name: t.filters.kinds.Lesson, exact: true });
      await lessonsOnly.click();
      const paging = page.getByRole("navigation", { name: tList.pagination, exact: true });
      const previous = paging.getByRole("button", { name: tList.previous });
      const next = paging.getByRole("button", { name: tList.next });
      await next.click();
      await expect(rows.nth(0)).toContainText("Paged lesson 20");
      await next.click();
      await expect(rows).toHaveCount(1);
      await expect(rows.nth(0)).toContainText("Paged lesson 00");

      // The page's only bookmark removed: the last page with bookmarks (2 of 2), the kind filter kept.
      await remove(0, "Paged lesson 00");
      await expect(rows).toHaveCount(20);
      await expect(rows.nth(0)).toContainText("Paged lesson 20");
      await expect(next).toBeDisabled();
      await expect(previous).toBeEnabled();
      await expect(lessonsOnly).toHaveAttribute("aria-pressed", "true");
      await expect(page.locator('[data-testid="bookmark"][data-kind="Quiz"]')).toHaveCount(0);
      await expect(page.getByRole("heading", { name: t.bookmarks.emptyFilteredTitle })).toHaveCount(
        0,
      );

      // One removed while others are left: the page stays.
      await remove(0, "Paged lesson 20");
      await expect(rows).toHaveCount(19);
      await expect(rows.nth(0)).toContainText("Paged lesson 19");
      await expect(previous).toBeEnabled();
      await expect(next).toBeDisabled();

      // Every other bookmark removed in another window, then this one here: none left, so page 1 and its empty state.
      await seedStudentTools(setup.world, { bookmarks: [] }, setup.user.id);
      await remove(0, "Paged lesson 19");
      await expect(
        page.getByRole("heading", { name: t.bookmarks.emptyFilteredTitle }),
      ).toBeVisible();
      await expect(rows).toHaveCount(0);
      await expect(paging).toHaveCount(0);
      await expect(lessonsOnly).toHaveAttribute("aria-pressed", "true");
      expect(errors).toEqual([]);
    });
  }

  test("a practice quiz is bookmarked from its subject page", async ({ page }) => {
    const errors = trackBrowserErrors(page);
    const setup = await studentWithTools(page, "en");

    await page.goto(`/student/subjects/${setup.subject.id}`);
    await page
      .getByTestId("student-quizzes")
      .getByRole("button", { expanded: false })
      .first()
      .click();
    const quiz = page.getByTestId("student-quiz");
    const toggle = quiz.getByTestId("bookmark-toggle").getByRole("button");
    await expect(toggle).toHaveAccessibleName(`${tt("en").bookmark.add}: ${setup.quizTitle}`);
    await toggle.click();
    await expect(toggle).toHaveAttribute("aria-pressed", "true");
    await expect(toggle).toHaveAccessibleName(`${tt("en").bookmark.remove}: ${setup.quizTitle}`);
    expect(errors).toEqual([]);
  });

  test("the limit of 1,000 bookmarks is explained, and a failed load offers a retry", async ({
    page,
  }) => {
    const setup = await studentWithTools(page, "en");
    const t = tt("en");
    await seedStudentTools(setup.world, { extraBookmarks: 1000 });

    await page.goto(`/student/content/${setup.free}`);
    await page.getByTestId("bookmark-toggle").getByRole("button").click();
    await expect(page.getByTestId("bookmark-error")).toHaveText(
      t.errors.student_tools_bookmark_limit_reached,
    );

    // Every attempt fails (the first request and the query's two automatic retries of a 5xx).
    await injectFault(setup.world, {
      method: "GET",
      path: "/api/v1/me/bookmarks",
      action: "respond",
      status: 500,
      times: 3,
    });
    await page.goto("/student/bookmarks");
    await page
      .getByRole("button", { name: catalogs.en.common.actions.tryAgain })
      .click({ timeout: 15_000 });
    await expect(page.getByRole("heading", { name: t.bookmarks.emptyTitle })).toBeVisible();
  });
});

test.describe("dashboard", () => {
  for (const locale of LOCALES) {
    test(`shows upcoming tests by opening time, the mistakes summary and recent bookmarks and notes (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      const setup = await studentWithTools(page, locale);
      const t = tt(locale);
      const tMistakes = catalogs[locale].studentMistakes;
      await seedStudentTools(
        setup.world,
        {
          upcoming: [
            upcomingTest(
              "00000000-0000-7000-8000-00000000d002",
              CLASS(9),
              "Geometry test",
              48,
              "Locked",
            ),
            upcomingTest(setup.testId, CLASS(9), "Algebra test", 0),
          ],
          bookmarks: [{ kind: "Lesson", targetId: setup.free }],
          notes: [{ itemId: setup.free, body: "First line of my note\nsecond line" }],
        },
        setup.user.id,
      );
      await seedMistakes(setup.world, setup.user.id, [
        {
          versionId: "00000000-0000-7000-8000-00000000f001",
          classId: CLASS(6),
          status: "Open",
          wrongCount: 1,
          lastWrongAt: "2026-12-19T10:00:00Z",
          stem: "What is 2 + 2?",
          revision: "Available",
          lastWrongKind: "Quiz",
          lastWrongAttemptId: "00000000-0000-7000-8000-00000000b001",
          question: {
            selectMultiple: false,
            options: [{ id: "00000000-0000-7000-8000-0000000a0001", text: "4" }],
            correctOptionIds: ["00000000-0000-7000-8000-0000000a0001"],
          },
        },
      ]);

      await page.goto("/student");
      const upcoming = page.getByTestId("dashboard-upcoming-tests");
      await expect(
        upcoming.getByRole("heading", { name: t.dashboard.upcomingTitle }),
      ).toBeVisible();
      const tests = upcoming.getByTestId("student-test");
      await expect(tests).toHaveCount(2);
      await expect(tests.nth(0)).toContainText("Algebra test");
      await expect(tests.nth(1)).toContainText("Geometry test");
      await expect(tests.nth(1)).toHaveAttribute("data-access", "Locked");
      await expect(tests.nth(0).getByTestId("bookmark-toggle")).toBeVisible();

      const mistakes = page.getByTestId("dashboard-mistakes");
      const classSummary = mistakes.getByTestId("dashboard-class-mistakes");
      await expect(classSummary).toHaveCount(2);
      await expect(
        classSummary.nth(0).getByRole("link", { name: tMistakes.revision.start }),
      ).toHaveAttribute("href", new RegExp(`/student/mistakes\\?class=${CLASS(6)}$`));
      await expect(classSummary.nth(1)).toContainText(tMistakes.revision.nothingOpen);

      await expect(page.getByTestId("dashboard-bookmarks").getByTestId("bookmark")).toContainText(
        "Fractions",
      );
      const recent = page.getByTestId("dashboard-notes").getByTestId("note-body");
      await expect(recent).toHaveText("First line of my note");
      await expect(
        page.getByTestId("dashboard-notes").getByRole("link", { name: t.dashboard.allNotes }),
      ).toHaveAttribute("href", /\/student\/notes$/);
      expect(errors).toEqual([]);
    });
  }

  test("a Student without tools or tests sees empty states, and the navigation offers the tool pages", async ({
    page,
  }) => {
    const errors = trackBrowserErrors(page);
    const world = newWorld();
    const { user } = await signInAs(page.context(), "Student", { language: "en", world });
    await setClassAccess(world, user.id, { approved: [CLASS(7)] });
    const t = tt("en");

    await page.goto("/student");
    await expect(page.getByRole("heading", { name: t.dashboard.upcomingEmptyTitle })).toBeVisible();
    await expect(page.getByRole("heading", { name: t.bookmarks.emptyTitle })).toBeVisible();
    await expect(page.getByRole("heading", { name: t.notes.emptyTitle })).toBeVisible();

    const nav = catalogs.en.navigation.panels;
    if ((page.viewportSize()?.width ?? 1280) < 768) {
      await page.getByRole("button", { name: nav.openNavigation }).click();
    }
    await page.getByRole("link", { name: nav.myNotes }).click();
    await expect(page.getByRole("heading", { level: 1, name: t.notes.title })).toBeVisible();
    expect(errors).toEqual([]);
  });
});
