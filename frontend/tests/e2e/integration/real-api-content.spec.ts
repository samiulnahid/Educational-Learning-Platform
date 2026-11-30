import { dirname } from "node:path";

import * as nextEnv from "@next/env";
import {
  expect,
  test,
  type APIRequestContext,
  type APIResponse,
  type Locator,
  type Page,
  type Response,
} from "@playwright/test";

import { catalogs } from "../support/i18n";
import {
  accounts,
  collectCsp,
  expectNoCspReports,
  nextSuperAdminCode,
  submitLogin,
  submitTotp,
  type CspCollector,
} from "./support/real-api";

/**
 * C0: Admin › Learning content against the REAL API, with the FAKE accounts of a DISPOSABLE database only.
 *
 * Content rows can never be deleted (versions, translations, decisions and audit events are permanent by design), so
 * every run leaves permanent rows behind. This file therefore refuses to run anywhere but an isolated, disposable
 * stack (see `assertDisposableTarget`): it fails closed before the first sign-in unless `LP_IT_DISPOSABLE=1` is set,
 * the API origin is given explicitly and is not the Development API, and the frontend build under test really talks to
 * that origin. Without `LP_IT_ACCOUNTS` it is skipped, like every authenticated real-API spec (nothing can sign in, so
 * nothing can be written).
 *
 * One SuperAdmin sign-in (the real second step) and one AcademicAdmin sign-in for the whole file. The AcademicAdmin
 * role's permissions and the AcademicAdmin's classes are read first, changed through the real Roles and class-access
 * APIs, and restored afterwards. Every run uses its own uniquely titled items (`RUN`); items are archived where the
 * workflow allows it, never deleted. The detailed database rules (deferred checks, races, anchor publishability) are
 * covered by the Testcontainers tests and are not repeated here.
 */

test.describe.configure({ mode: "serial", timeout: 180_000 });

const en = catalogs.en;
const c = en.content;
const RUN = Date.now().toString(36).toUpperCase().slice(-6);
const CLASS_6 = "00000000-0000-7000-8000-000000001006";
const CLASS_9 = "00000000-0000-7000-8000-000000001009";
const CONTENT_PERMISSIONS = ["content.author", "content.review", "content.withdraw"];

// ---- Safety guard: the disposable target ---------------------------------------------------------------------------

/**
 * The Development API's ports (`launchSettings.json`: the http profile on 15080, the https profile on 15443). They
 * are refused on EVERY hostname, so no spelling of the host (a trailing dot, an IPv4-mapped IPv6 loopback, the
 * machine name, another alias) can reach the Development API through this spec.
 */
const DEVELOPMENT_API_PORTS = new Set(["15080", "15443"]);

/** An absolute http(s) origin, or `undefined` for anything else (missing, relative, another scheme, unparsable). */
function originOf(value: string | undefined): string | undefined {
  if (!value) return undefined;
  try {
    const url = new URL(value);
    return url.protocol === "http:" || url.protocol === "https:" ? url.origin : undefined;
  } catch {
    return undefined;
  }
}

/** Whether an origin (as returned by `originOf`) uses a Development API port, whatever its hostname or scheme. */
function isDevelopmentApi(origin: string): boolean {
  return DEVELOPMENT_API_PORTS.has(new URL(origin).port);
}

function refuse(reason: string): never {
  throw new Error(`real-api-content.spec.ts refuses to run: ${reason}`);
}

/** The two API addresses of the frontend under test, as Next.js resolves them for its production build and server. */
type ResolvedApiTargets = {
  publicApiBaseUrl: string | undefined;
  internalApiUrl: string | undefined;
};

/**
 * The API addresses Next.js gives the build and the server under test, resolved exactly as `next build` and
 * `next start` do (installed `@next/env` 16.4.6), read without leaving any change in this process.
 *
 * Mode (L4, verified in the installed code): `next build` and `next start` both call `loadEnvConfig(dir, false)`,
 * and `@next/env` picks the files from `NODE_ENV === "test" ? "test" : dev ? "development" : "production"`. The Next
 * CLI only defaults `NODE_ENV` (`NODE_ENV ||= "production"`), Playwright never sets it, and the web server and this
 * worker inherit the same value from the runner. So calling it here with `dev = false` reads the same files as the
 * build (`.env.production.local`, `.env.local`, `.env.production`, `.env`, or the `test` set when `NODE_ENV=test`).
 *
 * Precedence (H1): `loadEnvConfig` returns `combinedEnv` as the live `process.env` object, which is restored below,
 * so it is not used. `parsedEnv` is a separate object holding exactly the file-derived values: for each key not in the
 * initial process environment, the value of the first file that defines it. A key in the process environment always
 * wins (an empty value included), as it does for Next.js.
 */
function nextEnvironment(): ResolvedApiTargets {
  // The frontend directory is the directory of the Playwright configuration file (playwright.api.config.ts).
  const configFile = test.info().config.configFile;
  if (!configFile)
    refuse("the Playwright configuration file (and so the frontend directory) is unknown.");
  const frontendDir = dirname(configFile);

  const before: Record<string, string | undefined> = { ...process.env };
  let fromFiles: Record<string, string | undefined>;
  try {
    const { parsedEnv } = nextEnv.loadEnvConfig(
      frontendDir,
      false,
      { info: () => {}, error: () => {} },
      true,
    );
    fromFiles = { ...(parsedEnv ?? {}) };
  } finally {
    // Exact restoration: keys the call added are removed, keys it removed or changed get their old values back.
    for (const key of Object.keys(process.env)) if (!(key in before)) delete process.env[key];
    for (const [key, value] of Object.entries(before))
      if (value !== undefined) process.env[key] = value;
  }

  // `@next/env` treats the environment it first saw in this process as "the process environment". If that differs
  // from the current one for the two keys checked here, its file precedence would not match the build: refuse.
  for (const key of ["NEXT_PUBLIC_API_BASE_URL", "API_INTERNAL_URL"]) {
    // Read through the namespace: `initialEnv` is a live export, set by the call above.
    if (nextEnv.initialEnv?.[key] !== before[key]) {
      refuse(`${key} changed in this process after @next/env first read the environment.`);
    }
  }
  const resolve = (key: string) => (key in before ? before[key] : fromFiles[key]);
  return {
    publicApiBaseUrl: resolve("NEXT_PUBLIC_API_BASE_URL"),
    internalApiUrl: resolve("API_INTERNAL_URL"),
  };
}

/**
 * Fails closed unless the run targets a disposable stack. Every check runs before any sign-in or write:
 * 1. `LP_IT_DISPOSABLE` is exactly `1`.
 * 2. `NEXT_PUBLIC_API_BASE_URL` is set in the process environment (never taken from `.env.local`), is an absolute
 *    http(s) URL, and does not use a Development API port (15080 or 15443) on any hostname.
 * 3. As Next.js resolves the environment, `NEXT_PUBLIC_API_BASE_URL` is that same origin and `API_INTERNAL_URL` (the
 *    server-side API address) is unset or the same origin.
 * 4. The frontend under test really talks to it: its enforced CSP `connect-src` (compiled into the build from the API
 *    origin the browser bundle uses) contains that origin and no Development API origin. This is a read of the
 *    frontend's public login page only.
 * Returns the API origin.
 */
async function assertDisposableTarget(
  request: APIRequestContext,
  baseURL: string,
): Promise<string> {
  if (process.env.LP_IT_DISPOSABLE !== "1") {
    refuse("LP_IT_DISPOSABLE must be exactly 1 (this spec writes permanent content rows).");
  }
  const raw = process.env.NEXT_PUBLIC_API_BASE_URL;
  const api = originOf(raw);
  if (!api)
    refuse(
      "NEXT_PUBLIC_API_BASE_URL must be set explicitly to the disposable API's absolute http(s) URL.",
    );
  if (isDevelopmentApi(api)) refuse(`${api} is the Development API.`);

  // The process environment and every applicable frontend/.env* file, with Next.js's precedence. A file-defined
  // API_INTERNAL_URL would send the frontend server's own requests (/me, the localization settings) elsewhere.
  const resolved = nextEnvironment();
  if (originOf(resolved.publicApiBaseUrl) !== api) {
    refuse("the frontend build would resolve NEXT_PUBLIC_API_BASE_URL to another origin.");
  }
  if (resolved.internalApiUrl !== undefined && originOf(resolved.internalApiUrl) !== api) {
    refuse(
      "API_INTERNAL_URL (the frontend server's API address, from the environment or a frontend/.env* file) is " +
        "set to another origin or is not an absolute http(s) URL.",
    );
  }

  const page = await request.get(new URL("/en/login", baseURL).href);
  const csp = page.headers()["content-security-policy"];
  if (!csp)
    refuse(
      "the frontend under test sends no enforced Content-Security-Policy to read its API origin from.",
    );
  const connect = csp
    .split(";")
    .map((directive) => directive.trim().split(/\s+/))
    .find(([name]) => name === "connect-src");
  const sources = (connect ?? [])
    .slice(1)
    .map((source) => originOf(source))
    .filter((origin) => origin !== undefined);
  if (!sources.includes(api))
    refuse(`the frontend under test does not talk to ${api} (connect-src: ${connect?.join(" ")}).`);
  if (sources.some(isDevelopmentApi)) refuse("the frontend under test allows the Development API.");
  return api;
}

// ---- Shared state -------------------------------------------------------------------------------------------------

let api: string;
let frontendOrigin: string;
let sa: Page;
let aa: Page;
let saCsp: CspCollector;
let aaCsp: CspCollector;
let academicRoleId: string | undefined;
let initialPermissions: string[] = [];
let academicAdminId: string | undefined;
let initialClassIds: string[] = [];
/** The main item of the workflow tests (authored by the AcademicAdmin). */
let mainItem: string;

test.beforeAll(async ({ browser, baseURL, playwright }) => {
  if (!process.env.LP_IT_ACCOUNTS) return; // skipped by `accounts()` in every test: nothing signs in
  const probe = await playwright.request.newContext();
  try {
    api = await assertDisposableTarget(probe, baseURL!);
  } finally {
    await probe.dispose();
  }
  frontendOrigin = new URL(baseURL!).origin;
  sa = await (await browser.newContext({ baseURL })).newPage();
  aa = await (await browser.newContext({ baseURL })).newPage();
  saCsp = await collectCsp(sa);
  aaCsp = await collectCsp(aa);
});

test.afterAll(async () => {
  // M2: each cleanup step is attempted on its own; a failure in one never stops the others, and every failure is
  // reported together at the end. Content rows are permanent and are never deleted.
  const failures: string[] = [];
  const attempt = async (step: string, run: () => Promise<unknown>) => {
    try {
      await run();
    } catch (error) {
      failures.push(`${step}: ${error instanceof Error ? error.message : String(error)}`);
    }
  };
  if (sa && academicRoleId) {
    await attempt("restore the AcademicAdmin role's permissions", () =>
      setAcademicPermissions(initialPermissions),
    );
  }
  if (sa && academicAdminId) {
    await attempt("restore the AcademicAdmin's classes", () =>
      setAcademicAdminClasses(initialClassIds),
    );
  }
  if (aa) await attempt("close the AcademicAdmin context", () => aa.context().close());
  if (sa) await attempt("close the SuperAdmin context", () => sa.context().close());
  if (failures.length > 0) {
    throw new Error(
      `Cleanup failed (fix the disposable database by hand):\n- ${failures.join("\n- ")}`,
    );
  }
});

// ---- Helpers ------------------------------------------------------------------------------------------------------

type Version = {
  id: string;
  number: number;
  state: string;
  authorId: string;
  version: string;
  translations: { languageCode: string; title: string; body: string }[];
  decisions: { kind: string; text: string | null }[];
  withdrawalCategory: string | null;
  withdrawalReason: string | null;
};
type Detail = {
  item: {
    id: string;
    status: string;
    publishedVersionId: string | null;
    title: string | null;
    version: string;
  };
  versions: Version[];
};

/** A write through the real API with this page's session: Origin and anti-forgery token as the browser sends them. */
async function write(
  page: Page,
  method: "POST" | "PUT",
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

async function setAcademicAdminClasses(classIds: string[]) {
  const response = await write(sa, "PUT", `/api/v1/users/${academicAdminId}/class-access`, {
    classIds,
  });
  expect(response.status(), "class access saved").toBe(200);
}

const withoutContent = () => initialPermissions.filter((code) => !code.startsWith("content."));
const withContent = () => [...withoutContent(), ...CONTENT_PERMISSIONS];

const item = (page: Page, id: string) => read<Detail>(page, `/api/v1/content/items/${id}`);
const versionOf = (detail: Detail, number: number) =>
  detail.versions.find((version) => version.number === number)!;
const itemsOf = (page: Page, classId: string) =>
  page.request.get(
    `${api}/api/v1/content/items?anchorKind=Class&anchorId=${classId}&page=1&pageSize=100`,
  );

const versionCard = (page: Page, number: number) =>
  page.getByRole("article", { name: `Version ${number}`, exact: true });
const status = (page: Page) => page.getByRole("status");
/** The app's error alert (not the Next.js route announcer, which also has role="alert"). */
const alertOf = (page: Page) => page.locator('[data-slot="alert"][role="alert"]');
const badge = (card: Locator, state: keyof typeof c.states) =>
  card.locator('[data-slot="badge"]').getByText(c.states[state], { exact: true });
const itemStatus = (page: Page) => page.getByRole("group", { name: c.item.stateLabel });

async function confirm(page: Page, label: string) {
  await page.getByRole("alertdialog").getByRole("button", { name: label, exact: true }).click();
}

/** Creates a Bangla TextNote on a class through the UI; returns the new item's id (from the real API's answer). */
async function createNote(page: Page, classId: string, title: string): Promise<string> {
  await page.goto(`/admin/content/class/${classId}`);
  await page.getByRole("button", { name: c.anchor.newNote }).click();
  await page.locator("#new-note-bn-title").fill(title);
  await page.locator("#new-note-bn-body").fill(`# ${title}\n\nপরীক্ষার লেখা (${RUN}).`);
  const created = page.waitForResponse(
    (response) =>
      response.request().method() === "POST" &&
      new URL(response.url()).origin === api &&
      new URL(response.url()).pathname === "/api/v1/content/items",
  );
  await page.getByRole("button", { name: c.anchor.createDraft }).click();
  const response = await created;
  expect(response.status(), "create TextNote").toBe(201);
  const id = ((await response.json()) as Detail).item.id;
  await expect(page).toHaveURL(new RegExp(`/admin/content/items/${id}$`), { timeout: 15_000 });
  await expect(page.getByRole("heading", { level: 1 })).toHaveText(title);
  return id;
}

async function openItem(page: Page, id: string) {
  await page.goto(`/admin/content/items/${id}`);
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible({ timeout: 15_000 });
}

async function editTitle(page: Page, number: number, title: string) {
  const card = versionCard(page, number);
  await card.getByRole("button", { name: c.actions.edit }).click();
  await card.getByRole("textbox", { name: c.editor.title }).first().fill(title);
  await card.getByRole("button", { name: c.actions.saveDraft }).click();
  await expect(status(page)).toHaveText(c.done.saveDraft);
}

async function submit(page: Page, number: number) {
  await versionCard(page, number).getByRole("button", { name: c.actions.submit }).click();
  await expect(status(page)).toHaveText(c.done.submit);
}

async function approve(page: Page, number: number) {
  await versionCard(page, number)
    .getByRole("button", { name: c.actions.approveAndPublish })
    .click();
  await confirm(page, c.actions.approveAndPublish);
  await expect(status(page)).toHaveText(c.done.publish);
}

async function newVersionFrom(page: Page, number: number) {
  await versionCard(page, number)
    .getByRole("button", { name: `New version from version ${number}` })
    .click();
  await expect(status(page)).toHaveText(c.done.newVersion);
}

// ---- 1. Authentication, permissions and class scope ---------------------------------------------------------------

test("sign-in; without a content permission the page is 404 and the API 403; granted, it opens; another class is 404", async () => {
  const { superAdmin, academicAdmin } = accounts();
  await submitLogin(sa, superAdmin);
  await expect(sa.getByRole("heading", { name: en.auth.twoFactor.verify.title })).toBeVisible();
  await submitTotp(sa, await nextSuperAdminCode());
  await expect(sa).toHaveURL(/\/admin$/);

  const roles = await read<{ id: string; name: string; permissions: string[] }[]>(
    sa,
    "/api/v1/roles",
  );
  // M1: every original value is read into a local first; the cleanup state is assigned only once all reads have
  // succeeded, so a failed read can never make afterAll "restore" an empty or default permission or class list.
  const academic = roles.find((role) => role.name === "AcademicAdmin");
  if (!academic) throw new Error("The AcademicAdmin role was not found.");
  const users = await read<{ items: { id: string; email: string }[] }>(
    sa,
    `/api/v1/users?role=AcademicAdmin&search=${encodeURIComponent(academicAdmin.email)}`,
  );
  const adminId = users.items.find((user) => user.email === academicAdmin.email)?.id;
  if (!adminId) throw new Error("The fake AcademicAdmin account was not found.");
  const originalClassIds = (
    await read<{ classIds: string[] }>(sa, `/api/v1/users/${adminId}/class-access`)
  ).classIds;
  initialPermissions = [...academic.permissions];
  initialClassIds = [...originalClassIds];
  academicRoleId = academic.id;
  academicAdminId = adminId;
  // For this run: Class 9 only, and no content permission yet.
  await setAcademicAdminClasses([CLASS_9]);
  await setAcademicPermissions(withoutContent());

  await submitLogin(aa, academicAdmin);
  await expect(aa).toHaveURL(/\/admin$/);
  await aa.goto(`/admin/content/class/${CLASS_9}`);
  await expect(aa.getByRole("heading", { level: 1 })).toHaveText(en.common.notFound.title);
  await expectProblem(await itemsOf(aa, CLASS_9), 403, "auth.forbidden");

  await setAcademicPermissions(withContent());
  await aa.goto(`/admin/content/class/${CLASS_9}`);
  await expect(aa.getByRole("heading", { level: 1 })).toHaveText(
    `Learning content of this ${c.anchorKinds.Class}`,
  );
  await expect(aa.getByRole("button", { name: c.anchor.newNote })).toBeVisible();

  // Outside the class scope: answered like a missing anchor, on the page and by the API.
  await expectProblem(await itemsOf(aa, CLASS_6), 404, "content.anchor.not_found");
  await aa.goto(`/admin/content/class/${CLASS_6}`);
  await expect(aa.getByRole("heading", { level: 1 })).toHaveText(c.view.anchorNotFoundTitle);
  await expectNoCspReports(aa, aaCsp);
});

// ---- 2. CSRF, Origin and CORS -------------------------------------------------------------------------------------

test("writes need the anti-forgery token and the frontend Origin; the frontend's preflight is allowed; nothing is created", async () => {
  accounts();
  const before = ((await (await itemsOf(aa, CLASS_9)).json()) as { totalCount: number }).totalCount;
  const note = {
    anchorKind: "Class",
    anchorId: CLASS_9,
    translations: [{ languageCode: "bn", title: `CSRF ${RUN}`, body: "লেখা" }],
  };

  await expectProblem(
    await write(aa, "POST", "/api/v1/content/items", note, { csrf: false }),
    403,
    "auth.csrf_invalid",
  );
  await expectProblem(
    await write(aa, "POST", "/api/v1/content/items", note, { origin: "https://evil.example" }),
    403,
    "auth.origin_invalid",
  );

  const preflight = await aa.request.fetch(`${api}/api/v1/content/items`, {
    method: "OPTIONS",
    headers: {
      Origin: frontendOrigin,
      "Access-Control-Request-Method": "POST",
      "Access-Control-Request-Headers": "content-type,x-csrf-token",
    },
  });
  expect(preflight.status(), "preflight").toBeLessThan(300);
  expect(preflight.headers()["access-control-allow-origin"]).toBe(frontendOrigin);
  expect(preflight.headers()["access-control-allow-credentials"]).toBe("true");

  const after = ((await (await itemsOf(aa, CLASS_9)).json()) as { totalCount: number }).totalCount;
  expect(after, "no item was created by the refused writes").toBe(before);
});

// ---- 3. Draft, submission and reviewer separation -----------------------------------------------------------------

test("an AcademicAdmin drafts, edits and submits; nobody reviews their own version, SuperAdmin included", async () => {
  accounts();
  mainItem = await createNote(aa, CLASS_9, `C0 ${RUN} মূল নোট`);
  await editTitle(aa, 1, `C0 ${RUN} সংস্করণ ১`);
  await submit(aa, 1);
  await expect(
    versionCard(aa, 1).getByRole("button", { name: c.actions.approveAndPublish }),
  ).toHaveCount(0);
  await expect(aa.getByText(c.version.ownSubmission)).toBeVisible();

  // The real server refuses self-review even when the request is made directly.
  const v1 = versionOf(await item(aa, mainItem), 1);
  expect(v1.state).toBe("Submitted");
  await expectProblem(
    await write(
      aa,
      "POST",
      `/api/v1/content/items/${mainItem}/versions/${v1.id}/approve-and-publish`,
      { version: v1.version },
    ),
    422,
    "content.review.self_review_forbidden",
  );

  // Reverse direction: the SuperAdmin's own submission is refused for the SuperAdmin; the AcademicAdmin may approve it.
  const superAdminItem = await createNote(sa, CLASS_9, `C0 ${RUN} সুপার অ্যাডমিনের নোট`);
  await submit(sa, 1);
  await expect(
    versionCard(sa, 1).getByRole("button", { name: c.actions.approveAndPublish }),
  ).toHaveCount(0);
  const own = versionOf(await item(sa, superAdminItem), 1);
  await expectProblem(
    await write(
      sa,
      "POST",
      `/api/v1/content/items/${superAdminItem}/versions/${own.id}/approve-and-publish`,
      { version: own.version },
    ),
    422,
    "content.review.self_review_forbidden",
  );
  await openItem(aa, superAdminItem);
  await approve(aa, 1);
  expect(versionOf(await item(aa, superAdminItem), 1).state).toBe("Published");

  // Tidy (archiving needs nothing published): withdraw and archive the SuperAdmin's item. Rows stay, by design.
  const published = versionOf(await item(aa, superAdminItem), 1);
  expect(
    (
      await write(
        aa,
        "POST",
        `/api/v1/content/items/${superAdminItem}/versions/${published.id}/withdraw`,
        {
          version: published.version,
          category: "Other",
          reason: `E2E run ${RUN}`,
        },
      )
    ).status(),
  ).toBe(200);
  const withdrawn = await item(aa, superAdminItem);
  expect(
    (
      await write(aa, "POST", `/api/v1/content/items/${superAdminItem}/archive`, {
        version: withdrawn.item.version,
      })
    ).status(),
  ).toBe(200);
  await expectNoCspReports(sa, saCsp);
});

// ---- 4. Revision and supersede ------------------------------------------------------------------------------------

test("approve v1; a revision request on v2 with a comment; v3 approved supersedes v1", async () => {
  accounts();
  await openItem(sa, mainItem);
  await approve(sa, 1);

  await openItem(aa, mainItem);
  await newVersionFrom(aa, 1);
  await editTitle(aa, 2, `C0 ${RUN} সংস্করণ ২`);
  await submit(aa, 2);

  await openItem(sa, mainItem);
  const v2Card = versionCard(sa, 2);
  await v2Card.getByRole("button", { name: c.actions.requestRevision }).click();
  await v2Card
    .getByRole("textbox", { name: c.forms.revisionComment })
    .fill("একটি উদাহরণ যোগ করুন।");
  await v2Card.getByRole("button", { name: c.actions.requestRevision }).last().click();
  await expect(status(sa)).toHaveText(c.done.requestRevision);
  await expect(badge(v2Card, "RevisionRequested")).toBeVisible();

  await openItem(aa, mainItem);
  await expect(versionCard(aa, 2).getByRole("button", { name: c.actions.edit })).toHaveCount(0);
  await newVersionFrom(aa, 2);
  await editTitle(aa, 3, `C0 ${RUN} সংস্করণ ৩`);
  await submit(aa, 3);

  await openItem(sa, mainItem);
  await approve(sa, 3);
  await expect(badge(versionCard(sa, 3), "Published")).toBeVisible();
  await expect(badge(versionCard(sa, 1), "Superseded")).toBeVisible();

  const detail = await item(sa, mainItem);
  expect(detail.versions.map((version) => [version.number, version.state]).sort()).toEqual([
    [1, "Superseded"],
    [2, "RevisionRequested"],
    [3, "Published"],
  ]);
  expect(detail.item.publishedVersionId).toBe(versionOf(detail, 3).id);
  expect(versionOf(detail, 2).decisions).toEqual([
    expect.objectContaining({ kind: "RevisionRequested", text: "একটি উদাহরণ যোগ করুন।" }),
  ]);
});

// ---- 5. Withdrawal and restoration --------------------------------------------------------------------------------

test("withdraw v3 with a category and a reason; another reviewer restores v1; the decision history is recorded", async () => {
  accounts();
  await openItem(aa, mainItem);
  const v3Card = versionCard(aa, 3);
  await v3Card.getByRole("button", { name: c.actions.withdraw }).click();
  await v3Card.getByRole("button", { name: c.actions.withdraw }).last().click();
  await expect(v3Card.getByText(en.content.validation.categoryRequired)).toBeVisible();
  await v3Card.getByLabel(c.forms.withdrawCategory).selectOption("FactualError");
  await v3Card
    .getByRole("textbox", { name: c.forms.withdrawReason })
    .fill("দ্বিতীয় অনুচ্ছেদে ভুল তারিখ।");
  await v3Card.getByRole("button", { name: c.actions.withdraw }).last().click();
  await expect(status(aa)).toHaveText(c.done.withdraw);
  await expect(itemStatus(aa).getByText(c.itemStatus.NotPublished, { exact: true })).toBeVisible();
  // The AcademicAdmin wrote v1, so it is not offered restoring it.
  await expect(versionCard(aa, 1).getByRole("button", { name: c.actions.restore })).toHaveCount(0);

  await openItem(sa, mainItem);
  const v1Card = versionCard(sa, 1);
  await v1Card.getByRole("button", { name: c.actions.restore }).click();
  await v1Card.getByRole("textbox", { name: c.forms.restoreReason }).fill("সংস্করণ ১ সঠিক ছিল।");
  await v1Card.getByRole("button", { name: c.actions.restore }).last().click();
  await expect(status(sa)).toHaveText(c.done.restore);
  await expect(badge(v1Card, "Published")).toBeVisible();
  await expect(sa.getByRole("heading", { level: 1 })).toHaveText(`C0 ${RUN} সংস্করণ ১`);

  const detail = await item(sa, mainItem);
  const v1 = versionOf(detail, 1);
  const v3 = versionOf(detail, 3);
  expect(detail.item.publishedVersionId).toBe(v1.id);
  expect(v1.state).toBe("Published");
  expect(v1.decisions.map((decision) => decision.kind)).toEqual(["Approved", "Restored"]);
  expect(v3).toMatchObject({
    state: "Withdrawn",
    withdrawalCategory: "FactualError",
    withdrawalReason: "দ্বিতীয় অনুচ্ছেদে ভুল তারিখ।",
  });
  await expectNoCspReports(aa, aaCsp);
});

// ---- 6. Retract and archive ---------------------------------------------------------------------------------------

test("item archive is refused with an open draft; retract, archive the version, then archive the item", async () => {
  accounts();
  const id = await createNote(aa, CLASS_9, `C0 ${RUN} আর্কাইভ`);

  await aa.getByRole("button", { name: c.actions.archiveItem }).click();
  await confirm(aa, c.actions.archiveItem);
  await expect(alertOf(aa)).toHaveText(c.errors.content_item_has_open_version);
  expect((await item(aa, id)).item.status).toBe("Active");

  await submit(aa, 1);
  await versionCard(aa, 1).getByRole("button", { name: c.actions.retract }).click();
  await confirm(aa, c.actions.retract);
  await expect(status(aa)).toHaveText(c.done.retract);
  await expect(badge(versionCard(aa, 1), "Retracted")).toBeVisible();

  await versionCard(aa, 1).getByRole("button", { name: c.actions.archiveVersion }).click();
  await confirm(aa, c.actions.archiveVersion);
  await expect(status(aa)).toHaveText(c.done.archiveVersion);

  await aa.getByRole("button", { name: c.actions.archiveItem }).click();
  await confirm(aa, c.actions.archiveItem);
  await expect(status(aa)).toHaveText(c.done.archiveItem);
  await expect(itemStatus(aa).getByText(c.itemStatus.Archived, { exact: true })).toBeVisible();

  const detail = await item(aa, id);
  expect(detail.item.status).toBe("Archived");
  expect(versionOf(detail, 1).state).toBe("Archived");
});

// ---- 7. A real version conflict -----------------------------------------------------------------------------------

test("two tabs of one session: the newer save wins, the stale save gets the real 409 and overwrites nothing", async () => {
  accounts();
  const id = await createNote(aa, CLASS_9, `C0 ${RUN} দ্বন্দ্ব`);
  const second = await aa.context().newPage();
  try {
    await openItem(second, id);
    const isSave = (response: Response) =>
      response.request().method() === "PUT" &&
      new URL(response.url()).pathname.startsWith(`/api/v1/content/items/${id}/versions/`);
    const titleField = (page: Page) =>
      versionCard(page, 1).getByRole("textbox", { name: c.editor.title }).first();

    await versionCard(aa, 1).getByRole("button", { name: c.actions.edit }).click();
    await titleField(aa).fill(`C0 ${RUN} প্রথম ট্যাব`);
    await versionCard(second, 1).getByRole("button", { name: c.actions.edit }).click();
    await titleField(second).fill(`C0 ${RUN} দ্বিতীয় ট্যাব`);

    const saved = second.waitForResponse(isSave);
    await versionCard(second, 1).getByRole("button", { name: c.actions.saveDraft }).click();
    expect((await saved).status()).toBe(200);

    const stale = aa.waitForResponse(isSave);
    await versionCard(aa, 1).getByRole("button", { name: c.actions.saveDraft }).click();
    expect((await stale).status()).toBe(409);
    await expect(alertOf(aa)).toHaveText(c.editor.conflict);
    await expect(titleField(aa)).toHaveValue(`C0 ${RUN} প্রথম ট্যাব`);

    expect(versionOf(await item(aa, id), 1).translations[0]!.title).toBe(
      `C0 ${RUN} দ্বিতীয় ট্যাব`,
    );
    await aa.reload();
    await expect(aa.getByRole("heading", { level: 1 })).toHaveText(`C0 ${RUN} দ্বিতীয় ট্যাব`);
  } finally {
    await second.close();
  }

  // Tidy: archive the draft and the item (rows stay, by design).
  const draft = versionOf(await item(aa, id), 1);
  expect(
    (
      await write(aa, "POST", `/api/v1/content/items/${id}/versions/${draft.id}/archive`, {
        version: draft.version,
      })
    ).status(),
  ).toBe(200);
  const archived = await item(aa, id);
  expect(
    (
      await write(aa, "POST", `/api/v1/content/items/${id}/archive`, {
        version: archived.item.version,
      })
    ).status(),
  ).toBe(200);
});

// ---- 8. Audit ------------------------------------------------------------------------------------------------------

test("the audit log records this run's publication and restoration of v1, readable by the SuperAdmin", async () => {
  accounts();
  const v1 = versionOf(await item(sa, mainItem), 1);
  const events = await read<{
    items: { action: string; entityType: string | null; entityId: string | null }[];
  }>(sa, `/api/v1/audit-logs?entityType=content_version&entityId=${v1.id}&pageSize=100`);
  const actions = events.items.map((event) => event.action);
  for (const action of [
    "content.version_submitted",
    "content.version_published",
    "content.version_restored",
  ]) {
    expect(actions, action).toContain(action);
  }

  // The Audit log page shows it with its label.
  await sa.goto("/admin/audit-logs");
  const rows = sa.locator("[data-testid='audit-row']:visible, [data-testid='audit-card']:visible");
  await expect(rows.first()).toBeVisible();
  await sa
    .getByLabel(en.audit.filters.action, { exact: true })
    .selectOption("content.version_restored");
  await sa.getByRole("button", { name: en.audit.filters.apply }).click();
  await expect
    .poll(async () => {
      const texts = await rows.allInnerTexts();
      return (
        texts.length > 0 &&
        texts.every((text) => text.includes(en.audit.actions.content_version_restored))
      );
    })
    .toBe(true);
  await expectNoCspReports(sa, saCsp);
});
