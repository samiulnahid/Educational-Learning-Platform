import { expect, test, type Page } from "@playwright/test";

import { catalogs, format, LOCALES, trackBrowserErrors, type Locale } from "./support/i18n";
import {
  newWorld,
  seedAcademicTree,
  seedContentItem,
  seedQuiz,
  setClassAccess,
  setRolePermissions,
  signInAs,
} from "./support/stub";

/**
 * L4 MCQ questions and L5 practice quizzes against the TEST-ONLY stub API (stub-content.mjs, stub-quiz.mjs mirror the
 * contract). Admin: an author writes a question (single or multiple correct options, both languages) that has no
 * preview or files; `quiz.manage` creates, publishes and archives a quiz, and the publish check is explained;
 * `content.preview` makes it a free preview. Student: a free-preview quiz starts and resumes, never shows the key or the
 * explanation before submission, grades on submit and shows the result; a locked quiz has no start. No console or CSP
 * errors.
 */

const CLASS_6 = "00000000-0000-7000-8000-000000001006";

const en = catalogs.en;

async function adminWith(page: Page, permissions: string[]) {
  const world = newWorld();
  await setRolePermissions(world, "AcademicAdmin", permissions);
  const { user } = await signInAs(page.context(), "AcademicAdmin", { language: "en", world });
  return { world, user };
}

const question = (
  stem: string,
  correct: number[],
  difficulty: "Easy" | "Medium" | "Hard" = "Medium",
) => ({
  anchorKind: "Class" as const,
  anchorId: CLASS_6,
  classId: CLASS_6,
  translations: [
    { languageCode: "bn", title: `${stem} লেবেল`, body: `${stem} (বাংলা)?` },
    { languageCode: "en", title: `${stem} label`, body: `${stem}?` },
  ],
  question: {
    difficulty,
    options: ["A", "B", "C"].map((letter, index) => ({
      isCorrect: correct.includes(index),
      texts: [
        { languageCode: "bn", text: `${letter} বিকল্প` },
        { languageCode: "en", text: `${stem} option ${letter}` },
      ],
    })),
    explanations: [
      { languageCode: "bn", text: "SECRET-EXPLANATION ব্যাখ্যা" },
      { languageCode: "en", text: "SECRET-EXPLANATION because" },
    ],
  },
});

test.describe("MCQ questions", () => {
  test("an author writes a multiple-answer question; it has no preview or files and warns on exact duplicates", async ({
    page,
  }) => {
    const errors = trackBrowserErrors(page);
    const { world } = await adminWith(page, [
      "content.author",
      "content.preview",
      "content.review",
    ]);
    await seedContentItem(world, question("What is two plus two", [0]));

    await page.goto(`/admin/content/class/${CLASS_6}`);
    await page.getByRole("button", { name: en.content.anchor.newQuestion }).click();
    const form = page
      .locator("form")
      .filter({ has: page.getByLabel(en.content.question.stem).first() });
    // Nothing filled: the default language is asked for.
    await form.getByRole("button", { name: en.content.anchor.createDraft }).click();
    await expect(
      form.getByText(en.content.questionValidation.defaultLanguageRequired).first(),
    ).toBeVisible();

    await page.locator("#new-question-bn-label").fill("দুই যোগ দুই");
    await page.locator("#new-question-bn-stem").fill("What is two plus two (বাংলা)?");
    await page.locator("#new-question-en-label").fill("Two plus two");
    await page.locator("#new-question-en-stem").fill("What is two plus two?");
    await page.locator("#new-question-bn-explanation").fill("কারণ ২ + ২ = ৪");
    await page.locator("#new-question-option-0-bn").fill("৪");
    await page.locator("#new-question-option-1-bn").fill("চার");
    await page.getByLabel(format(en.content.question.optionCorrect, { number: String(2) })).check();
    await page.getByRole("button", { name: en.content.question.addOption }).click();
    await page.locator("#new-question-option-2-bn").fill("৫");
    await page.locator("#new-question-tags").fill("Arithmetic, Sums");
    await form.getByRole("button", { name: en.content.anchor.createDraft }).click();

    await expect(page).toHaveURL(/\/admin\/content\/items\//);
    const view = page.getByTestId("question-view");
    await expect(view.getByText(en.content.question.correct)).toHaveCount(4); // 2 correct options × 2 language blocks
    await expect(view.getByText("arithmetic", { exact: true })).toBeVisible();
    // OB-41: the exact same English stem exists already — a warning, nothing merged.
    await expect(page.getByTestId("duplicate-warning")).toContainText("What is two plus two label");
    // A question is never a free preview and has no files.
    await expect(page.getByRole("heading", { name: en.content.preview.title })).toHaveCount(0);
    await expect(page.getByRole("heading", { name: en.content.files.heading })).toHaveCount(0);

    // Edit the Draft: the editor starts from the saved question.
    await page.getByRole("button", { name: en.content.actions.edit }).click();
    await expect(page.locator("[id^='edit-'][id$='-option-1-bn']")).toHaveValue("চার");
    await page.getByRole("button", { name: en.content.actions.saveDraft }).click();
    // The duplicate warning is also a status region; the save confirmation is the other one.
    await expect(
      page.getByRole("status").filter({ hasText: en.content.done.saveDraft }),
    ).toHaveCount(1);

    // The anchor lists it with its type.
    await page.goto(`/admin/content/class/${CLASS_6}`);
    await expect(page.getByText(en.content.contentTypes.McqQuestion).first()).toBeVisible();
    expect(errors).toEqual([]);
  });
});

test.describe("quizzes (admin)", () => {
  test("quiz.manage creates a quiz that another administrator must publish, and publishes another author's quiz once enough questions exist; content.preview makes it a free preview", async ({
    page,
  }) => {
    // The early publish is refused with a 422 on purpose; the browser logs that failed resource.
    const errors = trackBrowserErrors(page, { allowFailedResources: true });
    const { world } = await adminWith(page, ["quiz.manage", "content.preview"]);
    await seedContentItem(world, question("Q one", [0], "Easy"));

    await page.goto(`/admin/content/class/${CLASS_6}`);
    // No content permission besides content.preview: still the items; quiz.manage adds the quizzes.
    const quizzes = page.getByTestId("anchor-quizzes");
    await expect(quizzes.getByRole("heading", { name: en.quiz.admin.emptyTitle })).toBeVisible();
    await quizzes.getByRole("button", { name: en.quiz.admin.newQuiz }).click();
    await page.locator("#new-quiz-bn-title").fill("অনুশীলন");
    await page.locator("#new-quiz-en-title").fill("Practice");
    await page.locator("#new-quiz-rule-0-count").fill("2");
    await quizzes.getByRole("button", { name: en.quiz.admin.createDraft }).click();
    await expect(quizzes.getByRole("status")).toHaveText(en.quiz.done.created);

    // Reviewer ≠ author: the author edits their own Draft but is never offered its publication.
    const mine = quizzes
      .getByRole("article")
      .filter({ has: page.getByRole("heading", { name: "Practice", exact: true }) });
    await expect(mine.getByText(en.quiz.status.Draft, { exact: true })).toBeVisible();
    await expect(mine.getByRole("button", { name: en.quiz.admin.edit })).toBeVisible();
    await expect(mine.getByRole("button", { name: en.quiz.admin.publish })).toHaveCount(0);
    await expect(mine.getByText(en.quiz.admin.reviewRequired)).toBeVisible();

    // Another administrator's Draft: this administrator reviews and publishes it, but does not edit it.
    await seedQuiz(world, {
      anchorKind: "Class",
      anchorId: CLASS_6,
      classId: CLASS_6,
      translations: [
        { languageCode: "bn", title: "পর্যালোচনার কুইজ" },
        { languageCode: "en", title: "Quiz to review" },
      ],
      rules: [{ questionCount: 2 }],
      status: "Draft",
    });
    await page.reload();
    const card = quizzes
      .getByRole("article")
      .filter({ has: page.getByRole("heading", { name: "Quiz to review", exact: true }) });
    await expect(card.getByText(en.quiz.status.Draft, { exact: true })).toBeVisible();
    await expect(card.getByRole("button", { name: en.quiz.admin.edit })).toHaveCount(0);
    await expect(card.getByText(en.quiz.admin.reviewRequired)).toHaveCount(0);
    await expect(
      card.getByText(format(en.quiz.admin.available, { count: String(1) })),
    ).toBeVisible();
    await card.getByRole("button", { name: en.quiz.admin.publish }).click();
    await page
      .getByRole("alertdialog")
      .getByRole("button", { name: en.quiz.admin.publish })
      .click();
    await expect(quizzes.getByRole("alert")).toHaveText(
      en.quiz.errors.assessment_quiz_not_enough_questions,
    );

    await seedContentItem(world, question("Q two", [1], "Hard"));
    await page.reload();
    await expect(
      card.getByText(format(en.quiz.admin.available, { count: String(2) })),
    ).toBeVisible();
    await card.getByRole("button", { name: en.quiz.admin.publish }).click();
    await page
      .getByRole("alertdialog")
      .getByRole("button", { name: en.quiz.admin.publish })
      .click();
    await expect(quizzes.getByRole("status")).toHaveText(en.quiz.done.publish);
    await expect(card.getByText(en.quiz.status.Published, { exact: true })).toBeVisible();
    // Published: no edit.
    await expect(card.getByRole("button", { name: en.quiz.admin.edit })).toHaveCount(0);

    await card.getByRole("button", { name: en.quiz.admin.setPreview }).click();
    await expect(quizzes.getByRole("status")).toHaveText(en.quiz.done.previewSet);
    await expect(card.getByText(en.quiz.status.Preview, { exact: true })).toBeVisible();

    await card.getByRole("button", { name: en.quiz.admin.archive }).click();
    await page
      .getByRole("alertdialog")
      .getByRole("button", { name: en.quiz.admin.archive })
      .click();
    await expect(card.getByText(en.quiz.status.Archived, { exact: true })).toBeVisible();
    await expect(card.getByRole("button")).toHaveCount(0);
    expect(errors).toEqual([]);
  });

  test("without quiz.manage or content.preview there is no quiz section; quiz.manage alone opens the page", async ({
    page,
  }) => {
    const { world } = await adminWith(page, ["content.author"]);
    await page.goto(`/admin/content/class/${CLASS_6}`);
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
    await expect(page.getByTestId("anchor-quizzes")).toHaveCount(0);

    await setRolePermissions(world, "AcademicAdmin", ["quiz.manage"]);
    await page.reload();
    await expect(page.getByTestId("anchor-quizzes")).toBeVisible();
    await expect(page.getByRole("button", { name: en.content.anchor.newNote })).toHaveCount(0);
    await expect(page.getByText(en.content.anchor.quizOnlyDescription)).toBeVisible();
  });
});

/** A Student with Class 6 approved, a subject, two published questions on the class, a preview and a locked quiz. */
async function studentWithQuizzes(page: Page, locale: Locale) {
  const world = newWorld();
  const { user } = await signInAs(page.context(), "Student", { language: locale, world });
  await setClassAccess(world, user.id, { approved: [CLASS_6] });
  await seedAcademicTree(world, [
    { classId: CLASS_6, names: { bn: "গণিত", en: "Mathematics" }, chapters: [] },
  ]);
  await seedContentItem(world, question("Single", [1]));
  await seedContentItem(world, question("Multiple", [0, 2]));
  const translations = (en: string, bn: string) => [
    { languageCode: "bn", title: bn },
    { languageCode: "en", title: en },
  ];
  await seedQuiz(world, {
    anchorKind: "Class",
    anchorId: CLASS_6,
    classId: CLASS_6,
    translations: translations("Free practice", "ফ্রি অনুশীলন"),
    rules: [{ questionCount: 2 }],
    isPreview: true,
  });
  await seedQuiz(world, {
    anchorKind: "Class",
    anchorId: CLASS_6,
    classId: CLASS_6,
    translations: translations("Paid practice", "পেইড অনুশীলন"),
    rules: [{ questionCount: 1 }],
  });
  return { world, user };
}

test.describe("quizzes (Student)", () => {
  for (const locale of LOCALES) {
    test(`a free-preview quiz is answered, graded once and explained only after submission (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      await studentWithQuizzes(page, locale);
      const text = catalogs[locale].quiz.student;

      await page.goto(`/student/classes/${CLASS_6}`);
      const toggle = page.getByTestId("student-quizzes").first().getByRole("button");
      await toggle.click();
      const entries = page.getByTestId("student-quiz");
      await expect(entries).toHaveCount(2);
      await expect(entries.first()).toHaveAttribute("data-access", "Preview");
      await expect(entries.nth(1)).toHaveAttribute("data-access", "Locked");
      // Only the L9a bookmark toggle: no start or resume action.
      await expect(entries.nth(1).getByRole("button")).toHaveCount(1);
      await expect(entries.nth(1).getByTestId("bookmark-toggle").getByRole("button")).toHaveCount(
        1,
      );
      for (const action of [text.start, text.resume]) {
        await expect(entries.nth(1).getByRole("button", { name: action })).toHaveCount(0);
      }
      await expect(page.getByText(text.lockedNote)).toBeVisible();

      await entries.first().getByRole("button", { name: text.start }).click();
      await expect(page).toHaveURL(/\/student\/quiz-attempts\//);
      const questions = page.getByTestId("attempt-question");
      await expect(questions).toHaveCount(2);
      // Never the key or the explanation before submission.
      await expect(page.getByText(/SECRET-EXPLANATION/)).toHaveCount(0);

      // Answer only the single-answer question, wrongly (its correct option is B): pick A.
      const single = questions.filter({
        has: page.getByText(locale === "en" ? "Single?" : "Single (বাংলা)?"),
      });
      await single.getByRole("radio").first().check();
      const optionA = await single.locator("label").first().textContent();
      const answeredWrong = !(optionA ?? "").includes(locale === "en" ? "option B" : "B বিকল্প");
      await expect(
        page.getByText(format(text.answered, { answered: "1", total: "2" })),
      ).toBeVisible();

      // One unanswered: a confirmation first.
      await page.getByRole("button", { name: text.submit }).click();
      await expect(page.getByRole("alertdialog")).toContainText(text.confirmUnansweredTitle);
      await page.getByRole("alertdialog").getByRole("button", { name: text.submit }).click();

      await expect(page.getByTestId("attempt-score")).toHaveText(
        format(text.score, { correct: answeredWrong ? "0" : "1", total: "2" }),
      );
      await expect(page.getByText(/SECRET-EXPLANATION/).first()).toBeVisible();
      await expect(page.getByText(text.unanswered)).toBeVisible();

      // Back to the class: the latest result is shown and a new attempt can start.
      await page.goto(`/student/classes/${CLASS_6}`);
      await page.getByTestId("student-quizzes").first().getByRole("button").click();
      await expect(page.getByTestId("student-quiz").first()).toContainText(
        format(text.lastResult, { correct: answeredWrong ? "0" : "1", total: "2", date: "" })
          .split("(")[0]!
          .trim(),
      );
      expect(errors).toEqual([]);
    });
  }

  test("an attempt in progress is resumed, not restarted", async ({ page }) => {
    await studentWithQuizzes(page, "en");
    const text = en.quiz.student;
    await page.goto(`/student/classes/${CLASS_6}`);
    await page.getByTestId("student-quizzes").first().getByRole("button").click();
    await page
      .getByTestId("student-quiz")
      .first()
      .getByRole("button", { name: text.start })
      .click();
    await expect(page).toHaveURL(/\/student\/quiz-attempts\//);
    const first = page.url();

    await page.goto(`/student/classes/${CLASS_6}`);
    await page.getByTestId("student-quizzes").first().getByRole("button").click();
    await page
      .getByTestId("student-quiz")
      .first()
      .getByRole("button", { name: text.resume })
      .click();
    await expect(page).toHaveURL(first);
  });
});
