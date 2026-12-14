import { expect, test, type Page } from "@playwright/test";

import { tabTo } from "./support/a11y";
import {
  catalogs,
  format,
  isMobile,
  LOCALES,
  trackBrowserErrors,
  type Locale,
} from "./support/i18n";
import {
  injectFault,
  newWorld,
  requestsOf,
  revokeSession,
  seedAcademicTree,
  setClassAccess,
  signInAs,
  STUB_API_URL,
  type SeedChapter,
  type SeedSubject,
} from "./support/stub";

/**
 * C.1c: Student › My classes against the TEST-ONLY stub API (stub-academic.mjs mirrors the C.1a
 * contract). The approved classes only, a class's published subjects, a subject's chapters with their
 * topics and subtopics loaded per chapter, pagination, both languages and the fallback note, the empty
 * states, not available (404) and staff (redirected to their panel; 403 from the API), the ended
 * session (back to sign-in), errors with retry, loading, keyboard operation, landmarks and labels, no
 * administrative data, and no console or CSP errors, on desktop and mobile.
 */

const CLASS = (grade: number) =>
  `00000000-0000-7000-8000-00000000${String(1000 + grade).padStart(4, "0")}`;
const classLabel = (locale: Locale, grade: number) =>
  catalogs[locale].academic.classes[
    `grade${grade}` as keyof (typeof catalogs)["en"]["academic"]["classes"]
  ];

/** A Student (in its own world) with these approved classes, signed in, and the seeded subjects. */
async function student(
  page: Page,
  {
    locale = "en",
    approved = [CLASS(6)],
    declared,
    subjects = [],
  }: { locale?: Locale; approved?: string[]; declared?: string; subjects?: SeedSubject[] } = {},
) {
  const world = newWorld();
  const { user, session } = await signInAs(page.context(), "Student", { language: locale, world });
  await setClassAccess(world, user.id, { approved, ...(declared ? { declared } : {}) });
  const tree = await seedAcademicTree(world, subjects);
  return { world, user, session, tree };
}

const chapters = (count: number, prefix = "Chapter"): SeedChapter[] =>
  Array.from({ length: count }, (_, index) => ({
    names: { bn: `${prefix} ${index + 1} বাংলা`, en: `${prefix} ${index + 1}` },
  }));

test.describe("my classes", () => {
  for (const locale of LOCALES) {
    test(`only the approved classes are listed, never a declared one (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      await student(page, { locale, approved: [CLASS(9), CLASS(6)], declared: CLASS(7) });
      const t = catalogs[locale].studentAcademic;

      await page.goto("/student/classes");

      await expect(page.getByRole("heading", { level: 1, name: t.classes.title })).toBeVisible();
      const list = page.getByRole("list", { name: t.classes.listLabel });
      await expect(list.getByRole("link")).toHaveText([
        classLabel(locale, 6),
        classLabel(locale, 9),
      ]);
      await expect(page.getByRole("link", { name: classLabel(locale, 7) })).toHaveCount(0);
      expect(errors).toEqual([]);
    });

    test(`without approved classes the Student is told to contact an Academic Admin (${locale})`, async ({
      page,
    }) => {
      await student(page, { locale, approved: [] });
      const t = catalogs[locale].studentAcademic;

      await page.goto("/student/classes");

      await expect(
        page.getByRole("heading", { level: 2, name: t.classes.emptyTitle }),
      ).toBeVisible();
      await expect(page.getByText(t.classes.emptyDescription)).toBeVisible();
    });
  }

  test("the navigation leads to My classes on desktop and mobile, and marks it active", async ({
    page,
  }) => {
    await student(page);
    const nav = catalogs.en.navigation.panels;
    await page.goto("/student");

    if (isMobile(page)) await page.getByRole("button", { name: nav.openNavigation }).click();
    await page
      .getByRole("navigation", { name: format(nav.navigationLabel, { panel: nav.student }) })
      .getByRole("link", { name: nav.myClasses })
      .click();

    await expect(page).toHaveURL(/\/student\/classes$/);
    if (isMobile(page)) await page.getByRole("button", { name: nav.openNavigation }).click();
    const sidebar = page.getByRole("navigation", {
      name: format(nav.navigationLabel, { panel: nav.student }),
    });
    await expect(sidebar.getByRole("link", { name: nav.myClasses })).toHaveAttribute(
      "aria-current",
      "page",
    );
  });
});

test.describe("a class and its subjects", () => {
  test("only published subjects with a name in the chain, in display order, with their groups", async ({
    page,
  }) => {
    await student(page, {
      approved: [CLASS(9)],
      subjects: [
        {
          classId: CLASS(9),
          order: 2,
          names: { bn: "পদার্থবিজ্ঞান", en: "Physics" },
          groups: ["Science"],
        },
        { classId: CLASS(9), order: 1, names: { bn: "বাংলা", en: "Bangla" } },
        {
          classId: CLASS(9),
          order: 3,
          status: "Draft",
          names: { bn: "খসড়া", en: "Draft subject" },
        },
        {
          classId: CLASS(9),
          order: 4,
          status: "Archived",
          names: { bn: "আর্কাইভ", en: "Archived subject" },
        },
        { classId: CLASS(9), order: 5, names: {} }, // no translation: not visible
      ],
    });
    const t = catalogs.en.studentAcademic;

    await page.goto(`/student/classes/${CLASS(9)}`);

    await expect(page.getByRole("heading", { level: 1, name: classLabel("en", 9) })).toBeVisible();
    const list = page.getByRole("list", {
      name: format(t.class.subjectsLabel, { class: classLabel("en", 9) }),
    });
    await expect(list.getByRole("link")).toHaveText(["Bangla", "Physics"]);
    await expect(
      list.getByText(format(t.groups, { groups: catalogs.en.academic.groups.Science })),
    ).toBeVisible();
    for (const hidden of ["Draft subject", "Archived subject"])
      await expect(page.getByText(hidden)).toHaveCount(0);
    // Breadcrumb: My classes › Class 9.
    await expect(
      page
        .getByRole("navigation", { name: t.trail.label })
        .getByRole("link", { name: catalogs.en.navigation.panels.myClasses }),
    ).toBeVisible();
  });

  test("a class without published subjects shows a helpful empty state", async ({ page }) => {
    await student(page, { approved: [CLASS(6)] });
    const t = catalogs.en.studentAcademic;

    await page.goto(`/student/classes/${CLASS(6)}`);

    await expect(page.getByRole("heading", { level: 3, name: t.class.emptyTitle })).toBeVisible();
    await expect(page.getByText(t.class.emptyDescription)).toBeVisible();
  });

  test("a class the Student was not approved for is not available (the API answers 404)", async ({
    page,
  }) => {
    await student(page, { approved: [CLASS(6)], declared: CLASS(7) });
    const t = catalogs.en.studentAcademic;

    await page.goto(`/student/classes/${CLASS(7)}`);

    await expect(
      page.getByRole("heading", { level: 1, name: t.states.notFoundTitle }),
    ).toBeVisible();
    await page.getByRole("link", { name: t.states.backToClasses }).click();
    await expect(page).toHaveURL(/\/student\/classes$/);
  });
});

test.describe("a subject, its chapters, topics and subtopics", () => {
  test("a chapter loads its topics only when opened, with nested subtopics, and closes again", async ({
    page,
  }) => {
    const { user, tree } = await student(page, {
      subjects: [
        {
          classId: CLASS(6),
          names: { bn: "গণিত", en: "Mathematics" },
          chapters: [
            {
              names: { bn: "সংখ্যা", en: "Numbers" },
              topics: [
                {
                  names: { bn: "ভগ্নাংশ", en: "Fractions" },
                  subtopics: [
                    { names: { bn: "লব ও হর", en: "Numerator and denominator" } },
                    { names: { bn: "খসড়া", en: "Draft subtopic" }, status: "Draft" },
                  ],
                },
                { names: { bn: "খসড়া টপিক", en: "Draft topic" }, status: "Draft" },
              ],
            },
            { names: { bn: "জ্যামিতি", en: "Geometry" } },
          ],
        },
      ],
    });
    const subjectId = tree.subjects[0]!.id;
    const chapterId = tree.subjects[0]!.chapters[0]!.id;
    const t = catalogs.en.studentAcademic;

    await page.goto(`/student/subjects/${subjectId}`);
    await expect(page.getByRole("heading", { level: 1, name: "Mathematics" })).toBeVisible();
    const trail = page.getByRole("navigation", { name: t.trail.label });
    await expect(trail.getByRole("link", { name: classLabel("en", 6) })).toBeVisible();
    const numbers = page.getByRole("button", { name: /^Numbers/ });
    await expect(numbers).toHaveAttribute("aria-expanded", "false");
    expect((await requestsOf(user.id)).some((request) => request.path.endsWith("/topics"))).toBe(
      false,
    );

    await numbers.click();

    await expect(numbers).toHaveAttribute("aria-expanded", "true");
    const topics = page.getByRole("list", {
      name: format(t.subject.topicsLabel, { chapter: "Numbers" }),
    });
    await expect(topics.getByTestId("student-topic")).toHaveCount(1);
    const subtopics = topics.getByRole("list", {
      name: format(t.subject.subtopicsLabel, { topic: "Fractions" }),
    });
    await expect(subtopics.getByRole("listitem").locator("span[lang]")).toHaveText([
      "Numerator and denominator",
    ]);
    for (const hidden of ["Draft topic", "Draft subtopic"])
      await expect(page.getByText(hidden)).toHaveCount(0);
    const topicRequests = (await requestsOf(user.id)).filter((request) =>
      request.path.endsWith("/topics"),
    );
    expect(topicRequests.map((request) => request.path)).toEqual([
      `/api/v1/me/academic/chapters/${chapterId}/topics`,
    ]);

    await numbers.click();
    await expect(numbers).toHaveAttribute("aria-expanded", "false");
    await expect(topics).toBeHidden();
  });

  test("chapters are paged; the next page loads the rest in order", async ({ page }) => {
    const { tree } = await student(page, {
      subjects: [
        { classId: CLASS(6), names: { bn: "বিজ্ঞান", en: "Science" }, chapters: chapters(25) },
      ],
    });
    const list = catalogs.en.academic.list;

    await page.goto(`/student/subjects/${tree.subjects[0]!.id}`);

    const items = page.getByTestId("student-chapter");
    await expect(items).toHaveCount(20);
    await expect(items.first()).toContainText("Chapter 1");
    await page.getByRole("button", { name: list.next }).click();
    await expect(items).toHaveCount(5);
    await expect(items.first()).toContainText("Chapter 21");
    await expect(items.last()).toContainText("Chapter 25");
  });

  test("a subject without published chapters, and a chapter without topics, show helpful empty states", async ({
    page,
  }) => {
    const { tree } = await student(page, {
      subjects: [
        { classId: CLASS(6), names: { bn: "শূন্য", en: "Empty" } },
        {
          classId: CLASS(6),
          names: { bn: "একটি", en: "One" },
          chapters: [{ names: { bn: "শুরু", en: "Start" } }],
        },
      ],
    });
    const t = catalogs.en.studentAcademic;

    await page.goto(`/student/subjects/${tree.subjects[0]!.id}`);
    await expect(page.getByRole("heading", { level: 3, name: t.subject.emptyTitle })).toBeVisible();

    await page.goto(`/student/subjects/${tree.subjects[1]!.id}`);
    await page.getByRole("button", { name: /Start/ }).click();
    await expect(page.getByText(t.subject.topicsEmpty)).toBeVisible();
  });

  test("a name missing in English is shown in Bangla, with the fallback note", async ({ page }) => {
    const { tree } = await student(page, {
      subjects: [
        {
          classId: CLASS(6),
          names: { bn: "ইতিহাস" },
          chapters: [{ names: { bn: "প্রাচীন যুগ" } }],
        },
      ],
    });
    const note = format(catalogs.en.studentAcademic.fallback, {
      language: catalogs.en.academic.languages.bn,
    });

    await page.goto(`/student/subjects/${tree.subjects[0]!.id}`);

    const heading = page.getByRole("heading", { level: 1, name: "ইতিহাস" });
    await expect(heading.locator("[lang=bn]")).toHaveText("ইতিহাস");
    await expect(page.getByTestId("fallback-note").first()).toContainText(note);
    await expect(page.getByTestId("student-chapter").getByTestId("fallback-note")).toHaveText(note);
  });

  test("in Bangla, Bangla names are shown without a fallback note", async ({ page }) => {
    const { tree } = await student(page, {
      locale: "bn",
      subjects: [
        { classId: CLASS(6), names: { bn: "ইতিহাস", en: "History" }, chapters: chapters(1) },
      ],
    });

    await page.goto(`/student/subjects/${tree.subjects[0]!.id}`);

    await expect(page.getByRole("heading", { level: 1, name: "ইতিহাস" })).toBeVisible();
    await expect(page.getByTestId("fallback-note")).toHaveCount(0);
  });

  test("a subject of another class is not available, like a missing one", async ({ page }) => {
    const world = newWorld();
    const { user } = await signInAs(page.context(), "Student", { language: "en", world });
    await setClassAccess(world, user.id, { approved: [CLASS(6)] });
    const tree = await seedAcademicTree(world, [
      { classId: CLASS(8), names: { bn: "অন্য", en: "Other" } },
    ]);
    const t = catalogs.en.studentAcademic;

    for (const id of [tree.subjects[0]!.id, crypto.randomUUID()]) {
      await page.goto(`/student/subjects/${id}`);
      await expect(
        page.getByRole("heading", { level: 1, name: t.states.notFoundTitle }),
      ).toBeVisible();
      await expect(page.getByText("Other")).toHaveCount(0);
    }
  });

  test("no administrative data is shown: no statuses, codes, versions or admin links", async ({
    page,
  }) => {
    const { tree } = await student(page, {
      subjects: [
        {
          classId: CLASS(6),
          code: "MATH",
          names: { bn: "গণিত", en: "Mathematics" },
          chapters: chapters(2),
        },
      ],
    });
    const a = catalogs.en.academic;

    await page.goto(`/student/subjects/${tree.subjects[0]!.id}`);
    await page.getByRole("button", { name: /Chapter 1/ }).click();

    const main = page.getByRole("main");
    for (const adminText of [a.status.Published, a.status.Draft, a.visibility.Visible, "MATH"])
      await expect(main.getByText(adminText, { exact: true })).toHaveCount(0);
    await expect(page.locator('a[href*="/admin"]')).toHaveCount(0);
  });
});

test.describe("errors, session and roles", () => {
  test("a failed load offers a retry that recovers", async ({ page }) => {
    const { world } = await student(page);
    await injectFault(world, {
      method: "GET",
      path: "/api/v1/me/academic/classes",
      action: "respond",
      status: 500,
      times: 3,
    });
    const t = catalogs.en.studentAcademic;

    await page.goto("/student/classes");

    await expect(page.getByRole("heading", { name: t.states.loadErrorTitle })).toBeVisible({
      timeout: 20_000,
    });
    await page.getByRole("button", { name: catalogs.en.common.actions.tryAgain }).click();
    await expect(page.getByRole("list", { name: t.classes.listLabel })).toBeVisible();
  });

  test("while loading, a labelled loading state is shown", async ({ page }) => {
    const { world } = await student(page);
    await injectFault(world, {
      method: "GET",
      path: "/api/v1/me/academic/classes",
      action: "delay",
      delayMs: 2_000,
    });

    await page.goto("/student/classes");

    await expect(
      page.getByRole("status").filter({ hasText: catalogs.en.studentAcademic.states.loading }),
    ).toBeVisible();
    await expect(
      page.getByRole("list", { name: catalogs.en.studentAcademic.classes.listLabel }),
    ).toBeVisible();
  });

  test("an ended session returns to the sign-in page", async ({ page }) => {
    const { session } = await student(page);
    await page.goto("/student/classes");
    await expect(
      page.getByRole("heading", { level: 1, name: catalogs.en.studentAcademic.classes.title }),
    ).toBeVisible();

    await revokeSession(session.sessionId);
    await page.reload();

    await expect(page).toHaveURL(/\/login/);
  });

  for (const role of ["AcademicAdmin", "Marketing"] as const) {
    test(`${role} is sent to their own panel; the API refuses them with 403`, async ({
      page,
      request,
    }) => {
      await signInAs(page.context(), role, { language: "en" });

      await page.goto("/student/classes");

      await expect(page).toHaveURL(role === "Marketing" ? /\/marketing/ : /\/admin/);
      const cookies = await page.context().cookies();
      const access = cookies.find((cookie) => cookie.name === "lp_at")!.value;
      const response = await request.get(`${STUB_API_URL}/api/v1/me/academic/classes`, {
        headers: { Cookie: `lp_at=${access}` },
      });
      expect(response.status()).toBe(403);
    });
  }
});

test.describe("keyboard and screen readers", () => {
  test("classes, subjects and chapters work with the keyboard; landmarks and labels are present", async ({
    page,
  }) => {
    test.skip(isMobile(page), "keyboard operation is checked on desktop");
    await student(page, {
      subjects: [
        {
          classId: CLASS(6),
          names: { bn: "গণিত", en: "Mathematics" },
          chapters: [
            {
              names: { bn: "সংখ্যা", en: "Numbers" },
              topics: [{ names: { bn: "ভগ্নাংশ", en: "Fractions" } }],
            },
          ],
        },
      ],
    });
    const t = catalogs.en.studentAcademic;

    await page.goto("/student/classes");
    await expect(page.getByRole("heading", { level: 1 })).toHaveCount(1);
    const classLink = page.getByRole("link", { name: classLabel("en", 6) });
    await tabTo(page, classLink);
    await page.keyboard.press("Enter");
    await expect(page.getByRole("heading", { level: 1, name: classLabel("en", 6) })).toBeVisible();

    const subjectLink = page.getByRole("link", { name: "Mathematics" });
    await tabTo(page, subjectLink);
    await page.keyboard.press("Enter");
    await expect(page.getByRole("heading", { level: 1, name: "Mathematics" })).toBeVisible();
    await expect(page.getByRole("heading", { level: 1 })).toHaveCount(1);
    await expect(page.getByRole("navigation", { name: t.trail.label })).toBeVisible();

    const chapter = page.getByRole("button", { name: /^Numbers/ });
    await tabTo(page, chapter);
    await page.keyboard.press("Enter");
    await expect(chapter).toHaveAttribute("aria-expanded", "true");
    await expect(page.locator(`#${await chapter.getAttribute("aria-controls")}`)).toBeVisible();
    await expect(
      page.getByRole("list", { name: format(t.subject.topicsLabel, { chapter: "Numbers" }) }),
    ).toBeVisible();
    await page.keyboard.press("Space");
    await expect(chapter).toHaveAttribute("aria-expanded", "false");
  });

  test("the pages fit a 360 px screen without horizontal scrolling", async ({ page }) => {
    await page.setViewportSize({ width: 360, height: 740 });
    const { tree } = await student(page, {
      subjects: [
        {
          classId: CLASS(6),
          names: {
            bn: "একটি খুব লম্বা বিষয়ের নাম যা মোড়ানো উচিত",
            en: "A very long subject name that should wrap nicely on small screens",
          },
          chapters: chapters(3),
        },
      ],
    });

    for (const path of [
      "/student/classes",
      `/student/classes/${CLASS(6)}`,
      `/student/subjects/${tree.subjects[0]!.id}`,
    ]) {
      await page.goto(path);
      await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
      const overflow = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
      );
      expect(overflow).toBeLessThanOrEqual(0);
    }
  });
});
