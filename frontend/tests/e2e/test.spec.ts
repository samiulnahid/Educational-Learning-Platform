import { expect, test, type Page } from "@playwright/test";

import { catalogs, format, LOCALES, trackBrowserErrors, type Locale } from "./support/i18n";
import {
  closeTestWindow,
  injectFault,
  newWorld,
  seedAcademicTree,
  seedContentItem,
  seedTest,
  setClassAccess,
  setRolePermissions,
  signInAs,
} from "./support/stub";

/**
 * L6.1 timed tests against the TEST-ONLY stub API (stub-test.mjs mirrors the contract). Admin: `exam.manage` creates a
 * test with the question picker (exact questions, in order) and reserves questions; the author never publishes their own
 * test, another administrator does once every question is reserved; a reserved question in use stays reserved; unpublish
 * only before any attempt; `content.preview` designates a free preview; the schedule is shown in the viewer's labelled
 * time zone. Student: tests listed with their window; the instructions before the start; answers saved one by one (a
 * failed save is shown); no score, key or explanation before the window closes; the deadline ends the attempt; results
 * once released. No console or CSP errors.
 */

const CLASS_6 = "00000000-0000-7000-8000-000000001006";
const en = catalogs.en;

// Whole flows (several reloads, an attempt and its release) take longer than the default budget on a busy machine.
test.describe.configure({ timeout: 60_000 });

async function adminWith(page: Page, permissions: string[]) {
  const world = newWorld();
  await setRolePermissions(world, "AcademicAdmin", permissions);
  const { user } = await signInAs(page.context(), "AcademicAdmin", { language: "en", world });
  return { world, user };
}

const question = (stem: string, correct: number[]) => ({
  anchorKind: "Class" as const,
  anchorId: CLASS_6,
  classId: CLASS_6,
  translations: [
    { languageCode: "bn", title: `${stem} লেবেল`, body: `${stem} (বাংলা)?` },
    { languageCode: "en", title: `${stem} label`, body: `${stem}?` },
  ],
  question: {
    difficulty: "Medium" as const,
    options: ["A", "B", "C"].map((letter, index) => ({
      isCorrect: correct.includes(index),
      texts: [
        { languageCode: "bn", text: `${stem} ${letter} বিকল্প` },
        { languageCode: "en", text: `${stem} option ${letter}` },
      ],
    })),
    explanations: [
      { languageCode: "bn", text: "SECRET-EXPLANATION ব্যাখ্যা" },
      { languageCode: "en", text: "SECRET-EXPLANATION because" },
    ],
  },
});

const titles = (english: string, bangla: string) => [
  { languageCode: "bn", title: bangla },
  { languageCode: "en", title: english },
];

const confirm = (page: Page, name: string) =>
  page.getByRole("alertdialog").getByRole("button", { name }).click();

test.describe("timed tests (admin)", () => {
  test("exam.manage builds a test from exact questions; another administrator publishes it once every question is reserved; content.preview makes it a free preview", async ({
    page,
  }) => {
    // The refused publish and release are 422s on purpose; the browser logs those failed resources.
    const errors = trackBrowserErrors(page, { allowFailedResources: true });
    const { world } = await adminWith(page, ["exam.manage", "content.preview"]);
    const { id: first } = await seedContentItem(world, question("Q one", [0]));
    const { id: second } = await seedContentItem(world, question("Q two", [1]));
    await seedTest(world, {
      anchorKind: "Class",
      anchorId: CLASS_6,
      classId: CLASS_6,
      translations: titles("Test to review", "পর্যালোচনার পরীক্ষা"),
      questionItemIds: [first],
      status: "Draft",
    });

    await page.goto(`/admin/content/class/${CLASS_6}`);
    const section = page.getByTestId("anchor-tests");
    await expect(section.getByTestId("time-zone-note").first()).toBeVisible();
    const review = section
      .getByRole("article")
      .filter({ has: page.getByRole("heading", { name: "Test to review", exact: true }) });
    await expect(review.getByText(en.test.status.Draft, { exact: true })).toBeVisible();
    // Another administrator's Draft: published here, never edited.
    await expect(review.getByRole("button", { name: en.test.admin.edit })).toHaveCount(0);
    await expect(review.getByText(en.test.admin.notReserved)).toBeVisible();
    await review.getByRole("button", { name: en.test.admin.publish }).click();
    await confirm(page, en.test.admin.publish);
    await expect(section.getByRole("alert")).toHaveText(
      en.test.errors.assessment_test_question_not_reserved,
    );

    // A new test: the picker reserves a question (it leaves practice quizzes) and keeps the chosen order.
    await section.getByRole("button", { name: en.test.admin.newTest }).click();
    const picker = section.getByTestId("question-picker");
    const candidateOne = picker.getByTestId("candidate").filter({ hasText: "Q one label" });
    await expect(candidateOne).toHaveAttribute("data-reserved", "false");
    await picker
      .getByRole("button", { name: format(en.test.form.reserveFor, { title: "Q one label" }) })
      .click();
    await expect(candidateOne).toHaveAttribute("data-reserved", "true");
    await page.locator(`#new-test-candidate-${first}`).check();
    await page.locator(`#new-test-candidate-${second}`).check();
    await picker
      .getByRole("button", { name: format(en.test.form.moveUp, { number: String(2) }) })
      .click();
    await expect(picker.getByTestId("selected-question").first()).toContainText("Q two label");
    // Nothing titled: the default language is asked for.
    await section.getByRole("button", { name: en.test.admin.createDraft }).click();
    await expect(section.getByText(en.test.validation.defaultLanguageRequired)).toBeVisible();
    await page.locator("#new-test-bn-title").fill("সাপ্তাহিক পরীক্ষা");
    await page.locator("#new-test-en-title").fill("Weekly test");
    await page.locator("#new-test-duration").fill("20");
    await section.getByRole("button", { name: en.test.admin.createDraft }).click();
    await expect(section.getByRole("status")).toHaveText(en.test.done.created);

    // Reviewer ≠ author: the author edits their own Draft and is never offered its publication.
    const mine = section
      .getByRole("article")
      .filter({ has: page.getByRole("heading", { name: "Weekly test", exact: true }) });
    await expect(mine.getByRole("button", { name: en.test.admin.edit })).toBeVisible();
    await expect(mine.getByRole("button", { name: en.test.admin.publish })).toHaveCount(0);
    await expect(mine.getByText(en.test.admin.reviewRequired)).toBeVisible();
    await expect(mine.getByTestId("admin-test-question").first()).toContainText("Q two label");
    await expect(mine.getByText("20 minutes")).toBeVisible();

    // Q one is reserved now: the other administrator's test publishes and pins its version.
    await review.getByRole("button", { name: en.test.admin.publish }).click();
    await confirm(page, en.test.admin.publish);
    await expect(section.getByRole("status")).toHaveText(en.test.done.publish);
    await expect(review.getByText(en.test.status.Published, { exact: true })).toBeVisible();
    await expect(review.getByText(en.test.admin.pinned)).toBeVisible();
    await expect(review.getByRole("button", { name: en.test.admin.edit })).toHaveCount(0);

    // A question of a published test whose window is open stays reserved.
    await section.getByRole("button", { name: en.test.admin.newTest }).click();
    await picker
      .getByRole("button", { name: format(en.test.form.releaseFor, { title: "Q one label" }) })
      .click();
    await expect(section.getByRole("alert")).toHaveText(
      en.test.errors.assessment_reservation_in_use,
    );
    await section.getByRole("button", { name: en.content.actions.cancel }).click();

    await review.getByRole("button", { name: en.test.admin.setPreview }).click();
    await expect(section.getByRole("status")).toHaveText(en.test.done.previewSet);
    await expect(review.getByText(en.test.status.Preview, { exact: true })).toBeVisible();

    // Nobody attempted it: it can return to Draft (and loses the preview), then be archived for good.
    await review.getByRole("button", { name: en.test.admin.unpublish }).click();
    await confirm(page, en.test.admin.unpublish);
    await expect(section.getByRole("status")).toHaveText(en.test.done.unpublish);
    await expect(review.getByText(en.test.status.Draft, { exact: true })).toBeVisible();
    await expect(review.getByText(en.test.status.Preview, { exact: true })).toHaveCount(0);
    await review.getByRole("button", { name: en.test.admin.archive }).click();
    await confirm(page, en.test.admin.archive);
    await expect(review.getByText(en.test.status.Archived, { exact: true })).toBeVisible();
    await expect(review.getByRole("button")).toHaveCount(0);
    expect(errors).toEqual([]);
  });

  test("an attempted test offers archive, not unpublish; content.preview alone sees tests but cannot manage them; without either there is no test section", async ({
    page,
  }) => {
    const { world } = await adminWith(page, ["exam.manage", "content.preview"]);
    const { id } = await seedContentItem(world, question("Q one", [0]));
    await seedTest(world, {
      anchorKind: "Class",
      anchorId: CLASS_6,
      classId: CLASS_6,
      translations: titles("Running test", "চলমান পরীক্ষা"),
      questionItemIds: [id],
      isPreview: true,
      attemptCount: 2,
    });

    await page.goto(`/admin/content/class/${CLASS_6}`);
    const section = page.getByTestId("anchor-tests");
    const card = section.getByTestId("admin-test");
    await expect(card.getByTestId("attempt-count")).toHaveText("2");
    await expect(card.getByText(en.test.admin.hasAttempts)).toBeVisible();
    await expect(card.getByRole("button", { name: en.test.admin.unpublish })).toHaveCount(0);
    await expect(card.getByRole("button", { name: en.test.admin.archive })).toBeVisible();

    await setRolePermissions(world, "AcademicAdmin", ["content.preview"]);
    await page.reload();
    await expect(card).toHaveCount(1);
    await expect(section.getByRole("button", { name: en.test.admin.newTest })).toHaveCount(0);
    await expect(card.getByRole("button", { name: en.test.admin.archive })).toHaveCount(0);
    await expect(card.getByText(en.test.admin.hasAttempts)).toHaveCount(0);
    await expect(card.getByRole("button", { name: en.test.admin.clearPreview })).toBeVisible();

    // exam.manage alone opens the anchor page with the tests only (no content items, no quizzes).
    await setRolePermissions(world, "AcademicAdmin", ["exam.manage"]);
    await page.reload();
    await expect(page.getByText(en.content.anchor.testOnlyDescription)).toBeVisible();
    await expect(page.getByTestId("anchor-quizzes")).toHaveCount(0);
    await expect(card.getByRole("button", { name: en.test.admin.archive })).toBeVisible();

    await setRolePermissions(world, "AcademicAdmin", ["content.author"]);
    await page.reload();
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
    await expect(page.getByTestId("anchor-tests")).toHaveCount(0);
  });
});

test.describe("timed tests (time zone)", () => {
  test.use({ timezoneId: "Asia/Dhaka" });

  test("the schedule is shown in the viewer's time zone, labelled", async ({ page }) => {
    const { world } = await adminWith(page, ["exam.manage"]);
    const { id } = await seedContentItem(world, question("Q one", [0]));
    await seedTest(world, {
      anchorKind: "Class",
      anchorId: CLASS_6,
      classId: CLASS_6,
      translations: titles("Board test", "বোর্ড পরীক্ষা"),
      questionItemIds: [id],
      opensAt: "2030-01-01T00:00:00Z",
      closesAt: "2030-01-01T03:30:00Z",
    });
    await page.goto(`/admin/content/class/${CLASS_6}`);
    const section = page.getByTestId("anchor-tests");
    await expect(section.getByTestId("time-zone-note").first()).toHaveText(
      format(en.test.timeZoneNote, { zone: "Asia/Dhaka" }),
    );
    const times = section.getByTestId("admin-test").locator("time");
    // 00:00 and 03:30 UTC are 06:00 and 09:30 in Dhaka (UTC+6), with the zone named.
    await expect(times.nth(0)).toHaveAttribute("datetime", "2030-01-01T00:00:00.000Z");
    await expect(times.nth(0)).toContainText("06:00");
    await expect(times.nth(0)).toContainText("GMT+6");
    await expect(times.nth(1)).toContainText("09:30");
  });
});

/** A Student with Class 6 approved and three published questions on the class. */
async function studentWithQuestions(page: Page, locale: Locale) {
  const world = newWorld();
  const { user } = await signInAs(page.context(), "Student", { language: locale, world });
  await setClassAccess(world, user.id, { approved: [CLASS_6] });
  await seedAcademicTree(world, [
    { classId: CLASS_6, names: { bn: "গণিত", en: "Mathematics" }, chapters: [] },
  ]);
  const ids: string[] = [];
  for (const [stem, correct] of [
    ["Single", [1]],
    ["Multiple", [0, 2]],
  ] as const)
    ids.push((await seedContentItem(world, question(stem, [...correct]))).id);
  return { world, user, ids };
}

const openTests = async (page: Page) => {
  await page.goto(`/student/classes/${CLASS_6}`);
  await page.getByTestId("student-tests").first().getByRole("button").first().click();
  return page.getByTestId("student-test");
};

test.describe("timed tests (Student)", () => {
  for (const locale of LOCALES) {
    test(`a free-preview test: instructions, autosave, submission without results, then results once the window closes (${locale})`, async ({
      page,
    }) => {
      // The injected save failure is a 500 on purpose; the browser logs that failed resource.
      const errors = trackBrowserErrors(page, { allowFailedResources: true });
      const { world, ids } = await studentWithQuestions(page, locale);
      const text = catalogs[locale].test.student;
      const { id: free } = await seedTest(world, {
        anchorKind: "Class",
        anchorId: CLASS_6,
        classId: CLASS_6,
        translations: titles("Free test", "ফ্রি পরীক্ষা"),
        questionItemIds: ids,
        isPreview: true,
      });
      await seedTest(world, {
        anchorKind: "Class",
        anchorId: CLASS_6,
        classId: CLASS_6,
        translations: titles("Paid test", "পেইড পরীক্ষা"),
        questionItemIds: ids,
      });
      await seedTest(world, {
        anchorKind: "Class",
        anchorId: CLASS_6,
        classId: CLASS_6,
        translations: titles("Later test", "পরের পরীক্ষা"),
        questionItemIds: ids,
        isPreview: true,
        opensAt: new Date(Date.now() + 86_400_000).toISOString(),
        closesAt: new Date(Date.now() + 2 * 86_400_000).toISOString(),
      });

      const entries = await openTests(page);
      await expect(entries).toHaveCount(3);
      const freeEntry = entries.filter({ hasText: locale === "en" ? "Free test" : "ফ্রি পরীক্ষা" });
      const paid = entries.filter({ hasText: locale === "en" ? "Paid test" : "পেইড পরীক্ষা" });
      const later = entries.filter({ hasText: locale === "en" ? "Later test" : "পরের পরীক্ষা" });
      await expect(freeEntry).toHaveAttribute("data-state", "Open");
      await expect(paid).toHaveAttribute("data-access", "Locked");
      // Only the L9a bookmark toggle: no start or resume action.
      await expect(paid.getByRole("button")).toHaveCount(1);
      await expect(paid.getByTestId("bookmark-toggle").getByRole("button")).toHaveCount(1);
      for (const action of [text.start, text.startNow, text.resume]) {
        await expect(paid.getByRole("button", { name: action })).toHaveCount(0);
      }
      await expect(later).toHaveAttribute("data-state", "Upcoming");
      // Only the L9a bookmark toggle: no start or resume action.
      await expect(later.getByRole("button")).toHaveCount(1);
      await expect(later.getByTestId("bookmark-toggle").getByRole("button")).toHaveCount(1);
      for (const action of [text.start, text.startNow, text.resume]) {
        await expect(later.getByRole("button", { name: action })).toHaveCount(0);
      }
      await expect(page.getByText(text.lockedNote)).toBeVisible();
      await expect(page.getByTestId("time-zone-note").first()).toBeVisible();

      // The instructions come first; the attempt starts only on confirmation.
      await freeEntry.getByRole("button", { name: text.start }).click();
      const dialog = page.getByRole("alertdialog");
      await expect(dialog).toContainText(text.instructionsDeadline);
      await dialog.getByRole("button", { name: text.startNow }).click();
      await expect(page).toHaveURL(/\/student\/test-attempts\//, { timeout: 15_000 });
      const attemptId = page.url().split("/").pop()!;
      await expect(page.getByTestId("test-countdown")).toBeVisible();
      const questions = page.getByTestId("test-question");
      await expect(questions).toHaveCount(2);
      await expect(page.getByText(/SECRET-EXPLANATION/)).toHaveCount(0);

      // Each answer is saved as it is chosen, and the server keeps it.
      const single = questions.filter({
        has: page.getByText(locale === "en" ? "Single?" : "Single (বাংলা)?"),
      });
      await single.getByRole("radio").first().check();
      await expect(single).toHaveAttribute("data-save", "saved");
      await expect(single.getByTestId("save-status")).toHaveText(text.saved);
      await page.reload();
      await expect(single.getByRole("radio").first()).toBeChecked();

      // A failed save is shown; only saved answers count.
      const multiple = questions.filter({
        has: page.getByText(locale === "en" ? "Multiple?" : "Multiple (বাংলা)?"),
      });
      // The position is the Student's own (random) order.
      const position =
        (await questions
          .nth(0)
          .getByText(/^Multiple/)
          .count()) > 0
          ? 1
          : 2;
      await injectFault(world, {
        method: "PUT",
        path: `/api/v1/me/test-attempts/${attemptId}/answers/${position}`,
        action: "respond",
        status: 500,
      });
      await multiple.getByRole("checkbox").first().check();
      await expect(multiple).toHaveAttribute("data-save", "failed");
      const saveFailed = page.getByRole("alert").filter({ hasText: text.saveFailedHelp });
      await expect(saveFailed).toBeVisible();
      await multiple.getByRole("checkbox").first().uncheck();
      await expect(multiple).toHaveAttribute("data-save", "saved");
      await expect(saveFailed).toHaveCount(0);

      // Submitted before the window closes: no score, no key, no questions.
      await page.getByRole("button", { name: text.submit }).click();
      await confirm(page, text.submit);
      await expect(page.getByTestId("attempt-finished")).toHaveText(text.submittedMessage);
      await expect(page.getByTestId("results-available-at")).toBeVisible();
      await expect(page.getByTestId("test-score")).toHaveCount(0);
      await expect(page.getByText(/SECRET-EXPLANATION/)).toHaveCount(0);
      await expect(page.getByText(locale === "en" ? "Single?" : "Single (বাংলা)?")).toHaveCount(0);

      // The list: results pending, no attempts left (the default limit is one).
      await openTests(page);
      await expect(freeEntry.getByTestId("test-results-pending")).toBeVisible();
      await expect(freeEntry.getByText(text.noAttemptsLeft)).toBeVisible();
      await expect(freeEntry.getByTestId("test-last-result")).toHaveCount(0);

      // The window closes: the result, the key and the explanations are released.
      await closeTestWindow(world, free);
      await openTests(page);
      await expect(freeEntry).toHaveAttribute("data-state", "Closed");
      const answeredRight = await (async () => {
        await freeEntry.getByTestId("test-last-result").click();
        await expect(page).toHaveURL(new RegExp(attemptId));
        return (await page.getByTestId("test-score").textContent()) ?? "";
      })();
      expect([
        format(text.score, { correct: "0", total: "2" }),
        format(text.score, { correct: "1", total: "2" }),
      ]).toContain(answeredRight);
      await expect(page.getByTestId("test-result-question")).toHaveCount(2);
      await expect(page.getByText(/SECRET-EXPLANATION/).first()).toBeVisible();
      await expect(page.getByText(text.unanswered)).toBeVisible();
      expect(errors).toEqual([]);
    });
  }

  test("the deadline ends the attempt on the server's clock: the countdown reaches zero and the saved answers are kept", async ({
    page,
  }) => {
    test.setTimeout(90_000);
    const errors = trackBrowserErrors(page, { allowFailedResources: true });
    const { world, ids } = await studentWithQuestions(page, "en");
    const text = en.test.student;
    // The window closes in a few seconds, so the attempt's deadline is the close (min(start + 30 min, close)).
    await seedTest(world, {
      anchorKind: "Class",
      anchorId: CLASS_6,
      classId: CLASS_6,
      translations: titles("Short test", "সংক্ষিপ্ত পরীক্ষা"),
      questionItemIds: ids,
      isPreview: true,
      closesAt: new Date(Date.now() + 25_000).toISOString(),
    });
    const entries = await openTests(page);
    await entries.first().getByRole("button", { name: text.start }).click();
    await confirm(page, text.startNow);
    await expect(page).toHaveURL(/\/student\/test-attempts\//, { timeout: 15_000 });
    const single = page.getByTestId("test-question").filter({ has: page.getByText("Single?") });
    await single.getByRole("radio").nth(1).check();
    await expect(single).toHaveAttribute("data-save", "saved");

    // At zero the server is asked: the attempt is Expired and, the window being closed, released at once.
    await expect(page.getByTestId("test-score")).toBeVisible({ timeout: 45_000 });
    await expect(page.getByText(text.finishedExpired)).toBeVisible();
    await expect(page.getByTestId("test-countdown")).toHaveCount(0);
    expect(errors).toEqual([]);
  });

  test("an attempt in progress is resumed, not restarted", async ({ page }) => {
    const { world, ids } = await studentWithQuestions(page, "en");
    await seedTest(world, {
      anchorKind: "Class",
      anchorId: CLASS_6,
      classId: CLASS_6,
      translations: titles("Free test", "ফ্রি পরীক্ষা"),
      questionItemIds: ids,
      isPreview: true,
      maxAttempts: 2,
    });
    let entries = await openTests(page);
    await entries.first().getByRole("button", { name: en.test.student.start }).click();
    await confirm(page, en.test.student.startNow);
    await expect(page).toHaveURL(/\/student\/test-attempts\//, { timeout: 15_000 });
    const first = page.url();

    entries = await openTests(page);
    await expect(entries.first().getByRole("button", { name: en.test.student.start })).toHaveCount(
      0,
    );
    await entries.first().getByRole("button", { name: en.test.student.resume }).click();
    await expect(page).toHaveURL(first);
    await expect(page.getByTestId("test-countdown")).toBeVisible();
  });
});
