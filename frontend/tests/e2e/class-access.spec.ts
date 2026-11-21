import { expect, test, type Page } from "@playwright/test";

import {
  catalogs,
  format,
  isMobile,
  LOCALES,
  trackBrowserErrors,
  type Locale,
} from "./support/i18n";
import {
  classAccessIn,
  createUser,
  injectFault,
  newWorld,
  requestsOf,
  setClassAccess,
  setRolePermissions,
  setUserState,
  signInAs,
  type AccountStatus,
  type Role,
} from "./support/stub";

/**
 * Admin › Class access (S4.4, `/admin/class-access`) against the TEST-ONLY stub API, which mirrors the
 * S4.3/S4.4 contract. Every test uses its own stub world, so parallel desktop and mobile runs never
 * interfere. The stub's effective classes only copy the server's rule so the page can be exercised;
 * the server-side scope and authorization are verified by the backend tests and the real-API specs.
 */

const PATH = "/admin/class-access";
const CLASS = (grade: number) =>
  `00000000-0000-7000-8000-00000000${String(1000 + grade).padStart(4, "0")}`;
const classLabel = (locale: Locale, grade: number) =>
  catalogs[locale].academic.classes[
    `grade${grade}` as keyof (typeof catalogs)["en"]["academic"]["classes"]
  ];

let counter = 0;
const uniqueName = (prefix: string) => `${prefix} ${Date.now().toString(36)}${counter++}`;

async function openAsSuperAdmin(page: Page, locale: Locale, world = newWorld()) {
  const signedIn = await signInAs(page.context(), "SuperAdmin", { language: locale, world });
  await page.goto(PATH);
  await expect(page.getByRole("heading", { level: 1 })).toHaveText(
    catalogs[locale].classAccess.page.title,
  );
  return { ...signedIn, world };
}

async function target(
  world: string,
  role: Exclude<Role, "SuperAdmin">,
  options: {
    status?: AccountStatus;
    suspendedUntil?: string | null;
    emailConfirmed?: boolean;
    invited?: boolean;
  } = {},
) {
  const fullName = uniqueName(role);
  return createUser({ role, world, fullName, preferredLanguage: "en", ...options });
}

async function choose(page: Page, locale: Locale, role: Exclude<Role, "SuperAdmin">, name: string) {
  const { picker, roles } = catalogs[locale].classAccess;
  await page.getByLabel(picker.roleLabel).selectOption({ label: roles[role] });
  await page.getByRole("searchbox", { name: picker.searchLabel }).fill(name);
  await page.getByRole("button", { name: picker.search, exact: true }).click();
  await page.getByRole("button", { name: new RegExp(escape(name)) }).click();
  await expect(page.getByRole("heading", { level: 2, name })).toBeVisible();
}

const escape = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
const box = (page: Page, locale: Locale, grade: number) =>
  page.getByRole("checkbox", { name: classLabel(locale, grade), exact: true });
const save = (page: Page, locale: Locale) =>
  page.getByRole("button", { name: catalogs[locale].classAccess.editor.save, exact: true });
const dialog = (page: Page) => page.getByRole("alertdialog");

async function expectSaved(page: Page, locale: Locale) {
  await expect(
    page.getByRole("status").filter({ hasText: catalogs[locale].classAccess.editor.savedTitle }),
  ).toBeVisible();
}

const classAccessPuts = async (userId: string, targetId: string) =>
  (await requestsOf(userId)).filter(
    (entry) => entry.method === "PUT" && entry.path === `/api/v1/users/${targetId}/class-access`,
  ).length;

// ---- Access and navigation -------------------------------------------------------------------------

test.describe("access", () => {
  for (const locale of LOCALES) {
    test(`SuperAdmin sees the menu item, the page and the empty selection (${locale})`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page);
      const { classAccess, navigation } = catalogs[locale];
      await openAsSuperAdmin(page, locale);

      if (isMobile(page))
        await page.getByRole("button", { name: navigation.panels.openNavigation }).click();
      const nav = page.getByRole("navigation", {
        name: format(navigation.panels.navigationLabel, { panel: navigation.panels.admin }),
      });
      await expect(nav.getByRole("link", { name: navigation.panels.classAccess })).toHaveAttribute(
        "href",
        new RegExp(`${PATH}$`),
      );
      if (isMobile(page)) await page.keyboard.press("Escape");
      await expect(
        page.getByRole("heading", { name: classAccess.account.noneSelectedTitle }),
      ).toBeVisible();
      expect(errors).toEqual([]);
    });
  }

  test("an AcademicAdmin, even with every permission it may hold, gets the 404 page and fetches nothing", async ({
    page,
  }) => {
    const world = newWorld();
    await setRolePermissions(world, "AcademicAdmin", [
      "users.read",
      "academic.manage",
      "academic.publish",
    ]);
    const { user } = await signInAs(page.context(), "AcademicAdmin", { language: "en", world });
    await page.goto(PATH);

    await expect(page.getByRole("heading", { level: 1 })).toHaveText(
      catalogs.en.common.notFound.title,
    );
    await expect(
      page.getByRole("link", { name: catalogs.en.navigation.panels.classAccess }),
    ).toHaveCount(0);
    const browserCalls = (await requestsOf(user.id)).filter(
      (entry) => entry.source === "browser" && entry.path.startsWith("/api/v1/users"),
    );
    expect(browserCalls).toEqual([]);
  });
});

// ---- Search and pagination ---------------------------------------------------------------------------

test("search, role filter and pagination use the API's list", async ({ page }) => {
  const { world } = await openAsSuperAdmin(page, "en");
  const { picker, roles } = catalogs.en.classAccess;
  const prefix = uniqueName("Paged");
  for (let index = 0; index < 21; index++) {
    await createUser({
      role: "Marketing",
      world,
      fullName: `${prefix} ${index}`,
      preferredLanguage: "en",
    });
  }
  const student = await target(world, "Student");

  await page.getByLabel(picker.roleLabel).selectOption({ label: roles.Marketing });
  const list = page.getByRole("list", { name: picker.resultsLabel });
  await expect(list.getByRole("listitem")).toHaveCount(20);
  const pages = page.getByRole("navigation", { name: picker.pagination });
  await pages.getByRole("button", { name: picker.next }).click();
  await expect(list.getByRole("listitem")).toHaveCount(1);
  await expect(pages.getByRole("button", { name: picker.next })).toBeDisabled();

  // The search is applied on submit; a Student is listed only under its role.
  await page.getByRole("searchbox", { name: picker.searchLabel }).fill(student.fullName);
  await page.getByRole("button", { name: picker.search, exact: true }).click();
  await expect(page.getByRole("heading", { name: picker.emptyTitle })).toBeVisible();
  await page.getByLabel(picker.roleLabel).selectOption({ label: roles.Student });
  await expect(list.getByRole("listitem")).toHaveCount(1);

  // Longer than the API allows: refused before any request.
  await page.getByRole("searchbox", { name: picker.searchLabel }).fill("x".repeat(101));
  await page.getByRole("button", { name: picker.search, exact: true }).click();
  await expect(
    page.getByText(picker.searchTooLong.replace("{max, number, integer}", "100")),
  ).toBeVisible();
});

// ---- Staff assignments --------------------------------------------------------------------------------

test("staff: additions save at once; removals and clearing ask first; Discard restores the server state", async ({
  page,
}) => {
  const { world, user: admin } = await openAsSuperAdmin(page, "en");
  const staff = await target(world, "AcademicAdmin");
  const { editor, access } = catalogs.en.classAccess;
  await choose(page, "en", "AcademicAdmin", staff.fullName);

  // Additions: no confirmation.
  await box(page, "en", 6).check();
  await box(page, "en", 9).check();
  await save(page, "en").click();
  await expectSaved(page, "en");
  await expect(dialog(page)).toHaveCount(0);
  expect((await classAccessIn(world, staff.id)).classIds).toEqual([CLASS(6), CLASS(9)]);
  await expect(page.getByRole("term").filter({ hasText: access.storedStaff })).toBeVisible();

  // Discard: back to the server state, nothing sent.
  await box(page, "en", 7).check();
  await page.getByRole("button", { name: editor.reset }).click();
  await expect(box(page, "en", 7)).not.toBeChecked();

  // A replacement removes Class 6: confirm, then cancel changes nothing.
  await box(page, "en", 6).uncheck();
  await box(page, "en", 7).check();
  await save(page, "en").click();
  await expect(dialog(page).getByRole("heading", { name: editor.confirmStaffTitle })).toBeVisible();
  await expect(dialog(page)).toContainText(classLabel("en", 6));
  await dialog(page).getByRole("button", { name: editor.cancel }).click();
  expect((await classAccessIn(world, staff.id)).classIds).toEqual([CLASS(6), CLASS(9)]);
  await expect(box(page, "en", 7)).toBeChecked(); // the selection is kept

  await save(page, "en").click();
  await dialog(page).getByRole("button", { name: editor.confirmStaff }).click();
  await expectSaved(page, "en");
  expect((await classAccessIn(world, staff.id)).classIds).toEqual([CLASS(7), CLASS(9)]);

  // Clear all: a removal, so it asks; afterwards nothing is stored.
  await page.getByRole("button", { name: editor.clearAll }).click();
  await save(page, "en").click();
  await dialog(page).getByRole("button", { name: editor.confirmStaff }).click();
  await expectSaved(page, "en");
  expect((await classAccessIn(world, staff.id)).classIds).toEqual([]);
  expect(await classAccessPuts(admin.id, staff.id)).toBe(3); // the cancelled dialog sent nothing
});

// ---- Students --------------------------------------------------------------------------------------------

test("Student: approved, declared and primary class are separate; revoking the primary class says so and clears it (bn)", async ({
  page,
}) => {
  const { world } = await openAsSuperAdmin(page, "bn");
  const student = await target(world, "Student");
  await setClassAccess(world, student.id, {
    approved: [CLASS(7), CLASS(9)],
    revoked: [CLASS(8)],
    declared: CLASS(6),
    primary: CLASS(9),
  });
  const { editor, access } = catalogs.bn.classAccess;
  await choose(page, "bn", "Student", student.fullName);

  const studentBox = page.getByRole("region", { name: access.studentTitle });
  await expect(studentBox.getByText(access.declaredHint)).toBeVisible();
  await expect(studentBox).toContainText(classLabel("bn", 6));
  await expect(studentBox).toContainText(classLabel("bn", 9));
  await expect(box(page, "bn", 7)).toBeChecked();
  await expect(box(page, "bn", 8)).not.toBeChecked(); // revoked rows are not approved
  await expect(box(page, "bn", 6)).not.toBeChecked(); // the declared class grants nothing

  await box(page, "bn", 9).uncheck();
  await save(page, "bn").click();
  await expect(
    dialog(page).getByRole("heading", { name: editor.confirmStudentTitle }),
  ).toBeVisible();
  await expect(dialog(page)).toContainText(editor.confirmPrimaryCleared);
  await dialog(page).getByRole("button", { name: editor.confirmStudent }).click();
  await expectSaved(page, "bn");

  const stored = await classAccessIn(world, student.id);
  expect(stored.classIds).toEqual([CLASS(7)]);
  expect(stored.student).toEqual({ declaredClassId: CLASS(6), primaryClassId: null });
  await expect(studentBox).toContainText(access.notSet);

  // Approving again: an addition, so no dialog; the primary class is not restored.
  await box(page, "bn", 9).check();
  await save(page, "bn").click();
  await expectSaved(page, "bn");
  expect((await classAccessIn(world, student.id)).classIds).toEqual([CLASS(7), CLASS(9)]);
});

// ---- Stored versus effective (D-D, D-2) ------------------------------------------------------------------

for (const [state, note] of [
  [{ status: "Suspended" as const }, "suspended"],
  [{ status: "Blocked" as const }, "blocked"],
  [{ status: "Disabled" as const }, "disabled"],
] as const) {
  test(`a ${state.status} account keeps its stored classes but has no effective access`, async ({
    page,
  }) => {
    const { world } = await openAsSuperAdmin(page, "en");
    const staff = await target(world, "Marketing", state);
    await setClassAccess(world, staff.id, { classIds: [CLASS(6)] });
    const { access, account } = catalogs.en.classAccess;
    await choose(page, "en", "Marketing", staff.fullName);

    await expect(page.getByText(account.notes[note])).toBeVisible();
    await expect(page.getByText(access.noEffectiveTitle)).toBeVisible();
    await expect(box(page, "en", 6)).toBeChecked();
    const effective = page.getByRole("definition").filter({ hasText: access.effectiveHint });
    await expect(effective).toContainText(access.none);
  });
}

test("an unverified Student and a pending invitation are explained; an ended suspension is usable again", async ({
  page,
}) => {
  const { world } = await openAsSuperAdmin(page, "en");
  const { access, account } = catalogs.en.classAccess;

  const unverified = await target(world, "Student", { emailConfirmed: false });
  await setClassAccess(world, unverified.id, { approved: [CLASS(7)] });
  await choose(page, "en", "Student", unverified.fullName);
  await expect(page.getByText(account.notes.emailUnconfirmed)).toBeVisible();
  await expect(page.getByText(access.noEffectiveTitle)).toBeVisible();

  // Assigning a class does not activate an account: still no effective access afterwards.
  await box(page, "en", 8).check();
  await save(page, "en").click();
  await expectSaved(page, "en");
  await expect(page.getByText(access.noEffectiveTitle)).toBeVisible();
  expect((await classAccessIn(world, unverified.id)).effectiveClassIds).toEqual([]);

  const invited = await target(world, "AcademicAdmin", { invited: true });
  await setClassAccess(world, invited.id, { classIds: [CLASS(9)] });
  await choose(page, "en", "AcademicAdmin", invited.fullName);
  await expect(page.getByText(account.notes.invitationPending)).toBeVisible();

  const ended = await target(world, "AcademicAdmin");
  await setUserState(ended.id, { status: "Suspended", suspendedUntil: "2026-01-01T00:00:00Z" });
  await setClassAccess(world, ended.id, { classIds: [CLASS(10)] });
  await choose(page, "en", "AcademicAdmin", ended.fullName);
  await expect(
    page.getByText(account.notes.suspensionEnded.split("{until}")[0]!.trim()),
  ).toBeVisible();
  await expect(page.getByText(access.noEffectiveTitle)).toHaveCount(0);
});

// ---- Accounts that cannot sign in now: never "can use now" (review follow-ups M1, L1) --------------

/** The term (label) and definition (classes) of the effective-classes entry. */
const effectiveEntry = (page: Page) =>
  page.getByRole("definition").filter({ hasText: catalogs.en.classAccess.access.effectiveHint });

for (const [name, state, expected] of [
  ["a pending invitation", { invited: true }, "effectiveAfterSignIn"],
  [
    "a running sign-in lockout",
    { lockedOutUntil: "2099-01-01T00:00:00Z" },
    "effectiveAfterLockout",
  ],
  [
    "a pending invitation and a running lockout",
    { invited: true, lockedOutUntil: "2099-01-01T00:00:00Z" },
    "effectiveAfterInvitationAndLockout",
  ],
  ["a lockout that has ended", { lockedOutUntil: "2026-01-01T00:00:00Z" }, "effective"],
] as const) {
  test(`staff with ${name}: the server's effective classes, labelled accurately`, async ({
    page,
  }) => {
    const { world } = await openAsSuperAdmin(page, "en");
    const staff = await target(world, "Marketing", { invited: "invited" in state });
    if ("lockedOutUntil" in state)
      await setUserState(staff.id, { lockedOutUntil: state.lockedOutUntil });
    await setClassAccess(world, staff.id, { classIds: [CLASS(9)] });
    const { access, account } = catalogs.en.classAccess;
    await choose(page, "en", "Marketing", staff.fullName);

    // The effective classes stay the server's answer (Class 9), unchanged by the wording.
    expect((await classAccessIn(world, staff.id)).effectiveClassIds).toEqual([CLASS(9)]);
    await expect(effectiveEntry(page)).toContainText(classLabel("en", 9));
    await expect(page.getByRole("term").filter({ hasText: access[expected] })).toHaveText(
      access[expected],
    );
    if (expected !== "effective") {
      await expect(page.getByRole("term").filter({ hasText: access.effective })).toHaveCount(0);
    }
    const lockoutNote = page.getByText(account.notes.lockedOut.split("{until}")[0]!.trim());
    await expect(lockoutNote).toHaveCount(expected.includes("Lockout") ? 1 : 0);
    await expect(page.getByText(account.notes.invitationPending)).toHaveCount(
      "invited" in state ? 1 : 0,
    );
  });
}

// ---- Errors, uncertain outcomes, unsaved edits ------------------------------------------------------------

test("a refusal shows the API's message and keeps the selection; an unanswered save is uncertain", async ({
  page,
}) => {
  const errors = trackBrowserErrors(page, { allowFailedResources: true });
  const { world } = await openAsSuperAdmin(page, "en");
  const staff = await target(world, "AcademicAdmin");
  const { editor } = catalogs.en.classAccess;
  await choose(page, "en", "AcademicAdmin", staff.fullName);
  const path = `/api/v1/users/${staff.id}/class-access`;

  await injectFault(world, {
    method: "PUT",
    path,
    action: "respond",
    status: 422,
    code: "identity.class_access.role_not_eligible",
  });
  await box(page, "en", 6).check();
  await save(page, "en").click();
  await expect(page.getByRole("alert").filter({ hasText: editor.errorTitle })).toContainText(
    "identity.class_access.role_not_eligible",
  );
  await expect(box(page, "en", 6)).toBeChecked();

  // A server error: the outcome is uncertain, and the reloaded server state (nothing) decides.
  await injectFault(world, { method: "PUT", path, action: "respond", status: 500 });
  await save(page, "en").click();
  await expect(page.getByRole("alert").filter({ hasText: editor.uncertainTitle })).toBeVisible();
  expect((await classAccessIn(world, staff.id)).classIds).toEqual([]);
  await expect(box(page, "en", 6)).toBeChecked(); // the selection is kept for a retry

  // Committed but the answer was lost: the reload shows the attempt stored, so it counts as saved.
  await injectFault(world, { method: "PUT", path, action: "commit-drop" });
  await save(page, "en").click();
  await expectSaved(page, "en");
  expect((await classAccessIn(world, staff.id)).classIds).toEqual([CLASS(6)]);
  expect(errors.filter((error) => !error.startsWith("Failed to load resource"))).toEqual([]);
});

test("a first load that fails shows an error with a retry; a malformed answer is never editable", async ({
  page,
}) => {
  const { world } = await openAsSuperAdmin(page, "en");
  const staff = await target(world, "AcademicAdmin");
  const { account } = catalogs.en.classAccess;
  await injectFault(world, {
    method: "GET",
    path: `/api/v1/users/${staff.id}/class-access`,
    action: "invalid",
  });

  await choose(page, "en", "AcademicAdmin", staff.fullName).catch(() => undefined);
  await expect(page.getByRole("heading", { name: account.loadErrorTitle })).toBeVisible();
  await expect(page.getByRole("checkbox")).toHaveCount(0);
  await page.getByRole("button", { name: catalogs.en.common.actions.tryAgain }).click();
  await expect(box(page, "en", 6)).toBeVisible();
});

test("unsaved edits are protected on leaving; without edits nothing asks", async ({
  browser,
  baseURL,
}) => {
  for (const edit of [true, false]) {
    const context = await browser.newContext({ baseURL });
    const page = await context.newPage();
    const { world } = await openAsSuperAdmin(page, "en");
    const staff = await target(world, "AcademicAdmin");
    await choose(page, "en", "AcademicAdmin", staff.fullName);
    if (edit) await box(page, "en", 6).check();
    else await box(page, "en", 6).focus();

    const opened = new Promise<string | undefined>((resolve) => {
      page.once("dialog", (shown) => {
        resolve(shown.type());
        void shown.accept();
      });
      page.once("close", () => resolve(undefined));
    });
    await page.close({ runBeforeUnload: true });
    expect(await opened, edit ? "with unsaved edits" : "without edits").toBe(
      edit ? "beforeunload" : undefined,
    );
    await context.close();
  }
});

test("a change made elsewhere is adopted without edits, and warned about with edits", async ({
  page,
}) => {
  await page.clock.install();
  const { world } = await openAsSuperAdmin(page, "en");
  const staff = await target(world, "AcademicAdmin");
  const { editor } = catalogs.en.classAccess;
  await choose(page, "en", "AcademicAdmin", staff.fullName);

  const refetch = async () => {
    await page.clock.fastForward("00:31");
    await page.evaluate(() =>
      document.dispatchEvent(new Event("visibilitychange", { bubbles: true })),
    );
  };

  await setClassAccess(world, staff.id, { classIds: [CLASS(5)] });
  await refetch();
  await expect(box(page, "en", 5)).toBeChecked(); // adopted silently

  await box(page, "en", 6).check(); // an unsaved edit
  await setClassAccess(world, staff.id, { classIds: [CLASS(12)] });
  await refetch();
  await expect(
    page.getByRole("note").filter({ hasText: editor.changedElsewhereTitle }),
  ).toBeVisible();
  await expect(box(page, "en", 6)).toBeChecked();
  await expect(box(page, "en", 12)).not.toBeChecked();
});
