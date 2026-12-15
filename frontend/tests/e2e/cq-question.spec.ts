import { expect, test, type Page } from "@playwright/test";

import { catalogs, format, trackBrowserErrors } from "./support/i18n";
import { newWorld, setRolePermissions, signInAs } from "./support/stub";

/**
 * L6.2 CQs against the TEST-ONLY stub API (stub-content.mjs mirrors the contract). An author writes a CQ in both
 * languages with sub-questions, marks, model answers and an optional marking guide; reorders and removes
 * sub-questions; the admin view shows the total marks and the confidential model answers; a CQ has no preview, files or
 * duplicate warning; submitting without a model answer in the default language is refused with its own message, and
 * succeeds once it is added. No console or CSP errors.
 */

const CLASS_6 = "00000000-0000-7000-8000-000000001006";

const en = catalogs.en;

async function author(page: Page) {
  const world = newWorld();
  await setRolePermissions(world, "AcademicAdmin", [
    "content.author",
    "content.preview",
    "content.review",
  ]);
  await signInAs(page.context(), "AcademicAdmin", { language: "en", world });
  return world;
}

test.describe("CQs", () => {
  test("an author writes a CQ with sub-questions and marks; it is submitted only with model answers", async ({
    page,
  }) => {
    // The refused submission (422) is expected; nothing else may fail.
    const errors = trackBrowserErrors(page, { allowFailedResources: true });
    await author(page);

    await page.goto(`/admin/content/class/${CLASS_6}`);
    await page.getByRole("button", { name: en.content.anchor.newCq }).click();
    const form = page.locator("form").filter({ has: page.locator("#new-cq-bn-stem") });

    // Nothing filled: the default language and the first prompt are asked for.
    await form.getByRole("button", { name: en.content.anchor.createDraft }).click();
    await expect(
      form.getByText(en.content.cqValidation.defaultLanguageRequired).first(),
    ).toBeVisible();
    await expect(form.getByText(en.content.cqValidation.promptRequired).first()).toBeVisible();

    await page.locator("#new-cq-bn-label").fill("সৃজনশীল ১");
    await page.locator("#new-cq-bn-stem").fill("রহিম একটি বাগান করল। (উদ্দীপক)");
    await page.locator("#new-cq-en-label").fill("Creative question 1");
    await page.locator("#new-cq-en-stem").fill("Rahim made a garden. (stimulus)");
    await page.locator("#new-cq-part-0-prompts-bn").fill("সালোকসংশ্লেষণ কী?");
    await page.locator("#new-cq-part-0-modelAnswers-bn").fill("SECRET-ANSWER উদ্ভিদের খাদ্য তৈরি");
    await page.locator("#new-cq-part-0-markingGuides-en").fill("SECRET-GUIDE one mark per point");

    // Marks are whole numbers from 1 to 20.
    await page.locator("#new-cq-part-0-marks").fill("21");
    await form.getByRole("button", { name: en.content.anchor.createDraft }).click();
    await expect(form.getByText(en.content.cqValidation.marksInvalid)).toBeVisible();
    await page.locator("#new-cq-part-0-marks").fill("2");

    // Two more sub-questions; the last one is moved up, then the middle one removed.
    await page.getByRole("button", { name: en.content.cq.addPart }).click();
    await page.locator("#new-cq-part-1-prompts-bn").fill("দ্বিতীয় প্রশ্ন");
    await page.locator("#new-cq-part-1-marks").fill("3");
    await page.getByRole("button", { name: en.content.cq.addPart }).click();
    await page.locator("#new-cq-part-2-prompts-bn").fill("তৃতীয় প্রশ্ন");
    await page.locator("#new-cq-part-2-marks").fill("4");
    await expect(page.getByTestId("cq-total-marks")).toHaveText("Total: 9 marks");
    await page.getByRole("button", { name: format(en.content.cq.moveUp, { number: "3" }) }).click();
    await expect(page.locator("#new-cq-part-1-prompts-bn")).toHaveValue("তৃতীয় প্রশ্ন");
    await page
      .getByRole("button", { name: format(en.content.cq.removePart, { number: "3" }) })
      .click();
    await page.locator("#new-cq-tags").fill("Biology, Plants");
    await form.getByRole("button", { name: en.content.anchor.createDraft }).click();

    await expect(page).toHaveURL(/\/admin\/content\/items\//);
    const view = page.getByTestId("cq-view");
    await expect(view.getByText("Total: 6 marks")).toBeVisible();
    await expect(view.getByText("biology", { exact: true })).toBeVisible();
    await expect(view.getByText(en.content.cq.confidential)).toBeVisible();
    await expect(view.getByText("SECRET-ANSWER উদ্ভিদের খাদ্য তৈরি")).toBeVisible();
    await expect(view.getByText("SECRET-GUIDE one mark per point")).toBeVisible();
    // One sub-question still lacks its model answer in the default language.
    await expect(view.getByText("One sub-question has no model answer")).toBeVisible();
    // A CQ is never a free preview, has no files and no duplicate warning.
    await expect(page.getByRole("heading", { name: en.content.preview.title })).toHaveCount(0);
    await expect(page.getByRole("heading", { name: en.content.files.heading })).toHaveCount(0);
    await expect(page.getByTestId("duplicate-warning")).toHaveCount(0);

    // Submitting without every model answer is refused with the CQ's own message.
    await page.getByRole("button", { name: en.content.actions.submit }).click();
    await expect(page.getByText(en.content.errors.content_cq_question_incomplete)).toBeVisible();

    // Edit the Draft: the editor starts from the saved CQ, in part order.
    await page.getByRole("button", { name: en.content.actions.edit }).click();
    await expect(page.locator("[id^='edit-'][id$='-part-1-prompts-bn']")).toHaveValue(
      "তৃতীয় প্রশ্ন",
    );
    await expect(page.locator("[id^='edit-'][id$='-part-1-marks']")).toHaveValue("4");
    await page.locator("[id^='edit-'][id$='-part-1-modelAnswers-bn']").fill("তৃতীয় উত্তর");
    await page.getByRole("button", { name: en.content.actions.saveDraft }).click();
    await expect(
      page.getByRole("status").filter({ hasText: en.content.done.saveDraft }),
    ).toHaveCount(1);
    await expect(view.getByText("One sub-question has no model answer")).toHaveCount(0);

    await page.getByRole("button", { name: en.content.actions.submit }).click();
    await expect(page.getByRole("status").filter({ hasText: en.content.done.submit })).toHaveCount(
      1,
    );

    // The anchor lists it with its type.
    await page.goto(`/admin/content/class/${CLASS_6}`);
    await expect(page.getByText(en.content.contentTypes.CqQuestion, { exact: true })).toBeVisible();
    expect(errors).toEqual([]);
  });
});
