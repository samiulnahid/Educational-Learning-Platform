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
 * editing (restored afterwards), the Audit log with filters and the detail sheet, the Class access page for the fake
 * Marketing account with its effective scope across a suspension and reactivation and the audit trail (S4.5; restored
 * afterwards), and the Security page. One sign-in for the whole file (rate limits and TOTP replay protection stay on).
 * This file runs last (alphabetical order, one worker), after the Marketing account's only sign-in, because a
 * suspension ends that account's sessions.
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

type ClassAccess = { role: string; classIds: string[]; effectiveClassIds: string[] };

test("Class access: a Marketing assignment, its effective scope across suspension and reactivation, and the audit trail", async ({
  baseURL,
}) => {
  const { marketing } = accounts();
  const api = apiBaseUrl();
  const origin = new URL(baseURL!).origin;
  const ca = en.classAccess;
  const write = async (method: "POST" | "PUT", path: string, data: unknown) => {
    const token = await page.request.get(`${api}/api/v1/auth/csrf`);
    const csrf = ((await token.json()) as { token: string }).token;
    return page.request.fetch(`${api}${path}`, {
      method,
      headers: { Accept: "application/json", Origin: origin, "X-CSRF-TOKEN": csrf },
      data,
    });
  };
  const read = async <T>(path: string): Promise<T> => {
    const response = await page.request.get(`${api}${path}`);
    expect(response.status(), path).toBe(200);
    return (await response.json()) as T;
  };
  const setStatus = async (status: "Active" | "Suspended") => {
    const body = status === "Active" ? { status } : { status, reason: "S4.5 real-API check" };
    const response = await write("POST", `/api/v1/users/${marketingId}/status`, body);
    expect(response.status(), `status ${status}`).toBe(200);
    expect(((await response.json()) as { status: string }).status).toBe(status);
  };

  const started = new Date(Date.now() - 1_000).toISOString();
  const users = await read<{ items: { id: string; email: string }[] }>(
    `/api/v1/users?role=Marketing&search=${encodeURIComponent(marketing.email)}`,
  );
  const marketingId = users.items.find((user) => user.email === marketing.email)!.id;
  const accessPath = `/api/v1/users/${marketingId}/class-access`;
  const initial = await read<ClassAccess>(accessPath);
  expect(initial.role).toBe("Marketing");
  const [grade, classId] = initial.classIds.includes("00000000-0000-7000-8000-000000001007")
    ? [8, "00000000-0000-7000-8000-000000001008"]
    : [7, "00000000-0000-7000-8000-000000001007"];
  const classBox = page.getByRole("checkbox", {
    name: en.academic.classes[`grade${grade}` as keyof typeof en.academic.classes],
    exact: true,
  });
  const openMarketing = async () => {
    await page.goto("/admin/class-access");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText(ca.page.title);
    await page.getByLabel(ca.picker.roleLabel).selectOption({ label: ca.roles.Marketing });
    await page.getByRole("searchbox", { name: ca.picker.searchLabel }).fill(marketing.email);
    await page.getByRole("button", { name: ca.picker.search, exact: true }).click();
    await page
      .getByRole("button", {
        name: new RegExp(marketing.email.replace(/[.*+?^${}()|[\]\\]/g, "\\$&")),
      })
      .click();
    await expect(classBox).toBeVisible();
  };

  try {
    // 1. Assigned on the page (an addition: no confirmation, D-5); the real API stores it and it is effective.
    await openMarketing();
    await classBox.check();
    await page.getByRole("button", { name: ca.editor.save, exact: true }).click();
    await expect(page.getByRole("status").filter({ hasText: ca.editor.savedTitle })).toBeVisible();
    const assigned = await read<ClassAccess>(accessPath);
    expect(assigned.classIds).toContain(classId);
    expect(assigned.effectiveClassIds).toContain(classId);

    // 2. Suspended (no end date): the stored classes stay, the server gives no class scope (S4.2, D-D).
    await setStatus("Suspended");
    const suspended = await read<ClassAccess>(accessPath);
    expect(suspended.classIds).toEqual(assigned.classIds);
    expect(suspended.effectiveClassIds).toEqual([]);
    await openMarketing();
    await expect(page.getByText(ca.account.notes.suspended, { exact: true })).toBeVisible();
    await expect(page.getByText(ca.access.noEffectiveTitle, { exact: true })).toBeVisible();

    // 3. Reactivated: the same stored classes are effective again.
    await setStatus("Active");
    const reactivated = await read<ClassAccess>(accessPath);
    expect(reactivated.classIds).toEqual(assigned.classIds);
    expect(reactivated.effectiveClassIds).toEqual(assigned.classIds);
  } finally {
    // 5. Restore (repeatable runs): Active, and exactly the initial classes, through the real API.
    const detail = await read<{ status: string }>(`/api/v1/users/${marketingId}`);
    if (detail.status !== "Active") await setStatus("Active");
    const restored = await write("PUT", accessPath, { classIds: initial.classIds });
    expect(restored.status(), "Marketing class access restored").toBe(200);
  }
  const final = await read<ClassAccess>(accessPath);
  expect(final.classIds).toEqual(initial.classIds);

  // 4. The audit trail for this account since the test started, newest first: assignment, suspension,
  // reactivation, restore (each change one event; no-ops write none).
  const audit = await read<{ items: { action: string; outcome: string }[] }>(
    `/api/v1/audit-logs?entityType=user&entityId=${marketingId}&from=${encodeURIComponent(started)}&pageSize=100`,
  );
  const actions = audit.items
    .filter((item) =>
      ["identity.class_access_changed", "identity.user_status_changed"].includes(item.action),
    )
    .map((item) => item.action)
    .reverse();
  expect(actions).toEqual([
    "identity.class_access_changed",
    "identity.user_status_changed",
    "identity.user_status_changed",
    "identity.class_access_changed",
  ]);
  expect(audit.items.every((item) => item.outcome === "Success")).toBe(true);
});

test("Security page: sessions and the recovery-codes card (no code regenerated)", async () => {
  accounts();
  await page.goto("/admin/security");
  await expect(page.getByTestId("session-item").first()).toBeVisible();
  await expect(page.getByRole("heading", { name: en.account.recoveryCodes.title })).toBeVisible();
  await expect(page.getByRole("form", { name: en.account.recoveryCodes.formLabel })).toBeVisible();
  await expectNoCspReports(page, collected);
});
