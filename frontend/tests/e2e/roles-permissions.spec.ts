import {
  expect,
  request as playwrightRequest,
  test,
  type Locator,
  type Page,
} from "@playwright/test";

import {
  catalogs,
  format,
  isMobile,
  LOCALES,
  trackBrowserErrors,
  type Locale,
} from "./support/i18n";
import { collectPageTexts, escapeRegExp, leftoversFor } from "./support/page-texts";
import {
  browserRequests,
  card,
  CATALOG,
  grantable,
  expectCardsLoaded,
  CATALOG_IN_PAGE_ORDER,
  GROUPS,
  label,
  NOT_EFFECTIVE_YET,
  openAsSuperAdmin,
  ROLE_IDS,
  ROLES_PATH,
} from "./support/roles";
import {
  createSession,
  createUser,
  injectFault,
  newWorld,
  requestsOf,
  rolePermissionsIn,
  setRolePermissions,
  signInAs,
  STUB_API_URL,
  type Role,
} from "./support/stub";

/**
 * Admin › Roles & Permissions (S2.2b, read-only) against the TEST-ONLY stub API, which mirrors the
 * S2.1c contract. Every test uses its own stub world (role mappings and faults), so parallel
 * desktop and mobile runs never interfere. Not a backend integration test.
 */

const PATH = ROLES_PATH;

/** The panel navigation that is visible now: the sidebar, or the drawer on small screens. */
async function panelNavigation(page: Page, locale: Locale) {
  const { navigation } = catalogs[locale];
  if (isMobile(page)) {
    await page.getByRole("button", { name: navigation.panels.openNavigation }).click();
  }
  return page.getByRole("navigation", {
    name: format(navigation.panels.navigationLabel, { panel: navigation.panels.admin }),
  });
}

const browserReads = (userId: string, path: string) => browserRequests(userId, "GET", path);

// ---- Access and navigation (V-01 to V-09) ------------------------------------------------------

test.describe("access", () => {
  for (const locale of LOCALES) {
    test(`SuperAdmin sees the menu item and the page (${locale})`, async ({ page }) => {
      const errors = trackBrowserErrors(page);
      const { roles, navigation } = catalogs[locale];
      await openAsSuperAdmin(page, locale);

      await expect(page.getByRole("heading", { level: 1 })).toHaveText(roles.page.title);
      await expect(page).toHaveTitle(new RegExp(`^${escapeRegExp(roles.page.metaTitle)} · `));
      await expect(page.locator('meta[name="robots"]')).toHaveAttribute("content", /noindex/);
      await expectCardsLoaded(page, locale);

      const nav = await panelNavigation(page, locale);
      const link = nav.getByRole("link", { name: navigation.panels.roles });
      await expect(link).toHaveAttribute("href", PATH);
      await expect(link).toHaveAttribute("aria-current", "page");
      expect(errors).toEqual([]);
    });
  }

  test("AcademicAdmin sees no menu item, in the sidebar or the drawer", async ({ page }) => {
    await signInAs(page.context(), "AcademicAdmin", { language: "en" });
    await page.goto("/admin");
    const nav = await panelNavigation(page, "en");
    await expect(
      nav.getByRole("link", { name: catalogs.en.navigation.panels.dashboard }),
    ).toBeVisible();
    await expect(nav.getByRole("link", { name: catalogs.en.navigation.panels.roles })).toHaveCount(
      0,
    );
    await expect(page.getByRole("link", { name: catalogs.en.navigation.panels.roles })).toHaveCount(
      0,
    );
  });

  for (const locale of LOCALES) {
    test(`AcademicAdmin gets the localized 404 page and nothing is fetched (${locale})`, async ({
      page,
    }) => {
      const { common, roles } = catalogs[locale];
      const { user } = await signInAs(page.context(), "AcademicAdmin", { language: locale });

      await page.goto(PATH);

      await expect(page.getByRole("heading", { level: 1 })).toHaveText(common.notFound.title);
      await expect(page).not.toHaveTitle(new RegExp(escapeRegExp(roles.page.metaTitle)));
      await expect(page.getByRole("checkbox")).toHaveCount(0);
      await expect(page.getByText(roles.page.description)).toHaveCount(0);
      const log = await requestsOf(user.id);
      expect(log.some((entry) => entry.path === "/api/v1/roles")).toBe(false);
      expect(log.some((entry) => entry.path === "/api/v1/permissions")).toBe(false);
    });
  }

  for (const [role, home] of [
    ["Student", "/student"],
    ["Marketing", "/marketing"],
  ] as const) {
    test(`${role} is sent to their own panel`, async ({ page }) => {
      const { user } = await signInAs(page.context(), role, { language: "en" });
      await page.goto(PATH);
      await expect(page).toHaveURL(new RegExp(`${home}$`));
      expect((await requestsOf(user.id)).some((entry) => entry.path === "/api/v1/roles")).toBe(
        false,
      );
    });
  }

  test("without a session the request is redirected to the login page", async ({ request }) => {
    const response = await request.get(PATH, {
      maxRedirects: 0,
      headers: { Cookie: "lp_locale=en" },
    });
    expect(response.status()).toBe(307);
    expect(response.headers()["location"]).toMatch(/^\/en\/login\?returnTo=%2Fadmin%2Froles/);
  });

  test("V-09: HTTP status of the denied page (recorded) and of the allowed page", async ({
    request,
  }) => {
    const statusFor = async (role: Role) => {
      const user = await createUser({ role, preferredLanguage: "en" });
      const session = await createSession(user.id);
      return request.get(PATH, {
        maxRedirects: 0,
        headers: { Cookie: `lp_at=${session.accessToken}; lp_locale=en` },
      });
    };

    const denied = await statusFor("AcademicAdmin");
    test.info().annotations.push({
      type: "V-09 AcademicAdmin /admin/roles status",
      description: String(denied.status()),
    });
    console.log(`V-09: AcademicAdmin GET ${PATH} -> HTTP ${denied.status()}`);
    expect([200, 404]).toContain(denied.status());
    const deniedHtml = await denied.text();
    expect(deniedHtml).toMatch(/<meta name="robots" content="noindex[,"]/);
    expect(deniedHtml).toContain(catalogs.en.common.notFound.title);

    const allowed = await statusFor("SuperAdmin");
    expect(allowed.status()).toBe(200);
    expect(await allowed.text()).toMatch(/<meta name="robots" content="noindex[,"]/);
  });
});

// ---- Presentation (V-10 to V-14) ---------------------------------------------------------------

test.describe("presentation", () => {
  for (const locale of LOCALES) {
    test(`cards show exactly the stored permissions, in catalog order and groups (${locale})`, async ({
      page,
    }) => {
      const world = newWorld();
      await setRolePermissions(world, "AcademicAdmin", ["users.read", "academic.manage"]);
      await setRolePermissions(world, "Marketing", ["marketing.manage"]);
      await openAsSuperAdmin(page, locale, world);
      const { roles } = catalogs[locale];

      const held: Record<"AcademicAdmin" | "Marketing", string[]> = {
        AcademicAdmin: ["users.read", "academic.manage"],
        Marketing: ["marketing.manage"],
      };
      for (const role of ["AcademicAdmin", "Marketing"] as const) {
        const region = card(page, locale, role);
        const boxes = region.getByRole("checkbox");
        await expect(boxes).toHaveCount(CATALOG.length);
        await expect(boxes).toHaveText(CATALOG.map(() => ""));
        expect(await accessibleNames(boxes)).toEqual(
          CATALOG_IN_PAGE_ORDER.map(([code]) => label(locale, code)),
        );
        for (const [code] of CATALOG) {
          const box = region.getByRole("checkbox", { name: label(locale, code), exact: true });
          // S2.2c, OB-59: only permissions delegable to this role can be toggled; SuperAdmin-only
          // ones and those reserved for the other role stay disabled.
          if (grantable(code, role)) await expect(box).toBeEnabled();
          else await expect(box).toBeDisabled();
          if (held[role].includes(code)) await expect(box).toBeChecked();
          else await expect(box).not.toBeChecked();
        }
        for (const group of GROUPS) {
          await expect(
            region.getByRole("group", { name: roles.groups[group], exact: true }),
          ).toHaveCount(1);
        }
        await expect(region.locator('code[translate="no"][lang="en"]')).toHaveText(
          CATALOG_IN_PAGE_ORDER.map(([code]) => code),
        );
        await expect(region.getByText(roles.card.editableExplanation)).toBeVisible();
        await expect(region.getByRole("button", { name: roles.form.save })).toBeDisabled();
        await expect(region.getByText(roles.form.noChanges)).toBeVisible();
      }
    });
  }

  test("SuperAdmin: every permission checked and read-only, with the explanation", async ({
    page,
  }) => {
    await openAsSuperAdmin(page, "en");
    const { roles } = catalogs.en;
    const region = card(page, "en", "SuperAdmin");
    const boxes = region.getByRole("checkbox");
    await expect(boxes).toHaveCount(CATALOG.length);
    for (const box of await boxes.all()) {
      await expect(box).toBeChecked();
      await expect(box).toBeDisabled();
    }
    await expect(region.getByText(roles.card.superAdminExplanation)).toBeVisible();
    await expect(region.getByText(roles.card.readOnly, { exact: true })).toBeVisible();
    await expect(region.getByText(roles.badges.superAdminOnly, { exact: true })).toHaveCount(0);
    await expect(region.getByText(roles.badges.notEffectiveYet, { exact: true })).toHaveCount(0);
  });

  test("Student: the explanation only, no permission list", async ({ page }) => {
    await openAsSuperAdmin(page, "en");
    const { roles } = catalogs.en;
    const region = card(page, "en", "Student");
    await expect(region.getByText(roles.card.studentExplanation)).toBeVisible();
    await expect(region.getByText(roles.card.readOnly, { exact: true })).toBeVisible();
    await expect(region.getByRole("checkbox")).toHaveCount(0);
    await expect(region.getByRole("group")).toHaveCount(0);
  });

  for (const locale of LOCALES) {
    test(`SuperAdmin-only and "not effective yet" are marked and explained (${locale})`, async ({
      page,
    }) => {
      await openAsSuperAdmin(page, locale);
      const { roles } = catalogs[locale];
      for (const role of ["AcademicAdmin", "Marketing"] as const) {
        const region = card(page, locale, role);
        // Every SuperAdmin-only catalog entry (6 since S4.1b added users.manage-class-access).
        await expect(region.getByText(roles.badges.superAdminOnly, { exact: true })).toHaveCount(
          CATALOG.filter(([, , delegable]) => !delegable).length,
        );
        await expect(region.getByText(roles.badges.notEffectiveYet, { exact: true })).toHaveCount(
          NOT_EFFECTIVE_YET.filter((code) => grantable(code, role)).length,
        );
        // OB-59: delegable, but reserved for the other role (AcademicAdmin: marketing.manage;
        // Marketing: the users, academic and content permissions, C.2 content.preview, L5 quiz.manage and the two L6.1
        // exam permissions included).
        await expect(region.getByText(roles.badges.notForRole, { exact: true })).toHaveCount(
          role === "AcademicAdmin" ? 1 : 11,
        );
        for (const [code, , delegable] of CATALOG) {
          const box = region.getByRole("checkbox", { name: label(locale, code), exact: true });
          const description = await box.evaluate(
            (element) =>
              document.getElementById(element.getAttribute("aria-describedby") ?? "")
                ?.textContent ?? "",
          );
          expect(description.includes(roles.explanations.superAdminOnly), code).toBe(!delegable);
          expect(description.includes(roles.explanations.notForRole), code).toBe(
            delegable && !grantable(code, role),
          );
          expect(description.includes(roles.explanations.notEffectiveYet), code).toBe(
            grantable(code, role) && NOT_EFFECTIVE_YET.includes(code),
          );
        }
      }
    });
  }
});

/** The accessible name of each checkbox, through its `<label for>`. */
function accessibleNames(boxes: Locator) {
  return boxes.evaluateAll((elements) =>
    elements.map(
      (element) => document.querySelector(`label[for="${element.id}"]`)?.textContent?.trim() ?? "",
    ),
  );
}

// ---- States (V-15 to V-18, V-21) ---------------------------------------------------------------

test.describe("loading, error and empty states", () => {
  test("a server error shows the error state; retry loads the page", async ({ page }) => {
    const world = newWorld();
    // The first load and its two automatic retries (query defaults) fail.
    await injectFault(world, {
      method: "GET",
      path: "/api/v1/roles",
      action: "respond",
      status: 500,
      times: 3,
    });
    await openAsSuperAdmin(page, "en", world);
    const { roles, common } = catalogs.en;

    const alert = page.getByRole("alert").filter({ hasText: roles.states.loadErrorTitle });
    await expect(alert).toBeVisible({ timeout: 15_000 });
    await expect(alert).toContainText(common.apiErrors.server_error);
    await expect(page.getByRole("checkbox")).toHaveCount(0);

    await alert.getByRole("button", { name: common.actions.tryAgain }).click();
    await expectCardsLoaded(page, "en");
  });

  test("a network failure shows the network message", async ({ page }) => {
    const world = newWorld();
    // Chromium itself re-sends an idempotent request once when a reused connection is reset, so
    // every attempt may consume two faults: enough for all of them (the query's two retries included).
    await injectFault(world, {
      method: "GET",
      path: "/api/v1/permissions",
      action: "drop",
      times: 20,
    });
    await openAsSuperAdmin(page, "bn", world);
    const { roles, common } = catalogs.bn;
    const alert = page.getByRole("alert").filter({ hasText: roles.states.loadErrorTitle });
    await expect(alert).toBeVisible({ timeout: 15_000 });
    await expect(alert).toContainText(common.apiErrors.client_network_error);
    await expect(page.getByRole("checkbox")).toHaveCount(0);
  });

  test("while loading, an announced skeleton is shown", async ({ page }) => {
    const world = newWorld();
    await injectFault(world, {
      method: "GET",
      path: "/api/v1/roles",
      action: "delay",
      delayMs: 2_500,
    });
    await openAsSuperAdmin(page, "en", world);
    await expect(
      page.getByRole("status").filter({ hasText: catalogs.en.roles.states.loading }),
    ).toBeVisible();
    await expectCardsLoaded(page, "en");
    await expect(
      page.getByRole("status").filter({ hasText: catalogs.en.roles.states.loading }),
    ).toHaveCount(0);
  });

  test("an empty answer shows the empty state", async ({ page }) => {
    const world = newWorld();
    await injectFault(world, {
      method: "GET",
      path: "/api/v1/roles",
      action: "respond",
      status: 200,
      body: [],
    });
    await openAsSuperAdmin(page, "en", world);
    await expect(
      page.getByRole("heading", { name: catalogs.en.roles.states.emptyTitle }),
    ).toBeVisible();
    await expect(page.getByRole("checkbox")).toHaveCount(0);
  });

  for (const [name, fault] of [
    ["a non-JSON answer", { action: "invalid" }],
    ["a role of the wrong shape", { action: "respond", status: 200, body: [{ id: "x", name: 3 }] }],
    [
      "a catalog of the wrong shape",
      {
        action: "respond",
        status: 200,
        body: [{ code: "users.read" }],
        path: "/api/v1/permissions",
      },
    ],
  ] as const) {
    test(`${name} fails safely: invalid-response error, no cards, not retried`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page, { allowFailedResources: true });
      const world = newWorld();
      const path = "path" in fault ? fault.path : "/api/v1/roles";
      await injectFault(world, { method: "GET", ...fault, path } as Parameters<
        typeof injectFault
      >[1]);
      const { user } = await openAsSuperAdmin(page, "en", world);

      const alert = page
        .getByRole("alert")
        .filter({ hasText: catalogs.en.roles.states.loadErrorTitle });
      await expect(alert).toContainText(catalogs.en.common.apiErrors.client_invalid_response);
      await expect(page.getByRole("checkbox")).toHaveCount(0);
      expect(await browserReads(user.id, path)).toBe(1);
      expect(errors).toEqual([]);
    });
  }
});

// ---- Localization, requests, isolation, accessibility, layout (V-19, V-20, V-22) ---------------

test.describe("quality", () => {
  for (const locale of LOCALES) {
    test(`no text of the other language is left on the page (${locale})`, async ({ page }) => {
      await openAsSuperAdmin(page, locale);
      await expectCardsLoaded(page, locale);
      expect(leftoversFor(locale, PATH, await collectPageTexts(page, locale))).toEqual([]);
    });
  }

  test("the page reads roles and the catalog exactly once each", async ({ page }) => {
    const { user } = await openAsSuperAdmin(page, "en");
    await expectCardsLoaded(page, "en");
    expect(await browserReads(user.id, "/api/v1/roles")).toBe(1);
    expect(await browserReads(user.id, "/api/v1/permissions")).toBe(1);
  });

  test("stub worlds are isolated: mappings and faults of one world never reach another", async ({
    browser,
    baseURL,
  }) => {
    const [first, second] = [newWorld(), newWorld()];
    await setRolePermissions(first, "AcademicAdmin", ["users.read"]);
    await injectFault(first, {
      method: "GET",
      path: "/api/v1/roles",
      action: "respond",
      status: 500,
      times: 10,
    });

    const context = await browser.newContext({ baseURL });
    const page = await context.newPage();
    await openAsSuperAdmin(page, "en", second);
    await expect(
      card(page, "en", "AcademicAdmin").getByRole("checkbox", { name: label("en", "users.read") }),
    ).not.toBeChecked();
    await context.close();

    expect(await rolePermissionsIn(first)).toEqual({
      AcademicAdmin: ["users.read"],
      Marketing: [],
    });
    expect(await rolePermissionsIn(second)).toEqual({ AcademicAdmin: [], Marketing: [] });
  });

  for (const width of [360, 768, 1280]) {
    test(`no horizontal scrolling at ${width} px`, async ({ page }) => {
      await page.setViewportSize({ width, height: 900 });
      await openAsSuperAdmin(page, "bn");
      await expectCardsLoaded(page, "bn");
      const overflow = await page.evaluate(
        () => document.documentElement.scrollWidth - document.documentElement.clientWidth,
      );
      expect(overflow).toBeLessThanOrEqual(0);
    });
  }
});

// ---- The stub's PUT mirrors the S2.1c contract (used by S2.2c) ---------------------------------

test.describe("stub contract: PUT /api/v1/roles/{id}/permissions", () => {
  test("authorization, CSRF, validation, refusals and the committed answer", async ({
    baseURL,
  }) => {
    const world = newWorld();
    const origin = new URL(baseURL ?? "http://localhost").origin;
    const api = await playwrightRequest.newContext();
    const signIn = async (role: Role) => {
      const user = await createUser({ role, preferredLanguage: "en", world });
      const session = await createSession(user.id);
      const csrf = await api.get(`${STUB_API_URL}/api/v1/auth/csrf`, {
        headers: { Cookie: `lp_at=${session.accessToken}` },
      });
      const csrfCookie = (csrf.headers()["set-cookie"] ?? "").split(";")[0];
      const { token } = (await csrf.json()) as { token: string };
      return { cookie: `lp_at=${session.accessToken}; ${csrfCookie}`, token };
    };
    const put = (
      caller: { cookie: string; token: string },
      role: Role | string,
      body: unknown,
      headers: Record<string, string> = {},
    ) =>
      api.put(`${STUB_API_URL}/api/v1/roles/${ROLE_IDS[role as Role] ?? role}/permissions`, {
        data: body,
        headers: {
          Cookie: caller.cookie,
          Origin: origin,
          "X-CSRF-TOKEN": caller.token,
          ...headers,
        },
      });
    const code = async (response: Awaited<ReturnType<typeof put>>) => [
      response.status(),
      ((await response.json()) as { code?: string }).code,
    ];

    const admin = await signIn("SuperAdmin");
    const academic = await signIn("AcademicAdmin");

    const saved = await put(admin, "AcademicAdmin", {
      permissions: ["academic.manage", "users.read"],
    });
    expect(saved.status()).toBe(200);
    expect(await saved.json()).toMatchObject({
      name: "AcademicAdmin",
      permissions: ["users.read", "academic.manage"],
    });
    expect(
      (
        await put(admin, "AcademicAdmin", { permissions: ["users.read", "academic.manage"] })
      ).status(),
    ).toBe(200);

    expect(
      await code(await put(academic, "AcademicAdmin", { permissions: ["users.read"] })),
    ).toEqual([403, "auth.forbidden"]);
    expect(
      await code(await put(admin, "Marketing", { permissions: [] }, { "X-CSRF-TOKEN": "wrong" })),
    ).toEqual([403, "auth.csrf_invalid"]);
    expect(
      await code(
        await put(admin, "Marketing", { permissions: [] }, { Origin: "https://evil.example" }),
      ),
    ).toEqual([403, "auth.origin_invalid"]);
    for (const body of [
      {},
      { permissions: ["users.read", "users.read"] },
      { permissions: ["users.unknown"] },
    ]) {
      expect(await code(await put(admin, "Marketing", body))).toEqual([400, "validation.failed"]);
    }
    expect(await code(await put(admin, crypto.randomUUID(), { permissions: [] }))).toEqual([
      404,
      "identity.role.not_found",
    ]);
    expect(await code(await put(admin, "SuperAdmin", { permissions: [] }))).toEqual([
      422,
      "identity.role.superadmin_protected",
    ]);
    expect(await code(await put(admin, "Student", { permissions: [] }))).toEqual([
      422,
      "identity.role.not_editable",
    ]);
    expect(await code(await put(admin, "Marketing", { permissions: ["audit.read"] }))).toEqual([
      422,
      "identity.role.permission_not_delegable",
    ]);
    // OB-59: delegable, but not to this role.
    for (const permissions of [
      ["academic.manage"],
      ["users.read"],
      ["marketing.manage", "academic.publish"],
    ]) {
      expect(await code(await put(admin, "Marketing", { permissions }))).toEqual([
        422,
        "identity.role.permission_not_delegable_to_role",
      ]);
    }
    expect(
      await code(await put(admin, "AcademicAdmin", { permissions: ["marketing.manage"] })),
    ).toEqual([422, "identity.role.permission_not_delegable_to_role"]);

    // Every refusal left the committed set unchanged, and only this world changed.
    expect(await rolePermissionsIn(world)).toEqual({
      AcademicAdmin: ["users.read", "academic.manage"],
      Marketing: [],
    });
    await api.dispose();
  });
});
