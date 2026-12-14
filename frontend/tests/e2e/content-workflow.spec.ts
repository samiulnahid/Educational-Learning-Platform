import {
  expect,
  test,
  type Browser,
  type BrowserContext,
  type Locator,
  type Page,
  type Request,
  type Response,
} from "@playwright/test";

import { catalogs, trackBrowserErrors } from "./support/i18n";
import { injectFault, type Language, newWorld, setRolePermissions, signInAs } from "./support/stub";

/**
 * C0 follow-up: the later steps of the content workflow in the browser, against the TEST-ONLY stub API
 * (stub-content.mjs mirrors the contract). Each test checks the real UI action, the request body the browser
 * sends, and the state shown after the answer: request revision, retract, withdraw (category and reason
 * required), supersede, restore (including a refusal from the API), archive a version, archive an item (including
 * a refusal), and a stale save (409, nothing overwritten). Author and reviewer offers are checked where they
 * differ. Every test uses its own stub world with two AcademicAdmins holding all three content permissions.
 */

const en = catalogs.en.content;
const CLASS_6 = "00000000-0000-7000-8000-000000001006";
const CONTENT = ["content.author", "content.review", "content.withdraw"];
const ITEM_URL = /\/admin\/content\/items\/([0-9a-f-]{36})$/;

type Actor = { context: BrowserContext; page: Page; errors: string[] };

/**
 * Every browser context the current test opened and has not closed yet. `close()` checks a context's browser errors
 * and closes it; `test.afterEach` closes whatever is left, so a test that fails part-way (or a failed error check)
 * never leaves its contexts open until the worker exits, and the browser errors of a failed test are attached to its
 * report instead of being lost (C0 Defect A, L1).
 */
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

/** Two AcademicAdmins of a fresh world with all three content permissions: the author and an independent reviewer. */
async function team(browser: Browser) {
  const world = newWorld();
  await setRolePermissions(world, "AcademicAdmin", CONTENT);
  return { world, author: await actor(browser, world), reviewer: await actor(browser, world) };
}

/** The card of version `number` on an item page (an `article` named by its heading). */
const versionCard = (page: Page, number: number) =>
  page.getByRole("article", { name: `Version ${number}`, exact: true });

const status = (page: Page) => page.getByRole("status");

/** The id of the version a card shows (its heading id is `version-<id>-heading`). */
const versionIdOf = (card: Locator) =>
  card.evaluate((element) =>
    element.getAttribute("aria-labelledby")!.replace(/^version-|-heading$/g, ""),
  );

/** The app's error alert (not the Next.js route announcer, which also has role="alert"). */
const alertOf = (page: Page) => page.locator('[data-slot="alert"][role="alert"]');

/** The JSON body of the next browser request to a path ending in `suffix`, captured while `act` runs. */
async function bodyOf(page: Page, method: string, suffix: string, act: () => Promise<void>) {
  const request = page.waitForRequest(
    (candidate: Request) =>
      candidate.method() === method && new URL(candidate.url()).pathname.endsWith(suffix),
  );
  await act();
  return (await request).postDataJSON() as Record<string, unknown>;
}

/** Records every browser request whose path ends in `suffix` (to prove that none was sent). */
function watch(page: Page, suffix: string) {
  const seen: string[] = [];
  page.on("request", (request) => {
    if (new URL(request.url()).pathname.endsWith(suffix)) seen.push(request.method());
  });
  return seen;
}

/** The author creates a Bangla TextNote on Class 6 and lands on its item page; returns the item id. */
async function createNote(page: Page, title: string, body = "লেখা") {
  await page.goto(`/admin/content/class/${CLASS_6}`);
  await page.getByRole("button", { name: en.anchor.newNote }).click();
  await page.locator("#new-note-bn-title").fill(title);
  await page.locator("#new-note-bn-body").fill(body);
  await page.getByRole("button", { name: en.anchor.createDraft }).click();
  await expect(page).toHaveURL(ITEM_URL, { timeout: 15_000 });
  await expect(page.getByRole("heading", { level: 1 })).toHaveText(title);
  const itemId = ITEM_URL.exec(page.url())?.[1];
  if (!itemId) throw new Error(`Not an item page: ${page.url()}`);
  return itemId;
}

async function confirm(page: Page, label: string) {
  await page.getByRole("alertdialog").getByRole("button", { name: label, exact: true }).click();
}

async function submit(page: Page, number = 1) {
  await versionCard(page, number).getByRole("button", { name: en.actions.submit }).click();
  await expect(status(page)).toHaveText(en.done.submit);
}

async function publish(page: Page, itemId: string, number = 1) {
  await page.goto(`/admin/content/items/${itemId}`);
  await versionCard(page, number)
    .getByRole("button", { name: en.actions.approveAndPublish })
    .click();
  await confirm(page, en.actions.approveAndPublish);
  await expect(status(page)).toHaveText(en.done.publish);
}

/** v1 by the author, published by the reviewer; then v2 from v1 with a new title, published too (v1 Superseded). */
async function publishTwoVersions(author: Page, reviewer: Page) {
  const itemId = await createNote(author, "প্রথম সংস্করণ");
  await submit(author);
  await publish(reviewer, itemId);

  await author.goto(`/admin/content/items/${itemId}`);
  const created = await bodyOf(author, "POST", "/versions", () =>
    versionCard(author, 1).getByRole("button", { name: "New version from version 1" }).click(),
  );
  expect(Object.keys(created).sort()).toEqual(["sourceVersionId", "version"]); // Defect B
  await expect(status(author)).toHaveText(en.done.newVersion);
  const v2 = versionCard(author, 2);
  await v2.getByRole("button", { name: en.actions.edit }).click();
  await v2.getByRole("textbox", { name: en.editor.title }).first().fill("দ্বিতীয় সংস্করণ");
  const saved = await bodyOf(author, "PUT", await versionIdOf(v2), () =>
    v2.getByRole("button", { name: en.actions.saveDraft }).click(),
  );
  expect(Object.keys(saved).sort()).toEqual(["translations", "version"]); // Defect B
  await expect(status(author)).toHaveText(en.done.saveDraft);
  await submit(author, 2);
  await publish(reviewer, itemId, 2);
  return itemId;
}

/** The state badge of a version card (not the same words in its review history). */
const stateOf = (card: Locator, state: keyof typeof en.states) =>
  expect(
    card.locator('[data-slot="badge"]').getByText(en.states[state], { exact: true }),
  ).toBeVisible();

/** The item's status badge, in its labelled group (hidden earlier routes kept by Next.js are excluded). */
const itemStatus = (page: Page) => page.getByRole("group", { name: en.item.stateLabel });

/**
 * Defect A, L3: tab 1 of the author opens the draft's editor and types text it never saves; then `change` alters the
 * version in a second tab of the same author, and tab 1 learns of it from a real background refetch (tab 1 must have
 * a fake clock installed before its first page load: its data goes stale after 30 s). Returns tab 1's version card.
 */
async function editWhileChangedElsewhere(
  author: Actor,
  itemId: string,
  unsaved: string,
  change: (second: Page) => Promise<void>,
) {
  const second = await author.context.newPage();
  await second.goto(`/admin/content/items/${itemId}`);
  const card = versionCard(author.page, 1);
  await card.getByRole("button", { name: en.actions.edit }).click();
  const title = card.getByRole("textbox", { name: en.editor.title }).first();
  await title.fill(unsaved);
  await expect(title).toHaveValue(unsaved);
  await expect(card.getByText(en.editor.leftDraft)).toHaveCount(0);

  await change(second);
  const refetched = author.page.waitForResponse(
    (response) =>
      response.request().method() === "GET" &&
      new URL(response.url()).pathname === `/api/v1/content/items/${itemId}`,
  );
  await author.page.clock.fastForward(31_000);
  await author.page.evaluate(() => window.dispatchEvent(new Event("visibilitychange")));
  await refetched;
  return card;
}

/**
 * Defect A, L3: the left-draft notice is shown, no editor field and no Save remain, and the unsaved text appears
 * nowhere on the page: the card shows only the saved title. A version that is neither open nor published (e.g.
 * Archived) has its text loaded on demand (C0 read path): `textOnDemand` opens it first.
 */
async function expectLeftDraft(
  page: Page,
  card: Locator,
  savedTitle: string,
  unsaved: string,
  { textOnDemand = false } = {},
) {
  await expect(card.getByRole("status")).toHaveText(new RegExp(escapeRegExp(en.editor.leftDraft)));
  await expect(card.getByRole("textbox")).toHaveCount(0);
  await expect(card.getByRole("button", { name: en.actions.saveDraft })).toHaveCount(0);
  if (textOnDemand) {
    await expect(card.getByRole("heading", { level: 4 })).toHaveCount(0);
    await card.getByRole("button", { name: en.version.showText }).click();
  }
  await expect(card.getByRole("heading", { level: 4 })).toHaveText(savedTitle);
  await expect(page.getByText(unsaved)).toHaveCount(0);
}

async function close(...actors: Actor[]) {
  for (const closing of actors) {
    expect(closing.errors).toEqual([]);
    const index = open.indexOf(closing);
    if (index >= 0) open.splice(index, 1);
    await closing.context.close();
  }
}

test.describe("content workflow (C0 follow-up)", () => {
  test.slow(); // two browser contexts against a production build

  // Playwright hooks take the fixtures object first; none is needed here.
  test.afterEach(async ({}, testInfo) => {
    const leftover = open.splice(0);
    for (const { context, errors } of leftover) {
      if (testInfo.status !== testInfo.expectedStatus && errors.length > 0) {
        await testInfo.attach("browser-errors", {
          body: errors.join("\n"),
          contentType: "text/plain",
        });
      }
      await context.close().catch(() => undefined);
    }
  });

  test("request revision: a comment is required; the version becomes final and the author starts a new one", async ({
    browser,
  }) => {
    const { author, reviewer } = await team(browser);
    const itemId = await createNote(author.page, "সংশোধনের নোট");
    await submit(author.page);
    // The author is never offered reviewing their own submission.
    await expect(
      versionCard(author.page, 1).getByRole("button", { name: en.actions.requestRevision }),
    ).toHaveCount(0);

    await reviewer.page.goto(`/admin/content/items/${itemId}`);
    const card = versionCard(reviewer.page, 1);
    const sent = watch(reviewer.page, "/request-revision");
    await card.getByRole("button", { name: en.actions.requestRevision }).click();
    await card.getByRole("button", { name: en.actions.requestRevision }).last().click();
    await expect(card.getByText(en.validation.textRequired)).toBeVisible();
    expect(sent).toEqual([]);

    await card
      .getByRole("textbox", { name: en.forms.revisionComment })
      .fill("  উদাহরণ যোগ করুন।  ");
    const body = await bodyOf(reviewer.page, "POST", "/request-revision", () =>
      card.getByRole("button", { name: en.actions.requestRevision }).last().click(),
    );
    // The comment is trimmed as the API trims it. The body is exactly the request contract { version, comment }: the
    // item and version ids travel in the URL only (C0 Defect B).
    expect(Object.keys(body).sort()).toEqual(["comment", "version"]);
    expect(JSON.stringify(body)).not.toContain(itemId);
    expect(JSON.stringify(body)).not.toContain(await versionIdOf(card));
    expect(body.comment).toBe("উদাহরণ যোগ করুন।");
    expect(typeof body.version).toBe("string");
    await expect(status(reviewer.page)).toHaveText(en.done.requestRevision);
    await stateOf(card, "RevisionRequested");
    await expect(card.getByText("উদাহরণ যোগ করুন।")).toBeVisible();

    await author.page.reload();
    const authorCard = versionCard(author.page, 1);
    await stateOf(authorCard, "RevisionRequested");
    await expect(authorCard.getByRole("button", { name: en.actions.edit })).toHaveCount(0);
    await expect(authorCard.getByRole("button", { name: en.actions.submit })).toHaveCount(0);
    await expect(
      authorCard.getByRole("button", { name: "New version from version 1" }),
    ).toBeVisible();
    await close(author, reviewer);
  });

  test("retract: only the author is offered it; after confirmation the version is final", async ({
    browser,
  }) => {
    const { author, reviewer } = await team(browser);
    const itemId = await createNote(author.page, "প্রত্যাহারের নোট");
    await submit(author.page);

    await reviewer.page.goto(`/admin/content/items/${itemId}`);
    await expect(
      versionCard(reviewer.page, 1).getByRole("button", { name: en.actions.retract }),
    ).toHaveCount(0);

    const card = versionCard(author.page, 1);
    await card.getByRole("button", { name: en.actions.retract }).click();
    await expect(author.page.getByRole("alertdialog")).toContainText(en.confirm.retractDescription);
    const body = await bodyOf(author.page, "POST", "/retract", () =>
      confirm(author.page, en.actions.retract),
    );
    expect(Object.keys(body)).toEqual(["version"]);
    await expect(status(author.page)).toHaveText(en.done.retract);
    await stateOf(card, "Retracted");
    await expect(card.getByRole("button", { name: en.actions.submit })).toHaveCount(0);
    await expect(card.getByRole("button", { name: en.actions.retract })).toHaveCount(0);
    // A Retracted version is still visible to reviewers, and nothing can be approved.
    await reviewer.page.reload();
    await stateOf(versionCard(reviewer.page, 1), "Retracted");
    await expect(
      versionCard(reviewer.page, 1).getByRole("button", { name: en.actions.approveAndPublish }),
    ).toHaveCount(0);
    await close(author, reviewer);
  });

  test("withdraw: category and reason are both required; afterwards nothing is published", async ({
    browser,
  }) => {
    const { author, reviewer } = await team(browser);
    const itemId = await createNote(author.page, "প্রত্যাহৃত নোট");
    await submit(author.page);
    await publish(reviewer.page, itemId);

    const page = reviewer.page;
    const card = versionCard(page, 1);
    const sent = watch(page, "/withdraw");
    await card.getByRole("button", { name: en.actions.withdraw }).click();
    const submitWithdraw = () =>
      card.getByRole("button", { name: en.actions.withdraw }).last().click();
    await submitWithdraw();
    await expect(card.getByText(en.validation.categoryRequired)).toBeVisible();
    await expect(card.getByText(en.validation.textRequired)).toBeVisible();
    await card.getByLabel(en.forms.withdrawCategory).selectOption("FactualError");
    await submitWithdraw();
    await expect(card.getByText(en.validation.categoryRequired)).toHaveCount(0);
    await expect(card.getByText(en.validation.textRequired)).toBeVisible();
    expect(sent).toEqual([]);

    await card
      .getByRole("textbox", { name: en.forms.withdrawReason })
      .fill("দ্বিতীয় অনুচ্ছেদে ভুল তারিখ।");
    const body = await bodyOf(page, "POST", "/withdraw", submitWithdraw);
    expect(Object.keys(body).sort()).toEqual(["category", "reason", "version"]); // ids in the URL only (Defect B)
    expect(body).toMatchObject({
      category: "FactualError",
      reason: "দ্বিতীয় অনুচ্ছেদে ভুল তারিখ।",
    });
    expect(typeof body.version).toBe("string");
    await expect(status(page)).toHaveText(en.done.withdraw);
    await stateOf(card, "Withdrawn");
    await expect(card.getByText(en.categories.FactualError, { exact: true })).toBeVisible();
    await expect(card.getByText("দ্বিতীয় অনুচ্ছেদে ভুল তারিখ।")).toBeVisible();
    await expect(
      itemStatus(page).getByText(en.itemStatus.NotPublished, { exact: true }),
    ).toBeVisible();
    await expect(card.getByRole("button", { name: en.actions.withdraw })).toHaveCount(0);
    await close(author, reviewer);
  });

  test("supersede: approving a second version supersedes the first and the item shows the new one", async ({
    browser,
  }) => {
    const { author, reviewer } = await team(browser);
    await publishTwoVersions(author.page, reviewer.page);

    const page = reviewer.page;
    await stateOf(versionCard(page, 2), "Published");
    await stateOf(versionCard(page, 1), "Superseded");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("দ্বিতীয় সংস্করণ");
    await expect(
      itemStatus(page).getByText(en.itemStatus.Published, { exact: true }),
    ).toBeVisible();
    // Restore is offered only while nothing is published.
    await expect(
      versionCard(page, 1).getByRole("button", { name: en.actions.restore }),
    ).toHaveCount(0);
    await close(author, reviewer);
  });

  test("history text on demand: a Superseded version's text loads only when asked; a failed load can be retried (English and Bangla)", async ({
    browser,
  }) => {
    const bn = catalogs.bn.content;
    const { world, author, reviewer } = await team(browser);
    const itemId = await publishTwoVersions(author.page, reviewer.page);
    const page = reviewer.page;
    const v1 = versionCard(page, 1);
    const versionId = await versionIdOf(v1);
    const versionPath = `/api/v1/content/items/${itemId}/versions/${versionId}`;
    const fetched = watch(page, `/versions/${versionId}`);

    // The published version's text is in the item detail; the Superseded one's is not, and nothing is fetched for it.
    await stateOf(v1, "Superseded");
    await expect(versionCard(page, 2).getByRole("heading", { level: 4 })).toHaveText(
      "দ্বিতীয় সংস্করণ",
    );
    await expect(v1.getByRole("heading", { level: 4 })).toHaveCount(0);
    const show = v1.getByRole("button", { name: en.version.showText });
    await expect(show).toHaveAttribute("aria-expanded", "false");
    expect(fetched).toEqual([]);

    // A failed load is explained and can be retried (a 4xx is not retried automatically).
    await injectFault(world, {
      method: "GET",
      path: versionPath,
      action: "respond",
      status: 404,
      code: "content.version.not_found",
    });
    await show.click();
    await expect(v1.getByRole("alert")).toContainText(en.version.textError);
    await v1.getByRole("button", { name: en.version.textRetry }).click();
    await expect(v1.getByRole("heading", { level: 4 })).toHaveText("প্রথম সংস্করণ");
    await expect(v1.getByRole("alert")).toHaveCount(0);
    expect(fetched).toEqual(["GET", "GET"]);

    // Hiding and showing again reuses the loaded text.
    await v1.getByRole("button", { name: en.version.hideText }).click();
    await expect(v1.getByRole("heading", { level: 4 })).toHaveCount(0);
    await v1.getByRole("button", { name: en.version.showText }).click();
    await expect(v1.getByRole("heading", { level: 4 })).toHaveText("প্রথম সংস্করণ");
    expect(fetched).toEqual(["GET", "GET"]);

    // The same in Bangla.
    const bnReviewer = await actor(browser, world, "bn");
    await bnReviewer.page.goto(`/admin/content/items/${itemId}`);
    const bnV1 = bnReviewer.page.getByRole("article", {
      name: bn.version.title.replace(/\{number[^}]*\}/, "1"),
      exact: true,
    });
    await bnV1.getByRole("button", { name: bn.version.showText }).click();
    await expect(bnV1.getByRole("heading", { level: 4 })).toHaveText("প্রথম সংস্করণ");
    await expect(bnV1.getByRole("button", { name: bn.version.hideText })).toHaveAttribute(
      "aria-expanded",
      "true",
    );
    await close(author, reviewer, bnReviewer);
  });

  test("restore: after a withdrawal an independent reviewer restores the earlier version; the API's refusal is shown", async ({
    browser,
  }) => {
    const { world, author, reviewer } = await team(browser);
    const itemId = await publishTwoVersions(author.page, reviewer.page);
    const page = reviewer.page;
    await versionCard(page, 2).getByRole("button", { name: en.actions.withdraw }).click();
    await versionCard(page, 2).getByLabel(en.forms.withdrawCategory).selectOption("Other");
    await versionCard(page, 2)
      .getByRole("textbox", { name: en.forms.withdrawReason })
      .fill("পুরনো তথ্য।");
    await versionCard(page, 2).getByRole("button", { name: en.actions.withdraw }).last().click();
    await expect(status(page)).toHaveText(en.done.withdraw);

    // The author of version 1 is not offered restoring it.
    await author.page.reload();
    await stateOf(versionCard(author.page, 1), "Superseded");
    await expect(
      versionCard(author.page, 1).getByRole("button", { name: en.actions.restore }),
    ).toHaveCount(0);

    const card = versionCard(page, 1);
    await card.getByRole("button", { name: en.actions.restore }).click();
    await card.getByRole("button", { name: en.actions.restore }).last().click();
    await expect(card.getByText(en.validation.textRequired)).toBeVisible();
    await card.getByRole("textbox", { name: en.forms.restoreReason }).fill("সংস্করণ ১ সঠিক ছিল।");

    // A refusal from the API is explained and changes nothing on the page.
    const versionId = await versionIdOf(card);
    await injectFault(world, {
      method: "POST",
      path: `/api/v1/content/items/${itemId}/versions/${versionId}/restore`,
      action: "respond",
      status: 422,
      code: "content.restore.published_version_exists",
    });
    await card.getByRole("button", { name: en.actions.restore }).last().click();
    await expect(alertOf(page)).toHaveText(en.errors.content_restore_published_version_exists);
    await stateOf(card, "Superseded");

    const body = await bodyOf(page, "POST", "/restore", () =>
      card.getByRole("button", { name: en.actions.restore }).last().click(),
    );
    expect(Object.keys(body).sort()).toEqual(["reason", "version"]); // ids in the URL only (Defect B)
    expect(body).toMatchObject({ reason: "সংস্করণ ১ সঠিক ছিল।" });
    await expect(status(page)).toHaveText(en.done.restore);
    await stateOf(card, "Published");
    await stateOf(versionCard(page, 2), "Withdrawn");
    await expect(card.getByText(en.decisions.Restored, { exact: true })).toBeVisible();
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("প্রথম সংস্করণ");
    await close(author, reviewer);
  });

  test("archive a version: only its author archives it, after confirmation; it is final", async ({
    browser,
  }) => {
    const { author, reviewer } = await team(browser);
    const itemId = await createNote(author.page, "আর্কাইভ সংস্করণ");

    // A Draft is the author's only: the reviewer cannot even open the item.
    await reviewer.page.goto(`/admin/content/items/${itemId}`);
    await expect(reviewer.page.getByRole("heading", { level: 1 })).toHaveText(
      en.view.notFoundTitle,
    );

    const card = versionCard(author.page, 1);
    await card.getByRole("button", { name: en.actions.archiveVersion }).click();
    await expect(author.page.getByRole("alertdialog")).toContainText(
      en.confirm.archiveVersionDescription,
    );
    const body = await bodyOf(author.page, "POST", "/archive", () =>
      confirm(author.page, en.actions.archiveVersion),
    );
    expect(Object.keys(body)).toEqual(["version"]);
    await expect(status(author.page)).toHaveText(en.done.archiveVersion);
    await stateOf(card, "Archived");
    for (const action of [en.actions.edit, en.actions.submit, en.actions.archiveVersion]) {
      await expect(card.getByRole("button", { name: action, exact: true })).toHaveCount(0);
    }
    await close(author, reviewer);
  });

  test("archive an item: refused while a draft is open (the API's answer is shown), then final", async ({
    browser,
  }) => {
    const { author, reviewer } = await team(browser);
    const itemId = await createNote(author.page, "আর্কাইভ আইটেম");
    const page = author.page;

    // With an open draft the API refuses; the page shows why and the item stays Active.
    await page.getByRole("button", { name: en.actions.archiveItem }).click();
    await confirm(page, en.actions.archiveItem);
    await expect(alertOf(page)).toHaveText(en.errors.content_item_has_open_version);
    await expect(
      itemStatus(page).getByText(en.itemStatus.NotPublished, { exact: true }),
    ).toBeVisible();

    await versionCard(page, 1).getByRole("button", { name: en.actions.archiveVersion }).click();
    await confirm(page, en.actions.archiveVersion);
    await expect(status(page)).toHaveText(en.done.archiveVersion);

    await page.getByRole("button", { name: en.actions.archiveItem }).click();
    await expect(page.getByRole("alertdialog")).toContainText(en.confirm.archiveItemDescription);
    const body = await bodyOf(page, "POST", `/items/${itemId}/archive`, () =>
      confirm(page, en.actions.archiveItem),
    );
    expect(Object.keys(body)).toEqual(["version"]);
    await expect(status(page)).toHaveText(en.done.archiveItem);
    await expect(itemStatus(page).getByText(en.itemStatus.Archived, { exact: true })).toBeVisible();
    await expect(page.getByRole("button", { name: en.actions.archiveItem })).toHaveCount(0);
    await expect(page.getByRole("button", { name: /New version from version/ })).toHaveCount(0);
    await close(author, reviewer);
  });

  test("stale save: a save with an outdated token is refused with the conflict message, and the newer text is kept", async ({
    browser,
  }) => {
    const { author, reviewer } = await team(browser);
    const itemId = await createNote(author.page, "মূল শিরোনাম");
    // A second tab of the same author, both editing the same draft.
    const second = await author.context.newPage();
    await second.goto(`/admin/content/items/${itemId}`);

    const editIn = async (page: Page, title: string) => {
      const card = versionCard(page, 1);
      if ((await card.getByRole("button", { name: en.actions.saveDraft }).count()) === 0) {
        await card.getByRole("button", { name: en.actions.edit }).click();
      }
      await card.getByRole("textbox", { name: en.editor.title }).first().fill(title);
    };
    await editIn(author.page, "প্রথম ট্যাবের শিরোনাম");
    await editIn(second, "দ্বিতীয় ট্যাবের শিরোনাম");

    await versionCard(second, 1).getByRole("button", { name: en.actions.saveDraft }).click();
    await expect(status(second)).toHaveText(en.done.saveDraft);

    const responsePromise = author.page.waitForResponse(
      (response) =>
        response.request().method() === "PUT" &&
        /\/api\/v1\/content\/items\/[^/]+\/versions\/[^/]+$/.test(new URL(response.url()).pathname),
    );
    await versionCard(author.page, 1).getByRole("button", { name: en.actions.saveDraft }).click();
    expect((await responsePromise).status()).toBe(409);
    await expect(alertOf(author.page)).toHaveText(en.editor.conflict);

    // Nothing was overwritten: after a reload both tabs show the text saved first.
    for (const page of [author.page, second]) {
      await page.reload();
      await expect(page.getByRole("heading", { level: 1 })).toHaveText("দ্বিতীয় ট্যাবের শিরোনাম");
    }
    await close(author, reviewer);
  });
  test("editing session: a background refetch never replaces the token the editor started with (Defect A)", async ({
    browser,
  }) => {
    const { author, reviewer } = await team(browser);
    // A fake clock in tab 1 lets the test make its data stale (staleTime 30 s) without waiting.
    await author.page.clock.install();
    const itemId = await createNote(author.page, "মূল শিরোনাম");
    const second = await author.context.newPage();
    await second.goto(`/admin/content/items/${itemId}`);
    const isSave = (response: Response) =>
      response.request().method() === "PUT" &&
      new URL(response.url()).pathname.startsWith(`/api/v1/content/items/${itemId}/versions/`);
    const tokenOf = (detail: { versions: { number: number; version: string }[] }) =>
      detail.versions.find((version) => version.number === 1)!.version;
    const titleField = (page: Page) =>
      versionCard(page, 1).getByRole("textbox", { name: en.editor.title }).first();
    const saveButton = (page: Page) =>
      versionCard(page, 1).getByRole("button", { name: en.actions.saveDraft });

    // 1–2. Tab 1 opens the editor (token T1) and types its own text.
    await versionCard(author.page, 1).getByRole("button", { name: en.actions.edit }).click();
    await titleField(author.page).fill("প্রথম ট্যাবের শিরোনাম");

    // 3. Tab 2 saves the same draft with T1; the API answers with T2.
    await versionCard(second, 1).getByRole("button", { name: en.actions.edit }).click();
    await titleField(second).fill("দ্বিতীয় ট্যাবের শিরোনাম");
    const savedInSecond = second.waitForResponse(isSave);
    await saveButton(second).click();
    const secondResponse = await savedInSecond;
    expect(secondResponse.status()).toBe(200);
    const t1 = (secondResponse.request().postDataJSON() as { version: string }).version;
    const t2 = tokenOf(await secondResponse.json());
    expect(t2).not.toBe(t1);

    // 4. Tab 1's data goes stale and a real background refetch (tab focus) delivers T2 while the editor stays open.
    const refetched = author.page.waitForResponse(
      (response) =>
        response.request().method() === "GET" &&
        new URL(response.url()).pathname === `/api/v1/content/items/${itemId}`,
    );
    await author.page.clock.fastForward(31_000);
    await author.page.evaluate(() => window.dispatchEvent(new Event("visibilitychange")));
    expect(tokenOf(await (await refetched).json())).toBe(t2);
    await expect(author.page.getByRole("heading", { level: 1 })).toHaveText(
      "দ্বিতীয় ট্যাবের শিরোনাম",
    );

    // 5. The text typed in tab 1 is untouched.
    await expect(titleField(author.page)).toHaveValue("প্রথম ট্যাবের শিরোনাম");

    // 6–8. Saving still sends T1 and is refused, also when retried; the conflict guidance is shown.
    for (let attempt = 1; attempt <= 2; attempt++) {
      const attemptResponse = author.page.waitForResponse(isSave);
      await saveButton(author.page).click();
      const response = await attemptResponse;
      expect(
        (response.request().postDataJSON() as { version: string }).version,
        `attempt ${attempt}`,
      ).toBe(t1);
      expect(response.status(), `attempt ${attempt}`).toBe(409);
      await expect(alertOf(author.page)).toHaveText(en.editor.conflict);
      await expect(titleField(author.page)).toHaveValue("প্রথম ট্যাবের শিরোনাম");
    }

    // 9. Tab 2's saved text is intact in both tabs.
    await second.reload();
    await expect(second.getByRole("heading", { level: 1 })).toHaveText("দ্বিতীয় ট্যাবের শিরোনাম");
    await expect(author.page.getByRole("heading", { level: 1 })).toHaveText(
      "দ্বিতীয় ট্যাবের শিরোনাম",
    );

    // 10. Cancel and reopen: the editor loads the latest text and token, and a save now succeeds.
    await versionCard(author.page, 1).getByRole("button", { name: en.actions.cancel }).click();
    await versionCard(author.page, 1).getByRole("button", { name: en.actions.edit }).click();
    await expect(titleField(author.page)).toHaveValue("দ্বিতীয় ট্যাবের শিরোনাম");
    await titleField(author.page).fill("তৃতীয় শিরোনাম");
    const reopenedSave = author.page.waitForResponse(isSave);
    await saveButton(author.page).click();
    const reopened = await reopenedSave;
    expect((reopened.request().postDataJSON() as { version: string }).version).toBe(t2);
    expect(reopened.status()).toBe(200);
    await expect(status(author.page)).toHaveText(en.done.saveDraft);
    await second.reload();
    await expect(second.getByRole("heading", { level: 1 })).toHaveText("তৃতীয় শিরোনাম");
    await close(author, reviewer);
  });

  test("restore on an archived item: offered while the item is active, never once it is archived (English and Bangla)", async ({
    browser,
  }) => {
    const bn = catalogs.bn.content;
    const { world, author, reviewer } = await team(browser);
    const bnReviewer = await actor(browser, world, "bn");
    const bnCard = (page: Page, number: number) =>
      page.getByRole("article", {
        name: bn.version.title.replace(/\{number[^}]*\}/, String(number)),
        exact: true,
      });
    const itemId = await publishTwoVersions(author.page, reviewer.page);

    // Withdraw version 2: nothing is published, so the Superseded version 1 is restorable (the valid state).
    const page = reviewer.page;
    await versionCard(page, 2).getByRole("button", { name: en.actions.withdraw }).click();
    await versionCard(page, 2).getByLabel(en.forms.withdrawCategory).selectOption("Other");
    await versionCard(page, 2)
      .getByRole("textbox", { name: en.forms.withdrawReason })
      .fill("পুরনো তথ্য।");
    await versionCard(page, 2).getByRole("button", { name: en.actions.withdraw }).last().click();
    await expect(status(page)).toHaveText(en.done.withdraw);
    await expect(
      versionCard(page, 1).getByRole("button", { name: en.actions.restore }),
    ).toBeVisible();
    await bnReviewer.page.goto(`/admin/content/items/${itemId}`);
    await expect(
      bnCard(bnReviewer.page, 1).getByRole("button", { name: bn.actions.restore }),
    ).toBeVisible();

    // The reviewer opens the restore form, then archives the item: the form and the offer both disappear, and no
    // restore request is ever sent (the API would refuse it: content.item.archived).
    const sent = watch(page, "/restore");
    await versionCard(page, 1).getByRole("button", { name: en.actions.restore }).click();
    await expect(
      versionCard(page, 1).getByRole("textbox", { name: en.forms.restoreReason }),
    ).toBeVisible();
    await page.getByRole("button", { name: en.actions.archiveItem }).click();
    await confirm(page, en.actions.archiveItem);
    await expect(status(page)).toHaveText(en.done.archiveItem);
    await expect(itemStatus(page).getByText(en.itemStatus.Archived, { exact: true })).toBeVisible();
    await stateOf(versionCard(page, 1), "Superseded");
    await expect(
      versionCard(page, 1).getByRole("button", { name: en.actions.restore }),
    ).toHaveCount(0);
    await expect(
      versionCard(page, 1).getByRole("textbox", { name: en.forms.restoreReason }),
    ).toHaveCount(0);

    await bnReviewer.page.reload();
    await expect(
      bnCard(bnReviewer.page, 1)
        .locator('[data-slot="badge"]')
        .getByText(bn.states.Superseded, { exact: true }),
    ).toBeVisible();
    await expect(
      bnCard(bnReviewer.page, 1).getByRole("button", { name: bn.actions.restore }),
    ).toHaveCount(0);
    expect(sent).toEqual([]);
    await close(author, reviewer, bnReviewer);
  });

  test("left draft: when the draft is submitted in another tab, the open editor closes with a notice (Defect A, L3)", async ({
    browser,
  }) => {
    const { author, reviewer } = await team(browser);
    // A fake clock in tab 1 lets the test make its data stale (staleTime 30 s) without waiting.
    await author.page.clock.install();
    const itemId = await createNote(author.page, "মূল শিরোনাম");

    // Tab 1 types text it never saves; tab 2 submits the draft; tab 1 refetches while its editor is open.
    const card = await editWhileChangedElsewhere(author, itemId, "অসংরক্ষিত লেখা", (second) =>
      submit(second),
    );

    // The editor is closed with an explanation instead of silently; nothing can be saved any more, and the unsaved
    // text is not shown anywhere (it is not presented as saved content).
    await stateOf(card, "Submitted");
    await expectLeftDraft(author.page, card, "মূল শিরোনাম", "অসংরক্ষিত লেখা");
    await expect(card.getByRole("button", { name: en.actions.retract })).toBeVisible();

    // Dismissing removes the notice; the version stays Submitted with the text tab 2 submitted.
    await card.getByRole("button", { name: en.actions.dismiss }).click();
    await expect(card.getByText(en.editor.leftDraft)).toHaveCount(0);
    await stateOf(card, "Submitted");
    await expect(author.page.getByRole("heading", { level: 1 })).toHaveText("মূল শিরোনাম");
    await expect(author.page.getByText("অসংরক্ষিত লেখা")).toHaveCount(0);
    await close(author, reviewer);
  });

  test("left draft: when the draft is archived in another tab, the open editor closes with the same notice (Defect A, L3)", async ({
    browser,
  }) => {
    const { author, reviewer } = await team(browser);
    await author.page.clock.install();
    const itemId = await createNote(author.page, "মূল শিরোনাম");

    // Tab 1 types text it never saves; tab 2 archives the draft (after confirmation); tab 1 refetches.
    const card = await editWhileChangedElsewhere(
      author,
      itemId,
      "অসংরক্ষিত লেখা",
      async (second) => {
        await versionCard(second, 1)
          .getByRole("button", { name: en.actions.archiveVersion })
          .click();
        await confirm(second, en.actions.archiveVersion);
        await expect(status(second)).toHaveText(en.done.archiveVersion);
      },
    );

    // The same notice; the version is final (Archived): no editor, no Save, no Edit or Submit, no unsaved text.
    await stateOf(card, "Archived");
    await expectLeftDraft(author.page, card, "মূল শিরোনাম", "অসংরক্ষিত লেখা", {
      textOnDemand: true,
    });
    for (const action of [en.actions.edit, en.actions.submit]) {
      await expect(card.getByRole("button", { name: action, exact: true })).toHaveCount(0);
    }
    await card.getByRole("button", { name: en.actions.dismiss }).click();
    await expect(card.getByText(en.editor.leftDraft)).toHaveCount(0);
    await stateOf(card, "Archived");
    await close(author, reviewer);
  });
});

const escapeRegExp = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
