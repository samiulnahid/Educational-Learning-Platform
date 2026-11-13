import { expect, test, type Page } from "@playwright/test";

import { catalogs } from "../support/i18n";
import { actionLabel } from "../support/audit";
import { card, label } from "../support/roles";
import {
  accounts,
  apiBaseUrl,
  collectCsp,
  expectNoCspReports,
  nextSuperAdminCode,
  submitLogin,
  submitTotp,
} from "./support/real-api";

/**
 * Real API, the FAKE SuperAdmin of a DISPOSABLE database (S2.8 step 2): the real second sign-in step (one wrong
 * code, then a correct one; never more than one wrong code, so the lockout is never reached), Roles & Permissions
 * editing (restored afterwards), the Audit log with filters and the detail sheet, and the Security page. One sign-in
 * for the whole file (rate limits and TOTP replay protection stay on).
 */

test.describe.configure({ mode: "serial" });

const en = catalogs.en;
let page: Page;
let collected: Awaited<ReturnType<typeof collectCsp>>;

test.beforeAll(async ({ browser, baseURL }) => {
  if (!process.env.LP_IT_ACCOUNTS) return;
  const context = await browser.newContext({ baseURL });
  page = await context.newPage();
  collected = await collectCsp(page);
});

test.afterAll(async () => {
  await page?.context().close();
});

test("the second sign-in step: a wrong code is refused, the correct one signs in", async () => {
  const { superAdmin } = accounts();
  await submitLogin(page, superAdmin);
  await expect(page.getByRole("heading", { name: en.auth.twoFactor.verify.title })).toBeVisible();
  expect((await page.context().cookies()).map((c) => c.name)).not.toContain("lp_at");

  await submitTotp(page, "000000"); // well-formed, not the current code (counts once toward the lockout)
  await expect(
    page.getByRole("alert").filter({ hasText: en.auth.twoFactor.errors.codeInvalid }),
  ).toBeVisible();
  await submitTotp(page, await nextSuperAdminCode());
  await expect(page).toHaveURL(/\/admin$/);
  const access = (await page.context().cookies()).find((c) => c.name === "lp_at");
  expect(access).toMatchObject({ httpOnly: true });
});

test("Roles & Permissions: a delegable permission is saved through the real API, then restored", async () => {
  accounts();
  const api = apiBaseUrl();
  const permission = "users.read";
  const academic = async () =>
    (
      (await (await page.request.get(`${api}/api/v1/roles`)).json()) as {
        name: string;
        permissions: string[];
      }[]
    ).find((role) => role.name === "AcademicAdmin")!.permissions;

  await page.goto("/admin/roles");
  const box = card(page, "en", "AcademicAdmin").getByRole("checkbox", {
    name: label("en", permission),
    exact: true,
  });
  const save = card(page, "en", "AcademicAdmin").getByRole("button", {
    name: en.roles.form.save,
    exact: true,
  });
  const saved = card(page, "en", "AcademicAdmin")
    .getByRole("status")
    .filter({ hasText: en.roles.form.savedTitle });
  const initiallyOn = await box.isChecked();

  await box.setChecked(!initiallyOn);
  await save.click();
  await expect(saved).toBeVisible();
  expect((await academic()).includes(permission)).toBe(!initiallyOn);

  // Restore the original mapping (repeatable runs).
  await page.reload();
  await box.setChecked(initiallyOn);
  await save.click();
  await expect(saved).toBeVisible();
  expect((await academic()).includes(permission)).toBe(initiallyOn);
});

test("Audit log: real events, the action filter and the detail sheet", async () => {
  accounts();
  await page.goto("/admin/audit-logs");
  const rows = page.locator(
    "[data-testid='audit-row']:visible, [data-testid='audit-card']:visible",
  );
  await expect(rows.first()).toBeVisible();

  await page.getByLabel(en.audit.filters.action, { exact: true }).selectOption("auth.sign_in");
  await page.getByRole("button", { name: en.audit.filters.apply }).click();
  await expect(rows.first()).toBeVisible();
  const signInLabel = actionLabel("en", "auth.sign_in");
  for (const text of await rows.allInnerTexts()) expect(text).toContain(signInLabel);

  await page
    .getByRole("button", { name: new RegExp(`^${en.audit.list.viewDetails}: `) })
    .first()
    .click();
  await expect(page.getByRole("dialog")).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(page.getByRole("dialog")).toHaveCount(0);
});

test("Security page: sessions and the recovery-codes card (no code regenerated)", async () => {
  accounts();
  await page.goto("/admin/security");
  await expect(page.getByTestId("session-item").first()).toBeVisible();
  await expect(page.getByRole("heading", { name: en.account.recoveryCodes.title })).toBeVisible();
  await expect(page.getByRole("form", { name: en.account.recoveryCodes.formLabel })).toBeVisible();
  await expectNoCspReports(page, collected);
});
