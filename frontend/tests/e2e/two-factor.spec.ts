import { expect, test, type BrowserContext, type Page } from "@playwright/test";

import { tabTo } from "./support/a11y";
import { catalogs, LOCALES, type Locale } from "./support/i18n";
import { collectPageTexts, leftoversFor } from "./support/page-texts";
import {
  createSession,
  createUser,
  getUser,
  injectFault,
  newWorld,
  requestsOf,
  sessionCookies,
  type StubUser,
} from "./support/stub";
import { nextCode, wrongCode } from "./support/totp";

/**
 * SuperAdmin two-factor authentication in the browser (S2.5c) against the TEST-ONLY stub API, which
 * mirrors the accepted S2.5b contract: `202 {step, expiresAt}` and the HttpOnly `lp_2fa` challenge
 * instead of a session; `POST /auth/2fa/verify`, `/me/2fa/setup`, `/me/2fa/enable` and
 * `/me/2fa/recovery-codes`; single-use, rotated challenges; lockout after 5 wrong codes. Every secret,
 * code and recovery code here is FAKE stub data. This is not a test against the real API, and no
 * real SuperAdmin is involved.
 */

const VERIFY = "/api/v1/auth/2fa/verify";

/** An alert with this text (Next.js keeps its own empty route announcer, also `role="alert"`). */
const alertWith = (page: Page, text: string) => page.getByRole("alert").filter({ hasText: text });

/** Console output and network hosts of a page, to prove no secret is logged or sent elsewhere. */
function watch(page: Page) {
  const consoleTexts: string[] = [];
  const unexpectedErrors: string[] = [];
  const hosts = new Set<string>();
  page.on("console", (message) => {
    consoleTexts.push(message.text());
    // 400/429 answers are expected here; the browser logs them as failed resources.
    if (message.type() === "error" && !message.text().startsWith("Failed to load resource")) {
      unexpectedErrors.push(message.text());
    }
  });
  page.on("pageerror", (error) => unexpectedErrors.push(error.message));
  page.on("request", (request) => hosts.add(new URL(request.url()).hostname));
  return { consoleTexts, unexpectedErrors, hosts };
}

/** No secret in the URL, history entry, storage, script-readable cookies or the console. */
async function expectNothingLeaked(page: Page, secrets: string[], consoleTexts: string[]) {
  const state = await page.evaluate(() => ({
    url: location.href,
    historyState: JSON.stringify(history.state ?? null),
    local: Object.keys(localStorage).length,
    session: Object.keys(sessionStorage).length,
    cookies: document.cookie,
  }));
  expect(state.local, "localStorage").toBe(0);
  expect(state.session, "sessionStorage").toBe(0);
  expect(state.cookies).not.toMatch(/lp_2fa|lp_at|lp_rt/);
  for (const secret of secrets.filter(Boolean)) {
    expect(state.url).not.toContain(secret);
    expect(state.historyState).not.toContain(secret);
    for (const text of consoleTexts) expect(text).not.toContain(secret);
  }
}

async function signInWithPassword(page: Page, locale: Locale, user: StubUser) {
  const { auth } = catalogs[locale];
  await page.goto(`/${locale}/login`);
  const form = page.getByRole("form", { name: auth.login.formLabel });
  await form.getByLabel(auth.fields.email).fill(user.email);
  await form.getByLabel(auth.fields.password).fill(user.password);
  await form.getByRole("button", { name: auth.login.submit }).click();
}

const codeForm = (page: Page, locale: Locale) =>
  page.getByRole("form", { name: catalogs[locale].auth.twoFactor.formLabelCode });

async function submitCode(page: Page, locale: Locale, code: string) {
  const { twoFactor } = catalogs[locale].auth;
  const form = codeForm(page, locale);
  await form.getByLabel(twoFactor.verify.codeLabel).fill(code);
  await form.getByRole("button", { name: twoFactor.verify.submit }).click();
}

async function challengeCookie(context: BrowserContext) {
  return (await context.cookies("http://localhost/api/v1")).find((c) => c.name === "lp_2fa");
}

const enrolledSuperAdmin = (
  locale: Locale,
  extra: { world?: string; challengeSeconds?: number } = {},
) => createUser({ role: "SuperAdmin", preferredLanguage: locale, twoFactor: true, ...extra });

async function expectNoOtherLanguage(page: Page, locale: Locale) {
  const texts = await collectPageTexts(page, locale);
  expect(leftoversFor(locale, `/${locale}/login`, texts)).toEqual([]);
}

for (const locale of LOCALES) {
  const { auth, account } = catalogs[locale];
  const { twoFactor } = auth;

  test.describe(`two-factor sign-in (${locale})`, () => {
    test("a correct password alone creates no session; the code completes the sign-in", async ({
      page,
      context,
    }) => {
      const seen = watch(page);
      const user = await enrolledSuperAdmin(locale);
      await signInWithPassword(page, locale, user);

      // The second step, focused, with no session yet: only the HttpOnly challenge cookie.
      const heading = page.getByRole("heading", { name: twoFactor.verify.title });
      await expect(heading).toBeFocused();
      const challenge = await challengeCookie(context);
      expect(challenge).toMatchObject({ httpOnly: true, sameSite: "Strict", path: "/api/v1" });
      expect((await context.cookies()).map((c) => c.name)).not.toContain("lp_at");
      await expect(page).toHaveURL(new RegExp(`/${locale}/login$`));
      await expectNoOtherLanguage(page, locale);

      // A wrong code: a friendly message, the field cleared and focused, and a fresh challenge.
      await submitCode(page, locale, wrongCode(user.twoFactor.secret!));
      await expect(alertWith(page, twoFactor.errors.codeInvalid)).toBeVisible();
      const field = codeForm(page, locale).getByLabel(twoFactor.verify.codeLabel);
      await expect(field).toHaveValue("");
      await expect(field).toBeFocused();
      expect((await challengeCookie(context))?.value).not.toBe(challenge!.value);

      // The right code (typed with a space, as apps show it) signs in.
      const code = await nextCode(user.twoFactor.secret!);
      await submitCode(page, locale, `${code.slice(0, 3)} ${code.slice(3)}`);
      await expect(page).toHaveURL(/\/admin$/);
      await expect(page.getByTestId("user-menu-trigger")).toBeVisible();
      expect(await challengeCookie(context)).toBeUndefined();
      expect((await context.cookies()).find((c) => c.name === "lp_at")).toMatchObject({
        httpOnly: true,
      });

      const verifies = (await requestsOf(user.id)).filter((r) => r.path === VERIFY);
      expect(verifies).toHaveLength(2);
      for (const request of verifies) {
        expect(request).toMatchObject({ method: "POST", source: "browser", csrf: true });
        expect(request.cookies).toContain("lp_2fa");
      }
      await expectNothingLeaked(page, [user.twoFactor.secret!, code], seen.consoleTexts);
      expect([...seen.hosts]).toEqual(["localhost"]);
      expect(seen.unexpectedErrors).toEqual([]);
    });

    test("a recovery code is the alternative, and it works only once", async ({ page }) => {
      const seen = watch(page);
      const user = await enrolledSuperAdmin(locale);
      const [first] = user.twoFactor.recoveryCodes;
      await signInWithPassword(page, locale, user);

      await page.getByRole("button", { name: twoFactor.verify.useRecovery }).click();
      const form = page.getByRole("form", { name: twoFactor.formLabelRecovery });
      const field = form.getByLabel(twoFactor.verify.recoveryLabel);
      // Invalid shape: checked in the browser, nothing sent.
      await field.fill("ABCD");
      await form.getByRole("button", { name: twoFactor.verify.submit }).click();
      await expect(form).toContainText(twoFactor.validation.recoveryFormat);
      expect((await requestsOf(user.id)).filter((r) => r.path === VERIFY)).toHaveLength(0);

      // Lower case without hyphens is accepted (normalized before sending).
      await field.fill(first!.replaceAll("-", "").toLowerCase());
      await form.getByRole("button", { name: twoFactor.verify.submit }).click();
      await expect(page).toHaveURL(/\/admin$/);
      expect((await getUser(user.id)).twoFactor.recoveryCodes).not.toContain(first);

      // Used once: the next sign-in with the same code is refused.
      await page.context().clearCookies();
      await signInWithPassword(page, locale, user);
      await page.getByRole("button", { name: twoFactor.verify.useRecovery }).click();
      await page
        .getByRole("form", { name: twoFactor.formLabelRecovery })
        .getByLabel(twoFactor.verify.recoveryLabel)
        .fill(first!);
      await page.getByRole("button", { name: twoFactor.verify.submit }).click();
      await expect(alertWith(page, twoFactor.errors.recoveryInvalid)).toBeVisible();
      await expectNothingLeaked(page, [first!], seen.consoleTexts);
      expect(seen.unexpectedErrors).toEqual([]);
    });

    // The local countdown (review M2) is covered in two-factor-corrections.spec.ts.

    test("an ended challenge (expired, used or superseded) on the server: sign in again", async ({
      page,
    }) => {
      const world = newWorld();
      const user = await enrolledSuperAdmin(locale, { world });
      await signInWithPassword(page, locale, user);
      await injectFault(world, {
        method: "POST",
        path: VERIFY,
        action: "respond",
        status: 400,
        code: "auth.two_factor_challenge_invalid",
      });
      await submitCode(page, locale, await nextCode(user.twoFactor.secret!));
      const ended = page.getByRole("alert").filter({ hasText: twoFactor.expired.title });
      await expect(ended).toBeVisible();
      await expect(page.locator("div[tabindex='-1']").filter({ has: ended })).toBeFocused();
      // The raw backend text is never shown.
      await expect(page.getByText("auth.two_factor_challenge_invalid")).toHaveCount(0);
    });

    test("a superseded challenge: a newer sign-in elsewhere ends this step", async ({
      page,
      browser,
      baseURL,
    }) => {
      const user = await enrolledSuperAdmin(locale);
      await signInWithPassword(page, locale, user);
      await expect(page.getByRole("heading", { name: twoFactor.verify.title })).toBeVisible();

      const other = await browser.newContext({ baseURL });
      const otherPage = await other.newPage();
      await signInWithPassword(otherPage, locale, user);
      await expect(otherPage.getByRole("heading", { name: twoFactor.verify.title })).toBeVisible();
      await other.close();

      await submitCode(page, locale, await nextCode(user.twoFactor.secret!));
      await expect(
        page.getByRole("alert").filter({ hasText: twoFactor.expired.title }),
      ).toBeVisible();
    });

    test("rate limit and network failure: friendly messages, the step goes on", async ({
      page,
    }) => {
      const world = newWorld();
      const user = await enrolledSuperAdmin(locale, { world });
      await signInWithPassword(page, locale, user);

      await injectFault(world, {
        method: "POST",
        path: VERIFY,
        action: "respond",
        status: 429,
        code: "rate_limit.exceeded",
      });
      await submitCode(page, locale, wrongCode(user.twoFactor.secret!));
      await expect(alertWith(page, auth.errors.tooManyAttempts)).toBeVisible();
      await expect(page.getByText("rate_limit.exceeded")).toHaveCount(0);

      // Every attempt of this request is dropped (the browser may retry a reset connection once).
      await injectFault(world, { method: "POST", path: VERIFY, action: "drop", times: 5 });
      await submitCode(page, locale, wrongCode(user.twoFactor.secret!));
      await expect(
        alertWith(page, catalogs[locale].common.apiErrors.client_network_error),
      ).toBeVisible();
      await expect(codeForm(page, locale).getByLabel(twoFactor.verify.codeLabel)).toBeEnabled();
    });

    test("no duplicate submissions while a code is being checked", async ({ page }) => {
      const world = newWorld();
      const user = await enrolledSuperAdmin(locale, { world });
      await signInWithPassword(page, locale, user);

      // A slow answer: the form is disabled while it is pending, so Enter twice sends once.
      await injectFault(world, { method: "POST", path: VERIFY, action: "delay", delayMs: 1500 });
      const field = codeForm(page, locale).getByLabel(twoFactor.verify.codeLabel);
      await field.fill(await nextCode(user.twoFactor.secret!));
      await field.press("Enter");
      // While pending the whole fieldset is disabled: the field and the (relabelled) button.
      await expect(field).toBeDisabled();
      await expect(page.getByRole("button", { name: twoFactor.verify.submitting })).toBeDisabled();
      await page.keyboard.press("Enter");
      await expect(page).toHaveURL(/\/admin$/);
      expect((await requestsOf(user.id)).filter((r) => r.path === VERIFY)).toHaveLength(1);
    });

    test("five wrong codes lock the account; the password then fails generically", async ({
      page,
    }) => {
      const user = await enrolledSuperAdmin(locale);
      await signInWithPassword(page, locale, user);
      for (let attempt = 1; attempt <= 4; attempt++) {
        await submitCode(page, locale, wrongCode(user.twoFactor.secret!));
        await expect(alertWith(page, twoFactor.errors.codeInvalid)).toBeVisible();
      }
      await submitCode(page, locale, wrongCode(user.twoFactor.secret!));
      await expect(
        page.getByRole("alert").filter({ hasText: twoFactor.expired.title }),
      ).toBeVisible();
      expect((await getUser(user.id)).lockedOut).toBe(true);

      await page.getByRole("button", { name: twoFactor.expired.restart }).click();
      const form = page.getByRole("form", { name: auth.login.formLabel });
      await form.getByLabel(auth.fields.password).fill(user.password);
      await form.getByRole("button", { name: auth.login.submit }).click();
      await expect(alertWith(page, auth.errors.invalidCredentials)).toBeVisible();
    });

    test("cancel returns to the login form; switching modes is keyboard reachable", async ({
      page,
      context,
    }) => {
      const user = await enrolledSuperAdmin(locale);
      await signInWithPassword(page, locale, user);
      const toRecovery = page.getByRole("button", { name: twoFactor.verify.useRecovery });
      await tabTo(page, toRecovery);
      await page.keyboard.press("Enter");
      await expect(page.getByRole("form", { name: twoFactor.formLabelRecovery })).toBeVisible();
      const back = page.getByRole("button", { name: twoFactor.verify.useCode });
      await tabTo(page, back);
      await page.keyboard.press("Enter");
      await expect(codeForm(page, locale)).toBeVisible();

      await page.getByRole("button", { name: twoFactor.cancel }).click();
      await expect(page.getByRole("form", { name: auth.login.formLabel })).toBeVisible();
      expect((await context.cookies()).map((c) => c.name)).not.toContain("lp_at");
    });
  });

  test.describe(`two-factor enrollment (${locale})`, () => {
    test("setup: QR code and key, first code, recovery codes once, then sign in again", async ({
      page,
      context,
    }) => {
      const seen = watch(page);
      const user = await createUser({ role: "SuperAdmin", preferredLanguage: locale });
      await signInWithPassword(page, locale, user);

      await expect(page.getByRole("heading", { name: twoFactor.setup.title })).toBeFocused();
      await expectNoOtherLanguage(page, locale);
      // Nothing is requested until the user asks for it.
      expect(
        (await requestsOf(user.id)).filter((r) => r.path === "/api/v1/me/2fa/setup"),
      ).toHaveLength(0);
      await page.getByRole("button", { name: twoFactor.setup.start }).click();

      const qr = page.getByRole("img", { name: twoFactor.setup.qrLabel });
      await expect(qr).toBeVisible();
      expect(await qr.evaluate((svg) => svg.tagName.toLowerCase())).toBe("svg");
      const secret = (await page.getByTestId("two-factor-key").innerText()).replace(/\s/g, "");
      expect(secret).toMatch(/^[A-Z2-7]{32}$/);
      await expectNoOtherLanguage(page, locale);

      // A wrong first code: try again, with a fresh challenge.
      const form = page.getByRole("form", { name: twoFactor.setup.enable });
      await form.getByLabel(twoFactor.verify.codeLabel).fill(wrongCode(secret));
      await form.getByRole("button", { name: twoFactor.setup.enable }).click();
      await expect(alertWith(page, twoFactor.errors.codeInvalid)).toBeVisible();

      const code = await nextCode(secret);
      await form.getByLabel(twoFactor.verify.codeLabel).fill(code);
      await form.getByRole("button", { name: twoFactor.setup.enable }).click();

      // The 10 recovery codes, once; continuing requires confirming they were saved.
      const list = page.getByTestId("recovery-codes");
      await expect(list.getByRole("listitem")).toHaveCount(10);
      const stored = await getUser(user.id);
      expect(stored.twoFactor.enabled).toBe(true);
      expect(await list.getByRole("listitem").allInnerTexts()).toEqual(
        stored.twoFactor.recoveryCodes,
      );
      await expect(page.getByTestId("two-factor-key")).toHaveCount(0);
      await expect(qr).toHaveCount(0);
      const proceed = page.getByRole("button", { name: twoFactor.recovery.continue });
      await expect(proceed).toBeDisabled();
      await page.getByLabel(twoFactor.recovery.confirm).check();
      await proceed.click();

      // Back to the login form with the notice; the codes are gone from the page.
      await expect(
        page.getByRole("status").filter({ hasText: twoFactor.done.title }),
      ).toBeVisible();
      await expect(page.getByTestId("recovery-codes")).toHaveCount(0);
      expect((await context.cookies()).map((c) => c.name)).not.toContain("lp_at");
      expect(await challengeCookie(context)).toBeUndefined();

      // Signing in now asks for a code from the new secret.
      const login = page.getByRole("form", { name: auth.login.formLabel });
      await login.getByLabel(auth.fields.password).fill(user.password);
      await login.getByRole("button", { name: auth.login.submit }).click();
      await submitCode(page, locale, await nextCode(secret));
      await expect(page).toHaveURL(/\/admin$/);

      await expectNothingLeaked(
        page,
        [secret, code, ...stored.twoFactor.recoveryCodes],
        seen.consoleTexts,
      );
      expect([...seen.hosts]).toEqual(["localhost"]);
      expect(seen.unexpectedErrors).toEqual([]);
    });

    test("fits a 360px screen, keyboard first", async ({ page }) => {
      await page.setViewportSize({ width: 360, height: 740 });
      const user = await createUser({ role: "SuperAdmin", preferredLanguage: locale });
      await signInWithPassword(page, locale, user);
      const start = page.getByRole("button", { name: twoFactor.setup.start });
      await tabTo(page, start);
      await page.keyboard.press("Enter");
      await expect(page.getByRole("img", { name: twoFactor.setup.qrLabel })).toBeVisible();
      const overflow = () =>
        page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
      expect(await overflow()).toBeLessThanOrEqual(0);

      const secret = (await page.getByTestId("two-factor-key").innerText()).replace(/\s/g, "");
      const field = page
        .getByRole("form", { name: twoFactor.setup.enable })
        .getByLabel(twoFactor.verify.codeLabel);
      await tabTo(page, field);
      await page.keyboard.type(await nextCode(secret));
      await page.keyboard.press("Enter");
      await expect(page.getByTestId("recovery-codes").getByRole("listitem")).toHaveCount(10);
      await expect(page.getByRole("heading", { name: twoFactor.done.title })).toBeFocused();
      expect(await overflow()).toBeLessThanOrEqual(0);
      const confirm = page.getByLabel(twoFactor.recovery.confirm);
      await tabTo(page, confirm);
      await page.keyboard.press("Space");
      await expect(confirm).toBeChecked();
    });
  });

  test.describe(`recovery-code regeneration (${locale})`, () => {
    async function openSecurity(page: Page, context: BrowserContext, user: StubUser) {
      const session = await createSession(user.id);
      await context.addCookies([
        ...sessionCookies(session),
        { name: "lp_locale", value: locale, domain: "localhost", path: "/" },
      ]);
      await page.goto("/admin/security");
      return page.getByRole("form", { name: account.recoveryCodes.formLabel });
    }

    test("password and code required; new codes shown once; the old ones stop working", async ({
      page,
      context,
    }) => {
      const seen = watch(page);
      const user = await enrolledSuperAdmin(locale);
      const old = user.twoFactor.recoveryCodes;
      const form = await openSecurity(page, context, user);
      await expect(page.getByRole("heading", { name: account.recoveryCodes.title })).toBeVisible();
      await expect(page.getByText(account.recoveryCodes.warning)).toBeVisible();

      const password = form.getByLabel(account.recoveryCodes.password);
      const code = form.getByLabel(account.recoveryCodes.code);
      const submit = form.getByRole("button", { name: account.recoveryCodes.submit });

      await password.fill("not-the-password");
      await code.fill(await nextCode(user.twoFactor.secret!));
      await submit.click();
      await expect(alertWith(page, auth.errors.passwordIncorrect)).toBeVisible();
      await expect(password).toHaveValue("");
      await expect(code).toHaveValue("");
      await expect(password).toBeFocused();

      await password.fill(user.password);
      await code.fill(wrongCode(user.twoFactor.secret!));
      await submit.click();
      await expect(alertWith(page, account.recoveryCodes.codeInvalid)).toBeVisible();
      await expect(code).toBeFocused();

      await password.fill(user.password);
      await code.fill(await nextCode(user.twoFactor.secret!));
      await submit.click();
      await expect(
        page.getByRole("status").filter({ hasText: account.recoveryCodes.successTitle }),
      ).toBeVisible();
      const shown = await page.getByTestId("recovery-codes").getByRole("listitem").allInnerTexts();
      expect(shown).toHaveLength(10);
      const stored = (await getUser(user.id)).twoFactor.recoveryCodes;
      expect(shown).toEqual(stored);
      for (const earlier of old) expect(stored).not.toContain(earlier);

      const done = page.getByRole("button", { name: account.recoveryCodes.done });
      await expect(done).toBeDisabled();
      await page.getByLabel(twoFactor.recovery.confirm).check();
      await done.click();
      await expect(page.getByTestId("recovery-codes")).toHaveCount(0);
      await expect(form).toBeVisible();

      const texts = await collectPageTexts(page, locale);
      expect(leftoversFor(locale, "/admin/security", texts)).toEqual([]);
      await expectNothingLeaked(page, [...old, ...shown], seen.consoleTexts);
      expect(seen.unexpectedErrors).toEqual([]);
    });

    test("only SuperAdmin sees the card", async ({ page, context }) => {
      const user = await createUser({ role: "AcademicAdmin", preferredLanguage: locale });
      await openSecurity(page, context, user);
      await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
      await expect(page.getByRole("heading", { name: account.recoveryCodes.title })).toHaveCount(0);
    });
  });
}
