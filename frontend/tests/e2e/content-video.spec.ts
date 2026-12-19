import { expect, test, type Browser, type Page } from "@playwright/test";

import { catalogs, LOCALES, trackBrowserErrors } from "./support/i18n";
import { newWorld, setRolePermissions, signInAs } from "./support/stub";

/**
 * L3.1 against the TEST-ONLY stub API (stub-content.mjs mirrors the contract, with the fake provider): video lessons
 * are offered on topics and subtopics only; an author creates one, cannot submit it before the video is ready, uploads
 * a file (progress, then processing), checks the status until it is ready and submits; an independent reviewer previews
 * it (the development placeholder) and approves and publishes it. L3.2a: the reservation declares the file's size,
 * and the upload goes to the API's own fake address with tus 1.0.0 (HEAD for the offset, then PATCH with the CSRF
 * token), as it goes to the real provider. Both languages; no console or CSP errors.
 */

const TOPIC = "00000000-0000-7000-8000-00000000a001";
const CLASS_6 = "00000000-0000-7000-8000-000000001006";
const ITEM_URL = /\/admin\/content\/items\/([0-9a-f-]{36})$/;
const UPLOAD = /\/api\/v1\/content\/video-uploads\/fake\/[0-9a-f]{64}$/;

/** Opens a page and waits for its first heading (a fresh browser context's first page can take ~40 s here). */
async function open(page: Page, url: string) {
  await page.goto(url);
  await expect(page.getByRole("heading", { level: 1 }).first()).toBeVisible({ timeout: 120_000 });
}

/** The app's error alert (not the Next.js route announcer, which also has role="alert"). */
const alertOf = (page: Page) => page.locator('[data-slot="alert"][role="alert"]');

/** `allowFailedResources`: the author's deliberate early submit answers 422, which the browser logs as a failed resource. */
async function actor(
  browser: Browser,
  world: string,
  language: "bn" | "en",
  allowFailedResources = false,
) {
  const context = await browser.newContext();
  const page = await context.newPage();
  const errors = trackBrowserErrors(page, { allowFailedResources });
  await signInAs(context, "AcademicAdmin", { language, world });
  return { context, page, errors };
}

test.describe("video lessons (admin)", () => {
  test.describe.configure({ timeout: 300_000 });

  for (const locale of LOCALES) {
    test(`an author uploads a video, waits until it is ready and submits; a reviewer previews and publishes (${locale})`, async ({
      browser,
    }) => {
      const c = catalogs[locale].content;
      const prefix = locale === "en" ? "" : "/bn";
      const world = newWorld();
      await setRolePermissions(world, "AcademicAdmin", ["content.author", "content.review"]);
      const author = await actor(browser, world, locale, true);
      const reviewer = await actor(browser, world, locale);
      try {
        // Not on a class (or subject, chapter): no video form there.
        await open(author.page, `${prefix}/admin/content/class/${CLASS_6}`);
        await expect(author.page.getByRole("button", { name: c.anchor.newNote })).toBeVisible();
        await expect(author.page.getByRole("button", { name: c.anchor.newVideo })).toHaveCount(0);

        // On a topic: a new video lesson (title and description; no lesson kind).
        await open(author.page, `${prefix}/admin/content/topic/${TOPIC}`);
        await author.page.getByRole("button", { name: c.anchor.newVideo }).click();
        await expect(author.page.locator("#new-video-kind")).toHaveCount(0);
        await author.page.locator("#new-video-bn-title").fill("সালোকসংশ্লেষণ");
        await author.page.locator("#new-video-bn-body").fill("পাতায় খাদ্য তৈরি");
        await author.page.getByRole("button", { name: c.anchor.createDraft }).click();
        await expect(author.page).toHaveURL(ITEM_URL, { timeout: 15_000 });
        const itemUrl = new URL(author.page.url()).pathname;
        await expect(author.page.getByText(c.video.none)).toBeVisible();

        // Without a ready video it cannot be submitted; the reason is explained.
        await author.page.getByRole("button", { name: c.actions.submit }).click();
        await expect(alertOf(author.page)).toContainText(c.errors.content_video_not_ready);

        // The upload: an address is reserved for the file's size; the browser asks for the offset (HEAD) and sends the
        // file (PATCH, tus 1.0.0, with the anti-forgery token); then it is processed.
        const reserve = author.page.waitForRequest(
          (request) => request.method() === "POST" && request.url().endsWith("/upload"),
        );
        const offset = author.page.waitForRequest(
          (request) => request.method() === "HEAD" && UPLOAD.test(new URL(request.url()).pathname),
        );
        const upload = author.page.waitForRequest(
          (request) => request.method() === "PATCH" && UPLOAD.test(new URL(request.url()).pathname),
        );
        await author.page.getByLabel(c.video.add).setInputFiles({
          name: "lesson.mp4",
          mimeType: "video/mp4",
          buffer: Buffer.alloc(64 * 1024, 7),
        });
        expect((await reserve).postDataJSON()).toMatchObject({ sizeBytes: 64 * 1024 });
        expect(await (await offset).headerValue("tus-resumable")).toBe("1.0.0");
        const sent = await upload;
        expect(await sent.headerValue("x-csrf-token")).toBeTruthy();
        expect(await sent.headerValue("tus-resumable")).toBe("1.0.0");
        expect(await sent.headerValue("upload-offset")).toBe("0");
        expect(await sent.headerValue("content-type")).toBe("application/offset+octet-stream");
        const panel = author.page.getByTestId("video-status");
        await expect(panel).toContainText(c.video.statuses.Processing);

        // Checked again (by hand here; the page also checks every few seconds): ready, with its duration.
        await author.page.getByRole("button", { name: c.video.refresh }).click();
        await expect(panel).toContainText(c.video.statuses.Ready);
        await expect(panel).toContainText("10:00");
        await author.page.getByRole("button", { name: c.actions.submit }).click();
        await expect(
          author.page.getByRole("status").filter({ hasText: c.done.submit }),
        ).toBeVisible();

        // The reviewer previews what was submitted (the development placeholder) and publishes it.
        await open(reviewer.page, `${prefix}${itemUrl.replace(/^\/bn/, "")}`);
        await reviewer.page.getByRole("button", { name: c.video.preview }).click();
        await expect(reviewer.page.getByText(c.video.previewPlaceholder)).toBeVisible();
        await expect(reviewer.page.getByLabel(c.video.add)).toHaveCount(0);
        await expect(reviewer.page.getByRole("button", { name: c.video.remove })).toHaveCount(0);
        await reviewer.page.getByRole("button", { name: c.actions.approveAndPublish }).click();
        await reviewer.page
          .getByRole("alertdialog")
          .getByRole("button", { name: c.actions.approveAndPublish, exact: true })
          .click();
        await expect(reviewer.page.getByTestId("video-status")).toContainText(
          c.video.statuses.Ready,
        );
        await expect(
          reviewer.page.getByRole("button", { name: c.actions.approveAndPublish }),
        ).toHaveCount(0);

        expect(author.errors).toEqual([]);
        expect(reviewer.errors).toEqual([]);
      } finally {
        await author.context.close();
        await reviewer.context.close();
      }
    });
  }
});

/** The refresh path of a version's video (the stub and the API share it). */
const REFRESH = /\/api\/v1\/content\/videos\/[^/]+\/versions\/[^/]+\/refresh$/;

/**
 * An author's page with a fake clock and a video that stays Processing: every status check is answered "Processing"
 * here (the stub never sees it) until `release()`, after which checks reach the stub, which answers Ready. The page
 * counts the checks it starts (`checks()`), in session storage, so a reload could not hide one.
 */
async function processingVideo(browser: Browser, { pause = true }: { pause?: boolean } = {}) {
  const c = catalogs.en.content;
  const world = newWorld();
  await setRolePermissions(world, "AcademicAdmin", ["content.author"]);
  const author = await actor(browser, world, "en");
  const { page } = author;
  await page.addInitScript((pattern) => {
    const refresh = new RegExp(pattern);
    const original = window.fetch.bind(window);
    window.fetch = (input, init) => {
      const url = typeof input === "string" ? input : input instanceof URL ? input.href : input.url;
      if (refresh.test(new URL(url, location.href).pathname)) {
        sessionStorage.setItem(
          "refreshChecks",
          String(Number(sessionStorage.getItem("refreshChecks") ?? "0") + 1),
        );
      }
      return original(input, init);
    };
  }, REFRESH.source);
  await page.clock.install();

  await open(page, `/admin/content/topic/${TOPIC}`);
  await page.getByRole("button", { name: c.anchor.newVideo }).click();
  await page.locator("#new-video-bn-title").fill("আলোর প্রতিফলন");
  await page.locator("#new-video-bn-body").fill("দর্পণে আলো");
  await page.getByRole("button", { name: c.anchor.createDraft }).click();
  await expect(page).toHaveURL(ITEM_URL, { timeout: 15_000 });

  // `processing`: the answer to a check (set once the reservation is known); `released`: checks then reach the stub.
  const state: { released: boolean; processing?: Record<string, unknown> } = { released: false };
  await page.route(REFRESH, (route) =>
    state.released || !state.processing
      ? route.fallback()
      : route.fulfill({
          status: 200,
          contentType: "application/json",
          json: { ...state.processing, statusChangedAt: new Date().toISOString() },
        }),
  );
  const reserved = page.waitForResponse(
    (response) => response.request().method() === "POST" && response.url().endsWith("/upload"),
  );
  await page.getByLabel(c.video.add).setInputFiles({
    name: "lesson.mp4",
    mimeType: "video/mp4",
    buffer: Buffer.alloc(16 * 1024, 3),
  });
  const { video } = (await (await reserved).json()) as { video: Record<string, unknown> };
  state.processing = { ...video, status: "Processing", uploadExpiresAt: null };
  await expect(page.getByTestId("video-status")).toContainText(c.video.statuses.Processing);
  // From here only the test moves time (at most one check could have started on its own before this). The pause point
  // is a second ahead of the page's clock; on a slow machine that may already be past, so it is tried again.
  for (let attempt = 1; pause; attempt++) {
    try {
      await page.clock.pauseAt(new Date((await page.evaluate(() => Date.now())) + 1_000));
      break;
    } catch (error) {
      if (attempt >= 5) throw error;
    }
  }

  const checks = () => page.evaluate(() => Number(sessionStorage.getItem("refreshChecks") ?? "0"));
  /** Moves the clock a second at a time until the page has started `count` checks in all. */
  const until = (count: number) =>
    expect
      .poll(
        async () => {
          await page.clock.fastForward(1_000);
          return checks();
        },
        { timeout: 120_000, intervals: [25] },
      )
      .toBe(count);
  /** Moves the clock a minute (twelve check intervals) and lets the page run what that started. */
  const aMinuteLater = async () => {
    await page.clock.fastForward(60_000);
    await page.evaluate(() => undefined);
    return checks();
  };
  /**
   * The panel's status text once it contains `text`. With the clock paused, TanStack Query delivers its updates on a
   * zero-delay timer, so the clock moves 100 ms at a time while waiting (far less than a check interval).
   */
  const statusShows = (text: string) =>
    expect
      .poll(
        async () => {
          await page.clock.fastForward(100);
          return page.getByTestId("video-status").textContent();
        },
        { timeout: 30_000, intervals: [25] },
      )
      .toContain(text);
  return {
    ...author,
    c,
    checks,
    until,
    aMinuteLater,
    statusShows,
    release: () => (state.released = true),
  };
}

test.describe("video status checks while processing (admin)", () => {
  test.describe.configure({ timeout: 300_000 });

  test("a processing video is checked again and again, and no more once it is ready", async ({
    browser,
  }) => {
    const video = await processingVideo(browser);
    try {
      // Still processing after each check: the next one follows (three in a row).
      for (const count of [1, 2, 3]) await video.until(count);
      await expect(video.page.getByTestId("video-status")).toContainText(
        video.c.video.statuses.Processing,
      );

      // The next check reaches the stub, which reports it ready: checking stops.
      video.release();
      await video.until(4);
      await video.statusShows(video.c.video.statuses.Ready);
      expect(await video.aMinuteLater()).toBe(4);
      expect(await video.aMinuteLater()).toBe(4);
      expect(video.errors).toEqual([]);
    } finally {
      await video.context.close();
    }
  });

  test("at most 60 automatic checks, then the author checks by hand", async ({ browser }) => {
    const video = await processingVideo(browser);
    try {
      await video.until(60);
      expect(await video.aMinuteLater()).toBe(60);
      expect(await video.aMinuteLater()).toBe(60);
      await expect(video.page.getByTestId("video-status")).toContainText(
        video.c.video.statuses.Processing,
      );

      // The manual check still works after the limit.
      await video.page.getByRole("button", { name: video.c.video.refresh }).click();
      await expect.poll(video.checks).toBe(61);
      expect(video.errors).toEqual([]);
    } finally {
      await video.context.close();
    }
  });

  test("leaving the page stops the checks", async ({ browser }) => {
    // The clock is not paused here, so the router's own timers run during the navigation.
    const video = await processingVideo(browser, { pause: false });
    try {
      await video.until(2);
      // To the admin dashboard through the panel's own menu (client-side navigation, in far less real time than the
      // 5 s between checks). Next keeps the previous page in a hidden React Activity, which runs the effects' cleanup
      // as an unmount does: the panel is hidden, and its pending check is cancelled. Then the clock jumps ahead.
      await video.page
        .getByRole("link", { name: catalogs.en.navigation.panels.dashboard, exact: true })
        .first()
        .click();
      await expect(video.page).toHaveURL(/\/admin$/);
      await expect(video.page.getByTestId("video-status")).toBeHidden();
      expect(await video.aMinuteLater()).toBe(2);
      expect(await video.aMinuteLater()).toBe(2);
      expect(video.errors).toEqual([]);
    } finally {
      await video.context.close();
    }
  });
});
