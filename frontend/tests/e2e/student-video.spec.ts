import { expect, test, type Page } from "@playwright/test";

import { catalogs, format, LOCALES, trackBrowserErrors, type Locale } from "./support/i18n";
import {
  injectFault,
  newWorld,
  seedAcademicTree,
  seedContentItem,
  setClassAccess,
  signInAs,
} from "./support/stub";

/**
 * L3.2b-1: Student video lessons and playback against the TEST-ONLY stub API (stub-content.mjs mirrors the contract).
 * Video lessons are their own group in a topic's lessons; a video is never a free preview, so without a subscription
 * it is locked (no link, and its reader is the needs-a-subscription state); a Subscribed video shows its description
 * and "Play video" asks for a short-lived address (a POST with the CSRF token): the development fake's is a
 * placeholder, a real provider's is a link that opens in a new tab (never embedded). A refused request shows why
 * (not ready, too many requests, service unavailable). Both languages; no console or CSP errors.
 */

const CLASS_6 = "00000000-0000-7000-8000-000000001006";

const both = (title: string, body: string) => [
  { languageCode: "bn", title: `${title} (বাংলা)`, body: `${body} বাংলা` },
  { languageCode: "en", title, body },
];

const t = (locale: Locale) => catalogs[locale].studentAcademic;

/** A Student with Class 6 approved and video lessons on one topic. */
async function studentWithVideos(page: Page, locale: Locale) {
  const world = newWorld();
  const { user } = await signInAs(page.context(), "Student", { language: locale, world });
  await setClassAccess(world, user.id, { approved: [CLASS_6] });
  const tree = await seedAcademicTree(world, [
    {
      classId: CLASS_6,
      names: { bn: "গণিত", en: "Mathematics" },
      chapters: [
        {
          names: { bn: "বীজগণিত", en: "Algebra" },
          topics: [{ names: { bn: "সমীকরণ", en: "Equations" } }],
        },
      ],
    },
  ]);
  const subject = tree.subjects[0]!;
  const topic = subject.chapters[0]!.topics[0]!;
  const on = { anchorKind: "Topic" as const, anchorId: topic.id, classId: CLASS_6 };
  const playable = await seedContentItem(world, {
    ...on,
    translations: both("Solving equations", "How to solve a linear equation."),
    entitled: true,
    video: {},
  });
  // Designated a free preview behind the API's back: a video is still never a preview (OB-7 (b)).
  const locked = await seedContentItem(world, {
    ...on,
    translations: both("Locked video", "SECRET-LOCKED-DESCRIPTION"),
    isPreview: true,
    video: {},
  });
  const real = await seedContentItem(world, {
    ...on,
    translations: both("Real provider video", "Plays at the provider."),
    entitled: true,
    video: { provider: "CloudflareStream" },
  });
  const processing = await seedContentItem(world, {
    ...on,
    translations: both("Processing video", "Not ready yet."),
    entitled: true,
    video: { status: "Processing" },
  });
  return {
    world,
    subject,
    topic,
    playable: playable.id,
    locked: locked.id,
    real: real.id,
    processing: processing.id,
  };
}

const title = (locale: Locale, en: string) => (locale === "en" ? en : `${en} (বাংলা)`);

const playbackPath = (itemId: string) => `/api/v1/me/content/items/${itemId}/video-playback`;

test.describe("Student video lessons", () => {
  for (const locale of LOCALES) {
    test(`videos are their own group; a locked video has no link; a subscribed one plays (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      const { subject, playable } = await studentWithVideos(page, locale);
      const text = t(locale);
      const chapterName = locale === "en" ? "Algebra" : "বীজগণিত";
      const topicName = locale === "en" ? "Equations" : "সমীকরণ";

      await page.goto(`/student/subjects/${subject.id}`);
      await page.getByRole("button", { name: chapterName }).first().click();
      await page
        .getByRole("button", { name: format(text.content.showFor, { name: topicName }) })
        .click();

      const group = page.getByRole("list", { name: text.content.kinds.Video });
      await expect(group.getByTestId("student-lesson")).toHaveCount(4);
      // The free-preview designation never unlocks a video: locked, no link, no description.
      await expect(group.getByRole("link", { name: title(locale, "Locked video") })).toHaveCount(0);
      await expect(group.getByText(title(locale, "Locked video"))).toBeVisible();
      await expect(group.getByText(text.content.access.Preview)).toHaveCount(0);
      await expect(page.getByText(/SECRET-LOCKED-DESCRIPTION/)).toHaveCount(0);

      await group.getByRole("link", { name: title(locale, "Solving equations") }).click();
      await expect(page).toHaveURL(new RegExp(`/student/content/${playable}$`));
      await expect(
        page.getByRole("heading", { level: 1, name: title(locale, "Solving equations") }),
      ).toBeVisible();
      await expect(page.getByRole("region", { name: text.content.descriptionLabel })).toContainText(
        locale === "en" ? "How to solve a linear equation." : "বাংলা",
      );
      await expect(
        page.getByLabel(`${text.content.kindLabel}: ${text.content.kinds.Video}`),
      ).toHaveText(text.content.kinds.Video);
      await expect(page.getByTestId("markdown-preview")).toHaveCount(0);

      const video = page.getByTestId("student-video");
      await expect(video.getByRole("heading", { name: text.content.videoHeading })).toBeVisible();
      await expect(video.getByText(text.content.playHelp)).toBeVisible();
      const requested = page.waitForRequest(
        (request) => request.method() === "POST" && request.url().endsWith(playbackPath(playable)),
      );
      await video.getByRole("button", { name: text.content.play }).click();
      // The CSRF token goes with the request (the stub refuses it otherwise).
      expect((await requested).headers()["x-csrf-token"]).toBeTruthy();
      // The development fake has nothing to play: a placeholder, never a link.
      await expect(video.getByRole("status")).toContainText(text.content.playPlaceholder);
      await expect(video.getByRole("status")).toContainText(
        text.content.playExpires.split("{date}")[0]!.trim(),
      );
      await expect(video.getByRole("link")).toHaveCount(0);
      await expect(video.getByRole("alert")).toHaveCount(0);
      expect(errors).toEqual([]);
    });
  }

  test("a real provider's address is a link that opens in a new tab, never embedded", async ({
    page,
  }) => {
    const errors = trackBrowserErrors(page);
    const { real } = await studentWithVideos(page, "en");
    const text = t("en");

    await page.goto(`/student/content/${real}`);
    const video = page.getByTestId("student-video");
    await video.getByRole("button", { name: text.content.play }).click();

    const open = video.getByRole("link", { name: text.content.playOpen });
    await expect(open).toHaveAttribute("target", "_blank");
    await expect(open).toHaveAttribute("rel", "noopener noreferrer");
    await expect(open).toHaveAttribute(
      "href",
      /^https:\/\/customer-stub\.cloudflarestream\.com\/[0-9a-f]{32}\/iframe$/,
    );
    await expect(page.locator("iframe")).toHaveCount(0);
    expect(errors).toEqual([]);
  });

  for (const locale of LOCALES) {
    test(`a refused playback says why: not ready, too many requests, service unavailable (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page, { allowFailedResources: true });
      const { world, playable, processing } = await studentWithVideos(page, locale);
      const text = t(locale);

      await page.goto(`/student/content/${processing}`);
      const notReady = page.getByTestId("student-video");
      await notReady.getByRole("button", { name: text.content.play }).click();
      // Scoped: Next.js's route announcer is an alert too.
      await expect(notReady.getByRole("alert")).toHaveText(text.content.playErrors.notReady);

      await page.goto(`/student/content/${playable}`);
      const video = page.getByTestId("student-video");
      await injectFault(world, {
        method: "POST",
        path: playbackPath(playable),
        action: "respond",
        status: 429,
        code: "rate_limit.exceeded",
      });
      await video.getByRole("button", { name: text.content.play }).click();
      await expect(video.getByRole("alert")).toHaveText(text.content.playErrors.tooMany);

      await injectFault(world, {
        method: "POST",
        path: playbackPath(playable),
        action: "respond",
        status: 503,
        code: "content.video.provider_unavailable",
      });
      await video.getByRole("button", { name: text.content.play }).click();
      await expect(video.getByRole("alert")).toHaveText(
        text.content.playErrors.providerUnavailable,
      );

      // The next request succeeds again: the placeholder replaces the message.
      await video.getByRole("button", { name: text.content.play }).click();
      await expect(video.getByRole("status")).toContainText(text.content.playPlaceholder);
      await expect(video.getByRole("alert")).toHaveCount(0);
      expect(errors).toEqual([]);
    });
  }

  test("the reader of a locked video is the needs-a-subscription state, without its description", async ({
    page,
  }) => {
    const errors = trackBrowserErrors(page);
    const { locked } = await studentWithVideos(page, "en");
    const text = t("en");

    await page.goto(`/student/content/${locked}`);

    await expect(
      page.getByRole("heading", { level: 1, name: text.content.lockedTitle }),
    ).toBeVisible();
    await expect(page.getByText(/SECRET-LOCKED-DESCRIPTION/)).toHaveCount(0);
    await expect(page.getByTestId("student-video")).toHaveCount(0);
    // The API's 403 is the expected answer (the browser logs the failed request), never a page error.
    expect(errors.filter((error) => !error.startsWith("Failed to load resource"))).toEqual([]);
  });
});
