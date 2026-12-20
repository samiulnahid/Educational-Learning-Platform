import { expect, test, type Page } from "@playwright/test";

import { catalogs, format, LOCALES, trackBrowserErrors, type Locale } from "./support/i18n";
import { injectFault, newWorld, seedProgress, setClassAccess, signInAs } from "./support/stub";

/**
 * L7a: Student results and progress against the TEST-ONLY stub API (stub-progress.mjs mirrors the contract; the numbers
 * are seeded, the real aggregation is integration-tested). The dashboard shows each approved class's coverage and
 * accuracy; My progress breaks a class down by subject, chapter and topic and lists the attempt history, where an
 * unreleased test shows no score and MCQ results and CQ marks are shown apart; each attempt links to its own page. A
 * revoked class disappears; no approved class is an empty state; a failed load offers a retry. Both languages,
 * desktop and mobile; no console errors.
 */

const CLASS_6 = "00000000-0000-7000-8000-000000001006";
const CLASS_9 = "00000000-0000-7000-8000-000000001009";
const QUIZ_ATTEMPT = "00000000-0000-7000-8000-00000000b001";
const TEST_ATTEMPT = "00000000-0000-7000-8000-00000000b002";
const CQ_ATTEMPT = "00000000-0000-7000-8000-00000000b003";
const CQ_ONLY_ATTEMPT = "00000000-0000-7000-8000-00000000b004";

const totals = (
  practice: [number, number, number, number],
  tests: [number, number, number, number, number, number, number],
) => ({
  practice: {
    available: practice[0],
    attempted: practice[1],
    correctCount: practice[2],
    questionCount: practice[3],
  },
  tests: {
    available: tests[0],
    attempted: tests[1],
    awaitingResults: tests[2],
    mcqCorrectCount: tests[3],
    mcqQuestionCount: tests[4],
    cqMarks: tests[5],
    cqMaxMarks: tests[6],
  },
});

const text = (locale: Locale, en: string, bn: string) => ({
  name: locale === "en" ? en : bn,
  language: locale,
  isFallback: false,
});

const p = (locale: Locale) => catalogs[locale].studentProgress;

/** A Student with Classes 6 and 9 approved, progress in Class 6 and three attempts there. */
async function studentWithProgress(page: Page, locale: Locale) {
  const world = newWorld();
  const { user } = await signInAs(page.context(), "Student", { language: locale, world });
  await setClassAccess(world, user.id, { approved: [CLASS_6, CLASS_9] });
  const classTotals = totals([4, 2, 7, 10], [3, 2, 1, 4, 5, 6, 10]);
  await seedProgress(world, user.id, {
    classes: [
      {
        classId: CLASS_6,
        totals: classTotals,
        subjects: [
          {
            id: "00000000-0000-7000-8000-00000000c001",
            text: text(locale, "Mathematics", "গণিত"),
            totals: classTotals,
            chapters: [
              {
                id: "00000000-0000-7000-8000-00000000c002",
                text: text(locale, "Algebra", "বীজগণিত"),
                totals: totals([2, 1, 3, 5], [1, 1, 1, 0, 0, 0, 0]),
                topics: [
                  {
                    id: "00000000-0000-7000-8000-00000000c003",
                    text: text(locale, "Equations", "সমীকরণ"),
                    totals: totals([1, 1, 3, 5], [0, 0, 0, 0, 0, 0, 0]),
                  },
                ],
              },
            ],
          },
        ],
      },
    ],
    attempts: [
      {
        kind: "Test",
        attemptId: CQ_ATTEMPT,
        activityId: "00000000-0000-7000-8000-00000000d003",
        classId: CLASS_6,
        title: locale === "en" ? "Mixed test" : "মিশ্র পরীক্ষা",
        language: locale,
        isFallback: false,
        status: "Submitted",
        attemptNumber: 1,
        questionCount: 3,
        startedAt: "2026-12-19T10:00:00Z",
        finishedAt: "2026-12-19T10:20:00Z",
        resultsAvailable: true,
        correctCount: 1,
        mcqQuestionCount: 2,
        cqMarks: 6,
        cqMaxMarks: 10,
      },
      {
        kind: "Test",
        attemptId: TEST_ATTEMPT,
        activityId: "00000000-0000-7000-8000-00000000d002",
        classId: CLASS_6,
        title: locale === "en" ? "Weekly test" : "সাপ্তাহিক পরীক্ষা",
        language: locale,
        isFallback: false,
        status: "Expired",
        attemptNumber: 1,
        questionCount: 3,
        startedAt: "2026-12-18T10:00:00Z",
        finishedAt: "2026-12-18T10:05:00Z",
        resultsAvailable: false,
        correctCount: null,
        mcqQuestionCount: null,
        cqMarks: null,
        cqMaxMarks: null,
      },
      {
        kind: "Quiz",
        attemptId: QUIZ_ATTEMPT,
        activityId: "00000000-0000-7000-8000-00000000d001",
        classId: CLASS_6,
        title: locale === "en" ? "Fractions practice" : "ভগ্নাংশ অনুশীলন",
        language: locale,
        isFallback: false,
        status: "Submitted",
        attemptNumber: null,
        questionCount: 5,
        startedAt: "2026-12-17T10:00:00Z",
        finishedAt: "2026-12-17T10:04:00Z",
        resultsAvailable: true,
        correctCount: 3,
        mcqQuestionCount: 5,
        cqMarks: null,
        cqMaxMarks: null,
      },
    ],
  });
  return { world, user };
}

test.describe("Student results and progress", () => {
  for (const locale of LOCALES) {
    test(`the dashboard shows each class's coverage and accuracy, MCQ and CQ apart (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      await studentWithProgress(page, locale);
      const t = p(locale);
      const academic = catalogs[locale].academic;

      await page.goto("/student");

      const cards = page.getByTestId("dashboard-class-progress");
      await expect(cards).toHaveCount(2);
      const class6 = cards.filter({ hasText: academic.classes.grade6 });
      await expect(class6.getByTestId("progress-practice")).toContainText(
        format(t.totals.quizzesAttempted, { attempted: "2", available: "4" }),
      );
      await expect(class6.getByTestId("progress-practice")).toContainText(
        format(t.percent, { value: "50" }),
      );
      await expect(class6.getByTestId("progress-practice")).toContainText(
        format(t.totals.correctOf, { correct: "7", total: "10" }),
      );
      await expect(class6.getByTestId("progress-tests")).toContainText(
        format(t.totals.correctOf, { correct: "4", total: "5" }),
      );
      await expect(class6.getByTestId("progress-cq")).toContainText(
        format(t.totals.marksOf, { marks: "6", max: "10" }),
      );
      await expect(class6.getByTestId("progress-awaiting")).toContainText(
        format(t.totals.testsAwaiting, { shown: "1" }),
      );
      // A class without numbers says so instead of showing zero percent.
      const class9 = cards.filter({ hasText: academic.classes.grade9 });
      await expect(class9.getByText(t.totals.noQuizzes)).toBeVisible();
      await expect(class9.getByText(t.totals.noTests)).toBeVisible();

      await page.getByRole("link", { name: t.dashboard.openProgress }).click();
      await expect(page).toHaveURL(/\/student\/progress$/);
      await expect(page.getByRole("heading", { level: 1, name: t.page.title })).toBeVisible();
      expect(errors).toEqual([]);
    });

    test(`My progress breaks a class down and lists its attempts; unreleased scores stay hidden (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      await studentWithProgress(page, locale);
      const t = p(locale);

      await page.goto(`/student/progress?class=${CLASS_6}`);

      const tree = page.getByTestId("class-progress");
      await expect(
        tree.getByRole("heading", { name: catalogs[locale].academic.classes.grade6 }),
      ).toBeVisible();
      const subject = tree.getByTestId("subject-progress");
      await expect(subject).toContainText(locale === "en" ? "Mathematics" : "গণিত");
      // The disclosure's label is the subject's name alone; its totals follow it and show while it is closed.
      await expect(subject.locator("summary")).toHaveText(locale === "en" ? "Mathematics" : "গণিত");
      await expect(tree.getByTestId("subject-totals")).toBeVisible();
      await expect(subject.locator("summary").getByRole("heading")).toHaveCount(0);
      await subject.locator("summary").click();
      const chapter = subject.getByTestId("chapter-progress");
      await expect(chapter).toContainText(locale === "en" ? "Algebra" : "বীজগণিত");
      await expect(chapter.getByTestId("topic-progress")).toContainText(
        format(t.totals.quizzesAttempted, { attempted: "1", available: "1" }),
      );
      // Headings never skip a level going down: class h2, chapter h3, topic h4 (tree totals are labels).
      await expect(
        chapter.getByRole("heading", { level: 3, name: locale === "en" ? "Algebra" : "বীজগণিত" }),
      ).toBeVisible();
      await expect(
        chapter.getByRole("heading", { level: 4, name: locale === "en" ? "Equations" : "সমীকরণ" }),
      ).toBeVisible();
      await expect(subject.getByRole("heading", { name: t.totals.practiceTitle })).toHaveCount(0);

      const history = page.getByRole("list", { name: t.history.listLabel });
      const items = history.getByTestId("history-item");
      await expect(items).toHaveCount(3);
      // Newest first: the released mixed test (MCQ and CQ apart), the expired unreleased test, the quiz.
      await expect(items.nth(0).getByTestId("history-result")).toHaveText(
        `${format(t.history.mcqResult, { correct: "1", total: "2" })} · ${format(t.history.cqResult, { marks: "6", max: "10" })}`,
      );
      await expect(items.nth(1)).toHaveAttribute("data-results", "hidden");
      await expect(items.nth(1).getByTestId("history-result")).toContainText(
        t.history.awaitingRelease,
      );
      await expect(items.nth(1).getByTestId("history-result")).toContainText(t.history.expired);
      await expect(items.nth(2).getByTestId("history-result")).toHaveText(
        format(t.history.mcqResult, { correct: "3", total: "5" }),
      );
      await expect(items.nth(0).getByRole("link")).toHaveAttribute(
        "href",
        new RegExp(`/student/test-attempts/${CQ_ATTEMPT}$`),
      );
      await expect(items.nth(2).getByRole("link")).toHaveAttribute(
        "href",
        new RegExp(`/student/quiz-attempts/${QUIZ_ATTEMPT}$`),
      );

      // Filters: tests only, then quizzes only.
      // Scoped to the filter group: the user menu's name can contain the same word.
      const filters = page.getByRole("group", { name: t.history.filterLabel });
      await filters.getByRole("button", { name: t.history.filters.tests, exact: true }).click();
      await expect(items).toHaveCount(2);
      await filters.getByRole("button", { name: t.history.filters.quizzes, exact: true }).click();
      await expect(items).toHaveCount(1);

      // Another class: its own (empty) breakdown and history.
      await page
        .getByRole("group", { name: t.page.chooseClass })
        .getByRole("button", { name: catalogs[locale].academic.classes.grade9, exact: true })
        .click();
      await expect(page.getByText(t.tree.emptyTitle)).toBeVisible();
      await expect(page.getByText(t.history.emptyTitle)).toBeVisible();
      expect(errors).toEqual([]);
    });
  }

  test("a test with CQs only shows its CQ marks and no MCQ line", async ({ page }) => {
    const world = newWorld();
    const { user } = await signInAs(page.context(), "Student", { language: "en", world });
    await setClassAccess(world, user.id, { approved: [CLASS_6] });
    const cqOnly = totals([0, 0, 0, 0], [1, 1, 0, 0, 0, 7, 10]);
    await seedProgress(world, user.id, {
      classes: [{ classId: CLASS_6, totals: cqOnly, subjects: [] }],
      attempts: [
        {
          kind: "Test",
          attemptId: CQ_ONLY_ATTEMPT,
          activityId: "00000000-0000-7000-8000-00000000d004",
          classId: CLASS_6,
          title: "Creative test",
          language: "en",
          isFallback: false,
          status: "Submitted",
          attemptNumber: 1,
          questionCount: 2,
          startedAt: "2026-12-19T10:00:00Z",
          finishedAt: "2026-12-19T10:30:00Z",
          resultsAvailable: true,
          correctCount: 0,
          mcqQuestionCount: 0,
          cqMarks: 7,
          cqMaxMarks: 10,
        },
      ],
    });
    const t = p("en");

    await page.goto("/student");
    const card = page.getByTestId("dashboard-class-progress");
    await expect(card.getByTestId("progress-cq")).toContainText(
      format(t.totals.marksOf, { marks: "7", max: "10" }),
    );
    await expect(card.getByTestId("progress-mcq")).toHaveCount(0);
    // The dashboard's totals sit one level below the class heading.
    await expect(card.getByRole("heading", { level: 4, name: t.totals.testsTitle })).toBeVisible();

    await page.goto("/student/progress");
    const item = page.getByTestId("history-item");
    await expect(item.getByTestId("history-result")).toHaveText(
      format(t.history.cqResult, { marks: "7", max: "10" }),
    );
  });

  test("the navigation opens My progress", async ({ page }) => {
    await studentWithProgress(page, "en");
    await page.goto("/student");
    const nav = catalogs.en.navigation.panels.myProgress;
    const link = page.getByRole("link", { name: nav }).first();
    if (!(await link.isVisible())) {
      await page
        .getByRole("button", { name: catalogs.en.navigation.panels.openNavigation })
        .click();
    }
    await page.getByRole("link", { name: nav }).first().click();
    await expect(page).toHaveURL(/\/student\/progress$/);
  });

  test("a revoked class disappears at once", async ({ page }) => {
    const { world, user } = await studentWithProgress(page, "en");
    await setClassAccess(world, user.id, { approved: [CLASS_9], revoked: [CLASS_6] });

    await page.goto("/student/progress");

    await expect(
      page.getByTestId("class-progress").getByRole("heading", { name: "Class 9" }),
    ).toBeVisible();
    await expect(page.getByRole("button", { name: "Class 6", exact: true })).toHaveCount(0);
    await expect(page.getByText(p("en").history.emptyTitle)).toBeVisible();
  });

  test("without an approved class, both views are empty states", async ({ page }) => {
    const world = newWorld();
    await signInAs(page.context(), "Student", { language: "en", world });
    const t = p("en");

    await page.goto("/student");
    await expect(page.getByRole("heading", { name: t.dashboard.emptyTitle })).toBeVisible();
    await page.goto("/student/progress");
    await expect(page.getByRole("heading", { name: t.dashboard.emptyTitle })).toBeVisible();
  });

  test("a failed load offers a retry that recovers", async ({ page }) => {
    const { world } = await studentWithProgress(page, "en");
    await injectFault(world, {
      method: "GET",
      path: "/api/v1/me/progress",
      action: "respond",
      status: 500,
      times: 3,
    });

    await page.goto("/student");

    await expect(
      page.getByRole("heading", { name: catalogs.en.studentAcademic.states.loadErrorTitle }),
    ).toBeVisible({ timeout: 20_000 });
    await page.getByRole("button", { name: catalogs.en.common.actions.tryAgain }).click();
    await expect(page.getByTestId("dashboard-class-progress")).toHaveCount(2);
  });
});
