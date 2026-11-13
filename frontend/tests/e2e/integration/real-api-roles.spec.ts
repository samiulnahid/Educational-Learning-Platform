import { expect, test } from "@playwright/test";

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
 * per-email rate limits stay on. Every page visit is checked for CSP violations under the enforced policy.
 */

test.describe.configure({ mode: "serial" });

const en = catalogs.en;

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

test("Student: own panel only; admin pages and admin APIs are refused", async ({ page }) => {
  const { student } = accounts();
  const api = apiBaseUrl();
  const collected = await collectCsp(page);
  await submitLogin(page, student);
  await expect(page).toHaveURL(/\/student$/);
  await expect(page.getByTestId("user-menu-trigger")).toBeVisible();

  await page.goto("/admin");
  await expect(page).toHaveURL(/\/student$/); // the panel guard sends a Student to their own panel

  const me = await page.request.get(`${api}/api/v1/me`);
  expect(me.status()).toBe(200);
  expect((await me.json()).role).toBe("Student");
  for (const path of ["/api/v1/roles", "/api/v1/audit-logs", "/api/v1/users"]) {
    const response = await page.request.get(`${api}${path}`);
    expect(response.status(), path).toBe(403);
    expect(await response.text(), path).toContain("auth.forbidden");
    expectApiHeaders(response, `403 ${path}`);
  }
  await expectNoCspReports(page, collected);
});

test("Marketing: own panel and security page", async ({ page }) => {
  const { marketing } = accounts();
  const collected = await collectCsp(page);
  await submitLogin(page, marketing);
  await expect(page).toHaveURL(/\/marketing$/);
  await page.goto("/marketing/security");
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  await page.goto("/admin");
  await expect(page).toHaveURL(/\/marketing$/);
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
  const { academicAdmin } = accounts();
  const collected = await collectCsp(page);
  const other = await browser.newContext({ baseURL });
  const otherPage = await other.newPage();
  try {
    await submitLogin(otherPage, academicAdmin);
    await expect(otherPage).toHaveURL(/\/admin$/);

    await submitLogin(page, academicAdmin);
    await expect(page).toHaveURL(/\/admin$/);
    await page.goto("/admin/security");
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
    await otherPage.goto("/admin/security");
    await expect(otherPage).toHaveURL(/\/login/);
  } finally {
    await other.close();
  }
  await expectNoCspReports(page, collected);
});
