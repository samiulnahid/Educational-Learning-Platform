import { expect, test, type Page } from "@playwright/test";

import { catalogs, format, LOCALES, trackBrowserErrors, type Locale } from "./support/i18n";
import {
  injectFault,
  newWorld,
  seedMistakes,
  setClassAccess,
  signInAs,
  type SeededMistake,
} from "./support/stub";

/**
 * L8a: My mistakes and revision practice against the TEST-ONLY stub API (stub-mistakes.mjs mirrors the contract; the
 * mistakes are seeded, the real derivation is integration-tested). The log lists a class's open and resolved mistakes
 * with the question text only, each linking to the attempt where it was last made, and says why a mistake cannot be
 * practised; a revision of the open mistakes is answered and graded like a quiz (the key only once submitted), and a
 * correct answer resolves its mistake. A class can be chosen and is kept in the URL; a revoked class disappears; no
 * approved class is an empty state; a failed load offers a retry. Both languages, desktop and mobile; no console errors.
 */

const CLASS_6 = "00000000-0000-7000-8000-000000001006";
const CLASS_9 = "00000000-0000-7000-8000-000000001009";
const QUIZ_ATTEMPT = "00000000-0000-7000-8000-00000000b001";
const TEST_ATTEMPT = "00000000-0000-7000-8000-00000000b002";

const m = (locale: Locale) => catalogs[locale].studentMistakes;
const q = (locale: Locale) => catalogs[locale].quiz.student;

const option = (id: string, text: string) => ({ id, text });

/** The plural `log.wrongCount` text for more than one wrong answer (the helper `format` has no plurals). */
const wrongTimes = (locale: Locale, count: number) =>
  locale === "en" ? `Answered wrongly ${count} times` : `${count}বার ভুল উত্তর`;

function mistakes(locale: Locale): SeededMistake[] {
  const en = locale === "en";
  return [
    {
      versionId: "00000000-0000-7000-8000-00000000f001",
      classId: CLASS_6,
      status: "Open",
      wrongCount: 2,
      lastWrongAt: "2026-12-19T10:00:00Z",
      stem: en ? "What is 2 + 2?" : "২ + ২ = কত?",
      language: locale,
      revision: "Available",
      lastWrongKind: "Quiz",
      lastWrongAttemptId: QUIZ_ATTEMPT,
      question: {
        selectMultiple: false,
        options: [
          option("00000000-0000-7000-8000-0000000a0001", "3"),
          option("00000000-0000-7000-8000-0000000a0002", "4"),
        ],
        correctOptionIds: ["00000000-0000-7000-8000-0000000a0002"],
        explanation: en ? "Two and two make four." : "দুই আর দুই মিলে চার।",
      },
    },
    {
      versionId: "00000000-0000-7000-8000-00000000f002",
      classId: CLASS_6,
      status: "Open",
      wrongCount: 1,
      lastWrongAt: "2026-12-18T10:00:00Z",
      stem: en ? "Which is a prime number?" : "কোনটি মৌলিক সংখ্যা?",
      language: locale,
      revision: "Updated",
      lastWrongKind: "Test",
      lastWrongAttemptId: TEST_ATTEMPT,
      question: {
        selectMultiple: false,
        options: [option("00000000-0000-7000-8000-0000000a0003", "9")],
        correctOptionIds: ["00000000-0000-7000-8000-0000000a0003"],
      },
    },
    {
      versionId: "00000000-0000-7000-8000-00000000f003",
      classId: CLASS_6,
      status: "Resolved",
      wrongCount: 1,
      lastWrongAt: "2026-12-17T10:00:00Z",
      resolvedAt: "2026-12-18T12:00:00Z",
      stem: en ? "What is 10 / 2?" : "১০ / ২ = কত?",
      language: locale,
      revision: null,
      lastWrongKind: "Quiz",
      lastWrongAttemptId: QUIZ_ATTEMPT,
      question: {
        selectMultiple: false,
        options: [option("00000000-0000-7000-8000-0000000a0004", "5")],
        correctOptionIds: ["00000000-0000-7000-8000-0000000a0004"],
      },
    },
  ];
}

/** A Student with Classes 6 and 9 approved and three mistakes in Class 6. */
async function studentWithMistakes(page: Page, locale: Locale, seeded = mistakes(locale)) {
  const world = newWorld();
  const { user } = await signInAs(page.context(), "Student", { language: locale, world });
  await setClassAccess(world, user.id, { approved: [CLASS_6, CLASS_9] });
  await seedMistakes(world, user.id, seeded);
  return { world, user };
}

test.describe("Student mistakes and revision", () => {
  for (const locale of LOCALES) {
    test(`the log lists a class's mistakes; a revision resolves the one answered correctly (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      await studentWithMistakes(page, locale);
      const t = m(locale);
      const en = locale === "en";

      await page.goto("/student/mistakes");
      await expect(page.getByRole("heading", { level: 1, name: t.page.title })).toBeVisible();
      const counts = page.getByTestId("mistake-counts");
      await expect(counts).toContainText(t.counts.open);
      await expect(counts.locator("dd")).toHaveText(["2", "1", "1"]);

      // Open mistakes by default, newest first: the question text only, never its options or key.
      const log = page.getByRole("list", { name: t.log.listLabel });
      const rows = log.getByTestId("mistake");
      await expect(rows).toHaveCount(2);
      await expect(rows.nth(0)).toContainText(en ? "What is 2 + 2?" : "২ + ২ = কত?");
      await expect(rows.nth(0)).toContainText(wrongTimes(locale, 2));
      await expect(rows.nth(0)).not.toContainText(
        en ? "Two and two make four." : "দুই আর দুই মিলে চার।",
      );
      await expect(rows.nth(0).getByRole("link")).toHaveAttribute(
        "href",
        new RegExp(`/student/quiz-attempts/${QUIZ_ATTEMPT}$`),
      );
      await expect(rows.nth(1)).toHaveAttribute("data-revision", "Updated");
      await expect(rows.nth(1)).toContainText(t.revisionNote.Updated);
      await expect(rows.nth(1).getByRole("link")).toHaveAttribute(
        "href",
        new RegExp(`/student/test-attempts/${TEST_ATTEMPT}$`),
      );

      const filters = page.getByRole("group", { name: t.log.filterLabel });
      await filters.getByRole("button", { name: t.log.filters.resolved, exact: true }).click();
      await expect(rows).toHaveCount(1);
      await expect(rows.nth(0)).toHaveAttribute("data-status", "Resolved");
      await filters.getByRole("button", { name: t.log.filters.all, exact: true }).click();
      await expect(rows).toHaveCount(3);

      // A revision of the one mistake that can be practised: no key before submission.
      await page.getByRole("button", { name: t.revision.start }).click();
      await expect(page).toHaveURL(/\/student\/revision-attempts\/[0-9a-f-]{36}$/);
      await expect(page.getByRole("heading", { level: 1 })).toContainText(
        catalogs[locale].academic.classes.grade6,
      );
      await expect(page.getByTestId("attempt-question")).toHaveCount(1);
      await expect(
        page.getByText(en ? "Two and two make four." : "দুই আর দুই মিলে চার।"),
      ).toHaveCount(0);
      await page.getByRole("radio", { name: "4" }).check();
      await page.getByRole("button", { name: q(locale).submit }).click();

      await expect(page.getByTestId("attempt-score")).toHaveText(
        format(q(locale).score, { correct: "1", total: "1" }),
      );
      await expect(
        page.getByText(en ? "Two and two make four." : "দুই আর দুই মিলে চার।"),
      ).toBeVisible();
      await page.getByRole("link", { name: t.attempt.backToMistakes }).click();
      await expect(page).toHaveURL(new RegExp(`/student/mistakes\\?class=${CLASS_6}$`));
      await expect(page.getByTestId("mistake-counts").locator("dd")).toHaveText(["1", "2", "0"]);
      await expect(page.getByText(t.revision.nothingRevisable)).toBeVisible();
      expect(errors).toEqual([]);
    });
  }

  test("a wrong revision answer keeps the mistake open, counts it and links to the revision", async ({
    page,
  }) => {
    await studentWithMistakes(page, "en");
    const t = m("en");

    await page.goto("/student/mistakes");
    await page.getByRole("button", { name: t.revision.start }).click();
    await page.getByRole("radio", { name: "3" }).check();
    await page.getByRole("button", { name: q("en").submit }).click();
    await expect(page.getByTestId("attempt-score")).toHaveText(
      format(q("en").score, { correct: "0", total: "1" }),
    );
    const revisionUrl = page.url();

    await page.getByRole("link", { name: t.attempt.backToMistakes }).click();
    const first = page.getByTestId("mistake").first();
    await expect(first).toContainText(wrongTimes("en", 3));
    await expect(first.getByRole("link")).toHaveAttribute(
      "href",
      new RegExp(`${new URL(revisionUrl).pathname.replace(/^\/[a-z]{2}(?=\/)/, "")}$`),
    );
  });

  test("an unanswered question asks for confirmation; a revision in progress is resumed", async ({
    page,
  }) => {
    await studentWithMistakes(page, "en");
    const t = m("en");

    await page.goto("/student/mistakes");
    await page.getByRole("button", { name: t.revision.start }).click();
    await expect(page.getByTestId("attempt-question")).toHaveCount(1);
    const attemptUrl = page.url();

    await page.goto("/student/mistakes");
    await expect(page.getByText(t.revision.inProgressNote)).toBeVisible();
    await page.getByRole("link", { name: t.revision.resume }).click();
    await expect(page).toHaveURL(attemptUrl);

    await page.getByRole("button", { name: q("en").submit }).click();
    await expect(page.getByRole("alertdialog")).toContainText(q("en").confirmUnansweredTitle);
  });

  test("only locked mistakes: the log says why and starting explains the subscription", async ({
    page,
  }) => {
    const locked = mistakes("en").map((entry) =>
      entry.status === "Open" ? { ...entry, revision: "Locked" as const } : entry,
    );
    await studentWithMistakes(page, "en", locked);
    const t = m("en");

    await page.goto("/student/mistakes");
    await expect(page.getByTestId("mistake").first()).toContainText(t.revisionNote.Locked);
    await expect(page.getByText(t.revision.nothingRevisable)).toBeVisible();
    await expect(page.getByRole("button", { name: t.revision.start })).toHaveCount(0);
  });

  test("another class is chosen through the URL, and a revoked class disappears", async ({
    page,
  }) => {
    const { world, user } = await studentWithMistakes(page, "en");
    const t = m("en");

    await page.goto("/student/mistakes");
    await page
      .getByRole("group", { name: t.page.chooseClass })
      .getByRole("button", { name: "Class 9", exact: true })
      .click();
    await expect(page).toHaveURL(new RegExp(`\\?class=${CLASS_9}$`));
    await expect(page.getByRole("heading", { name: t.log.empty.open.title })).toBeVisible();
    await expect(page.getByText(t.revision.nothingOpen)).toBeVisible();

    await setClassAccess(world, user.id, { approved: [CLASS_9], revoked: [CLASS_6] });
    await page.goto(`/student/mistakes?class=${CLASS_6}`);
    await expect(
      page.getByTestId("class-mistakes").getByRole("heading", { name: "Class 9" }),
    ).toBeVisible();
    await expect(page.getByRole("button", { name: "Class 6", exact: true })).toHaveCount(0);
  });

  test("the navigation opens My mistakes", async ({ page }) => {
    await studentWithMistakes(page, "en");
    await page.goto("/student");
    const nav = catalogs.en.navigation.panels.myMistakes;
    const link = page.getByRole("link", { name: nav }).first();
    if (!(await link.isVisible())) {
      await page
        .getByRole("button", { name: catalogs.en.navigation.panels.openNavigation })
        .click();
    }
    await page.getByRole("link", { name: nav }).first().click();
    await expect(page).toHaveURL(/\/student\/mistakes$/);
  });

  test("without an approved class, the page is an empty state", async ({ page }) => {
    const world = newWorld();
    await signInAs(page.context(), "Student", { language: "en", world });

    await page.goto("/student/mistakes");
    await expect(page.getByRole("heading", { name: m("en").page.noClassesTitle })).toBeVisible();
  });

  test("a failed load offers a retry that recovers", async ({ page }) => {
    const { world } = await studentWithMistakes(page, "en");
    await injectFault(world, {
      method: "GET",
      path: "/api/v1/me/mistakes/summary",
      action: "respond",
      status: 500,
      times: 3,
    });

    await page.goto("/student/mistakes");

    await expect(
      page.getByRole("heading", { name: catalogs.en.studentAcademic.states.loadErrorTitle }),
    ).toBeVisible({ timeout: 20_000 });
    await page.getByRole("button", { name: catalogs.en.common.actions.tryAgain }).click();
    await expect(page.getByTestId("mistake")).toHaveCount(2);
  });
});
