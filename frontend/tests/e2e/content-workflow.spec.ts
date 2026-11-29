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
import { injectFault, newWorld, setRolePermissions, signInAs } from "./support/stub";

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

async function actor(browser: Browser, world: string): Promise<Actor> {
  const context = await browser.newContext();
  const page = await context.newPage();
  const errors = trackBrowserErrors(page, { allowFailedResources: true });
  await signInAs(context, "AcademicAdmin", { language: "en", world });
  return { context, page, errors };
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
  await versionCard(author, 1).getByRole("button", { name: "New version from version 1" }).click();
  await expect(status(author)).toHaveText(en.done.newVersion);
  const v2 = versionCard(author, 2);
  await v2.getByRole("button", { name: en.actions.edit }).click();
  await v2.getByRole("textbox", { name: en.editor.title }).first().fill("দ্বিতীয় সংস্করণ");
  await v2.getByRole("button", { name: en.actions.saveDraft }).click();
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

async function close(...actors: Actor[]) {
  for (const { context, errors } of actors) {
    expect(errors).toEqual([]);
    await context.close();
  }
}

test.describe("content workflow (C0 follow-up)", () => {
  test.slow(); // two browser contexts against a production build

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
    // The comment is trimmed as the API trims it. The request contract is { version, comment }; today the browser also
    // sends the item and version ids that are already in the URL (a known, harmless extra; see the C0 follow-ups).
    // Nothing else may be sent, and those ids must be the ones in the path.
    expect(Object.keys(body).sort()).toEqual(["comment", "itemId", "version", "versionId"]);
    expect(body.itemId).toBe(itemId);
    expect(body.versionId).toBe(await versionIdOf(card));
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
});
