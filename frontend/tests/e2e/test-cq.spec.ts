import { expect, test, type Page } from "@playwright/test";

import { catalogs, format, trackBrowserErrors } from "./support/i18n";
import {
  closeTestWindow,
  newWorld,
  seedAcademicTree,
  seedContentItem,
  seedTest,
  setClassAccess,
  setRolePermissions,
  signInAs,
} from "./support/stub";

/**
 * L6.3 CQ answering and manual grading against the TEST-ONLY stub API (stub-test.mjs mirrors the contract). A Student
 * answers a mixed MCQ + CQ test (typed answers autosaved per part and recovered on reload); nothing of the grade or the
 * model answer before the release, and the closed window alone releases nothing. A grader (`exam.grade`) sees a blind,
 * numbered queue, claims the attempt, sees the answers with the model answers and marking guides, and grades each part;
 * `exam.manage` releases once the window has closed and every part is graded. The Student then sees MCQ and CQ results
 * separately, the comment and the model answer — never a marking guide. No console or CSP errors.
 */

const CLASS_6 = "00000000-0000-7000-8000-000000001006";
const en = catalogs.en;
const text = en.test.student;
const grading = en.test.grading;

test.describe.configure({ timeout: 90_000 });

const confirm = (page: Page, name: string) =>
  page.getByRole("alertdialog").getByRole("button", { name }).click();

const both = (english: string) => [
  { languageCode: "bn", text: `${english} (বাংলা)` },
  { languageCode: "en", text: english },
];

test("a mixed test: CQ answers autosave, a blind grader grades, the explicit release shows separate results without marking guides", async ({
  page,
  browser,
  baseURL,
}) => {
  const errors = trackBrowserErrors(page);
  const world = newWorld();
  const { user } = await signInAs(page.context(), "Student", { language: "en", world });
  await setClassAccess(world, user.id, { approved: [CLASS_6] });
  await seedAcademicTree(world, [
    { classId: CLASS_6, names: { bn: "গণিত", en: "Mathematics" }, chapters: [] },
  ]);
  const { id: mcq } = await seedContentItem(world, {
    anchorKind: "Class",
    anchorId: CLASS_6,
    classId: CLASS_6,
    translations: [
      { languageCode: "bn", title: "এমসিকিউ", body: "Pick (বাংলা)?" },
      { languageCode: "en", title: "MCQ label", body: "Pick?" },
    ],
    question: {
      options: ["A", "B"].map((letter, index) => ({
        isCorrect: index === 0,
        texts: both(`Option ${letter}`),
      })),
    },
  });
  const { id: cq } = await seedContentItem(world, {
    anchorKind: "Class",
    anchorId: CLASS_6,
    classId: CLASS_6,
    translations: [
      { languageCode: "bn", title: "সিকিউ", body: "উদ্দীপক পড়ো।" },
      { languageCode: "en", title: "CQ label", body: "Read the stimulus." },
    ],
    cqQuestion: {
      parts: [
        {
          marks: 3,
          prompts: both("Explain the idea"),
          modelAnswers: both("SECRET-MODEL first"),
          markingGuides: both("SECRET-GUIDE first"),
        },
        {
          marks: 2,
          prompts: both("Give an example"),
          modelAnswers: both("SECRET-MODEL second"),
          markingGuides: [],
        },
      ],
    },
  });
  const testId = (
    await seedTest(world, {
      anchorKind: "Class",
      anchorId: CLASS_6,
      classId: CLASS_6,
      translations: [
        { languageCode: "bn", title: "মিশ্র পরীক্ষা" },
        { languageCode: "en", title: "Mixed test" },
      ],
      questionItemIds: [mcq, cq],
      isPreview: true,
    })
  ).id;

  // The Student starts: the instructions explain written answers and the release after grading.
  await page.goto(`/student/classes/${CLASS_6}`);
  await page.getByTestId("student-tests").first().getByRole("button").first().click();
  const entry = page.getByTestId("student-test");
  await entry.getByRole("button", { name: text.start }).click();
  const dialog = page.getByRole("alertdialog");
  await expect(dialog).toContainText(text.instructionsCq);
  await expect(dialog).toContainText(text.instructionsResultsCq);
  await dialog.getByRole("button", { name: text.startNow }).click();
  await expect(page).toHaveURL(/\/student\/test-attempts\//, { timeout: 15_000 });
  const attemptUrl = page.url();
  await expect(page.getByTestId("test-question")).toHaveCount(1);
  const cqQuestion = page.getByTestId("test-cq-question");
  await expect(cqQuestion).toContainText("Read the stimulus.");
  await expect(page.getByText(/SECRET-/)).toHaveCount(0);

  // Typed answers save after a pause and come back on reload.
  const parts = cqQuestion.getByTestId("test-cq-part");
  await expect(parts).toHaveCount(2);
  await parts.nth(0).getByRole("textbox").fill("My first answer");
  await expect(parts.nth(0)).toHaveAttribute("data-save", "saved");
  await expect(parts.nth(0).getByTestId("save-status")).toHaveText(text.saved);
  await expect(parts.nth(0)).toContainText("15 / ");
  await parts.nth(1).getByRole("textbox").fill("An example");
  await parts.nth(1).getByRole("textbox").blur();
  await expect(parts.nth(1)).toHaveAttribute("data-save", "saved");
  await page.getByTestId("test-question").getByRole("radio").first().check();
  await expect(page.getByTestId("test-question")).toHaveAttribute("data-save", "saved");
  await page.reload();
  await expect(parts.nth(0).getByRole("textbox")).toHaveValue("My first answer");
  await expect(page.getByText(format(text.answered, { answered: "2", total: "2" }))).toBeVisible();

  await page.getByRole("button", { name: text.submit }).click();
  await confirm(page, text.submit);
  await expect(page.getByTestId("attempt-finished")).toHaveText(text.submittedMessage);
  await expect(page.getByTestId("results-available-at")).toHaveText(text.resultsAfterGrading);
  await expect(page.getByText(/SECRET-/)).toHaveCount(0);

  // A grader with exam.grade and exam.manage, in another browser.
  const adminContext = await browser.newContext({ baseURL });
  const admin = await adminContext.newPage();
  const adminErrors = trackBrowserErrors(admin);
  await setRolePermissions(world, "AcademicAdmin", ["exam.manage", "exam.grade"]);
  await signInAs(adminContext, "AcademicAdmin", { language: "en", world });
  const openGrading = async () => {
    await admin.goto(`/admin/content/class/${CLASS_6}`);
    const card = admin.getByTestId("admin-test").filter({ hasText: "Mixed test" });
    await expect(card.getByText(en.test.admin.cq)).toBeVisible();
    const panel = card.getByTestId("grading-panel");
    await panel.getByRole("button", { name: grading.show }).click();
    return panel;
  };
  let panel = await openGrading();
  await expect(panel.getByText(grading.blindNote)).toBeVisible();
  const queued = panel.getByTestId("grading-attempt");
  await expect(queued).toHaveCount(1);
  await expect(queued).toContainText(format(grading.attemptLabel, { number: "1" }));
  await expect(queued).not.toContainText(user.id);
  // The window is still open: nothing to release yet.
  await expect(panel.getByRole("button", { name: grading.release })).toBeDisabled();

  await queued.getByRole("button", { name: grading.claim }).click();
  await expect(admin.getByText(grading.done.claimed, { exact: true })).toBeVisible();
  const view = panel.getByTestId("grading-attempt-view");
  await expect(view.getByTestId("grading-answer").first()).toHaveText("My first answer");
  await expect(view).toContainText("SECRET-MODEL first");
  await expect(view).toContainText("SECRET-GUIDE first");
  const gradeParts = view.getByTestId("grading-part");
  // Out of range: a hint here, before any request.
  await gradeParts.nth(0).locator("input").fill("4");
  await gradeParts.nth(0).getByRole("button", { name: grading.saveGrade }).click();
  await expect(gradeParts.nth(0)).toContainText(format(grading.marksInvalid, { max: "3" }));
  await gradeParts.nth(0).locator("input").fill("2");
  await gradeParts.nth(0).locator("textarea").fill("Well argued");
  await gradeParts.nth(0).getByRole("button", { name: grading.saveGrade }).click();
  await expect(admin.getByText(grading.done.graded, { exact: true })).toBeVisible();
  await gradeParts.nth(1).locator("input").fill("1");
  await gradeParts.nth(1).getByRole("button", { name: grading.saveGrade }).click();
  await expect(view.getByTestId("grading-attempt-marks")).toHaveText(
    format(grading.marks, { marks: "3", max: "5" }),
  );

  // L6-D17: closing the window releases nothing; the explicit release does.
  await closeTestWindow(world, testId);
  await page.goto(attemptUrl);
  await expect(page.getByTestId("results-available-at")).toHaveText(text.resultsAfterGrading);
  panel = await openGrading();
  await panel.getByRole("button", { name: grading.release }).click();
  await confirm(admin, grading.release);
  await expect(admin.getByText(grading.done.released, { exact: true })).toBeVisible();
  await expect(panel.getByTestId("results-released")).toBeVisible();

  // Released: MCQ and CQ results separately, the comment and the model answers; the marking guide never.
  await page.goto(attemptUrl);
  await expect(page.getByTestId("test-score-mcq")).toBeVisible();
  await expect(page.getByTestId("test-score-cq")).toHaveText(
    format(text.scoreCq, { marks: "3", max: "5" }),
  );
  await expect(page.getByText(text.separateResults)).toBeVisible();
  const result = page.getByTestId("test-result-cq");
  await expect(result).toContainText("Well argued");
  await expect(result.getByTestId("cq-model-answer").first()).toContainText("SECRET-MODEL first");
  await expect(page.getByText(/SECRET-GUIDE/)).toHaveCount(0);

  expect(errors).toEqual([]);
  expect(adminErrors).toEqual([]);
  await adminContext.close();
});
