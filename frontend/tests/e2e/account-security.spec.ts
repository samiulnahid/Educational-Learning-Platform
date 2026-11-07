import { expect, test, type BrowserContext, type Page } from "@playwright/test";

import { catalogs, format, isMobile, LOCALES, trackBrowserErrors } from "./support/i18n";
import {
  createSession,
  createUser,
  getUser,
  isSessionRevoked,
  requestsOf,
  revokeSession,
  sessionCookies,
  signInAs,
  STUB_API_URL,
  type Role,
} from "./support/stub";

/**
 * Profile › Security (S1.7d) against the TEST-ONLY stub API, which mirrors the S1.6 contract:
 * `GET /me/sessions` (with `isCurrent`), `DELETE /me/sessions/{id}` (own sessions only, `404
 * auth.session_not_found` otherwise), `POST /me/sessions/revoke-others`, `PUT /me/password`
 * (every session ends; a replacement session with new cookies). Not a backend integration test.
 */

const OTHER_IP = "203.0.113.42";
const OTHER_UA = "OtherBrowser/9.9 (Elsewhere OS) Marker-7f3a";
const NEW_PASSWORD = "a-brand-new-password";

const PANELS: [Role, string][] = [
  ["Student", "/student"],
  ["AcademicAdmin", "/admin"],
  ["Marketing", "/marketing"],
];

/** A second, independent browser signed in to the same account (another device). */
async function otherDevice(
  browser: import("@playwright/test").Browser,
  baseURL: string | undefined,
  userId: string,
  client: { ipAddress?: string; userAgent?: string } = {},
) {
  // Two browsers (each loading a streamed panel page) take longer: triple the time limit.
  test.slow();
  const session = await createSession(userId, {
    ipAddress: OTHER_IP,
    userAgent: OTHER_UA,
    ...client,
  });
  const context = await browser.newContext({ baseURL });
  await context.addCookies(sessionCookies(session));
  return { session, context };
}

async function expectSignedOut(context: BrowserContext, panel: string) {
  const page = await context.newPage();
  await page.goto(panel);
  await expect(page).toHaveURL(/\/login\?returnTo=/);
  await page.close();
}

async function openSecurity(page: Page, panel: string) {
  await page.goto(`${panel}/security`);
  await expect(page.getByTestId("session-item").first()).toBeVisible();
}

for (const locale of LOCALES) {
  const { account, auth, navigation } = catalogs[locale];

  test.describe(`${locale}: Security page`, () => {
    for (const [role, panel] of PANELS) {
      test(`${role}: reachable from the sidebar and the user menu, with the account summary`, async ({
        page,
        context,
      }) => {
        const errors = trackBrowserErrors(page);
        const { user } = await signInAs(context, role, { language: locale });
        await page.goto(panel);

        // Sidebar (a drawer on small screens).
        if (isMobile(page)) {
          await page.getByRole("button", { name: navigation.panels.openNavigation }).click();
        }
        const navLabel = format(navigation.panels.navigationLabel, {
          panel: navigation.panels[panel.slice(1) as "student" | "admin" | "marketing"],
        });
        await page
          .getByRole("navigation", { name: navLabel })
          .getByRole("link", { name: navigation.panels.security })
          .click();
        await expect(page).toHaveURL(new RegExp(`${panel}/security$`));
        await expect(page.getByRole("heading", { level: 1 })).toHaveText(account.security.title);
        const breadcrumb = page.getByRole("navigation", {
          name: catalogs[locale].common.a11y.breadcrumb,
        });
        await expect(breadcrumb.locator('[aria-current="page"]')).toHaveText(
          navigation.panels.security,
        );

        // Account summary (read-only).
        const main = page.getByRole("main");
        await expect(main).toContainText(user.fullName);
        await expect(main).toContainText(user.email);
        await expect(main).toContainText(auth.roles[role]);

        // User menu link.
        await page.goto(panel);
        await page.getByRole("button", { name: new RegExp(auth.userMenu.label) }).click();
        await page.getByRole("menuitem", { name: navigation.panels.security }).click();
        await expect(page).toHaveURL(new RegExp(`${panel}/security$`));
        expect(errors).toEqual([]);
      });
    }

    test("lists the sessions: this device marked, labels as approved, IP and browser as text", async ({
      page,
      context,
      browser,
      baseURL,
    }) => {
      const { user } = await signInAs(context, "Student", { language: locale });
      const other = await otherDevice(browser, baseURL, user.id);
      await openSecurity(page, "/student");

      const items = page.getByTestId("session-item");
      await expect(items).toHaveCount(2);
      const current = page.locator('[data-testid="session-item"][aria-current="true"]');
      await expect(current).toContainText(account.sessions.thisDevice);
      await expect(current.getByRole("button", { name: account.sessions.end })).toHaveCount(0);
      await expect(current).toContainText(account.sessions.currentHint);

      const second = items.filter({ hasText: OTHER_UA });
      await expect(second).toContainText(OTHER_IP);
      await expect(second).toContainText(account.sessions.lastSignInOrRefresh);
      await expect(second.getByRole("button", { name: account.sessions.end })).toBeVisible();
      // Never "Last active": lastSeenAt is the last sign-in or refresh.
      await expect(page.getByText(/last active/i)).toHaveCount(0);
      await other.context.close();
    });

    test("ending another session needs a confirmation and signs that device out at once", async ({
      page,
      context,
      browser,
      baseURL,
    }) => {
      const { user } = await signInAs(context, "Student", { language: locale });
      const other = await otherDevice(browser, baseURL, user.id);
      await openSecurity(page, "/student");
      const second = page.getByTestId("session-item").filter({ hasText: OTHER_UA });

      // Cancel keeps it.
      await second.getByRole("button", { name: account.sessions.end }).click();
      const dialog = page.getByRole("alertdialog", { name: account.sessions.endConfirmTitle });
      await dialog.getByRole("button", { name: account.sessions.cancel }).click();
      await expect(dialog).toBeHidden();
      expect(await isSessionRevoked(other.session.sessionId)).toBe(false);

      // Confirm ends it.
      await second.getByRole("button", { name: account.sessions.end }).click();
      await page
        .getByRole("alertdialog")
        .getByRole("button", { name: account.sessions.endConfirm })
        .click();
      await expect(
        page.getByRole("status").filter({ hasText: account.sessions.ended }),
      ).toBeVisible();
      await expect(page.getByTestId("session-item")).toHaveCount(1);
      expect(await isSessionRevoked(other.session.sessionId)).toBe(true);

      // The other device is signed out on its next request.
      await expectSignedOut(other.context, "/student");
      await other.context.close();
    });

    test("ending all other sessions keeps this one (plural message)", async ({
      page,
      context,
      browser,
      baseURL,
    }) => {
      const { user, session } = await signInAs(context, "Marketing", { language: locale });
      const first = await otherDevice(browser, baseURL, user.id);
      const second = await otherDevice(browser, baseURL, user.id, { ipAddress: "198.51.100.9" });
      await openSecurity(page, "/marketing");
      await expect(page.getByTestId("session-item")).toHaveCount(3);

      await page.getByRole("button", { name: account.sessions.endOthers }).click();
      await page
        .getByRole("alertdialog", { name: account.sessions.endOthersConfirmTitle })
        .getByRole("button", { name: account.sessions.endOthersConfirm })
        .click();

      const expected =
        locale === "en" ? "2 other sessions have been ended." : "অন্য 2টি সেশন বন্ধ করা হয়েছে।";
      await expect(page.getByRole("status").filter({ hasText: expected })).toBeVisible();
      await expect(page.getByTestId("session-item")).toHaveCount(1);
      await expect(page.getByText(account.sessions.noOthers)).toBeVisible();
      expect(await isSessionRevoked(first.session.sessionId)).toBe(true);
      expect(await isSessionRevoked(second.session.sessionId)).toBe(true);
      expect(await isSessionRevoked(session.sessionId)).toBe(false);

      await expectSignedOut(first.context, "/marketing");
      await page.reload();
      await expect(page.getByTestId("session-item")).toHaveCount(1);
      await first.context.close();
      await second.context.close();
    });
  });
}

test.describe("sessions: safety", () => {
  const { account } = catalogs.en;

  test("a session that had already ended gives a notice and a fresh list", async ({
    page,
    context,
    browser,
    baseURL,
  }) => {
    const { user } = await signInAs(context, "Student", { language: "en" });
    const other = await otherDevice(browser, baseURL, user.id);
    await openSecurity(page, "/student");

    await revokeSession(other.session.sessionId); // ended elsewhere meanwhile
    await page
      .getByTestId("session-item")
      .filter({ hasText: OTHER_UA })
      .getByRole("button", { name: account.sessions.end })
      .click();
    await page
      .getByRole("alertdialog")
      .getByRole("button", { name: account.sessions.endConfirm })
      .click();

    await expect(
      page.getByRole("status").filter({ hasText: account.sessions.alreadyEnded }),
    ).toBeVisible();
    await expect(page.getByTestId("session-item")).toHaveCount(1);
    await expect(page.getByRole("alert")).toHaveCount(1); // only Next's route announcer: no error
    await other.context.close();
  });

  test("another account's session cannot be ended (the same 404)", async ({ page, context }) => {
    await signInAs(context, "Student", { language: "en" });
    const stranger = await createUser({ role: "Student" });
    const theirs = await createSession(stranger.id);
    await openSecurity(page, "/student");

    // Straight through the page's own API client (with its CSRF token): ownership is the API's job.
    const status = await page.evaluate(
      async ({ api, id }) => {
        const csrf = await fetch(`${api}/api/v1/auth/csrf`, {
          credentials: "include",
        }).then((r) => r.json());
        const response = await fetch(`${api}/api/v1/me/sessions/${id}`, {
          method: "DELETE",
          credentials: "include",
          headers: { "X-CSRF-TOKEN": csrf.token },
        });
        return { status: response.status, code: (await response.json()).code };
      },
      { api: STUB_API_URL, id: theirs.sessionId },
    );
    expect(status).toEqual({ status: 404, code: "auth.session_not_found" });
    expect(await isSessionRevoked(theirs.sessionId)).toBe(false);
  });

  test("IP addresses and browsers are never in server HTML or URLs; markup stays text", async ({
    page,
    context,
    browser,
    baseURL,
    request,
  }) => {
    const { user, session } = await signInAs(context, "Student", { language: "en" });
    const hostile = `<img src=x onerror="window.__xss=1">${OTHER_UA}`;
    const other = await otherDevice(browser, baseURL, user.id, { userAgent: hostile });
    const urls: string[] = [];
    page.on("request", (r) => urls.push(r.url()));

    // The server-rendered page (the request a browser makes first) contains neither.
    const html = await (
      await request.get("/student/security", {
        headers: { Cookie: `lp_at=${session.accessToken}; lp_locale=en` },
      })
    ).text();
    expect(html).toContain(account.security.title);
    expect(html).not.toContain(OTHER_IP);
    expect(html).not.toContain("Marker-7f3a");

    await openSecurity(page, "/student");
    const agent = page
      .getByTestId("session-item")
      .filter({ hasText: "Marker-7f3a" })
      .getByTestId("session-user-agent");
    await expect(agent).toHaveText(hostile); // shown literally
    expect(
      await page.evaluate(() => (window as unknown as { __xss?: number }).__xss),
    ).toBeUndefined();
    await expect(page.locator('img[src="x"]')).toHaveCount(0);
    for (const url of urls) {
      expect(url).not.toContain(OTHER_IP);
      expect(url).not.toContain("Marker-7f3a");
    }

    // The full value is one click away (clipped by default).
    const toggle = page.getByRole("button", { name: account.sessions.showFull });
    await toggle.click();
    await expect(page.getByRole("button", { name: account.sessions.showLess })).toHaveAttribute(
      "aria-expanded",
      "true",
    );
    await other.context.close();
  });

  test("a session ended while the page is open leads to the login form", async ({
    page,
    context,
    browser,
    baseURL,
  }) => {
    const { user, session } = await signInAs(context, "Student", { language: "en" });
    const other = await otherDevice(browser, baseURL, user.id);
    await openSecurity(page, "/student");
    await revokeSession(session.sessionId); // this device, ended elsewhere

    await page.getByRole("button", { name: account.sessions.endOthers }).click();
    await page
      .getByRole("alertdialog")
      .getByRole("button", { name: account.sessions.endOthersConfirm })
      .click();

    // 401 → one refresh attempt (fails) → a full page load of the login page: allow for that chain.
    await expect(page).toHaveURL(/\/en\/login\?returnTo=%2Fstudent%2Fsecurity&resume=0$/, {
      timeout: 15_000,
    });
    expect(await isSessionRevoked(other.session.sessionId)).toBe(false); // nothing was done
    await other.context.close();
  });

  test("another role's Security page redirects to the user's own panel", async ({
    page,
    context,
  }) => {
    await signInAs(context, "Student", { language: "en" });
    await page.goto("/admin/security");
    await expect(page).toHaveURL(/\/student$/);
  });
});

test.describe("change password", () => {
  const { account, auth } = catalogs.en;

  async function fill(page: Page, current: string, next: string, confirm = next) {
    const form = page.getByRole("form", { name: account.password.formLabel });
    await form.getByLabel(account.password.current, { exact: true }).fill(current);
    await form.getByLabel(auth.fields.newPassword, { exact: true }).fill(next);
    await form.getByLabel(auth.fields.confirmPassword, { exact: true }).fill(confirm);
    await form.getByRole("button", { name: account.password.submit }).click();
    return form;
  }

  test("validates before any request", async ({ page, context }) => {
    await signInAs(context, "Student", { language: "en" });
    let requests = 0;
    page.on("request", (r) => {
      if (r.url().endsWith("/api/v1/me/password")) requests += 1;
    });
    await openSecurity(page, "/student");
    const form = page.getByRole("form", { name: account.password.formLabel });
    await form.getByRole("button", { name: account.password.submit }).click();
    await expect(form.getByText(auth.validation.currentPasswordRequired)).toBeVisible();
    await expect(form.getByText(auth.validation.newPasswordRequired)).toBeVisible();
    await fill(page, "x", "short", "short");
    await expect(form.locator("#newPassword-error")).toHaveText("Use at least 10 characters.");
    await fill(page, "x", NEW_PASSWORD, "different-password");
    await expect(form.getByText(auth.validation.passwordsDoNotMatch)).toBeVisible();
    expect(requests).toBe(0);
  });

  test("a wrong current password is one generic message on its field", async ({
    page,
    context,
  }) => {
    const { session } = await signInAs(context, "Student", { language: "en" });
    await openSecurity(page, "/student");
    const form = await fill(page, "not-my-password", NEW_PASSWORD);
    await expect(form.locator("#currentPassword-error")).toHaveText(auth.errors.passwordIncorrect);
    await expect(form.getByLabel(account.password.current, { exact: true })).toHaveValue("");
    expect(await isSessionRevoked(session.sessionId)).toBe(false);
  });

  for (const [name, status, body, check] of [
    [
      "an API policy rejection on the new-password field",
      400,
      { code: "validation.failed", errors: { newPassword: ["The API rejected this password."] } },
      "#newPassword-error",
    ],
    ["a rate limit (429)", 429, { code: "rate_limit.exceeded" }, auth.errors.tooManyAttempts],
  ] as const) {
    test(`shows ${name}`, async ({ page, context }) => {
      await signInAs(context, "Student", { language: "en" });
      await page.route("**/api/v1/me/password", (route) =>
        route.fulfill({
          status,
          contentType: "application/problem+json",
          body: JSON.stringify({ status, title: body.code, ...body }),
        }),
      );
      await openSecurity(page, "/student");
      const form = await fill(page, "Stub-Password-1", NEW_PASSWORD);
      if (check.startsWith("#")) {
        await expect(form.locator(check)).toHaveText("The API rejected this password.");
      } else {
        await expect(page.getByRole("alert").filter({ hasText: check })).toBeVisible();
      }
    });
  }

  test("success: replacement cookies and a new CSRF token work, other devices end, data refreshes", async ({
    page,
    context,
    browser,
    baseURL,
  }) => {
    const errors = trackBrowserErrors(page);
    const { user, session } = await signInAs(context, "AcademicAdmin", { language: "en" });
    const other = await otherDevice(browser, baseURL, user.id);
    const csrfFetches: string[] = [];
    page.on("request", (r) => {
      if (r.url().endsWith("/api/v1/auth/csrf")) csrfFetches.push(r.url());
    });
    await openSecurity(page, "/admin");
    await expect(page.getByTestId("session-item")).toHaveCount(2);
    const before = (await context.cookies()).find((c) => c.name === "lp_at")!.value;

    await fill(page, user.password, NEW_PASSWORD);
    await expect(
      page.getByRole("status").filter({ hasText: account.password.successTitle }),
    ).toBeVisible();

    // New cookies for a replacement session; the old one and the other device ended.
    const after = (await context.cookies()).find((c) => c.name === "lp_at")!.value;
    expect(after).not.toBe(before);
    expect(await isSessionRevoked(session.sessionId)).toBe(true);
    expect(await isSessionRevoked(other.session.sessionId)).toBe(true);
    // The session list was refreshed from the server: only the replacement session remains.
    await expect(page.getByTestId("session-item")).toHaveCount(1);
    await expect(page.locator('[data-testid="session-item"][aria-current="true"]')).toHaveCount(1);
    // The current user was refreshed too (GET /me after the change, from the browser).
    const meReads = (await requestsOf(user.id)).filter(
      (r) => r.path === "/api/v1/me" && r.source === "browser",
    );
    expect(meReads.length).toBeGreaterThanOrEqual(1);

    // A state-changing request after the change works with a NEW CSRF token.
    const csrfBefore = csrfFetches.length;
    await page.getByRole("button", { name: account.sessions.endOthers }).count(); // none left
    const status = await page.evaluate(async (api) => {
      const csrf = await fetch(`${api}/api/v1/auth/csrf`, {
        credentials: "include",
      }).then((r) => r.json());
      const response = await fetch(`${api}/api/v1/me/sessions/revoke-others`, {
        method: "POST",
        credentials: "include",
        headers: { "X-CSRF-TOKEN": csrf.token },
      });
      return response.status;
    }, STUB_API_URL);
    expect(status).toBe(200);
    expect(csrfFetches.length).toBeGreaterThan(csrfBefore);

    // Still signed in here (reload), the other device is not, and the new password signs in.
    await page.reload();
    await expect(page.getByTestId("user-menu-trigger")).toBeVisible();
    await expectSignedOut(other.context, "/admin");
    expect((await getUser(user.id)).password).toBe(NEW_PASSWORD);
    expect(errors).toEqual([]);
    await other.context.close();
  });

  test("the page's own next request after a change uses a fresh CSRF token", async ({
    page,
    context,
    browser,
    baseURL,
  }) => {
    const { user } = await signInAs(context, "Student", { language: "en" });
    const csrfTokens: string[] = [];
    page.on("request", (r) => {
      const token = r.headers()["x-csrf-token"];
      if (token && r.method() !== "GET")
        csrfTokens.push(`${r.url().split("/api/v1/")[1]} ${token}`);
    });
    await openSecurity(page, "/student");
    await fill(page, user.password, NEW_PASSWORD);
    await expect(
      page.getByRole("status").filter({ hasText: account.password.successTitle }),
    ).toBeVisible();

    // A new device signs in, then the page ends it: the app's own client must use a new token.
    const other = await otherDevice(browser, baseURL, user.id);
    await page.reload();
    await page.getByRole("button", { name: account.sessions.endOthers }).click();
    await page
      .getByRole("alertdialog")
      .getByRole("button", { name: account.sessions.endOthersConfirm })
      .click();
    await expect(
      page.getByRole("status").filter({ hasText: "1 other session has been ended." }),
    ).toBeVisible();
    expect(await isSessionRevoked(other.session.sessionId)).toBe(true);
    await other.context.close();
  });
});
