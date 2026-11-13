import { expect, test, type Page } from "@playwright/test";

import { catalogs, LOCALES, trackBrowserErrors } from "./support/i18n";
import {
  createSession,
  createUser,
  HOME,
  isSessionRevoked,
  requestsOf,
  revokeSession,
  sessionCookies,
  signInAs,
  type Role,
} from "./support/stub";
import { nextCode } from "./support/totp";

/**
 * Sign-in, silent session resume, panel guards, the user menu and sign-out (S1.7b), in both
 * languages, against the TEST-ONLY stub API (support/stub-api.mjs). The stub logs every request it
 * receives, including the Next.js server's own `GET /api/v1/me` (source "server").
 */

const REFRESH = "/api/v1/auth/refresh";

async function fillLogin(page: Page, locale: "bn" | "en", email: string, password: string) {
  const { auth } = catalogs[locale];
  const form = page.getByRole("form", { name: auth.login.formLabel });
  await form.getByLabel(auth.fields.email).fill(email);
  await form.getByLabel(auth.fields.password).fill(password);
  await form.getByRole("button", { name: auth.login.submit }).click();
  return form;
}

async function openUserMenu(page: Page, locale: "bn" | "en") {
  await page
    .getByRole("button", { name: new RegExp(catalogs[locale].auth.userMenu.label) })
    .click();
  return page.getByRole("menu");
}

/** No authentication material in any script-readable place. */
async function expectNoTokensInBrowser(page: Page, tokens: string[] = []) {
  const state = await page.evaluate(() => ({
    local: Object.keys(localStorage).length,
    session: Object.keys(sessionStorage).length,
    cookies: document.cookie,
    url: location.href,
  }));
  expect(state.local, "localStorage").toBe(0);
  expect(state.session, "sessionStorage").toBe(0);
  expect(state.cookies).not.toMatch(/lp_at|lp_rt|lp_csrf/);
  const html = await page.content();
  for (const token of tokens) {
    expect(state.url).not.toContain(token);
    expect(html, "page HTML and RSC payload").not.toContain(token);
  }
}

for (const locale of LOCALES) {
  const { auth } = catalogs[locale];

  test.describe(`${locale}: login form`, () => {
    test("validates email and password before any request", async ({ page }) => {
      const errors = trackBrowserErrors(page);
      const apiCalls: string[] = [];
      page.on("request", (request) => {
        if (request.url().includes("/api/v1/auth/login")) apiCalls.push(request.url());
      });
      await page.goto(`/${locale}/login`);
      const form = page.getByRole("form", { name: auth.login.formLabel });

      await form.getByRole("button", { name: auth.login.submit }).click();
      await expect(form.getByText(auth.validation.emailRequired)).toBeVisible();
      await expect(form.getByText(auth.validation.passwordRequired)).toBeVisible();
      await expect(form.getByLabel(auth.fields.email)).toHaveAttribute("aria-invalid", "true");

      await form.getByLabel(auth.fields.email).fill("not-an-email");
      await form.getByLabel(auth.fields.password).fill("x");
      await form.getByRole("button", { name: auth.login.submit }).click();
      await expect(form.getByText(auth.validation.emailInvalid)).toBeVisible();
      await expect(form.getByText(auth.validation.passwordRequired)).toHaveCount(0);

      expect(apiCalls).toEqual([]);
      // No remember-me option any more (decision D-10).
      await expect(page.getByRole("checkbox")).toHaveCount(0);
      expect(errors).toEqual([]);
    });

    test("one generic message for a wrong password and an unknown email", async ({ page }) => {
      const user = await createUser({ role: "Student", preferredLanguage: locale });
      await page.goto(`/${locale}/login`);

      for (const [email, password] of [
        [user.email, "wrong-password"],
        ["nobody@example.test", user.password],
      ]) {
        const form = await fillLogin(page, locale, email!, password!);
        const alert = page.locator('[data-slot="alert"][role="alert"]');
        await expect(alert).toContainText(auth.login.errorTitle);
        await expect(alert).toContainText(auth.errors.invalidCredentials);
        await expect(page).toHaveURL(new RegExp(`/${locale}/login$`));
        // The password is cleared after a failure; the email is kept.
        await expect(form.getByLabel(auth.fields.password)).toHaveValue("");
        await expect(form.getByLabel(auth.fields.email)).toHaveValue(email!);
      }
    });

    test("a network failure shows the shared, translated error", async ({ page }) => {
      const user = await createUser({ role: "Student" });
      await page.route("**/api/v1/auth/login", (route) => route.abort());
      await page.goto(`/${locale}/login`);
      await fillLogin(page, locale, user.email, user.password);
      await expect(page.locator('[data-slot="alert"][role="alert"]')).toContainText(
        catalogs[locale].common.apiErrors.client_network_error,
      );
    });
  });

  test(`${locale}: registration explains invitation-only accounts; no sign-up links remain`, async ({
    page,
  }) => {
    await page.goto(`/${locale}/register`);
    await expect(page.getByRole("heading", { level: 1 })).toHaveText(auth.register.title);
    await expect(page.getByText(auth.register.invitationHelp)).toBeVisible();
    await expect(page.getByRole("textbox")).toHaveCount(0);

    for (const path of [`/${locale}`, `/${locale}/login`, `/${locale}/register`]) {
      await page.goto(path);
      // Header, footer, mobile drawer and home page CTAs: no link to sign-up.
      // (The language switcher's own link to the other language's /register is not a sign-up link.)
      const signUp = page.locator(
        'header a[href*="/register"]:not([hreflang]), footer a[href*="/register"]:not([hreflang])',
      );
      await expect(signUp, path).toHaveCount(0);
      // The former sign-up labels ("Create account" / its Bangla text) are gone everywhere.
      await expect(page.getByRole("link", { name: /Create account|অ্যাকাউন্ট খুলুন/ })).toHaveCount(
        0,
      );
    }
    // Only the login page explains it, with a "learn more" link.
    await page.goto(`/${locale}/login`);
    await expect(page.getByRole("link", { name: auth.login.learnMore })).toHaveAttribute(
      "href",
      `/${locale}/register`,
    );
  });
}

test.describe("sign-in", () => {
  for (const role of ["Student", "AcademicAdmin", "SuperAdmin", "Marketing"] satisfies Role[]) {
    test(`${role} lands on their own panel, with the user menu`, async ({ page, context }) => {
      const errors = trackBrowserErrors(page);
      const user = await createUser({
        role,
        preferredLanguage: "bn",
        fullName: `পরীক্ষা ${role}`,
        twoFactor: role === "SuperAdmin",
      });
      await page.goto("/bn/login");
      await fillLogin(page, "bn", user.email, user.password);
      if (role === "SuperAdmin") {
        // S2.5: a SuperAdmin's password alone signs nobody in; the second step completes it
        // (two-factor.spec.ts covers that step in depth).
        const { twoFactor } = catalogs.bn.auth;
        const step = page.getByRole("form", { name: twoFactor.formLabelCode });
        await step
          .getByLabel(twoFactor.verify.codeLabel)
          .fill(await nextCode(user.twoFactor.secret!));
        await step.getByRole("button", { name: twoFactor.verify.submit }).click();
      }

      await expect(page).toHaveURL(new RegExp(`${HOME[role]}$`));
      await expect(page.locator("html")).toHaveAttribute("lang", "bn");
      await expect(page.getByTestId("user-menu-trigger")).toBeVisible();
      const access = (await context.cookies()).find((c) => c.name === "lp_at");
      expect(access).toMatchObject({ httpOnly: true, sameSite: "Lax" });
      await expectNoTokensInBrowser(page, [access!.value]);
      expect(errors).toEqual([]);
    });
  }

  test("a safe returnTo is honoured; the query string is kept", async ({ page }) => {
    const user = await createUser({ role: "Student", preferredLanguage: "en" });
    await page.goto(`/en/login?returnTo=${encodeURIComponent("/student?tab=2")}&resume=0`);
    await fillLogin(page, "en", user.email, user.password);
    await expect(page).toHaveURL(/\/student\?tab=2$/);
  });

  for (const unsafe of [
    "//evil.example/student",
    "https://evil.example/student",
    "/\\evil.example",
    "javascript:alert(1)",
    "/en/login",
    "/dev/health",
    "/admin", // valid path, but not this role's panel
  ]) {
    test(`an unsafe or foreign returnTo (${unsafe}) falls back to the role's home`, async ({
      page,
    }) => {
      const user = await createUser({ role: "Student", preferredLanguage: "en" });
      await page.goto(`/en/login?returnTo=${encodeURIComponent(unsafe)}&resume=0`);
      await fillLogin(page, "en", user.email, user.password);
      await expect(page).toHaveURL(/^http:\/\/localhost:\d+\/student$/);
    });
  }

  test("the user's preferred language applies after sign-in", async ({ page, context }) => {
    const user = await createUser({ role: "Student", preferredLanguage: "en", fullName: "Ada" });
    await page.goto("/bn/login");
    await fillLogin(page, "bn", user.email, user.password);

    await expect(page).toHaveURL(/\/student$/);
    await expect(page.locator("html")).toHaveAttribute("lang", "en");
    const localeCookie = (await context.cookies()).find((c) => c.name === "lp_locale");
    expect(localeCookie?.value).toBe("en");
  });
});

test.describe("silent session resume", () => {
  test("an expired access cookie with a valid session returns straight to the panel", async ({
    page,
    context,
  }) => {
    const user = await createUser({ role: "Marketing", preferredLanguage: "en" });
    const session = await createSession(user.id);
    // lp_at has expired (the browser dropped it); lp_rt is still valid.
    await context.addCookies(sessionCookies(session, { access: false }));

    await page.goto("/marketing?tab=3");

    await expect(page).toHaveURL(/\/marketing\?tab=3$/); // marker removed again by the proxy
    await expect(page.getByTestId("user-menu-trigger")).toBeVisible();
    const refreshes = (await requestsOf(user.id)).filter((r) => r.path === REFRESH);
    expect(refreshes).toEqual([expect.objectContaining({ method: "POST", csrf: true })]);
    await expectNoTokensInBrowser(page, [session.refreshToken]);
  });

  test("a failed refresh shows the login form once, without a loop", async ({ page, context }) => {
    const user = await createUser({ role: "Student", preferredLanguage: "bn" });
    const session = await createSession(user.id);
    await revokeSession(session.sessionId);
    await context.addCookies(sessionCookies(session, { access: false }));

    await page.goto("/student");

    await expect(page).toHaveURL(/\/bn\/login\?returnTo=%2Fstudent$/);
    await expect(page.getByRole("form", { name: catalogs.bn.auth.login.formLabel })).toBeVisible();
    await page.waitForTimeout(1000);
    await expect(page).toHaveURL(/\/bn\/login\?returnTo=%2Fstudent$/);
    const refreshes = (await requestsOf(user.id)).filter((r) => r.path === REFRESH);
    expect(refreshes).toHaveLength(1);
  });

  test("a resume whose cookie cannot reach the server stops after one attempt", async ({
    page,
    context,
  }) => {
    // Misconfiguration: the access cookie is scoped to /api, so the Next.js server never sees it.
    const user = await createUser({ role: "Student", preferredLanguage: "en", cookiePath: "/api" });
    const session = await createSession(user.id);
    await context.addCookies(sessionCookies(session, { access: false }));

    await page.goto("/student");

    await expect(page).toHaveURL(/\/en\/login\?returnTo=%2Fstudent&resume=0$/);
    await expect(page.getByText(catalogs.en.auth.login.sessionEndedTitle)).toBeVisible();
    await page.waitForTimeout(1000);
    const refreshes = (await requestsOf(user.id)).filter((r) => r.path === REFRESH);
    expect(refreshes).toHaveLength(1);
  });

  test("the login page without returnTo never refreshes", async ({ page, context }) => {
    const user = await createUser({ role: "Student" });
    const session = await createSession(user.id);
    await context.addCookies(sessionCookies(session, { access: false }));
    await page.goto("/en/login");
    await expect(page.getByRole("form", { name: catalogs.en.auth.login.formLabel })).toBeVisible();
    expect((await requestsOf(user.id)).filter((r) => r.path === REFRESH)).toHaveLength(0);
  });
});

test.describe("panel guards", () => {
  test("the server reads GET /me itself, forwarding only lp_at", async ({ page, context }) => {
    const { user } = await signInAs(context, "Student");
    await context.addCookies([{ name: "unrelated", value: "1", domain: "localhost", path: "/" }]);
    await page.goto("/student");
    await expect(page.getByTestId("user-menu-trigger")).toBeVisible();

    const serverReads = (await requestsOf(user.id)).filter(
      (r) => r.path === "/api/v1/me" && r.source === "server",
    );
    expect(serverReads.length).toBeGreaterThanOrEqual(1);
    for (const read of serverReads) expect(read.cookies).toEqual(["lp_at"]);
  });

  test("every page load reads the session again (no cached user data)", async ({
    browser,
    baseURL,
  }) => {
    const names: string[] = [];
    for (const fullName of ["প্রথম ব্যবহারকারী", "দ্বিতীয় ব্যবহারকারী"]) {
      const context = await browser.newContext({ baseURL });
      const user = await createUser({ role: "Student", preferredLanguage: "bn", fullName });
      await context.addCookies(sessionCookies(await createSession(user.id)));
      const page = await context.newPage();
      await page.goto("/student");
      // The name element is present on every screen size (visually hidden on small screens).
      names.push(
        (await page.getByTestId("user-menu-trigger").locator('[translate="no"]').textContent()) ??
          "",
      );
      await page.reload();
      await expect(page.getByTestId("user-menu-trigger")).toBeVisible();
      const reads = (await requestsOf(user.id)).filter(
        (r) => r.path === "/api/v1/me" && r.source === "server",
      );
      expect(reads.length, "one server read per page load").toBeGreaterThanOrEqual(2);
      await context.close();
    }
    expect(names).toEqual(["প্রথম ব্যবহারকারী", "দ্বিতীয় ব্যবহারকারী"]);
  });

  for (const [role, panel, home] of [
    ["Student", "/admin", "/student"],
    ["Student", "/marketing", "/student"],
    ["Marketing", "/student", "/marketing"],
    ["AcademicAdmin", "/marketing", "/admin"],
  ] as const) {
    test(`${role} opening ${panel} is sent to ${home}`, async ({ page, context }) => {
      await signInAs(context, role);
      await page.goto(panel);
      await expect(page).toHaveURL(new RegExp(`${home}$`));
      await expect(page.getByTestId("user-menu-trigger")).toBeVisible();
    });
  }

  test("an access cookie the API rejects leads to the login form, without a refresh", async ({
    page,
    context,
  }) => {
    const user = await createUser({ role: "Student", preferredLanguage: "bn" });
    const session = await createSession(user.id);
    await revokeSession(session.sessionId);
    await context.addCookies(sessionCookies(session));
    // A client-supplied return-path header is ignored: the proxy always sets its own.
    await page.setExtraHTTPHeaders({ "x-lp-return-to": "//evil.example" });

    await page.goto("/student?tab=1");

    await expect(page).toHaveURL(/\/bn\/login\?returnTo=%2Fstudent%3Ftab%3D1&resume=0$/);
    await expect(page.getByText(catalogs.bn.auth.login.sessionEndedTitle)).toBeVisible();
    expect((await requestsOf(user.id)).filter((r) => r.path === REFRESH)).toHaveLength(0);
  });
});

test.describe("user menu and sign-out", () => {
  for (const locale of LOCALES) {
    test(`${locale}: shows the user and signs out through the API`, async ({ page, context }) => {
      // The final visit's silent refresh fails with 401 by design (signed out): a failed resource.
      const errors = trackBrowserErrors(page, { allowFailedResources: true });
      const { auth } = catalogs[locale];
      const { user, session } = await signInAs(context, "AcademicAdmin", { language: locale });
      await page.goto("/admin");

      const menu = await openUserMenu(page, locale);
      await expect(menu).toContainText(user.fullName);
      await expect(menu).toContainText(user.email);
      await expect(menu).toContainText(auth.roles.AcademicAdmin);
      await menu.getByRole("menuitem", { name: auth.userMenu.signOut }).click();

      await expect(page).toHaveURL(new RegExp(`/${locale}/login$`));
      expect(await isSessionRevoked(session.sessionId)).toBe(true);
      expect((await context.cookies()).map((c) => c.name)).not.toContain("lp_at");
      const logout = (await requestsOf(user.id)).filter((r) => r.path === "/api/v1/auth/logout");
      expect(logout).toEqual([expect.objectContaining({ method: "POST", csrf: true })]);

      // "Back" never shows the signed-out user's panel again (bfcache restores reload).
      await page.goBack();
      await expect(page).toHaveURL(new RegExp(`/${locale}/login`));
      await expect(page.getByTestId("user-menu-trigger")).toHaveCount(0);

      // Signed out for real: the panel now asks to log in.
      await page.goto("/admin");
      await expect(page).toHaveURL(new RegExp(`/${locale}/login\\?returnTo=%2Fadmin`));
      expect(errors).toEqual([]);
    });
  }

  test("a failed sign-out says so and keeps the user signed in; retry works", async ({
    page,
    context,
  }) => {
    const { auth } = catalogs.en;
    const { session } = await signInAs(context, "Student", { language: "en" });
    await page.goto("/student");
    await page.route("**/api/v1/auth/logout", (route) => route.abort());

    const menu = await openUserMenu(page, "en");
    await menu.getByRole("menuitem", { name: auth.userMenu.signOut }).click();
    const dialog = page.getByRole("dialog", { name: auth.userMenu.signOutFailedTitle });
    await expect(dialog).toContainText(auth.userMenu.signOutFailedDescription);
    await expect(page).toHaveURL(/\/student$/);
    expect(await isSessionRevoked(session.sessionId)).toBe(false);

    await page.unroute("**/api/v1/auth/logout");
    await dialog.getByRole("button", { name: auth.userMenu.tryAgain }).click();
    await expect(page).toHaveURL(/\/en\/login$/);
    expect(await isSessionRevoked(session.sessionId)).toBe(true);
  });
});
