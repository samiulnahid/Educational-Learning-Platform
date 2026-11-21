import { expect, test, type APIResponse, type Page } from "@playwright/test";

import { actionLabel } from "../support/audit";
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
 * L1.4: Admin › Academic structure against the REAL API, with the FAKE accounts of a DISPOSABLE database
 * (`LP_IT_ACCOUNTS`; never a real or shared database). One SuperAdmin sign-in (the real second step) and one
 * AcademicAdmin sign-in for the whole file: the rate limits and TOTP replay protection stay on. The AcademicAdmin
 * role's stored permissions are changed through the real Roles API and restored afterwards. Every run creates its
 * own uniquely named items (`RUN`), so the file can run again on the same database. Every page is checked for CSP
 * violations under the enforced policy.
 *
 * S4.2–S4.4 (real class scope): an AcademicAdmin sees only its assigned classes. The SuperAdmin assigns the fake
 * AcademicAdmin Class 9, the class whose items it edits here, on the Class access page (S4.4), which stores it through the
 * real class-access API; a Student's approval and revocation run there too. Every change is checked against the real API,
 * the server's class scope is verified from the AcademicAdmin's own requests, and the previous classes are restored
 * through the API afterwards (D-G). Its Class 6 checks without an academic permission stay `403`.
 */

// Long flows against the real API (each one several page loads and API round trips): 2 minutes per test.
test.describe.configure({ mode: "serial", timeout: 120_000 });

const en = catalogs.en;
const a = en.academic;
const b = catalogs.bn.academic;
const RUN = Date.now().toString(36).toUpperCase().slice(-6);
const CLASS_6 = "00000000-0000-7000-8000-000000001006";
const CLASS_9 = "00000000-0000-7000-8000-000000001009";
const MANAGE = "academic.manage";
const PUBLISH = "academic.publish";

type Detail = {
  node: { id: string; status: string; version: string; childCount: number; visibility: string };
  translations: { languageCode: string; version: string }[];
};

let api: string;
let frontendOrigin: string;
let sa: Page;
let aa: Page;
let saCsp: CspCollector;
let aaCsp: CspCollector;
let academicRoleId: string;
let initialPermissions: string[] = [];
let academicAdminId: string | undefined;
let initialClassIds: string[] = [];
let studentId: string | undefined;
let initialStudentClassIds: string[] = [];
/** The items this run creates, filled in as the serial tests go. */
const ids = {} as Record<
  | "subject"
  | "class6Subject"
  | "chapter"
  | "chapter2"
  | "topic"
  | "topic2"
  | "subtopic"
  | "subtopic2",
  string
>;

test.beforeAll(async ({ browser, baseURL }) => {
  if (!process.env.LP_IT_ACCOUNTS) return;
  api = apiBaseUrl();
  frontendOrigin = new URL(baseURL!).origin;
  sa = await (await browser.newContext({ baseURL })).newPage();
  aa = await (await browser.newContext({ baseURL })).newPage();
  saCsp = await collectCsp(sa);
  aaCsp = await collectCsp(aa);
});

test.afterAll(async () => {
  // Restore the AcademicAdmin role's stored permissions and the AcademicAdmin's classes (repeatable runs).
  if (sa && academicRoleId) await setAcademicPermissions(initialPermissions);
  if (sa && academicAdminId) await setAcademicAdminClasses(initialClassIds);
  if (sa && studentId) {
    const restored = await write(sa, "PUT", `/api/v1/users/${studentId}/class-access`, {
      classIds: initialStudentClassIds,
    });
    expect(restored.status(), "Student class access restored").toBe(200);
  }
  await sa?.context().close();
  await aa?.context().close();
});

// ---- Helpers ------------------------------------------------------------------------------------------------

/** A write through the real API with this page's session: Origin and anti-forgery token as the browser sends them. */
async function write(
  page: Page,
  method: "POST" | "PUT" | "DELETE",
  path: string,
  body?: unknown,
  { csrf = true, origin = frontendOrigin }: { csrf?: boolean; origin?: string | null } = {},
): Promise<APIResponse> {
  const headers: Record<string, string> = { Accept: "application/json" };
  if (origin) headers.Origin = origin;
  if (csrf) {
    const token = await page.request.get(`${api}/api/v1/auth/csrf`);
    headers["X-CSRF-TOKEN"] = ((await token.json()) as { token: string }).token;
  }
  return page.request.fetch(`${api}${path}`, { method, headers, data: body });
}

const read = async <T>(page: Page, path: string): Promise<T> => {
  const response = await page.request.get(`${api}${path}`);
  expect(response.status(), path).toBe(200);
  return (await response.json()) as T;
};

async function expectProblem(response: APIResponse, status: number, code: string) {
  expect(response.status(), code).toBe(status);
  expect(((await response.json()) as { code: string }).code).toBe(code);
}

async function setAcademicPermissions(permissions: string[]) {
  const response = await write(sa, "PUT", `/api/v1/roles/${academicRoleId}/permissions`, {
    permissions,
  });
  expect(response.status(), "role permissions saved").toBe(200);
}

type ClassAccess = {
  userId: string;
  role: string;
  classIds: string[];
  effectiveClassIds: string[];
  student: { declaredClassId: string | null; primaryClassId: string | null } | null;
};

const ca = en.classAccess;
const classBox = (page: Page, grade: number) =>
  page.getByRole("checkbox", {
    name: en.academic.classes[`grade${grade}` as keyof typeof en.academic.classes],
    exact: true,
  });

/** Opens Admin › Class access and selects the account with this email (the real API's user list). */
async function openClassAccess(role: "AcademicAdmin" | "Student", email: string) {
  await sa.goto("/admin/class-access");
  await expect(sa.getByRole("heading", { level: 1 })).toHaveText(ca.page.title);
  await sa.getByLabel(ca.picker.roleLabel).selectOption({ label: ca.roles[role] });
  await sa.getByRole("searchbox", { name: ca.picker.searchLabel }).fill(email);
  await sa.getByRole("button", { name: ca.picker.search, exact: true }).click();
  await sa
    .getByRole("button", { name: new RegExp(email.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")) })
    .click();
  await expect(classBox(sa, 5)).toBeVisible();
}

async function saveClassAccess(confirm?: string) {
  await sa.getByRole("button", { name: ca.editor.save, exact: true }).click();
  if (confirm) await sa.getByRole("alertdialog").getByRole("button", { name: confirm }).click();
  await expect(sa.getByRole("status").filter({ hasText: ca.editor.savedTitle })).toBeVisible();
}

async function setAcademicAdminClasses(classIds: string[]) {
  const response = await write(sa, "PUT", `/api/v1/users/${academicAdminId}/class-access`, {
    classIds,
  });
  expect(response.status(), "class access saved").toBe(200);
  return (await response.json()) as ClassAccess;
}

const withAcademic = (...codes: string[]) => [
  ...initialPermissions.filter((code) => !code.startsWith("academic.")),
  ...codes,
];

const statusGroup = (page: Page) => page.getByRole("group", { name: a.node.stateLabel });

async function confirm(page: Page, button: string) {
  await page.getByRole("button", { name: button, exact: true }).first().click();
  await page.getByRole("alertdialog").getByRole("button", { name: button, exact: true }).click();
}

/** Removes a translation: its button, then the dialog's own confirmation button. */
async function removeTranslation(page: Page, language: "bn" | "en") {
  await page
    .getByRole("button", {
      name: format(a.translations.remove, { language: a.languages[language] }),
      exact: true,
    })
    .click();
  await page
    .getByRole("alertdialog")
    .getByRole("button", { name: a.translations.removeConfirm, exact: true })
    .click();
}

const nodeUrl = (segment: string, id: string) => `/admin/academic/${segment}/${id}`;

/** Creates an item through the dialog on the current page; returns its id from the real API's answer. */
async function createThroughDialog(
  page: Page,
  kind: "Subject" | "Chapter" | "Topic" | "Subtopic",
  fill: { code?: string; bnName: string; enName?: string; groups?: string[] },
): Promise<string> {
  await page.getByRole("button", { name: format(a.create.add, { kind: a.kinds[kind] }) }).click();
  const dialog = page.getByRole("dialog");
  if (fill.code) await dialog.getByLabel(a.create.code).fill(fill.code);
  for (const group of fill.groups ?? [])
    await dialog.getByLabel(a.groups[group as keyof typeof a.groups]).check();
  await dialog.getByLabel(a.create.bnName).fill(fill.bnName);
  if (fill.enName) await dialog.getByLabel(a.create.enName).fill(fill.enName);
  const created = page.waitForResponse(
    (response) =>
      response.request().method() === "POST" &&
      new URL(response.url()).origin === api &&
      new URL(response.url()).pathname.startsWith("/api/v1/academic/"),
  );
  await dialog.getByRole("button", { name: a.create.submit }).click();
  const response = await created;
  expect(response.status(), `create ${kind}`).toBe(201);
  await expect(dialog).toBeHidden();
  return ((await response.json()) as Detail).node.id;
}

async function openNode(page: Page, segment: string, id: string, title: string) {
  await page.goto(nodeUrl(segment, id));
  await expect(page.getByRole("heading", { level: 1, name: title })).toBeVisible({
    timeout: 15_000,
  });
}

const detail = (page: Page, segment: string, id: string) =>
  read<Detail>(page, `/api/v1/academic/${segment}/${id}`);

// ---- Access and permissions ---------------------------------------------------------------------------------

test("SuperAdmin: the real second sign-in step, then the Academic structure entry", async () => {
  const { superAdmin } = accounts();
  await submitLogin(sa, superAdmin);
  await expect(sa.getByRole("heading", { name: en.auth.twoFactor.verify.title })).toBeVisible();
  await submitTotp(sa, await nextSuperAdminCode());
  await expect(sa).toHaveURL(/\/admin$/);
  await expect(sa.getByRole("link", { name: en.navigation.panels.academic })).toBeVisible();

  const roles = await read<{ id: string; name: string; permissions: string[] }[]>(
    sa,
    "/api/v1/roles",
  );
  const academic = roles.find((role) => role.name === "AcademicAdmin")!;
  academicRoleId = academic.id;
  initialPermissions = academic.permissions;

  // S4.4: the AcademicAdmin's Class 9 is assigned on the Class access page, which stores it through the real
  // class-access API (never by SQL); the previous classes are read first and restored afterwards (D-G).
  const { academicAdmin } = accounts();
  const users = await read<{ items: { id: string; email: string }[] }>(
    sa,
    `/api/v1/users?role=AcademicAdmin&search=${encodeURIComponent(academicAdmin.email)}`,
  );
  academicAdminId = users.items.find((user) => user.email === academicAdmin.email)!.id;
  initialClassIds = (await read<ClassAccess>(sa, `/api/v1/users/${academicAdminId}/class-access`))
    .classIds;
  await expect(sa.getByRole("link", { name: en.navigation.panels.classAccess })).toBeVisible();
  await openClassAccess("AcademicAdmin", academicAdmin.email);
  if (!initialClassIds.includes(CLASS_9)) {
    await classBox(sa, 9).check();
    await saveClassAccess(); // an addition: no confirmation (D-5)
  }
  const assigned = await read<ClassAccess>(sa, `/api/v1/users/${academicAdminId}/class-access`);
  expect(assigned.role).toBe("AcademicAdmin");
  expect(assigned.classIds).toContain(CLASS_9);
  expect(assigned.effectiveClassIds).toContain(CLASS_9); // an active account: the server's answer
  expect(assigned.student).toBeNull();
  await expectNoCspReports(sa, saCsp);
});

test("Class access page: a Student's approval and revocation, stored and decided by the real API", async () => {
  const { student } = accounts();
  const students = await read<{ items: { id: string; email: string }[] }>(
    sa,
    `/api/v1/users?role=Student&search=${encodeURIComponent(student.email)}`,
  );
  studentId = students.items.find((user) => user.email === student.email)!.id;
  initialStudentClassIds = (await read<ClassAccess>(sa, `/api/v1/users/${studentId}/class-access`))
    .classIds;
  const target = initialStudentClassIds.includes(CLASS_6) ? 7 : 6;
  const targetId = target === 7 ? "00000000-0000-7000-8000-000000001007" : CLASS_6;

  await openClassAccess("Student", student.email);
  await expect(sa.getByRole("region", { name: ca.access.studentTitle })).toBeVisible();
  await classBox(sa, target).check();
  await saveClassAccess();
  const approved = await read<ClassAccess>(sa, `/api/v1/users/${studentId}/class-access`);
  expect(approved.classIds).toContain(targetId);
  expect(approved.effectiveClassIds).toContain(targetId); // the invitation confirmed the email
  expect(approved.student).not.toBeNull();

  // Revoking asks first (D-5), then the real API keeps the class out of the stored and effective sets.
  await classBox(sa, target).uncheck();
  await saveClassAccess(ca.editor.confirmStudent);
  const revoked = await read<ClassAccess>(sa, `/api/v1/users/${studentId}/class-access`);
  expect(revoked.classIds).not.toContain(targetId);
  expect(revoked.effectiveClassIds).not.toContain(targetId);
  await expectNoCspReports(sa, saCsp);
});

test("AcademicAdmin without an academic permission: the 404 page, no entry, and 403 from the API", async () => {
  const { academicAdmin } = accounts();
  await setAcademicPermissions(withAcademic());
  await submitLogin(aa, academicAdmin);
  await expect(aa).toHaveURL(/\/admin$/);
  await expect(aa.getByRole("link", { name: en.navigation.panels.academic })).toHaveCount(0);

  await aa.goto("/admin/academic");
  await expect(aa.getByRole("heading", { level: 1 })).toHaveText(en.common.notFound.title);
  await aa.goto(`/admin/academic/classes/${CLASS_6}`);
  await expect(aa.getByRole("heading", { level: 1 })).toHaveText(en.common.notFound.title);

  // S4.4: no class-access management for an AcademicAdmin: the 404 page and 403 from the real API.
  await expect(aa.getByRole("link", { name: en.navigation.panels.classAccess })).toHaveCount(0);
  await aa.goto("/admin/class-access");
  await expect(aa.getByRole("heading", { level: 1 })).toHaveText(en.common.notFound.title);
  await expectProblem(
    await write(aa, "PUT", `/api/v1/users/${academicAdminId}/class-access`, {
      classIds: [CLASS_6],
    }),
    403,
    "auth.forbidden",
  );

  await expectProblem(
    await aa.request.get(`${api}/api/v1/academic/classes`),
    403,
    "auth.forbidden",
  );
  await expectProblem(
    await write(aa, "POST", `/api/v1/academic/classes/${CLASS_6}/subjects`, {
      editionId: "00000000-0000-0000-0000-000000000000",
      code: `X${RUN}`,
      groups: [],
      translations: [{ languageCode: "bn", name: "অননুমোদিত", description: null }],
    }),
    403,
    "auth.forbidden",
  );
  await expectNoCspReports(aa, aaCsp);
});

// ---- Edition, classes and subjects --------------------------------------------------------------------------

test("the provisional NCTB Bangla Version edition and Classes 5–12, in English and Bangla", async () => {
  accounts();
  await sa.goto("/admin/academic");
  await expect(sa.getByRole("heading", { level: 1 })).toHaveText(a.page.title);
  const edition = sa.getByTestId("academic-edition");
  await expect(edition).toHaveCount(1);
  await expect(edition).toContainText(a.editions["NCTB-BN-INITIAL"]);
  await expect(edition).toContainText(a.overview.provisional);
  await expect(sa.getByTestId("academic-class")).toHaveCount(8);
  for (let grade = 5; grade <= 12; grade++) {
    const key = `grade${grade}` as keyof typeof a.classes;
    await expect(sa.getByRole("link", { name: a.classes[key], exact: true })).toBeVisible();
  }

  await sa.goto("/bn/admin/academic");
  await expect(sa).toHaveURL(/\/admin\/academic$/);
  await expect(sa.getByRole("heading", { level: 1 })).toHaveText(b.page.title);
  await expect(sa.getByTestId("academic-edition")).toContainText(b.editions["NCTB-BN-INITIAL"]);
  for (let grade = 5; grade <= 12; grade++) {
    const key = `grade${grade}` as keyof typeof b.classes;
    await expect(sa.getByRole("link", { name: b.classes[key], exact: true })).toBeVisible();
  }
  await sa.goto("/en/admin/academic");
  await expect(sa.getByRole("heading", { level: 1 })).toHaveText(a.page.title);
  await expectNoCspReports(sa, saCsp);
});

test("subjects in Classes 9 and 6: validation, a taken code, groups, and the API's refusals", async () => {
  accounts();
  const editions = await read<{ items: { id: string }[] }>(
    sa,
    "/api/v1/academic/editions?page=1&pageSize=100",
  );
  const editionId = editions.items[0]!.id;

  await sa.goto(`/admin/academic/classes/${CLASS_9}`);
  await sa.getByRole("button", { name: format(a.create.add, { kind: a.kinds.Subject }) }).click();
  const dialog = sa.getByRole("dialog");
  await dialog.getByLabel(a.create.code).fill("bad code");
  await dialog.getByRole("button", { name: a.create.submit }).click();
  await expect(dialog.getByText(a.validation.codeInvalid)).toBeVisible();
  await expect(dialog.getByText(a.validation.nameRequired)).toBeVisible();
  await dialog.getByRole("button", { name: a.actions.close }).click();

  ids.subject = await createThroughDialog(sa, "Subject", {
    code: `P${RUN}`,
    bnName: `পদার্থবিজ্ঞান ${RUN}`,
    enName: `Physics ${RUN}`,
    groups: ["Science"],
  });
  const row = sa.getByTestId("academic-node-row").filter({ hasText: `Physics ${RUN}` });
  await expect(row).toContainText(format(a.list.groups, { groups: a.groups.Science }));
  await expect(row).toContainText(a.status.Draft);

  // The same code again: the real API refuses it and the dialog explains why.
  await sa.getByRole("button", { name: format(a.create.add, { kind: a.kinds.Subject }) }).click();
  await dialog.getByLabel(a.create.code).fill(`p${RUN}`);
  await dialog.getByLabel(a.create.bnName).fill(`রসায়ন ${RUN}`);
  await dialog.getByRole("button", { name: a.create.submit }).click();
  await expect(dialog.getByRole("alert")).toHaveText(a.errors.academic_subject_code_taken);
  await dialog.getByRole("button", { name: a.actions.close }).click();

  // Class 6: no groups are offered, and the API refuses them anyway; the API validates like the form.
  await sa.goto(`/admin/academic/classes/${CLASS_6}`);
  await sa.getByRole("button", { name: format(a.create.add, { kind: a.kinds.Subject }) }).click();
  await expect(sa.getByRole("dialog").getByLabel(a.groups.Science)).toHaveCount(0);
  await sa.getByRole("dialog").getByRole("button", { name: a.actions.close }).click();
  ids.class6Subject = await createThroughDialog(sa, "Subject", {
    code: `G${RUN}`,
    bnName: `ভূগোল ${RUN}`,
  });
  const subjectBody = (code: string, groups: string[]) => ({
    editionId,
    code,
    groups,
    translations: [{ languageCode: "bn", name: `বিষয় ${RUN}`, description: null }],
  });
  await expectProblem(
    await write(
      sa,
      "POST",
      `/api/v1/academic/classes/${CLASS_6}/subjects`,
      subjectBody(`Q${RUN}`, ["Science"]),
    ),
    422,
    "academic.subject.groups_not_allowed",
  );
  const invalid = await write(
    sa,
    "POST",
    `/api/v1/academic/classes/${CLASS_6}/subjects`,
    subjectBody("bad code", []),
  );
  expect(invalid.status()).toBe(400);
  const problem = (await invalid.json()) as { code: string; errors: Record<string, string[]> };
  expect(problem.code).toBe("validation.failed");
  expect(Object.keys(problem.errors)).toContain("code");

  // Settings: a code change keeps the Class 9 subject's group (review M1, against the real API).
  await openNode(sa, "subjects", ids.subject, `Physics ${RUN}`);
  const settings = sa.getByRole("form", { name: a.settings.title });
  await settings.getByLabel(a.create.code).fill(`P${RUN}-1`);
  await settings.getByRole("button", { name: a.settings.save }).click();
  await expect(settings.getByRole("status")).toHaveText(a.settings.saved);
  const saved = await read<{ node: { code: string; groups: string[] } }>(
    sa,
    `/api/v1/academic/subjects/${ids.subject}`,
  );
  expect(saved.node).toMatchObject({ code: `P${RUN}-1`, groups: ["Science"] });
  await expectNoCspReports(sa, saCsp);
});

// ---- Hierarchy, translations, lifecycle ---------------------------------------------------------------------

test("Subject → Chapter → Topic → Subtopic with the location trail and HiddenByAncestor", async () => {
  accounts();
  await openNode(sa, "subjects", ids.subject, `Physics ${RUN}`);
  ids.chapter = await createThroughDialog(sa, "Chapter", { bnName: `গতি ${RUN}` });
  ids.chapter2 = await createThroughDialog(sa, "Chapter", { bnName: `বল ${RUN}` });
  await openNode(sa, "chapters", ids.chapter, `গতি ${RUN}`);
  ids.topic = await createThroughDialog(sa, "Topic", { bnName: `বেগ ${RUN}` });
  ids.topic2 = await createThroughDialog(sa, "Topic", { bnName: `ত্বরণ ${RUN}` });
  await openNode(sa, "topics", ids.topic, `বেগ ${RUN}`);
  ids.subtopic = await createThroughDialog(sa, "Subtopic", { bnName: `গড় বেগ ${RUN}` });
  ids.subtopic2 = await createThroughDialog(sa, "Subtopic", { bnName: `তাৎক্ষণিক বেগ ${RUN}` });
  await openNode(sa, "subtopics", ids.subtopic, `গড় বেগ ${RUN}`);

  const trail = sa.getByRole("navigation", { name: a.trail.label });
  for (const step of [
    a.page.title,
    a.classes.grade9,
    `Physics ${RUN}`,
    `গতি ${RUN}`,
    `বেগ ${RUN}`,
    `গড় বেগ ${RUN}`,
  ]) {
    await expect(trail).toContainText(step);
  }
  for (const kind of ["Chapter", "Topic", "Subtopic"] as const) {
    await expect(
      sa.getByRole("button", { name: format(a.create.add, { kind: a.kinds[kind] }) }),
    ).toHaveCount(0);
  }

  // Published below Draft ancestors: hidden by an ancestor, as the API computes it.
  await sa.getByRole("button", { name: a.lifecycle.publish, exact: true }).click();
  await expect(statusGroup(sa)).toContainText(a.status.Published);
  await expect(statusGroup(sa)).toContainText(a.visibility.HiddenByAncestor);
  expect((await detail(sa, "subtopics", ids.subtopic)).node.visibility).toBe("HiddenByAncestor");
  await expectNoCspReports(sa, saCsp);
});

test("translations: add and remove, the required language of a published item, a concurrent change", async () => {
  accounts();
  await openNode(sa, "topics", ids.topic, `বেগ ${RUN}`);
  const english = sa.getByRole("form", {
    name: format(a.translations.formLabel, { language: a.languages.en }),
  });
  const bangla = sa.getByRole("form", {
    name: format(a.translations.formLabel, { language: a.languages.bn }),
  });
  await english.getByLabel(a.translations.name).fill(`Velocity ${RUN}`);
  await english
    .getByRole("button", { name: format(a.translations.add, { language: a.languages.en }) })
    .click();
  await expect(english.getByRole("status")).toHaveText(
    format(a.translations.saved, { language: a.languages.en }),
  );

  // Removing a translation (Draft item).
  await removeTranslation(sa, "en");
  await expect
    .poll(async () =>
      (await detail(sa, "topics", ids.topic)).translations.map((t) => t.languageCode),
    )
    .toEqual(["bn"]);

  // Published: the required (platform default) language cannot be removed.
  await sa.getByRole("button", { name: a.lifecycle.publish, exact: true }).click();
  await expect(statusGroup(sa)).toContainText(a.status.Published);
  await removeTranslation(sa, "bn");
  await expect(bangla.getByRole("alert")).toHaveText(
    a.errors.academic_translation_required_language,
  );

  // A concurrent change in a second tab of the same session: the first tab's stale version is refused (409).
  await english.getByLabel(a.translations.name).fill(`Velocity ${RUN}`);
  await english
    .getByRole("button", { name: format(a.translations.add, { language: a.languages.en }) })
    .click();
  await expect(english.getByRole("status")).toBeVisible();
  const other = await sa.context().newPage();
  try {
    await openNode(other, "topics", ids.topic, `Velocity ${RUN}`);
    const otherEnglish = other.getByRole("form", {
      name: format(a.translations.formLabel, { language: a.languages.en }),
    });
    await otherEnglish.getByLabel(a.translations.name).fill(`Speed ${RUN}`);
    await otherEnglish
      .getByRole("button", { name: format(a.translations.save, { language: a.languages.en }) })
      .click();
    await expect(otherEnglish.getByRole("status")).toBeVisible();
  } finally {
    await other.close();
  }
  await english.getByLabel(a.translations.name).fill(`Velocity again ${RUN}`);
  await english
    .getByRole("button", { name: format(a.translations.save, { language: a.languages.en }) })
    .click();
  await expect(english.getByRole("alert")).toHaveText(a.errors.academic_node_version_conflict);
  await expectNoCspReports(sa, saCsp);
});

test("academic.manage only: editing, but no publishing; the API refuses publish and archiving published items", async () => {
  accounts();
  await setAcademicPermissions(withAcademic(MANAGE));

  // The real server-side class scope (S4.2), from the AcademicAdmin's own requests: exactly its assigned classes.
  const scope = await read<{ items: { id: string }[] }>(
    aa,
    "/api/v1/academic/classes?page=1&pageSize=100",
  );
  expect(scope.items.map((item) => item.id).sort()).toEqual(
    [...new Set([...initialClassIds, CLASS_9])].sort(),
  );
  if (!initialClassIds.includes(CLASS_6)) {
    await expectProblem(
      await aa.request.get(`${api}/api/v1/academic/classes/${CLASS_6}/subjects`),
      404,
      "academic.class.not_found",
    );
  }
  await openNode(aa, "chapters", ids.chapter, `গতি ${RUN}`);
  await expect(aa.getByRole("button", { name: a.lifecycle.publish, exact: true })).toHaveCount(0);
  await expect(aa.getByText(a.lifecycle.publishPermissionNeeded)).toBeVisible();
  await expect(aa.getByRole("button", { name: a.lifecycle.archive, exact: true })).toBeVisible();

  const chapter = await detail(aa, "chapters", ids.chapter);
  await expectProblem(
    await write(aa, "POST", `/api/v1/academic/chapters/${ids.chapter}/publish`, {
      version: chapter.node.version,
    }),
    403,
    "auth.forbidden",
  );
  // The published subtopic: archiving it needs academic.publish too.
  await openNode(aa, "subtopics", ids.subtopic, `গড় বেগ ${RUN}`);
  await expect(aa.getByRole("button", { name: a.lifecycle.archive, exact: true })).toHaveCount(0);
  await expect(aa.getByRole("button", { name: a.lifecycle.unpublish, exact: true })).toHaveCount(0);
  const subtopic = await detail(aa, "subtopics", ids.subtopic);
  await expectProblem(
    await write(aa, "POST", `/api/v1/academic/subtopics/${ids.subtopic}/archive`, {
      version: subtopic.node.version,
    }),
    403,
    "auth.forbidden",
  );
  // Editing works: a translation of the Draft chapter.
  await openNode(aa, "chapters", ids.chapter, `গতি ${RUN}`);
  const english = aa.getByRole("form", {
    name: format(a.translations.formLabel, { language: a.languages.en }),
  });
  await english.getByLabel(a.translations.name).fill(`Motion ${RUN}`);
  await english
    .getByRole("button", { name: format(a.translations.add, { language: a.languages.en }) })
    .click();
  await expect(english.getByRole("status")).toBeVisible();
  await expectNoCspReports(aa, aaCsp);
});

test("academic.manage and academic.publish: publish and unpublish with confirmation", async () => {
  accounts();
  await setAcademicPermissions(withAcademic(MANAGE, PUBLISH));
  await openNode(aa, "chapters", ids.chapter2, `বল ${RUN}`);
  await aa.getByRole("button", { name: a.lifecycle.publish, exact: true }).click();
  await expect(statusGroup(aa)).toContainText(a.status.Published);
  await confirm(aa, a.lifecycle.unpublish);
  await expect(statusGroup(aa)).toContainText(a.status.Draft);
  // Published once: no delete is offered, and the API refuses it.
  await expect(aa.getByRole("button", { name: a.lifecycle.delete, exact: true })).toHaveCount(0);
  const chapter2 = await detail(aa, "chapters", ids.chapter2);
  await expectProblem(
    await write(
      aa,
      "DELETE",
      `/api/v1/academic/chapters/${ids.chapter2}?version=${encodeURIComponent(chapter2.node.version)}`,
    ),
    422,
    "academic.node.previously_published",
  );
  await expectNoCspReports(aa, aaCsp);
});

test("archive (read-only) and restore; delete a never-published draft; no delete with children", async () => {
  accounts();
  // Archived topic: read-only, nothing can be added below it; restore brings it back as a Draft.
  await openNode(sa, "topics", ids.topic2, `ত্বরণ ${RUN}`);
  await confirm(sa, a.lifecycle.archive);
  await expect(statusGroup(sa)).toContainText(a.status.Archived);
  await expect(sa.getByText(a.translations.archivedReadOnly).first()).toBeVisible();
  await expect(
    sa.getByRole("button", { name: format(a.create.add, { kind: a.kinds.Subtopic }) }),
  ).toHaveCount(0);
  await sa.getByRole("button", { name: a.lifecycle.restore, exact: true }).click();
  await expect(statusGroup(sa)).toContainText(a.status.Draft);

  // A never-published draft is soft-deleted; the page returns to its parent.
  await openNode(sa, "chapters", ids.chapter, `Motion ${RUN}`);
  const temporary = await createThroughDialog(sa, "Topic", { bnName: `অস্থায়ী ${RUN}` });
  await openNode(sa, "topics", temporary, `অস্থায়ী ${RUN}`);
  await confirm(sa, a.lifecycle.delete);
  await expect(sa).toHaveURL(new RegExp(`/admin/academic/chapters/${ids.chapter}$`));
  await expect(sa.getByRole("link", { name: `অস্থায়ী ${RUN}`, exact: true })).toHaveCount(0);
  expect((await sa.request.get(`${api}/api/v1/academic/topics/${temporary}`)).status()).toBe(404);

  // A draft with children: delete is offered, the API refuses it and the page explains why.
  await confirm(sa, a.lifecycle.delete);
  await expect(
    sa.getByRole("alert").filter({ hasText: a.errors.academic_node_has_children }),
  ).toBeVisible();
  await expectNoCspReports(sa, saCsp);
});

// ---- Rules A and B, reordering ------------------------------------------------------------------------------

test("Rule A: nothing is created, published or restored below an archived ancestor; Rule B: no reorder under an archived parent", async () => {
  accounts();
  // The published subtopic becomes a Draft again (to try publishing it below an archived ancestor).
  const published = await detail(sa, "subtopics", ids.subtopic);
  expect(
    (
      await write(sa, "POST", `/api/v1/academic/subtopics/${ids.subtopic}/unpublish`, {
        version: published.node.version,
      })
    ).status(),
  ).toBe(200);
  // Archive subtopic 2 first (to restore it later), then its chapter (the topic stays Draft).
  const subtopic2 = await detail(sa, "subtopics", ids.subtopic2);
  expect(
    (
      await write(sa, "POST", `/api/v1/academic/subtopics/${ids.subtopic2}/archive`, {
        version: subtopic2.node.version,
      })
    ).status(),
  ).toBe(200);
  await openNode(sa, "chapters", ids.chapter, `Motion ${RUN}`);
  await confirm(sa, a.lifecycle.archive);
  await expect(statusGroup(sa)).toContainText(a.status.Archived);
  // Directly under the archived chapter: no Add, no Change order, and an explanation (Rules A and B).
  await expect(sa.getByText(a.list.parentArchived)).toBeVisible();
  await expect(
    sa.getByRole("button", { name: format(a.create.add, { kind: a.kinds.Topic }) }),
  ).toHaveCount(0);
  await expect(sa.getByRole("button", { name: a.reorder.start })).toHaveCount(0);
  const topics = await read<{ items: { id: string; version: string }[] }>(
    sa,
    `/api/v1/academic/chapters/${ids.chapter}/topics?page=1&pageSize=100`,
  );
  await expectProblem(
    await write(sa, "PUT", `/api/v1/academic/chapters/${ids.chapter}/topics/order`, {
      items: [...topics.items].reverse().map(({ id, version }) => ({ id, version })),
    }),
    422,
    "academic.node.parent_archived",
  );

  // Below the Draft topic (its chapter archived): the interface offers Add; the API refuses it (Rule A).
  await openNode(sa, "topics", ids.topic, `Speed ${RUN}`);
  await sa.getByRole("button", { name: format(a.create.add, { kind: a.kinds.Subtopic }) }).click();
  const dialog = sa.getByRole("dialog");
  await dialog.getByLabel(a.create.bnName).fill(`নিষিদ্ধ ${RUN}`);
  await dialog.getByRole("button", { name: a.create.submit }).click();
  await expect(dialog.getByRole("alert")).toHaveText(a.errors.academic_node_parent_archived);
  await dialog.getByRole("button", { name: a.actions.close }).click();
  // Restoring the archived subtopic and publishing the Draft one are refused too.
  await openNode(sa, "subtopics", ids.subtopic2, `তাৎক্ষণিক বেগ ${RUN}`);
  await sa.getByRole("button", { name: a.lifecycle.restore, exact: true }).click();
  await expect(
    sa.getByRole("alert").filter({ hasText: a.errors.academic_node_parent_archived }),
  ).toBeVisible();
  await openNode(sa, "subtopics", ids.subtopic, `গড় বেগ ${RUN}`);
  await sa.getByRole("button", { name: a.lifecycle.publish, exact: true }).click();
  await expect(
    sa.getByRole("alert").filter({ hasText: a.errors.academic_node_parent_archived }),
  ).toBeVisible();

  // Rule B counts only the DIRECT parent: the subtopics of the Draft topic can be reordered.
  const subtopics = await read<{ items: { id: string; version: string }[] }>(
    sa,
    `/api/v1/academic/topics/${ids.topic}/subtopics?page=1&pageSize=100`,
  );
  expect(
    (
      await write(sa, "PUT", `/api/v1/academic/topics/${ids.topic}/subtopics/order`, {
        items: [...subtopics.items].reverse().map(({ id, version }) => ({ id, version })),
      })
    ).status(),
  ).toBe(200);

  // Restore the chapter: everything is allowed again.
  await openNode(sa, "chapters", ids.chapter, `Motion ${RUN}`);
  await sa.getByRole("button", { name: a.lifecycle.restore, exact: true }).click();
  await expect(statusGroup(sa)).toContainText(a.status.Draft);
  await openNode(sa, "subtopics", ids.subtopic2, `তাৎক্ষণিক বেগ ${RUN}`);
  await sa.getByRole("button", { name: a.lifecycle.restore, exact: true }).click();
  await expect(statusGroup(sa)).toContainText(a.status.Draft);
  await expectNoCspReports(sa, saCsp);
});

test("reordering: the keyboard order is saved; stale versions are refused (409)", async () => {
  accounts();
  const before = await read<{ items: { id: string; version: string }[] }>(
    sa,
    `/api/v1/academic/subjects/${ids.subject}/chapters?page=1&pageSize=100`,
  );
  expect(before.items.map((item) => item.id)).toEqual([ids.chapter, ids.chapter2]);

  await openNode(sa, "subjects", ids.subject, `Physics ${RUN}`);
  await sa.getByRole("button", { name: a.reorder.start }).click();
  await sa
    .getByRole("button", { name: format(a.reorder.moveUp, { name: `বল ${RUN}` }) })
    .press("Enter");
  await expect(sa.getByTestId("academic-reorder-item").first()).toContainText(`বল ${RUN}`);
  await sa.getByRole("button", { name: a.reorder.save }).click();
  await expect(sa.getByRole("status").filter({ hasText: a.reorder.saved })).toBeVisible();
  const chapters = sa
    .getByRole("list", { name: a.kindsPlural.Chapter })
    .getByTestId("academic-node-row");
  await expect(chapters.first()).toContainText(`বল ${RUN}`);
  const after = await read<{ items: { id: string }[] }>(
    sa,
    `/api/v1/academic/subjects/${ids.subject}/chapters?page=1&pageSize=100`,
  );
  expect(after.items.map((item) => item.id)).toEqual([ids.chapter2, ids.chapter]);

  // The versions read before the save are stale now.
  await expectProblem(
    await write(sa, "PUT", `/api/v1/academic/subjects/${ids.subject}/chapters/order`, {
      items: before.items.map(({ id, version }) => ({ id, version })),
    }),
    409,
    "academic.node.version_conflict",
  );
  await expectNoCspReports(sa, saCsp);
});

// ---- Request protection, audit, language --------------------------------------------------------------------

test("academic writes need the anti-forgery token and an allowed Origin; refused writes change nothing", async () => {
  accounts();
  const path = `/api/v1/academic/subjects/${ids.subject}/chapters`;
  const body = { translations: [{ languageCode: "bn", name: `অবৈধ ${RUN}`, description: null }] };
  const count = async () => (await detail(sa, "subjects", ids.subject)).node.childCount;
  const before = await count();

  await expectProblem(
    await write(sa, "POST", path, body, { csrf: false }),
    403,
    "auth.csrf_invalid",
  );
  await expectProblem(
    await write(sa, "POST", path, body, { origin: "http://evil.example" }),
    403,
    "auth.origin_invalid",
  );
  await expectProblem(
    await write(sa, "POST", path, body, { csrf: false, origin: null }),
    403,
    "auth.origin_invalid",
  );
  expect(await count()).toBe(before);
});

test("the Audit log shows every academic action with its label", async () => {
  accounts();
  const actions = [
    "academic.node_created",
    "academic.node_updated",
    "academic.translation_saved",
    "academic.translation_removed",
    "academic.node_published",
    "academic.node_unpublished",
    "academic.node_archived",
    "academic.node_restored",
    "academic.node_deleted",
    "academic.children_reordered",
  ];
  for (const action of actions) {
    const page = await read<{ items: { action: string; entityType: string }[] }>(
      sa,
      `/api/v1/audit-logs?action=${action}&pageSize=20`,
    );
    expect(page.items.length, action).toBeGreaterThan(0);
  }

  const rows = sa.locator("[data-testid='audit-row']:visible, [data-testid='audit-card']:visible");
  for (const action of ["academic.node_created", "academic.children_reordered"]) {
    await sa.goto("/admin/audit-logs");
    await expect(rows.first()).toBeVisible(); // loaded and interactive (as real-api-superadmin.spec.ts)
    await sa.getByLabel(en.audit.filters.action, { exact: true }).selectOption(action);
    await sa.getByRole("button", { name: en.audit.filters.apply }).click();
    // Wait until the filtered list has replaced the previous one: every row shows the action's label.
    await expect
      .poll(async () => {
        const texts = await rows.allInnerTexts();
        return texts.length > 0 && texts.every((text) => text.includes(actionLabel("en", action)));
      })
      .toBe(true);
  }
  await expect(rows.filter({ hasText: en.audit.entityTypes.subject }).first()).toBeVisible();
  await expectNoCspReports(sa, saCsp);
});

test("languages: the Bangla interface and errors, and the fallback marker in both languages", async () => {
  accounts();
  // English interface: the Class 6 subject has no English name, so its Bangla name is marked as the fallback.
  await sa.goto(`/admin/academic/classes/${CLASS_6}`);
  const row = sa.getByTestId("academic-node-row").filter({ hasText: `ভূগোল ${RUN}` });
  await expect(row).toContainText(format(a.list.shownIn, { language: a.languages.bn }));

  // A Draft chapter with English only (Bangla removed): the Bangla interface shows English, marked.
  await openNode(sa, "chapters", ids.chapter, `Motion ${RUN}`);
  await removeTranslation(sa, "bn");
  await expect(sa.getByRole("heading", { level: 1, name: `Motion ${RUN}` })).toBeVisible();

  await sa.goto(`/bn/admin/academic/subjects/${ids.subject}`);
  await expect(sa).toHaveURL(new RegExp(`/admin/academic/subjects/${ids.subject}$`));
  await expect(sa.getByRole("heading", { level: 1 })).toHaveText(`পদার্থবিজ্ঞান ${RUN}`);
  const chapterRow = sa.getByTestId("academic-node-row").filter({ hasText: `Motion ${RUN}` });
  await expect(chapterRow).toContainText(format(b.list.shownIn, { language: b.languages.en }));

  // A Bangla error message from the real API's refusal (a taken code).
  await sa.goto(`/admin/academic/classes/${CLASS_9}`);
  await sa.getByRole("button", { name: format(b.create.add, { kind: b.kinds.Subject }) }).click();
  const dialog = sa.getByRole("dialog");
  await dialog.getByLabel(b.create.code).fill(`P${RUN}-1`);
  await dialog.getByLabel(b.create.bnName).fill(`আবার ${RUN}`);
  await dialog.getByRole("button", { name: b.create.submit }).click();
  await expect(dialog.getByRole("alert")).toHaveText(b.errors.academic_subject_code_taken);
  await dialog.getByRole("button", { name: b.actions.close }).click();

  await sa.goto("/en/admin/academic");
  await expect(sa.getByRole("heading", { level: 1 })).toHaveText(a.page.title);
  await expectNoCspReports(sa, saCsp);
});
