import { expect, test, type APIResponse, type Page } from "@playwright/test";

import { catalogs, format } from "../support/i18n";
import {
  accounts,
  apiBaseUrl,
  collectCsp,
  expectNoCspReports,
  nextSuperAdminCode,
  submitLogin,
  submitTotp,
  type CspCollector,
} from "./support/real-api";

/**
 * C.1d: Student academic browsing (C.1a API, C.1c pages) against the REAL API, with the FAKE accounts of a DISPOSABLE
 * database (`LP_IT_ACCOUNTS`; never a real or shared database). Nothing here is mocked: the fixture is created through
 * the real admin API by the fake SuperAdmin (one sign-in with the real second step), the fake Student's class access
 * is approved through the real class-access API, and every check reads the real Student API and the pages built on it.
 *
 * Fixture (unique per run, `RUN`): in Class 7 (approved) a published subject with a published chapter (bn and en), a
 * published chapter with Bangla only (the fallback case), a Draft chapter, a published topic with one published and
 * one Draft subtopic, and a Draft subject; in Class 8 (never approved) a published subject and chapter. Afterwards the
 * Student's previous class access is restored through the API, so the file can run again on the same database.
 *
 * Sign-ins: SuperAdmin 1, Student 1, AcademicAdmin 1, Marketing 1 (the real rate limits stay on). The API's per-IP
 * sign-in limit is a fixed window (10 per 60 s); the roles spec just before this file uses most of one, so this file
 * first waits one full window without signing in: its four sign-ins and the SuperAdmin spec's one after it then fit.
 */

/** One fixed window of the per-IP sign-in limit (`RateLimiting:Login`, 60 s), plus a margin. */
const SIGN_IN_WINDOW_MS = 61_000;

test.describe.configure({ mode: "serial", timeout: 120_000 });

const en = catalogs.en;
const bn = catalogs.bn;
const RUN = Date.now().toString(36).toUpperCase().slice(-6);
const CLASS = (grade: number) =>
  `00000000-0000-7000-8000-00000000${String(1000 + grade).padStart(4, "0")}`;
const CLASS_7 = CLASS(7);
const CLASS_8 = CLASS(8);
const ME = "/api/v1/me/academic";

type Text = { name: string; description: string | null; language: string; isFallback: boolean };
type PageOf<T> = {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};
type Detail = { node: { id: string; version: string } };

let api: string;
let frontendOrigin: string;
let sa: Page;
let st: Page;
let saCsp: CspCollector;
let stCsp: CspCollector;
let studentId: string | undefined;
let initialStudentClassIds: string[] | undefined;

/** The items this run creates, filled in by the fixture test. */
const ids = {} as Record<
  | "subject"
  | "draftSubject"
  | "chapter"
  | "bnOnlyChapter"
  | "draftChapter"
  | "topic"
  | "subtopic"
  | "draftSubtopic"
  | "class8Subject"
  | "class8Chapter",
  string
>;

const names = {
  subjectEn: `Biology ${RUN}`,
  subjectBn: `জীববিজ্ঞান ${RUN}`,
  draftSubjectEn: `Draft subject ${RUN}`,
  chapterEn: `Cells ${RUN}`,
  chapterBn: `কোষ ${RUN}`,
  bnOnlyChapter: `উদ্ভিদ ${RUN}`,
  draftChapterEn: `Draft chapter ${RUN}`,
  topicEn: `Cell membrane ${RUN}`,
  topicBn: `কোষঝিল্লি ${RUN}`,
  subtopicEn: `Diffusion ${RUN}`,
  subtopicBn: `ব্যাপন ${RUN}`,
  draftSubtopicEn: `Draft subtopic ${RUN}`,
  class8SubjectEn: `Chemistry ${RUN}`,
};

test.beforeAll(async ({ browser, baseURL }) => {
  if (!process.env.LP_IT_ACCOUNTS) return;
  test.setTimeout(SIGN_IN_WINDOW_MS + 30_000); // a hook has its own 30 s default
  await new Promise((resolve) => setTimeout(resolve, SIGN_IN_WINDOW_MS));
  api = apiBaseUrl();
  frontendOrigin = new URL(baseURL!).origin;
  sa = await (await browser.newContext({ baseURL })).newPage();
  st = await (await browser.newContext({ baseURL })).newPage();
  saCsp = await collectCsp(sa);
  stCsp = await collectCsp(st);
});

test.afterAll(async () => {
  // Restore the fake Student's previous class access (repeatable runs; the disposable database only).
  if (sa && studentId && initialStudentClassIds) {
    const restored = await write(sa, "PUT", `/api/v1/users/${studentId}/class-access`, {
      classIds: initialStudentClassIds,
    });
    expect(restored.status(), "Student class access restored").toBe(200);
  }
  await sa?.context().close();
  await st?.context().close();
});

// ---- Helpers ------------------------------------------------------------------------------------------------

/** A write through the real API with this page's session: Origin and anti-forgery token as the browser sends them. */
async function write(
  page: Page,
  method: "POST" | "PUT",
  path: string,
  body?: unknown,
): Promise<APIResponse> {
  const token = await page.request.get(`${api}/api/v1/auth/csrf`);
  return page.request.fetch(`${api}${path}`, {
    method,
    headers: {
      Accept: "application/json",
      Origin: frontendOrigin,
      "X-CSRF-TOKEN": ((await token.json()) as { token: string }).token,
    },
    data: body,
  });
}

/** A GET of the real API with this page's session, in the given interface language. */
const get = (page: Page, path: string, language: "bn" | "en" = "en") =>
  page.request.get(`${api}${path}`, { headers: { "Accept-Language": language } });

async function json<T>(response: APIResponse, label: string): Promise<T> {
  expect(response.status(), label).toBe(200);
  return (await response.json()) as T;
}

async function expectProblem(response: APIResponse, status: number, code: string) {
  expect(response.status(), code).toBe(status);
  expect(((await response.json()) as { code: string }).code).toBe(code);
}

/** Creates an item through the real admin API and returns its id and version. */
async function create(path: string, body: unknown): Promise<Detail["node"]> {
  const response = await write(sa, "POST", path, body);
  expect(response.status(), path).toBe(201);
  return ((await response.json()) as Detail).node;
}

async function publish(kind: string, node: Detail["node"]) {
  const response = await write(sa, "POST", `/api/v1/academic/${kind}/${node.id}/publish`, {
    version: node.version,
  });
  expect(response.status(), `publish ${kind}`).toBe(200);
}

const translations = (bnName: string, enName?: string) => [
  { languageCode: "bn", name: bnName, description: null },
  ...(enName ? [{ languageCode: "en", name: enName, description: null }] : []),
];

/** The six Student routes, for the given (existing or unknown) ids. */
const studentPaths = (classId: string, subjectId: string, chapterId: string) => [
  `${ME}/classes`,
  `${ME}/classes/${classId}/subjects`,
  `${ME}/subjects/${subjectId}`,
  `${ME}/subjects/${subjectId}/chapters`,
  `${ME}/chapters/${chapterId}`,
  `${ME}/chapters/${chapterId}/topics`,
];

const h1 = (page: Page) => page.getByRole("heading", { level: 1 });

// ---- Fixture ------------------------------------------------------------------------------------------------

test("fixture: the SuperAdmin publishes the test tree and approves the Student's Class 7 through the real API", async () => {
  const { superAdmin, student } = accounts();
  await submitLogin(sa, superAdmin);
  await expect(sa.getByRole("heading", { name: en.auth.twoFactor.verify.title })).toBeVisible();
  await submitTotp(sa, await nextSuperAdminCode());
  await expect(sa).toHaveURL(/\/admin$/);

  const editions = await json<{ items: { id: string }[] }>(
    await get(sa, "/api/v1/academic/editions?page=1&pageSize=100"),
    "editions",
  );
  const editionId = editions.items[0]!.id;
  const subjectBody = (code: string, bnName: string, enName?: string) => ({
    editionId,
    code,
    groups: [],
    translations: translations(bnName, enName),
  });

  const subject = await create(
    `/api/v1/academic/classes/${CLASS_7}/subjects`,
    subjectBody(`B${RUN}`, names.subjectBn, names.subjectEn),
  );
  await publish("subjects", subject);
  ids.subject = subject.id;
  ids.draftSubject = (
    await create(
      `/api/v1/academic/classes/${CLASS_7}/subjects`,
      subjectBody(`D${RUN}`, `খসড়া বিষয় ${RUN}`, names.draftSubjectEn),
    )
  ).id;

  const chapter = await create(`/api/v1/academic/subjects/${ids.subject}/chapters`, {
    translations: translations(names.chapterBn, names.chapterEn),
  });
  await publish("chapters", chapter);
  ids.chapter = chapter.id;
  const bnOnly = await create(`/api/v1/academic/subjects/${ids.subject}/chapters`, {
    translations: translations(names.bnOnlyChapter),
  });
  await publish("chapters", bnOnly);
  ids.bnOnlyChapter = bnOnly.id;
  ids.draftChapter = (
    await create(`/api/v1/academic/subjects/${ids.subject}/chapters`, {
      translations: translations(`খসড়া অধ্যায় ${RUN}`, names.draftChapterEn),
    })
  ).id;

  const topic = await create(`/api/v1/academic/chapters/${ids.chapter}/topics`, {
    translations: translations(names.topicBn, names.topicEn),
  });
  await publish("topics", topic);
  ids.topic = topic.id;
  const subtopic = await create(`/api/v1/academic/topics/${ids.topic}/subtopics`, {
    translations: translations(names.subtopicBn, names.subtopicEn),
  });
  await publish("subtopics", subtopic);
  ids.subtopic = subtopic.id;
  ids.draftSubtopic = (
    await create(`/api/v1/academic/topics/${ids.topic}/subtopics`, {
      translations: translations(`খসড়া উপবিষয় ${RUN}`, names.draftSubtopicEn),
    })
  ).id;

  const class8Subject = await create(
    `/api/v1/academic/classes/${CLASS_8}/subjects`,
    subjectBody(`C${RUN}`, `রসায়ন ${RUN}`, names.class8SubjectEn),
  );
  await publish("subjects", class8Subject);
  ids.class8Subject = class8Subject.id;
  const class8Chapter = await create(`/api/v1/academic/subjects/${ids.class8Subject}/chapters`, {
    translations: translations(`পরমাণু ${RUN}`, `Atoms ${RUN}`),
  });
  await publish("chapters", class8Chapter);
  ids.class8Chapter = class8Chapter.id;

  // The Student's class access: read first (restored afterwards), then exactly Class 7.
  const users = await json<{ items: { id: string; email: string }[] }>(
    await get(sa, `/api/v1/users?role=Student&search=${encodeURIComponent(student.email)}`),
    "student lookup",
  );
  studentId = users.items.find((user) => user.email === student.email)!.id;
  const before = await json<{ classIds: string[] }>(
    await get(sa, `/api/v1/users/${studentId}/class-access`),
    "class access before",
  );
  initialStudentClassIds = before.classIds;
  const approved = await write(sa, "PUT", `/api/v1/users/${studentId}/class-access`, {
    classIds: [CLASS_7],
  });
  expect(approved.status(), "Class 7 approved").toBe(200);
  expect(((await approved.json()) as { classIds: string[] }).classIds).toEqual([CLASS_7]);
  await expectNoCspReports(sa, saCsp);
});

// ---- The real Student API -----------------------------------------------------------------------------------

test("without a session every Student route is 401 auth.unauthenticated", async ({ request }) => {
  accounts();
  for (const path of studentPaths(CLASS_7, ids.subject, ids.chapter)) {
    await expectProblem(await request.get(`${api}${path}`), 401, "auth.unauthenticated");
  }
});

test("Student API: approved classes only, published items only, exact counts, the chapter detail, no caching", async () => {
  const { student } = accounts();
  await submitLogin(st, student);
  await expect(st).toHaveURL(/\/student$/);

  const classes = await get(st, `${ME}/classes`);
  expect(classes.headers()["cache-control"]).toBe("no-store");
  expect(await json<PageOf<{ id: string; grade: number }>>(classes, "classes")).toMatchObject({
    items: [{ id: CLASS_7, grade: 7 }],
    totalCount: 1,
    totalPages: 1,
  });

  const subjects = await json<
    PageOf<{ id: string; classId: string; text: Text; groups: string[] }>
  >(await get(st, `${ME}/classes/${CLASS_7}/subjects?page=1&pageSize=100`), "subjects");
  // Earlier runs on the same disposable database leave their own published subjects in Class 7: the exact count is
  // every Published subject of the class as the real admin API reports it, and this run's Draft one is neither
  // listed nor counted.
  const admin = await json<PageOf<{ id: string; status: string }>>(
    await get(sa, `/api/v1/academic/classes/${CLASS_7}/subjects?page=1&pageSize=100`),
    "admin subjects",
  );
  const published = admin.items
    .filter((item) => item.status === "Published")
    .map((item) => item.id);
  expect(subjects.totalCount).toBe(published.length);
  expect(subjects.items.map((item) => item.id).sort()).toEqual([...published].sort());
  expect(subjects.items.map((item) => item.id)).not.toContain(ids.draftSubject);
  expect(subjects.items.find((item) => item.id === ids.subject)).toEqual({
    id: ids.subject,
    classId: CLASS_7,
    text: { name: names.subjectEn, description: null, language: "en", isFallback: false },
    groups: [],
  });

  expect(
    await json<{ id: string; classId: string; classGrade: number; text: Text }>(
      await get(st, `${ME}/subjects/${ids.subject}`),
      "subject",
    ),
  ).toMatchObject({
    id: ids.subject,
    classId: CLASS_7,
    classGrade: 7,
    text: { name: names.subjectEn },
  });

  const chapters = await json<PageOf<{ id: string; text: Text }>>(
    await get(st, `${ME}/subjects/${ids.subject}/chapters`),
    "chapters",
  );
  expect(chapters.items.map((item) => item.id)).toEqual([ids.chapter, ids.bnOnlyChapter]);
  expect(chapters.totalCount).toBe(2);
  // The Bangla-only chapter in English: the platform default's text, marked as a fallback.
  expect(chapters.items[1]!.text).toEqual({
    name: names.bnOnlyChapter,
    description: null,
    language: "bn",
    isFallback: true,
  });

  // The chapter-detail route (not used by the pages yet): the chapter with its subject and class.
  expect(await json(await get(st, `${ME}/chapters/${ids.chapter}`), "chapter")).toEqual({
    id: ids.chapter,
    text: { name: names.chapterEn, description: null, language: "en", isFallback: false },
    subjectId: ids.subject,
    subjectText: { name: names.subjectEn, description: null, language: "en", isFallback: false },
    classId: CLASS_7,
    classGrade: 7,
  });
  await expectProblem(
    await get(st, `${ME}/chapters/${ids.draftChapter}`),
    404,
    "academic.chapter.not_found",
  );

  const topics = await json<
    PageOf<{ id: string; text: Text; subtopics: { id: string; text: Text }[] }>
  >(await get(st, `${ME}/chapters/${ids.chapter}/topics`), "topics");
  expect(topics.totalCount).toBe(1);
  expect(topics.items[0]!.id).toBe(ids.topic);
  expect(topics.items[0]!.subtopics.map((item) => item.id)).toEqual([ids.subtopic]); // the Draft one is hidden

  // Bangla interface: Bangla names, no fallback.
  const bnChapters = await json<PageOf<{ id: string; text: Text }>>(
    await get(st, `${ME}/subjects/${ids.subject}/chapters`, "bn"),
    "chapters (bn)",
  );
  expect(bnChapters.items.map((item) => item.text)).toEqual([
    { name: names.chapterBn, description: null, language: "bn", isFallback: false },
    { name: names.bnOnlyChapter, description: null, language: "bn", isFallback: false },
  ]);

  // Paging: an exact page and an out-of-range page size.
  const firstPage = await json<PageOf<{ id: string }>>(
    await get(st, `${ME}/subjects/${ids.subject}/chapters?page=2&pageSize=1`),
    "chapters page 2",
  );
  expect(firstPage).toMatchObject({ page: 2, pageSize: 1, totalCount: 2, totalPages: 2 });
  expect(firstPage.items.map((item) => item.id)).toEqual([ids.bnOnlyChapter]);
  expect((await get(st, `${ME}/classes/${CLASS_7}/subjects?pageSize=101`)).status()).toBe(400);
});

test("Student API: an unapproved class, its items and unknown ids are all 404, like a missing item", async () => {
  accounts();
  await expectProblem(
    await get(st, `${ME}/classes/${CLASS_8}/subjects`),
    404,
    "academic.class.not_found",
  );
  await expectProblem(
    await get(st, `${ME}/subjects/${ids.class8Subject}`),
    404,
    "academic.subject.not_found",
  );
  await expectProblem(
    await get(st, `${ME}/subjects/${ids.class8Subject}/chapters`),
    404,
    "academic.subject.not_found",
  );
  await expectProblem(
    await get(st, `${ME}/chapters/${ids.class8Chapter}`),
    404,
    "academic.chapter.not_found",
  );
  await expectProblem(
    await get(st, `${ME}/chapters/${ids.class8Chapter}/topics`),
    404,
    "academic.chapter.not_found",
  );
  await expectProblem(
    await get(st, `${ME}/subjects/${ids.draftSubject}`),
    404,
    "academic.subject.not_found",
  );
  const unknown = "00000000-0000-7000-8000-0000000000ff";
  await expectProblem(
    await get(st, `${ME}/subjects/${unknown}`),
    404,
    "academic.subject.not_found",
  );
});

// ---- The pages on the real API ------------------------------------------------------------------------------

test("Student pages in English: My classes → subjects → chapters → topics, loaded per chapter, with the fallback note", async () => {
  accounts();
  const topicRequests: string[] = [];
  st.on("request", (request) => {
    if (new URL(request.url()).pathname.endsWith("/topics")) topicRequests.push(request.url());
  });
  const s = en.studentAcademic;
  await st.goto("/en/student");
  await st.getByRole("link", { name: en.navigation.panels.myClasses }).first().click();
  await expect(st).toHaveURL(/\/student\/classes$/);
  await expect(h1(st)).toHaveText(s.classes.title);
  const classItems = st.getByTestId("student-class");
  await expect(classItems).toHaveCount(1);
  await expect(classItems).toContainText(en.academic.classes.grade7);

  await classItems.getByRole("link").first().click();
  await expect(st).toHaveURL(new RegExp(`/student/classes/${CLASS_7}$`));
  await expect(h1(st)).toHaveText(en.academic.classes.grade7);
  await expect(st.getByTestId("student-subject").filter({ hasText: names.subjectEn })).toHaveCount(
    1,
  );
  await expect(st.getByText(names.draftSubjectEn)).toHaveCount(0);

  await st.getByRole("link", { name: names.subjectEn }).click();
  await expect(st).toHaveURL(new RegExp(`/student/subjects/${ids.subject}$`));
  await expect(h1(st)).toHaveText(names.subjectEn);
  const trail = st.getByRole("navigation", { name: s.trail.label });
  await expect(trail.getByRole("link", { name: en.academic.classes.grade7 })).toBeVisible();
  const chapterItems = st.getByTestId("student-chapter");
  await expect(chapterItems).toHaveCount(2);
  await expect(st.getByText(names.draftChapterEn)).toHaveCount(0);
  const bnOnly = chapterItems.filter({ hasText: names.bnOnlyChapter });
  await expect(bnOnly.getByTestId("fallback-note")).toHaveText(
    format(s.fallback, { language: en.academic.languages.bn }),
  );
  await expect(bnOnly.locator('[lang="bn"]')).toHaveText(names.bnOnlyChapter);
  expect(topicRequests, "no topics before a chapter is opened").toEqual([]);

  const first = chapterItems.filter({ hasText: names.chapterEn });
  const toggle = first.getByRole("button", { name: new RegExp(names.chapterEn) });
  await expect(toggle).toHaveAttribute("aria-expanded", "false");
  await toggle.click();
  await expect(toggle).toHaveAttribute("aria-expanded", "true");
  await expect(first.getByTestId("student-topic")).toHaveText(new RegExp(names.topicEn));
  await expect(first.getByTestId("student-subtopic")).toHaveText(names.subtopicEn);
  await expect(st.getByText(names.draftSubtopicEn)).toHaveCount(0);
  expect(topicRequests).toHaveLength(1);
  expect(topicRequests[0]).toContain(`/chapters/${ids.chapter}/topics`);
  await expectNoCspReports(st, stCsp);
});

test("Student pages in Bangla: Bangla names without the fallback note; an unapproved class and its subject are not available", async () => {
  accounts();
  const s = bn.studentAcademic;
  await st.goto(`/bn/student/subjects/${ids.subject}`);
  await expect(st).toHaveURL(new RegExp(`/student/subjects/${ids.subject}$`));
  await expect(h1(st)).toHaveText(names.subjectBn);
  await expect(st.getByTestId("student-chapter")).toHaveCount(2);
  await expect(st.getByTestId("student-chapter").first()).toContainText(names.chapterBn);
  await expect(st.getByTestId("fallback-note")).toHaveCount(0);

  await st.goto(`/student/classes/${CLASS_8}`);
  await expect(h1(st)).toHaveText(s.states.notFoundTitle);
  await expect(st.getByText(names.class8SubjectEn)).toHaveCount(0);
  await st.goto(`/student/subjects/${ids.class8Subject}`);
  await expect(h1(st)).toHaveText(s.states.notFoundTitle);
  await st.getByRole("link", { name: s.states.backToClasses }).click();
  await expect(st).toHaveURL(/\/student\/classes$/);
  await expect(h1(st)).toHaveText(s.classes.title);
  await st.goto("/en/student/classes"); // back to English for the next tests
  await expect(h1(st)).toHaveText(en.studentAcademic.classes.title);
  await expectNoCspReports(st, stCsp);
});

test("AcademicAdmin and Marketing: every Student route is 403 auth.forbidden, and the Student pages send them to their panel", async ({
  browser,
  baseURL,
}) => {
  const { academicAdmin, marketing } = accounts();
  for (const [account, panel] of [
    [academicAdmin, /\/admin$/],
    [marketing, /\/marketing$/],
  ] as const) {
    const context = await browser.newContext({ baseURL });
    const page = await context.newPage();
    await submitLogin(page, account);
    await expect(page).toHaveURL(panel);
    for (const path of studentPaths(CLASS_7, ids.subject, ids.chapter)) {
      await expectProblem(await get(page, path), 403, "auth.forbidden");
    }
    await page.goto(`/student/subjects/${ids.subject}`);
    await expect(page).toHaveURL(panel);
    await context.close();
  }
});

test("revoked access applies on the next request, and signing out ends Student browsing (401, then the sign-in page)", async () => {
  accounts();
  // Revoke Class 7 through the real API: the Student's next requests no longer find it.
  const revoked = await write(sa, "PUT", `/api/v1/users/${studentId}/class-access`, {
    classIds: [],
  });
  expect(revoked.status(), "Class 7 revoked").toBe(200);
  expect(
    (await json<PageOf<unknown>>(await get(st, `${ME}/classes`), "classes after revoke"))
      .totalCount,
  ).toBe(0);
  await expectProblem(
    await get(st, `${ME}/subjects/${ids.subject}`),
    404,
    "academic.subject.not_found",
  );
  await st.goto("/en/student/classes");
  await expect(st.getByText(en.studentAcademic.classes.emptyTitle)).toBeVisible();

  const signedOut = await write(st, "POST", "/api/v1/auth/logout");
  expect(signedOut.status(), "logout").toBeLessThan(300);
  for (const path of studentPaths(CLASS_7, ids.subject, ids.chapter)) {
    await expectProblem(await get(st, path), 401, "auth.unauthenticated");
  }
  await st.goto("/student/classes");
  await expect(st).toHaveURL(/\/login/);
});
