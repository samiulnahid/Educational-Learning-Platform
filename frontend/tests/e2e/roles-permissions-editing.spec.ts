import {
  expect,
  request as playwrightRequest,
  test,
  type Dialog,
  type Page,
} from "@playwright/test";

import { catalogs, LOCALES, trackBrowserErrors, type Locale } from "./support/i18n";
import {
  browserRequests,
  card,
  expectCardsLoaded,
  label,
  openAsSuperAdmin,
  putPath,
} from "./support/roles";
import {
  createSession,
  createUser,
  injectFault,
  newWorld,
  revokeSession,
  rolePermissionsIn,
  setRolePermissions,
  STUB_API_URL,
  type EditableRole,
  type Role,
} from "./support/stub";

/**
 * Admin › Roles & Permissions editing (S2.2c) against the TEST-ONLY stub API (S2.1c contract):
 * full-set PUT, Save/Reset, change summary, every refusal and failure, uncertain outcomes, session
 * end, unsaved-change protection, background refetch and concurrent edits. Each test has its own
 * stub world. Not a backend integration test.
 */

const box = (page: Page, locale: Locale, role: Role, code: string) =>
  card(page, locale, role).getByRole("checkbox", { name: label(locale, code), exact: true });
const button = (page: Page, locale: Locale, role: Role, name: "save" | "saving" | "reset") =>
  card(page, locale, role).getByRole("button", {
    name: catalogs[locale].roles.form[name],
    exact: true,
  });
const form = (page: Page, locale: Locale, role: Role) => card(page, locale, role).getByRole("form");

/** The summary texts beside Save (ICU plurals of `roles.form.summary*`). */
function summary(locale: Locale, kind: "added" | "removed", count: number) {
  if (locale === "bn") {
    return `${count}টি অনুমতি ${kind === "added" ? "যোগ করা হয়েছে" : "সরানো হয়েছে"}`;
  }
  return `${count} ${count === 1 ? "permission" : "permissions"} ${kind}`;
}

/** The request bodies of the browser's PUTs for a role. */
function capturePuts(page: Page, role: EditableRole) {
  const bodies: unknown[] = [];
  page.on("request", (request) => {
    if (request.method() === "PUT" && new URL(request.url()).pathname === putPath(role)) {
      bodies.push(request.postDataJSON());
    }
  });
  return bodies;
}

async function expectSaved(page: Page, locale: Locale, role: Role) {
  const { form: texts } = catalogs[locale].roles;
  const status = card(page, locale, role).getByRole("status").filter({ hasText: texts.savedTitle });
  await expect(status).toContainText(texts.savedDescription);
  await expect(button(page, locale, role, "save")).toBeDisabled();
  await expect(card(page, locale, role).getByText(texts.noChanges)).toBeVisible();
}

const errorAlert = (page: Page, locale: Locale, role: Role) =>
  card(page, locale, role)
    .getByRole("alert")
    .filter({ hasText: catalogs[locale].roles.form.errorTitle });

const uncertainAlert = (page: Page, locale: Locale, role: Role) =>
  card(page, locale, role)
    .getByRole("alert")
    .filter({ hasText: catalogs[locale].roles.form.uncertainTitle });

// ---- Saving (V-23 to V-28, V-33, V-43) ---------------------------------------------------------

test.describe("saving", () => {
  for (const locale of LOCALES) {
    test(`grant and save: full set, success message, reload, next request (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      const world = newWorld();
      const bodies = capturePuts(page, "AcademicAdmin");
      const { user } = await openAsSuperAdmin(page, locale, world);
      await expectCardsLoaded(page, locale);

      await box(page, locale, "AcademicAdmin", "users.read").check();
      await expect(
        card(page, locale, "AcademicAdmin").getByText(summary(locale, "added", 1)),
      ).toBeVisible();
      await button(page, locale, "AcademicAdmin", "save").click();

      await expectSaved(page, locale, "AcademicAdmin");
      await expect(box(page, locale, "AcademicAdmin", "users.read")).toBeChecked();
      expect(bodies).toEqual([{ permissions: ["users.read"] }]);
      expect(await rolePermissionsIn(world)).toEqual({
        AcademicAdmin: ["users.read"],
        Marketing: [],
      });
      expect(await browserRequests(user.id, "PUT", putPath("AcademicAdmin"))).toBe(1);
      // The roles were reloaded after the save; the catalog was not.
      expect(await browserRequests(user.id, "GET", "/api/v1/roles")).toBe(2);
      expect(await browserRequests(user.id, "GET", "/api/v1/permissions")).toBe(1);

      // Next request: an AcademicAdmin of the same world now holds the permission.
      const academic = await createUser({ role: "AcademicAdmin", world });
      const session = await createSession(academic.id);
      const api = await playwrightRequest.newContext();
      const me = await api.get(`${STUB_API_URL}/api/v1/me`, {
        headers: { Cookie: `lp_at=${session.accessToken}` },
      });
      expect(((await me.json()) as { permissions: string[] }).permissions).toEqual(["users.read"]);
      await api.dispose();
      expect(errors).toEqual([]);
    });

    test(`revoke and grant in one save: the complete set in catalog order, with the summary (${locale})`, async ({
      page,
    }) => {
      const world = newWorld();
      await setRolePermissions(world, "AcademicAdmin", ["users.read", "academic.manage"]);
      const bodies = capturePuts(page, "AcademicAdmin");
      await openAsSuperAdmin(page, locale, world);

      await box(page, locale, "AcademicAdmin", "academic.manage").uncheck();
      await box(page, locale, "AcademicAdmin", "users.manage-status").check();
      const region = card(page, locale, "AcademicAdmin");
      await expect(region.getByText(summary(locale, "added", 1))).toBeVisible();
      await expect(region.getByText(summary(locale, "removed", 1))).toBeVisible();
      await button(page, locale, "AcademicAdmin", "save").click();

      await expectSaved(page, locale, "AcademicAdmin");
      expect(bodies).toEqual([{ permissions: ["users.read", "users.manage-status"] }]);
      expect((await rolePermissionsIn(world)).AcademicAdmin).toEqual([
        "users.read",
        "users.manage-status",
      ]);
    });
  }

  test("the summary counts several changes", async ({ page }) => {
    const world = newWorld();
    await setRolePermissions(world, "AcademicAdmin", ["academic.manage"]);
    await openAsSuperAdmin(page, "en", world);
    await box(page, "en", "AcademicAdmin", "users.read").check();
    await box(page, "en", "AcademicAdmin", "users.manage-status").check();
    await box(page, "en", "AcademicAdmin", "academic.manage").uncheck();
    const region = card(page, "en", "AcademicAdmin");
    await expect(region.getByText(summary("en", "added", 2))).toBeVisible();
    await expect(region.getByText(summary("en", "removed", 1))).toBeVisible();
    await expect(button(page, "en", "AcademicAdmin", "save")).toHaveAccessibleDescription(
      /2 permissions added.*1 permission removed/,
    );
  });

  test("Reset restores the stored set without a request", async ({ page }) => {
    const world = newWorld();
    await setRolePermissions(world, "AcademicAdmin", ["users.read"]);
    const { user } = await openAsSuperAdmin(page, "en", world);
    await box(page, "en", "AcademicAdmin", "users.read").uncheck();
    await box(page, "en", "AcademicAdmin", "academic.manage").check();

    await button(page, "en", "AcademicAdmin", "reset").click();

    await expect(box(page, "en", "AcademicAdmin", "users.read")).toBeChecked();
    await expect(box(page, "en", "AcademicAdmin", "academic.manage")).not.toBeChecked();
    await expect(button(page, "en", "AcademicAdmin", "save")).toBeDisabled();
    await expect(button(page, "en", "AcademicAdmin", "reset")).toBeDisabled();
    expect(await browserRequests(user.id, "PUT", putPath("AcademicAdmin"))).toBe(0);
  });

  test("no change: Save stays disabled and nothing is sent", async ({ page }) => {
    const { user } = await openAsSuperAdmin(page, "en");
    const target = box(page, "en", "AcademicAdmin", "users.read");
    await target.check();
    await expect(button(page, "en", "AcademicAdmin", "save")).toBeEnabled();
    await target.uncheck();
    await expect(button(page, "en", "AcademicAdmin", "save")).toBeDisabled();
    await expect(
      card(page, "en", "AcademicAdmin").getByText(catalogs.en.roles.form.noChanges),
    ).toBeVisible();
    await form(page, "en", "AcademicAdmin").evaluate((element) =>
      (element as HTMLFormElement).requestSubmit(),
    );
    expect(await browserRequests(user.id, "PUT", putPath("AcademicAdmin"))).toBe(0);
  });

  test("SuperAdmin-only permissions can't be selected or sent", async ({ page }) => {
    const { user } = await openAsSuperAdmin(page, "en");
    for (const code of [
      "users.invite",
      "roles.manage",
      "sessions.manage",
      "audit.read",
      "settings.manage",
    ]) {
      const target = box(page, "en", "Marketing", code);
      await expect(target).toBeDisabled();
      await target.click({ force: true });
      await expect(target).not.toBeChecked();
    }
    await expect(button(page, "en", "Marketing", "save")).toBeDisabled();
    expect(await browserRequests(user.id, "PUT", putPath("Marketing"))).toBe(0);
  });

  test("SuperAdmin and Student stay read-only", async ({ page }) => {
    await openAsSuperAdmin(page, "en");
    await expect(card(page, "en", "SuperAdmin").getByRole("button")).toHaveCount(0);
    for (const target of await card(page, "en", "SuperAdmin").getByRole("checkbox").all()) {
      await expect(target).toBeDisabled();
    }
    await expect(card(page, "en", "Student").getByRole("checkbox")).toHaveCount(0);
    await expect(card(page, "en", "Student").getByRole("button")).toHaveCount(0);
  });
});

// ---- Pending state, duplicate submits, other cards (V-34, V-35, V-42) --------------------------

test("while saving: busy, disabled, one request only; other cards stay usable", async ({
  page,
}) => {
  const world = newWorld();
  await injectFault(world, {
    method: "PUT",
    path: putPath("AcademicAdmin"),
    action: "delay",
    delayMs: 2_000,
  });
  const { user } = await openAsSuperAdmin(page, "en", world);
  await box(page, "en", "AcademicAdmin", "users.read").check();

  await button(page, "en", "AcademicAdmin", "save").dblclick();

  await expect(form(page, "en", "AcademicAdmin")).toHaveAttribute("aria-busy", "true");
  await expect(button(page, "en", "AcademicAdmin", "saving")).toBeDisabled();
  await expect(button(page, "en", "AcademicAdmin", "reset")).toBeDisabled();
  await expect(box(page, "en", "AcademicAdmin", "users.read")).toBeDisabled();
  // Another role's form is independent.
  await box(page, "en", "Marketing", "marketing.manage").check();
  await expect(button(page, "en", "Marketing", "save")).toBeEnabled();

  await expectSaved(page, "en", "AcademicAdmin");
  await expect(form(page, "en", "AcademicAdmin")).not.toHaveAttribute("aria-busy", "true");
  expect(await browserRequests(user.id, "PUT", putPath("AcademicAdmin"))).toBe(1);
  await expect(box(page, "en", "Marketing", "marketing.manage")).toBeChecked();
});

// ---- Refusals: localized ProblemDetails (V-29, V-31, V-32, V-47) -------------------------------

const REFUSALS = [
  [400, "validation.failed", true],
  [403, "auth.forbidden", false],
  [404, "identity.role.not_found", false],
  [422, "identity.role.superadmin_protected", true],
  [422, "identity.role.not_editable", true],
  [422, "identity.role.permission_not_delegable", true],
  [422, "identity.role.permission_not_delegable_to_role", true],
] as const;

for (const [status, code, reloadsCatalog] of REFUSALS) {
  for (const locale of LOCALES) {
    test(`${status} ${code}: the API's localized detail; selection kept; reloaded (${locale})`, async ({
      page,
    }) => {
      const world = newWorld();
      const detail = `${locale === "bn" ? "সার্ভারের বার্তা" : "Server message"}: ${code}`;
      await injectFault(world, {
        method: "PUT",
        path: putPath("Marketing"),
        action: "respond",
        status,
        body: { status, title: code, code, detail },
      });
      const { user } = await openAsSuperAdmin(page, locale, world);
      await box(page, locale, "Marketing", "marketing.manage").check();
      await button(page, locale, "Marketing", "save").click();

      await expect(errorAlert(page, locale, "Marketing")).toContainText(detail);
      await expect(box(page, locale, "Marketing", "marketing.manage")).toBeChecked();
      await expect(button(page, locale, "Marketing", "save")).toBeEnabled();
      expect((await rolePermissionsIn(world)).Marketing).toEqual([]);
      expect(await browserRequests(user.id, "PUT", putPath("Marketing"))).toBe(1);
      await expect.poll(() => browserRequests(user.id, "GET", "/api/v1/roles")).toBe(2);
      expect(await browserRequests(user.id, "GET", "/api/v1/permissions")).toBe(
        reloadsCatalog ? 2 : 1,
      );
    });
  }
}

// ---- CSRF and Origin (V-37) --------------------------------------------------------------------

test("a rejected CSRF token is renewed once and the save succeeds", async ({ page }) => {
  const world = newWorld();
  await injectFault(world, {
    method: "PUT",
    path: putPath("AcademicAdmin"),
    action: "respond",
    status: 403,
    code: "auth.csrf_invalid",
  });
  const { user } = await openAsSuperAdmin(page, "en", world);
  await box(page, "en", "AcademicAdmin", "users.read").check();
  await button(page, "en", "AcademicAdmin", "save").click();

  await expectSaved(page, "en", "AcademicAdmin");
  expect(await browserRequests(user.id, "PUT", putPath("AcademicAdmin"))).toBe(2);
  expect((await rolePermissionsIn(world)).AcademicAdmin).toEqual(["users.read"]);
});

for (const locale of LOCALES) {
  test(`an Origin failure is not retried and says to reload (${locale})`, async ({ page }) => {
    const world = newWorld();
    await injectFault(world, {
      method: "PUT",
      path: putPath("AcademicAdmin"),
      action: "respond",
      status: 403,
      code: "auth.origin_invalid",
    });
    const { user } = await openAsSuperAdmin(page, locale, world);
    await box(page, locale, "AcademicAdmin", "users.read").check();
    await button(page, locale, "AcademicAdmin", "save").click();

    await expect(errorAlert(page, locale, "AcademicAdmin")).toContainText(
      catalogs[locale].auth.errors.verificationFailed,
    );
    expect(await browserRequests(user.id, "PUT", putPath("AcademicAdmin"))).toBe(1);
    await expect(box(page, locale, "AcademicAdmin", "users.read")).toBeChecked();
  });
}

// ---- Uncertain outcomes (V-38, V-39) -----------------------------------------------------------

for (const locale of LOCALES) {
  for (const [name, fault] of [
    ["a network failure", { action: "drop", times: 5 }],
    ["a server error", { action: "respond", status: 500 }],
  ] as const) {
    test(`${name}: uncertain outcome, reloaded, selection kept for a retry (${locale})`, async ({
      page,
    }) => {
      const world = newWorld();
      await injectFault(world, { method: "PUT", path: putPath("Marketing"), ...fault });
      const { user } = await openAsSuperAdmin(page, locale, world);
      await box(page, locale, "Marketing", "marketing.manage").check();
      await button(page, locale, "Marketing", "save").click();

      await expect(uncertainAlert(page, locale, "Marketing")).toContainText(
        catalogs[locale].roles.form.uncertainDescription,
      );
      await expect(box(page, locale, "Marketing", "marketing.manage")).toBeChecked();
      await expect(button(page, locale, "Marketing", "save")).toBeEnabled();
      expect((await rolePermissionsIn(world)).Marketing).toEqual([]);
      await expect.poll(() => browserRequests(user.id, "GET", "/api/v1/roles")).toBe(2);
    });
  }
}

test("committed but the answer was lost: the reload shows it was saved", async ({ page }) => {
  const world = newWorld();
  // Every attempt (Chromium may re-send once on a reset connection) is committed, then dropped.
  await injectFault(world, {
    method: "PUT",
    path: putPath("Marketing"),
    action: "commit-drop",
    times: 5,
  });
  const { user } = await openAsSuperAdmin(page, "en", world);
  await box(page, "en", "Marketing", "marketing.manage").check();
  await button(page, "en", "Marketing", "save").click();

  await expectSaved(page, "en", "Marketing");
  await expect(uncertainAlert(page, "en", "Marketing")).toHaveCount(0);
  expect((await rolePermissionsIn(world)).Marketing).toEqual(["marketing.manage"]);
  expect(await browserRequests(user.id, "PUT", putPath("Marketing"))).toBeGreaterThanOrEqual(1);
});

test("a failed reload pauses saving and keeps the edits", async ({ page }) => {
  const world = newWorld();
  const { user } = await openAsSuperAdmin(page, "en", world);
  await expectCardsLoaded(page, "en");
  await injectFault(world, {
    method: "PUT",
    path: putPath("AcademicAdmin"),
    action: "respond",
    status: 500,
  });
  await injectFault(world, {
    method: "GET",
    path: "/api/v1/roles",
    action: "respond",
    status: 500,
    times: 10,
  });

  await box(page, "en", "AcademicAdmin", "users.read").check();
  await button(page, "en", "AcademicAdmin", "save").click();

  const { states } = catalogs.en.roles;
  await expect(page.getByRole("alert").filter({ hasText: states.reloadFailedTitle })).toContainText(
    states.reloadFailedDescription,
    { timeout: 15_000 },
  );
  await expect(uncertainAlert(page, "en", "AcademicAdmin")).toBeVisible();
  await expect(box(page, "en", "AcademicAdmin", "users.read")).toBeChecked();
  await expect(button(page, "en", "AcademicAdmin", "save")).toBeDisabled();
  // The cards stay: no full-page error replaces them.
  await expectCardsLoaded(page, "en");
  expect(await browserRequests(user.id, "PUT", putPath("AcademicAdmin"))).toBe(1);
});

// ---- Session end and unsaved changes (V-40, V-41) ----------------------------------------------

test("an ended session leads to the login page, without an unsaved-changes prompt", async ({
  page,
}) => {
  const dialogs: string[] = [];
  page.on("dialog", (dialog: Dialog) => {
    dialogs.push(dialog.type());
    void dialog.accept();
  });
  const { session } = await openAsSuperAdmin(page, "en");
  await box(page, "en", "AcademicAdmin", "users.read").check();
  await revokeSession(session.sessionId);

  await button(page, "en", "AcademicAdmin", "save").click();

  await expect(page).toHaveURL(/\/en\/login\?returnTo=%2Fadmin%2Froles/);
  expect(dialogs).toEqual([]);
});

test("unsaved edits are protected on leaving; without edits nothing asks", async ({
  browser,
  baseURL,
}) => {
  for (const edit of [true, false]) {
    const context = await browser.newContext({ baseURL });
    const page = await context.newPage();
    await openAsSuperAdmin(page, "en");
    await expectCardsLoaded(page, "en");
    if (edit) await box(page, "en", "Marketing", "marketing.manage").check();
    else await box(page, "en", "Marketing", "marketing.manage").focus();

    const dialog = new Promise<string | undefined>((resolve) => {
      page.once("dialog", (opened) => {
        resolve(opened.type());
        void opened.accept();
      });
      page.once("close", () => resolve(undefined));
    });
    await page.close({ runBeforeUnload: true });
    expect(await dialog, edit ? "with unsaved edits" : "without edits").toBe(
      edit ? "beforeunload" : undefined,
    );
    await context.close();
  }
});

// ---- Background refetch and concurrent edits (V-36) --------------------------------------------

test("a focus refetch adopts new server state, or keeps unsaved edits with a warning", async ({
  page,
}) => {
  await page.clock.install();
  const world = newWorld();
  await openAsSuperAdmin(page, "en", world);
  await expectCardsLoaded(page, "en");
  await box(page, "en", "AcademicAdmin", "users.read").check(); // unsaved edit

  // Another SuperAdmin changes both roles.
  await setRolePermissions(world, "AcademicAdmin", ["academic.manage"]);
  await setRolePermissions(world, "Marketing", ["marketing.manage"]);
  await page.clock.fastForward("00:31"); // the data is now stale (30 s)
  await page.evaluate(() =>
    document.dispatchEvent(new Event("visibilitychange", { bubbles: true })),
  );

  const { form: texts } = catalogs.en.roles;
  const academic = card(page, "en", "AcademicAdmin");
  await expect(
    academic.getByRole("status").filter({ hasText: texts.changedElsewhereTitle }),
  ).toContainText(texts.changedElsewhereDescription);
  await expect(box(page, "en", "AcademicAdmin", "users.read")).toBeChecked();
  await expect(box(page, "en", "AcademicAdmin", "academic.manage")).not.toBeChecked();
  await expect(academic.getByText(summary("en", "added", 1))).toBeVisible();
  await expect(academic.getByText(summary("en", "removed", 1))).toBeVisible();

  // No edits: the new state is adopted silently.
  await expect(box(page, "en", "Marketing", "marketing.manage")).toBeChecked();
  await expect(
    card(page, "en", "Marketing").getByText(texts.changedElsewhereTitle, { exact: true }),
  ).toHaveCount(0);

  // Last save wins: saving replaces the server set, and the warning disappears.
  await button(page, "en", "AcademicAdmin", "save").click();
  await expectSaved(page, "en", "AcademicAdmin");
  await expect(academic.getByText(texts.changedElsewhereTitle, { exact: true })).toHaveCount(0);
  expect((await rolePermissionsIn(world)).AcademicAdmin).toEqual(["users.read"]);
});

test("two SuperAdmins edit the same role: the warning appears, and the last save wins", async ({
  browser,
  baseURL,
}) => {
  test.slow();
  const world = newWorld();
  const contextA = await browser.newContext({ baseURL });
  const contextB = await browser.newContext({ baseURL });
  const a = await contextA.newPage();
  const b = await contextB.newPage();
  await openAsSuperAdmin(a, "en", world);
  await openAsSuperAdmin(b, "bn", world);
  await expectCardsLoaded(a, "en");
  await expectCardsLoaded(b, "bn");

  // OB-59: the contested role is AcademicAdmin (it can hold several permissions).
  await box(a, "en", "AcademicAdmin", "users.read").check(); // A: unsaved
  await box(b, "bn", "AcademicAdmin", "academic.manage").check();
  await button(b, "bn", "AcademicAdmin", "save").click(); // B saves first
  await expectSaved(b, "bn", "AcademicAdmin");

  // A's next reload (here: after saving another role) brings B's change.
  await box(a, "en", "Marketing", "marketing.manage").check();
  await button(a, "en", "Marketing", "save").click();
  await expectSaved(a, "en", "Marketing");
  const { form: texts } = catalogs.en.roles;
  await expect(
    card(a, "en", "AcademicAdmin").getByText(texts.changedElsewhereTitle, { exact: true }),
  ).toBeVisible();
  await expect(box(a, "en", "AcademicAdmin", "users.read")).toBeChecked();
  await expect(box(a, "en", "AcademicAdmin", "academic.manage")).not.toBeChecked();

  await button(a, "en", "AcademicAdmin", "save").click();
  await expectSaved(a, "en", "AcademicAdmin");
  expect(await rolePermissionsIn(world)).toEqual({
    AcademicAdmin: ["users.read"],
    Marketing: ["marketing.manage"],
  });
  await contextA.close();
  await contextB.close();
});

// ---- Keyboard (V-44) ---------------------------------------------------------------------------

test("keyboard only: toggle a permission with Space and save with Enter", async ({ page }) => {
  await openAsSuperAdmin(page, "en");
  await expectCardsLoaded(page, "en");
  const target = box(page, "en", "AcademicAdmin", "users.read");
  const save = button(page, "en", "AcademicAdmin", "save");

  const tabTo = async (locator: typeof target) => {
    for (let index = 0; index < 80; index++) {
      if (await locator.evaluate((element) => element === document.activeElement)) return;
      await page.keyboard.press("Tab");
    }
    throw new Error("not reachable with Tab");
  };
  await tabTo(target);
  await page.keyboard.press("Space");
  await expect(target).toBeChecked();
  await tabTo(save);
  await page.keyboard.press("Enter");
  await expectSaved(page, "en", "AcademicAdmin");
});
