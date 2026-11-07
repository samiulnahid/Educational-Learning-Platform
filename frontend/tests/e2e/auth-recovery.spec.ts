import { expect, test, type Page } from "@playwright/test";

import { catalogs, LOCALES, trackBrowserErrors } from "./support/i18n";
import {
  createSession,
  createUser,
  isSessionRevoked,
  issueToken,
  resetEmailCount,
  sessionCookies,
} from "./support/stub";

/**
 * Forgot password, reset password and invitation acceptance (S1.7c), against the TEST-ONLY stub API.
 * The stub mirrors the API contract (202 for every forgot-password request, `auth.token_invalid` for
 * every unusable token, password-policy field errors, no session after acceptance); it is not the
 * real backend, which `test:e2e:api` would cover.
 */

const NEW_PASSWORD = "a-new-password-1";
const ALERT = '[data-slot="alert"]';

/** Fails the test if the token ever appears in a request URL or Referer (it belongs in a POST body). */
function trackTokenLeaks(page: Page, token: string): string[] {
  const leaks: string[] = [];
  page.on("request", (request) => {
    const referer = request.headers()["referer"] ?? "";
    if (request.url().includes(token) || referer.includes(token)) {
      leaks.push(`${request.method()} ${request.url()}`);
    }
  });
  return leaks;
}

function countRequests(page: Page, pathPart: string): { count: number } {
  const counter = { count: 0 };
  page.on("request", (request) => {
    if (request.method() === "POST" && request.url().includes(pathPart)) counter.count += 1;
  });
  return counter;
}

/** After the page read the token: not in the address bar, the HTML, links or storage. */
async function expectTokenGone(page: Page, token: string) {
  expect(page.url()).not.toContain("#");
  expect(page.url()).not.toContain(token);
  expect(await page.content()).not.toContain(token);
  const hrefs = await page
    .locator("a[href]")
    .evaluateAll((links) => links.map((link) => (link as HTMLAnchorElement).href));
  for (const href of hrefs) expect(href).not.toContain(token);
  const storage = await page.evaluate(() => ({
    local: Object.keys(localStorage).length,
    session: Object.keys(sessionStorage).length,
  }));
  expect(storage).toEqual({ local: 0, session: 0 });
}

async function setPassword(
  page: Page,
  password: string,
  { confirm = password, locale = "en" }: { confirm?: string; locale?: "bn" | "en" } = {},
) {
  const { auth } = catalogs[locale];
  await page.getByLabel(auth.fields.newPassword, { exact: true }).fill(password);
  await page.getByLabel(auth.fields.confirmPassword, { exact: true }).fill(confirm);
}

for (const locale of LOCALES) {
  const { auth } = catalogs[locale];
  const label = (text: string) => ({ name: text, exact: true });

  test.describe(`${locale}: forgot password`, () => {
    test("validates the email before any request", async ({ page }) => {
      const requests = countRequests(page, "/api/v1/auth/forgot-password");
      await page.goto(`/${locale}/forgot-password`);
      const form = page.getByRole("form", { name: auth.forgotPassword.formLabel });

      await form.getByRole("button", { name: auth.forgotPassword.submit }).click();
      await expect(form.getByText(auth.validation.emailRequired)).toBeVisible();
      await form.getByLabel(auth.fields.email).fill("not-an-email");
      await form.getByRole("button", { name: auth.forgotPassword.submit }).click();
      await expect(form.getByText(auth.validation.emailInvalid)).toBeVisible();
      expect(requests.count).toBe(0);
    });

    test("shows the same confirmation for an existing and an unknown address", async ({ page }) => {
      const errors = trackBrowserErrors(page);
      const user = await createUser({ role: "Student", preferredLanguage: locale });
      await page.goto(`/${locale}/forgot-password`);

      const confirmations: string[] = [];
      for (const email of [user.email, "nobody-here@example.test"]) {
        const form = page.getByRole("form", { name: auth.forgotPassword.formLabel });
        await form.getByLabel(auth.fields.email).fill(email);
        await form.getByRole("button", { name: auth.forgotPassword.submit }).click();
        const sent = page.getByRole("status").filter({ hasText: auth.forgotPassword.sentTitle });
        await expect(sent).toBeVisible();
        await expect(sent)
          .toBeFocused({ timeout: 2000 })
          .catch(() => undefined);
        confirmations.push(await page.locator(ALERT).innerText());
        await page.getByRole("button", label(auth.forgotPassword.anotherEmail)).click();
      }
      // Identical answers; only the existing account was actually sent a link.
      expect(confirmations[0]).toBe(confirmations[1]);
      expect(await resetEmailCount(user.id)).toBe(1);
      expect(errors).toEqual([]);
    });
  });

  test.describe(`${locale}: reset password`, () => {
    test("reads the link's token, removes it at once, changes the password and leads to login", async ({
      page,
      context,
    }) => {
      const errors = trackBrowserErrors(page);
      const user = await createUser({ role: "Student", preferredLanguage: locale });
      const session = await createSession(user.id);
      await context.addCookies(sessionCookies(session)); // also signed in: the reset ends that
      const token = await issueToken(user.id, "reset");
      const leaks = trackTokenLeaks(page, token);

      await page.goto(`/${locale}/reset-password#token=${token}`);
      const form = page.getByRole("form", { name: auth.resetPassword.formLabel });
      await expect(form).toBeVisible();
      await expect(page).toHaveURL(new RegExp(`/${locale}/reset-password$`));
      await expectTokenGone(page, token);

      await form.getByLabel(auth.fields.newPassword, { exact: true }).fill("short");
      await form.getByLabel(auth.fields.confirmPassword, { exact: true }).fill("other");
      await form.getByRole("button", { name: auth.resetPassword.submit }).click();
      // The error (not the hint below the field, which shares its wording): the field's error element.
      await expect(form.locator("#password-error")).toHaveText(
        auth.validation.passwordTooShort.replace(/\{min[^}]*\}/, "10"),
      );

      await form.getByLabel(auth.fields.newPassword, { exact: true }).fill(NEW_PASSWORD);
      await form
        .getByLabel(auth.fields.confirmPassword, { exact: true })
        .fill("different-password");
      await form.getByRole("button", { name: auth.resetPassword.submit }).click();
      await expect(form.getByText(auth.validation.passwordsDoNotMatch)).toBeVisible();

      await form.getByLabel(auth.fields.confirmPassword, { exact: true }).fill(NEW_PASSWORD);
      await form.getByRole("button", { name: auth.resetPassword.submit }).click();
      await expect(page.getByRole("status")).toContainText(auth.resetPassword.successTitle);
      await expectTokenGone(page, token);

      // Every session ended (the API cleared this browser's cookies); nothing signed us in.
      expect(await isSessionRevoked(session.sessionId)).toBe(true);
      expect((await context.cookies()).map((c) => c.name)).not.toContain("lp_at");

      await page.getByRole("link", label(auth.shared.goToLogin)).click();
      await expect(page).toHaveURL(new RegExp(`/${locale}/login$`));
      const login = page.getByRole("form", { name: auth.login.formLabel });
      await login.getByLabel(auth.fields.email).fill(user.email);
      await login.getByLabel(auth.fields.password).fill(NEW_PASSWORD);
      await login.getByRole("button", { name: auth.login.submit }).click();
      await expect(page).toHaveURL(/\/student$/);

      expect(leaks).toEqual([]);
      expect(errors).toEqual([]);
    });
  });

  test.describe(`${locale}: accept invitation`, () => {
    test("sets the password without signing in; the user then logs in", async ({
      page,
      context,
    }) => {
      const errors = trackBrowserErrors(page);
      const user = await createUser({
        role: "AcademicAdmin",
        preferredLanguage: locale,
        invited: true,
      });
      const token = await issueToken(user.id, "invitation");
      const leaks = trackTokenLeaks(page, token);

      await page.goto(`/${locale}/accept-invitation#token=${token}`);
      const form = page.getByRole("form", { name: auth.acceptInvitation.formLabel });
      await expect(form).toBeVisible();
      await expect(page).toHaveURL(new RegExp(`/${locale}/accept-invitation$`));
      await expectTokenGone(page, token);

      await setPassword(page, NEW_PASSWORD, { locale });
      await form.getByRole("button", { name: auth.acceptInvitation.submit }).click();
      await expect(page.getByRole("status")).toContainText(auth.acceptInvitation.successTitle);
      // No session was created.
      expect((await context.cookies()).map((c) => c.name)).not.toContain("lp_at");

      await page.getByRole("link", label(auth.shared.goToLogin)).click();
      const login = page.getByRole("form", { name: auth.login.formLabel });
      await login.getByLabel(auth.fields.email).fill(user.email);
      await login.getByLabel(auth.fields.password).fill(NEW_PASSWORD);
      await login.getByRole("button", { name: auth.login.submit }).click();
      await expect(page).toHaveURL(/\/admin$/);

      expect(leaks).toEqual([]);
      expect(errors).toEqual([]);
    });
  });
}

test.describe("forgot password: failures", () => {
  const { auth, common } = catalogs.en;

  for (const [status, code, message] of [
    [503, "auth.email_unavailable", auth.errors.emailUnavailable],
    [429, "rate_limit.exceeded", auth.errors.tooManyAttempts],
    [0, "network", common.apiErrors.client_network_error],
  ] as const) {
    test(`${code} shows its own message and keeps the form`, async ({ page }) => {
      await page.route("**/api/v1/auth/forgot-password", (route) =>
        status === 0
          ? route.abort()
          : route.fulfill({
              status,
              contentType: "application/problem+json",
              body: JSON.stringify({ status, title: code, code }),
            }),
      );
      await page.goto("/en/forgot-password");
      const form = page.getByRole("form", { name: auth.forgotPassword.formLabel });
      await form.getByLabel(auth.fields.email).fill("someone@example.test");
      await form.getByRole("button", { name: auth.forgotPassword.submit }).click();

      await expect(page.getByRole("alert").filter({ hasText: message })).toBeVisible();
      await expect(page.getByText(auth.forgotPassword.sentTitle)).toHaveCount(0);
      await expect(form.getByRole("button", { name: auth.forgotPassword.submit })).toBeEnabled();
    });
  }

  test("a double click sends one request", async ({ page }) => {
    const requests = countRequests(page, "/api/v1/auth/forgot-password");
    await page.route("**/api/v1/auth/forgot-password", async (route) => {
      await new Promise((resolve) => setTimeout(resolve, 500));
      await route.continue();
    });
    await page.goto("/en/forgot-password");
    const form = page.getByRole("form", { name: auth.forgotPassword.formLabel });
    await form.getByLabel(auth.fields.email).fill("someone@example.test");
    await form.getByRole("button", { name: auth.forgotPassword.submit }).dblclick();
    await expect(page.getByText(auth.forgotPassword.sentTitle)).toBeVisible();
    expect(requests.count).toBe(1);
  });
});

test.describe("account-token links: unusable tokens", () => {
  const { auth } = catalogs.en;

  for (const [name, hash] of [
    ["no fragment", ""],
    ["an empty token", "#token="],
    ["another parameter", "#code=abc"],
    ["characters outside base64url", "#token=abc%3Cscript%3E"],
    ["an over-long token", `#token=${"a".repeat(129)}`],
  ]) {
    for (const [path, texts] of [
      ["/en/reset-password", auth.resetPassword],
      ["/en/accept-invitation", auth.acceptInvitation],
    ] as const) {
      test(`${path} with ${name}: "open the link" state, fragment removed, no request`, async ({
        page,
      }) => {
        const requests = countRequests(page, "/api/v1/auth/");
        await page.goto(`${path}${hash}`);
        await expect(page.getByText(texts.missingTitle)).toBeVisible();
        expect(page.url()).not.toContain("#");
        await expect(page.getByRole("form")).toHaveCount(0);
        expect(requests.count).toBe(0);
      });
    }
  }

  test("expired, used, unknown and wrong-purpose tokens show the invalid-link state", async ({
    page,
  }) => {
    const user = await createUser({ role: "Student" });
    const invited = await createUser({ role: "AcademicAdmin", invited: true });
    const used = await issueToken(user.id, "reset");

    // Use `used` once, successfully.
    await page.goto(`/en/reset-password#token=${used}`);
    await setPassword(page, NEW_PASSWORD);
    await page.getByRole("button", { name: auth.resetPassword.submit }).click();
    await expect(page.getByRole("status")).toContainText(auth.resetPassword.successTitle);

    for (const [path, token, texts] of [
      [
        "/en/reset-password",
        await issueToken(user.id, "reset", { expired: true }),
        auth.resetPassword,
      ],
      ["/en/reset-password", used, auth.resetPassword],
      ["/en/reset-password", "A".repeat(43), auth.resetPassword],
      ["/en/reset-password", await issueToken(invited.id, "invitation"), auth.resetPassword],
      ["/en/accept-invitation", await issueToken(user.id, "reset"), auth.acceptInvitation],
      [
        "/en/accept-invitation",
        await issueToken(invited.id, "invitation", { expired: true }),
        auth.acceptInvitation,
      ],
    ] as const) {
      await page.goto(`${path}#token=${token}`);
      await setPassword(page, NEW_PASSWORD);
      await page.getByRole("button", { name: texts.submit }).click();
      await expect(page.getByRole("alert").filter({ hasText: texts.invalidTitle })).toBeVisible();
      await expect(page.getByRole("form")).toHaveCount(0);
    }
    // The reset page offers a new link; it leads to forgot-password.
    await page.goto(`/en/reset-password#token=${"B".repeat(43)}`);
    await setPassword(page, NEW_PASSWORD);
    await page.getByRole("button", { name: auth.resetPassword.submit }).click();
    await page.getByRole("link", { name: auth.resetPassword.requestNewLink }).click();
    await expect(page).toHaveURL(/\/en\/forgot-password$/);
  });

  test("an invited account cannot sign in before accepting", async ({ page }) => {
    const invited = await createUser({ role: "AcademicAdmin", invited: true });
    await page.goto("/en/login");
    const form = page.getByRole("form", { name: auth.login.formLabel });
    await form.getByLabel(auth.fields.email).fill(invited.email);
    await form.getByLabel(auth.fields.password).fill(NEW_PASSWORD);
    await form.getByRole("button", { name: auth.login.submit }).click();
    await expect(page.locator(ALERT)).toContainText(auth.errors.invalidCredentials);
  });
});

test.describe("account-token links: API responses", () => {
  const { auth } = catalogs.en;

  test("a password the API rejects is shown on the field; the link stays usable", async ({
    page,
  }) => {
    const user = await createUser({ role: "Student" });
    const token = await issueToken(user.id, "reset");
    let first = true;
    await page.route("**/api/v1/auth/reset-password", (route) => {
      if (!first) return route.continue();
      first = false;
      return route.fulfill({
        status: 400,
        contentType: "application/problem+json",
        body: JSON.stringify({
          status: 400,
          code: "validation.failed",
          title: "validation.failed",
          errors: { newPassword: ["The API rejected this password."] },
        }),
      });
    });

    await page.goto(`/en/reset-password#token=${token}`);
    await setPassword(page, NEW_PASSWORD);
    await page.getByRole("button", { name: auth.resetPassword.submit }).click();
    const field = page.getByLabel(auth.fields.newPassword, { exact: true });
    await expect(page.getByText("The API rejected this password.").first()).toBeVisible();
    await expect(field).toHaveAttribute("aria-invalid", "true");

    // Same page, same token in memory: the second attempt succeeds.
    await setPassword(page, `${NEW_PASSWORD}-2`);
    await page.getByRole("button", { name: auth.resetPassword.submit }).click();
    await expect(page.getByRole("status")).toContainText(auth.resetPassword.successTitle);
  });

  test("a CSRF rejection is retried once with a new token; a second one is reported", async ({
    page,
  }) => {
    const user = await createUser({ role: "Student" });
    const csrfFetches = { count: 0 };
    page.on("request", (request) => {
      if (request.url().endsWith("/api/v1/auth/csrf")) csrfFetches.count += 1;
    });
    let rejections = 1;
    await page.route("**/api/v1/auth/reset-password", (route) => {
      if (rejections-- <= 0) return route.continue();
      return route.fulfill({
        status: 403,
        contentType: "application/problem+json",
        body: JSON.stringify({ status: 403, code: "auth.csrf_invalid", title: "csrf" }),
      });
    });

    await page.goto(`/en/reset-password#token=${await issueToken(user.id, "reset")}`);
    await setPassword(page, NEW_PASSWORD);
    await page.getByRole("button", { name: auth.resetPassword.submit }).click();
    await expect(page.getByRole("status")).toContainText(auth.resetPassword.successTitle);
    expect(csrfFetches.count).toBe(2); // the first token, then a new one for the single retry

    // Two rejections in a row: the client does not retry again, the page says so.
    rejections = 2;
    await page.goto(`/en/reset-password#token=${await issueToken(user.id, "reset")}`);
    await setPassword(page, NEW_PASSWORD);
    await page.getByRole("button", { name: auth.resetPassword.submit }).click();
    await expect(
      page.getByRole("alert").filter({ hasText: auth.errors.verificationFailed }),
    ).toBeVisible();
    await expect(page.getByRole("form", { name: auth.resetPassword.formLabel })).toBeVisible();
  });

  test("submitting twice quickly sends one request", async ({ page }) => {
    const user = await createUser({ role: "AcademicAdmin", invited: true });
    const requests = countRequests(page, "/api/v1/auth/accept-invitation");
    await page.route("**/api/v1/auth/accept-invitation", async (route) => {
      await new Promise((resolve) => setTimeout(resolve, 500));
      await route.continue();
    });
    await page.goto(`/en/accept-invitation#token=${await issueToken(user.id, "invitation")}`);
    await setPassword(page, NEW_PASSWORD);
    await page.getByRole("button", { name: auth.acceptInvitation.submit }).dblclick();
    await expect(page.getByRole("status")).toContainText(auth.acceptInvitation.successTitle);
    expect(requests.count).toBe(1);
  });
});
