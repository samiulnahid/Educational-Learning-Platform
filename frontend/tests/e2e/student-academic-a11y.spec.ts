import { expect, test, type Page } from "@playwright/test";

import { type A11yTools, focusContrast, installColorTools, setTheme, tabTo } from "./support/a11y";
import { catalogs, format, isMobile, LOCALES, type Locale } from "./support/i18n";
import {
  injectFault,
  newWorld,
  seedAcademicTree,
  setClassAccess,
  signInAs,
  type SeedChapter,
} from "./support/stub";

/**
 * C.1d: Student › My classes accessibility (WCAG 2.2 AA target, the project's own measurement helpers; no extra
 * dependency), against the TEST-ONLY stub API: focus-indicator and text contrast (light and dark, both languages),
 * target size, landmarks, labels and heading order, the chapter disclosure, the loading and error states, and the
 * layout from 360 to 1280 px. Keyboard operation of the whole flow is in student-academic.spec.ts.
 */

const CLASS_6 = "00000000-0000-7000-8000-000000001006";
const CLASS_9 = "00000000-0000-7000-8000-000000001009";

/** 25 chapters (so the paging is shown); the first with a topic and subtopics, the second in Bangla only. */
const chapters: SeedChapter[] = [
  {
    names: { bn: "সংখ্যা", en: "Numbers" },
    descriptions: { bn: "সংখ্যার ধারণা", en: "The idea of numbers" },
    topics: [
      {
        names: { bn: "ভগ্নাংশ", en: "Fractions" },
        subtopics: [
          { names: { bn: "সমতুল ভগ্নাংশ", en: "Equivalent fractions" } },
          { names: { bn: "মিশ্র ভগ্নাংশ", en: "Mixed numbers" } },
        ],
      },
    ],
  },
  { names: { bn: "জ্যামিতি" } },
  ...Array.from({ length: 23 }, (_, index) => ({
    names: { bn: `অধ্যায় ${index + 3}`, en: `Chapter ${index + 3}` },
  })),
];

/** A signed-in Student with Classes 6 and 9 approved; Class 6 has one subject with the chapters above. */
async function student(page: Page, locale: Locale = "en") {
  const world = newWorld();
  const { user } = await signInAs(page.context(), "Student", { language: locale, world });
  await setClassAccess(world, user.id, { approved: [CLASS_6, CLASS_9] });
  const tree = await seedAcademicTree(world, [
    {
      classId: CLASS_9,
      names: { bn: "পদার্থবিজ্ঞান", en: "Physics" },
      groups: ["Science"],
    },
    {
      classId: CLASS_6,
      names: { bn: "গণিত", en: "Mathematics" },
      descriptions: { bn: "গণিতের মূল বিষয়", en: "The basics of mathematics" },
      chapters,
    },
  ]);
  return { world, subjectId: tree.subjects[1]!.id };
}

/** The subject page with the first chapter open (topics and subtopics shown). */
async function openSubject(page: Page, locale: Locale) {
  const { subjectId, world } = await student(page, locale);
  await page.goto(`/student/subjects/${subjectId}`);
  const first = locale === "bn" ? "সংখ্যা" : "Numbers";
  const toggle = page.getByRole("button", { name: new RegExp(first) });
  await toggle.click();
  await expect(page.getByTestId("student-subtopic")).toHaveCount(2);
  return { subjectId, world, toggle };
}

const measure = (page: Page, selector: string) =>
  page
    .locator(selector)
    .evaluate((root) => (window as unknown as { __a11y: A11yTools }).__a11y.textContrasts(root));

const pagesOf = (subjectId: string) => [
  "/student/classes",
  `/student/classes/${CLASS_6}`,
  `/student/classes/${CLASS_9}`,
  `/student/subjects/${subjectId}`,
];

// ---- Structure ----------------------------------------------------------------------------------------------

test("landmarks, labels and heading order on every page; the breadcrumb marks the current page", async ({
  page,
}) => {
  const { subjectId } = await student(page);
  const t = catalogs.en.studentAcademic;
  for (const path of pagesOf(subjectId)) {
    await page.goto(path);
    await expect(page.getByRole("heading", { level: 1 })).toHaveCount(1);
    await expect(page.getByRole("main")).toHaveCount(1);
    // No heading level is skipped inside the main content (h1 → h2 → h3).
    const levels = await page
      .locator("main")
      .locator("h1, h2, h3, h4, h5, h6")
      .evaluateAll((headings) =>
        headings
          .filter((heading) => heading.getBoundingClientRect().height > 0)
          .map((heading) => Number(heading.tagName[1])),
      );
    expect(levels[0]).toBe(1);
    for (let index = 1; index < levels.length; index++) {
      expect(levels[index]! - levels[index - 1]!).toBeLessThanOrEqual(1);
    }
  }

  await page.goto(`/student/subjects/${subjectId}`);
  const trail = page.getByRole("navigation", { name: t.trail.label });
  await expect(trail).toBeVisible();
  await expect(trail.locator("[aria-current='page']")).toHaveText("Mathematics");
  await expect(
    page.getByRole("list", { name: format(t.subject.chaptersLabel, { subject: "Mathematics" }) }),
  ).toBeVisible();
});

test("the chapter disclosure: a named button that states and controls its region", async ({
  page,
}) => {
  const { subjectId } = await student(page);
  const t = catalogs.en.studentAcademic;
  await page.goto(`/student/subjects/${subjectId}`);
  const toggle = page.getByRole("button", { name: /^Numbers/ });
  await expect(toggle).toHaveAttribute("aria-expanded", "false");
  const regionId = await toggle.getAttribute("aria-controls");
  expect(regionId).toBeTruthy();
  const region = page.locator(`[id="${regionId}"]`);
  await expect(region).toHaveCount(1);
  await expect(region).toBeHidden();
  await expect(toggle).toContainText(t.subject.showTopics);

  await toggle.click();
  await expect(toggle).toHaveAttribute("aria-expanded", "true");
  await expect(toggle).toContainText(t.subject.hideTopics);
  await expect(region).toBeVisible();
  await expect(
    region.getByRole("list", { name: format(t.subject.topicsLabel, { chapter: "Numbers" }) }),
  ).toBeVisible();
  await expect(
    region.getByRole("list", { name: format(t.subject.subtopicsLabel, { topic: "Fractions" }) }),
  ).toBeVisible();
  // The chevron is decorative.
  await expect(toggle.locator("svg")).toHaveAttribute("aria-hidden", "true");
  // A fallback name is marked with its own language.
  await expect(page.getByTestId("student-chapter").nth(1).locator('[lang="bn"]')).toHaveText(
    "জ্যামিতি",
  );
});

// ---- Contrast -----------------------------------------------------------------------------------------------

for (const theme of ["light", "dark"] as const) {
  test(`focus indicators reach 3:1 (${theme})`, async ({ page }) => {
    test.skip(isMobile(page), "focus indicators are measured with the keyboard on desktop");
    await page.emulateMedia({ reducedMotion: "reduce" });
    await installColorTools(page);
    const { subjectId } = await student(page);
    const t = catalogs.en;

    await page.goto("/student/classes");
    await setTheme(page, theme);
    const classLink = page.getByRole("link", { name: t.academic.classes.grade6, exact: true });
    await tabTo(page, classLink);
    expect(await focusContrast(classLink)).toBeGreaterThanOrEqual(3);

    await page.goto(`/student/classes/${CLASS_6}`);
    await setTheme(page, theme);
    const subjectLink = page.getByRole("link", { name: "Mathematics" });
    await tabTo(page, subjectLink);
    expect(await focusContrast(subjectLink)).toBeGreaterThanOrEqual(3);

    await page.goto(`/student/subjects/${subjectId}`);
    await setTheme(page, theme);
    const trailLink = page
      .getByRole("navigation", { name: t.studentAcademic.trail.label })
      .getByRole("link", { name: t.academic.classes.grade6 });
    const toggle = page.getByRole("button", { name: /^Numbers/ });
    const next = page.getByRole("button", { name: t.academic.list.next });
    for (const [label, target] of [
      ["breadcrumb link", trailLink],
      ["chapter disclosure", toggle],
      ["paging button", next],
    ] as const) {
      await tabTo(page, target);
      // Soft: every target is measured and named in the report, with the same 3:1 minimum.
      expect.soft(await focusContrast(target), label).toBeGreaterThanOrEqual(3);
    }
  });

  for (const locale of LOCALES) {
    test(`every text reaches the AA contrast minimum (${theme}, ${locale})`, async ({ page }) => {
      await page.emulateMedia({ reducedMotion: "reduce" });
      await installColorTools(page);
      const { subjectId } = await openSubject(page, locale);
      await page.mouse.move(0, 0);
      await setTheme(page, theme);
      const subject = await measure(page, "main");
      // Headings, the trail, descriptions, chapter names, the fallback note, topics, subtopics and paging.
      expect(subject.length).toBeGreaterThan(40);
      expect(subject.filter((result) => result.ratio < result.needed)).toEqual([]);

      for (const path of pagesOf(subjectId).slice(0, 3)) {
        await page.goto(path);
        await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
        await page.mouse.move(0, 0);
        await setTheme(page, theme);
        const results = await measure(page, "main");
        expect(results.length).toBeGreaterThan(3);
        expect(results.filter((result) => result.ratio < result.needed)).toEqual([]);
      }
    });
  }
}

// ---- Target size --------------------------------------------------------------------------------------------

/**
 * WCAG 2.2 SC 2.5.8 (Target Size, Minimum): a link or button is at least 24 × 24 px, or (the spacing exception) a
 * 24 px circle centred on it intersects no other target. Returns the targets that meet neither.
 */
test("links and buttons in the content meet the 24 × 24 px target size (or its spacing exception)", async ({
  page,
}) => {
  const { subjectId } = await openSubject(page, "en");
  const small = async () =>
    page.locator("main a:visible, main button:visible").evaluateAll((elements) => {
      const rects = elements.map((element) => element.getBoundingClientRect());
      const distance = (x: number, y: number, rect: DOMRect) =>
        Math.hypot(
          Math.max(rect.left - x, 0, x - rect.right),
          Math.max(rect.top - y, 0, y - rect.bottom),
        );
      return elements
        .map((element, index) => {
          const rect = rects[index]!;
          const [x, y] = [rect.left + rect.width / 2, rect.top + rect.height / 2];
          const spaced = rects.every(
            (other, otherIndex) => otherIndex === index || distance(x, y, other) >= 12,
          );
          return {
            name: element.textContent?.trim().slice(0, 40),
            width: rect.width,
            height: rect.height,
            ok: (rect.width >= 24 && rect.height >= 24) || spaced,
          };
        })
        .filter(({ ok }) => !ok);
    });
  expect(await small()).toEqual([]);
  for (const path of pagesOf(subjectId).slice(0, 3)) {
    await page.goto(path);
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
    expect(await small(), path).toEqual([]);
  }
});

// ---- Loading and error states -------------------------------------------------------------------------------

test("the loading state is a labelled status; the error state has a heading, readable text and a reachable retry", async ({
  page,
}) => {
  await page.emulateMedia({ reducedMotion: "reduce" });
  await installColorTools(page);
  const { world } = await student(page);
  const t = catalogs.en;
  await injectFault(world, {
    method: "GET",
    path: "/api/v1/me/academic/classes",
    action: "delay",
    delayMs: 2_000,
  });
  await page.goto("/student/classes");
  await expect(
    page.getByRole("status").filter({ hasText: t.studentAcademic.states.loading }),
  ).toBeVisible();
  await expect(page.getByRole("list", { name: t.studentAcademic.classes.listLabel })).toBeVisible();

  await injectFault(world, {
    method: "GET",
    path: "/api/v1/me/academic/classes",
    action: "respond",
    status: 500,
    times: 3,
  });
  await page.reload();
  const errorHeading = page.getByRole("heading", { name: t.studentAcademic.states.loadErrorTitle });
  await expect(errorHeading).toBeVisible({ timeout: 20_000 });
  for (const theme of ["light", "dark"] as const) {
    await setTheme(page, theme);
    const results = await measure(page, "main");
    expect(results.length).toBeGreaterThan(1);
    expect(results.filter((result) => result.ratio < result.needed)).toEqual([]);
  }
  const retry = page.getByRole("button", { name: t.common.actions.tryAgain });
  if (!isMobile(page)) {
    await tabTo(page, retry);
    expect(await focusContrast(retry)).toBeGreaterThanOrEqual(3);
  }
  const box = await retry.boundingBox();
  expect(box!.width).toBeGreaterThanOrEqual(24);
  expect(box!.height).toBeGreaterThanOrEqual(24);
  await retry.click();
  await expect(page.getByRole("list", { name: t.studentAcademic.classes.listLabel })).toBeVisible();
});

// ---- Layout -------------------------------------------------------------------------------------------------

for (const width of [360, 768, 1280]) {
  for (const locale of LOCALES) {
    test(`layout at ${width} px (${locale}): no horizontal overflow, with a chapter open`, async ({
      page,
    }) => {
      await page.setViewportSize({ width, height: 900 });
      const { subjectId } = await openSubject(page, locale);
      const overflow = () =>
        page.evaluate(() => {
          const viewport = document.documentElement.clientWidth;
          return {
            page: document.documentElement.scrollWidth > viewport + 1,
            elements: [...document.querySelectorAll("main *")]
              .filter((element) => element.getBoundingClientRect().right > viewport + 1)
              .map((element) => element.tagName)
              .slice(0, 5),
          };
        });
      expect(await overflow()).toEqual({ page: false, elements: [] });
      for (const path of pagesOf(subjectId).slice(0, 3)) {
        await page.goto(path);
        await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
        expect(await overflow(), path).toEqual({ page: false, elements: [] });
      }
    });
  }
}
