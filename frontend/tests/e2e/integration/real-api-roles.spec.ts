import { expect, test, type Page } from "@playwright/test";

import { catalogs } from "../support/i18n";
import {
  accounts,
  apiBaseUrl,
  collectCsp,
  expectApiHeaders,
  expectNoCspReports,
  submitLogin,
} from "./support/real-api";

/**
 * Real API: sign-in, panels and denied access for the non-SuperAdmin roles, and session handling (S2.8 step 2).
 * Fake accounts of a DISPOSABLE database only (`LP_IT_ACCOUNTS`). Few sign-ins on purpose: the real API's per-IP and
 * per-email rate limits stay on. Every page visit is checked for CSP violations under the enforced policy. S4.5 adds,
 * within the same sign-ins: the Student's own `studentClassAccess`, and the refusal of the class-access management
 * API for anonymous, Student and Marketing requests.
 */

test.describe.configure({ mode: "serial" });

const en = catalogs.en;

/**
 * S4.5: the class-access management API (`users.manage-class-access`, SuperAdmin only) refuses this session, for
 * reading and for replacing (a write with Origin and anti-forgery token, as the browser sends it).
 */
async function expectClassAccessForbidden(page: Page, userId: string, origin: string) {
  const api = apiBaseUrl();
  const path = `/api/v1/users/${userId}/class-access`;
  const token = await page.request.get(`${api}/api/v1/auth/csrf`);
  const csrf = ((await token.json()) as { token: string }).token;
  const responses = [
    await page.request.get(`${api}${path}`),
    await page.request.put(`${api}${path}`, {
      headers: { Accept: "application/json", Origin: origin, "X-CSRF-TOKEN": csrf },
      data: { classIds: ["00000000-0000-7000-8000-000000001006"] },
    }),
  ];
  for (const response of responses) {
    expect(response.status(), path).toBe(403);
    expect(((await response.json()) as { code: string }).code, path).toBe("auth.forbidden");
    expectApiHeaders(response, `403 ${path}`);
  }
}

test("class-access management API: an anonymous request is 401", async ({ request }) => {
  const api = apiBaseUrl();
  const path = "/api/v1/users/00000000-0000-7000-8000-000000000001/class-access";
  const response = await request.get(`${api}${path}`);
  expect(response.status(), path).toBe(401);
  expectApiHeaders(response, `401 ${path}`);
});

test("a wrong password gets the one generic answer", async ({ page }) => {
  accounts();
  const collected = await collectCsp(page);
  // An unknown address, so no test account's failure count changes.
  await submitLogin(page, { email: "s28-nobody@example.test", password: "not-the-password-1" });
  await expect(
    page.getByRole("alert").filter({ hasText: en.auth.errors.invalidCredentials }),
  ).toBeVisible();
  await expect(page).toHaveURL(/\/en\/login$/);
  await expectNoCspReports(page, collected);
});

test("Student: own panel only; admin pages and admin APIs are refused", async ({
  page,
  baseURL,
}) => {
  const { student } = accounts();
  const api = apiBaseUrl();
  const collected = await collectCsp(page);
  await submitLogin(page, student);
  await expect(page).toHaveURL(/\/student$/);
  await expect(page.getByTestId("user-menu-trigger")).toBeVisible();

  await page.goto("/admin");
  await expect(page).toHaveURL(/\/student$/); // the panel guard sends a Student to their own panel
  await page.goto("/admin/class-access");
  await expect(page).toHaveURL(/\/student$/);

  const me = await page.request.get(`${api}/api/v1/me`);
  expect(me.status()).toBe(200);
  const own = (await me.json()) as {
    id: string;
    role: string;
    studentClassAccess: {
      declaredClassId: string | null;
      approvedClassIds: string[];
      primaryClassId: string | null;
    } | null;
  };
  expect(own.role).toBe("Student");
  // S4.3 (D-C): the Student's own class access from the real API. The disposable data has no Student profile, and the
  // academic spec restores every class it approved, so nothing is approved and nothing is primary.
  expect(own.studentClassAccess).toEqual({
    declaredClassId: null,
    approvedClassIds: [],
    primaryClassId: null,
  });
  for (const path of ["/api/v1/roles", "/api/v1/audit-logs", "/api/v1/users"]) {
    const response = await page.request.get(`${api}${path}`);
    expect(response.status(), path).toBe(403);
    expect(await response.text(), path).toContain("auth.forbidden");
    expectApiHeaders(response, `403 ${path}`);
  }
  // S4.3: a Student can neither read nor change class access, not even its own.
  await expectClassAccessForbidden(page, own.id, new URL(baseURL!).origin);
  await expectNoCspReports(page, collected);
});

test("Marketing: own panel and security page; no class-access management", async ({
  page,
  baseURL,
}) => {
  const { marketing } = accounts();
  const api = apiBaseUrl();
  const collected = await collectCsp(page);
  await submitLogin(page, marketing);
  await expect(page).toHaveURL(/\/marketing$/);
  await page.goto("/marketing/security");
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  await page.goto("/admin");
  await expect(page).toHaveURL(/\/marketing$/);
  await page.goto("/admin/class-access");
  await expect(page).toHaveURL(/\/marketing$/); // the panel guard: no admin page, so no class-access page

  const me = await page.request.get(`${api}/api/v1/me`);
  expect(me.status()).toBe(200);
  const own = (await me.json()) as { id: string; role: string; studentClassAccess: unknown };
  expect(own.role).toBe("Marketing");
  expect(own.studentClassAccess).toBeNull(); // only Students carry the field (S4.3, D-C)
  await expectClassAccessForbidden(page, own.id, new URL(baseURL!).origin);
  await expectNoCspReports(page, collected);
});

test("AcademicAdmin: admin panel, but no Roles & Permissions, Audit log or role APIs", async ({
  page,
}) => {
  const { academicAdmin } = accounts();
  const api = apiBaseUrl();
  const collected = await collectCsp(page);
  await submitLogin(page, academicAdmin);
  await expect(page).toHaveURL(/\/admin$/);

  for (const path of ["/admin/roles", "/admin/audit-logs"]) {
    // Permission-gated pages render the localized 404 page; with streaming the HTTP status can already be 200
    // (decision P1, lib/auth/session.server.ts), so the page content is checked, and the data stays with the API.
    await page.goto(path);
    await expect(page.getByRole("heading", { level: 1 })).toHaveText(en.common.notFound.title);
    await expect(
      page.getByRole("region", { name: en.auth.roles.AcademicAdmin, exact: true }),
    ).toHaveCount(0);
    await expect(page.locator("[data-testid='audit-row'], [data-testid='audit-card']")).toHaveCount(
      0,
    );
  }
  for (const path of ["/api/v1/roles", "/api/v1/audit-logs"]) {
    const response = await page.request.get(`${api}${path}`);
    expect(response.status(), path).toBe(403);
  }
  await expectNoCspReports(page, collected);
});

test("sessions: a second device appears, ending it signs that device out", async ({
  page,
  browser,
  baseURL,
}) => {
  const { marketing } = accounts();
  const collected = await collectCsp(page);
  const other = await browser.newContext({ baseURL });
  const otherPage = await other.newPage();
  try {
    await submitLogin(otherPage, marketing);
    await expect(otherPage).toHaveURL(/\/marketing$/);

    await submitLogin(page, marketing);
    await expect(page).toHaveURL(/\/marketing$/);
    await page.goto("/marketing/security");
    const ending = page
      .getByTestId("session-item")
      .filter({ has: page.getByRole("button", { name: en.account.sessions.end }) });
    await expect(ending.first()).toBeVisible();
    await ending.first().getByRole("button", { name: en.account.sessions.end }).click();
    const dialog = page.getByRole("alertdialog", { name: en.account.sessions.endConfirmTitle });
    await dialog.getByRole("button", { name: en.account.sessions.endConfirm }).click();
    await expect(
      page.getByRole("status").filter({ hasText: en.account.sessions.ended }),
    ).toBeVisible();

    // The other device's session no longer works: its next panel visit asks for a sign-in.
    await otherPage.goto("/marketing/security");
    await expect(otherPage).toHaveURL(/\/login/);
  } finally {
    await other.close();
  }
  await expectNoCspReports(page, collected);
});
