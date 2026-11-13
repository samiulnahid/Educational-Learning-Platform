import { expect, test, type Page } from "@playwright/test";

import { catalogs, LOCALES, type Locale } from "./support/i18n";
import {
  createSession,
  createUser,
  requestsOf,
  sessionCookies,
  type StubUser,
} from "./support/stub";
import { nextCode, wrongCode } from "./support/totp";

/**
 * Regression tests for the S2.5c review corrections, in the browser against the TEST-ONLY stub API (S2.5b mirror):
 * M1 (no sensitive value left in TanStack Query's mutation cache), M2 (the local countdown ignores the device wall
 * clock), L1 (one request per submission), L2 (empty vs. incorrect password), L3 (focus and announcements after the
 * two flows), L4 (clipboard hint), the QR safeguard and the pagehide cleanup. All secrets and codes are fake stub
 * data; nothing here involves the real API or a real SuperAdmin.
 */

const VERIFY = "/api/v1/auth/2fa/verify";
const SETUP = "/api/v1/me/2fa/setup";
const ENABLE = "/api/v1/me/2fa/enable";

const alertWith = (page: Page, text: string) => page.getByRole("alert").filter({ hasText: text });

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
  await codeForm(page, locale).getByLabel(twoFactor.verify.codeLabel).fill(code);
  await codeForm(page, locale).getByRole("button", { name: twoFactor.verify.submit }).click();
}

/**
 * Everything TanStack Query's MutationCache holds (status, variables, data of every mutation), read from the page's
 * QueryClientProvider through React's fiber tree. Test-only inspection of the real production build.
 */
function mutationCache(page: Page): Promise<string> {
  return page.evaluate(() => {
    type Fiber = { memoizedProps?: { client?: unknown }; return: Fiber | null };
    type Client = {
      getMutationCache: () => { getAll: () => { state: Record<string, unknown> }[] };
    };
    const start = document.querySelector("form, h1, main");
    const key = start && Object.keys(start).find((name) => name.startsWith("__reactFiber$"));
    let fiber = key ? ((start as unknown as Record<string, Fiber>)[key] ?? null) : null;
    while (fiber) {
      const client = fiber.memoizedProps?.client as Client | undefined;
      if (client && typeof client.getMutationCache === "function") {
        return JSON.stringify(
          client
            .getMutationCache()
            .getAll()
            .map(({ state }) => ({
              status: state.status,
              variables: state.variables,
              data: state.data,
            })),
        );
      }
      fiber = fiber.return;
    }
    throw new Error("QueryClientProvider not found");
  });
}

/** Waits until none of `values` is anywhere in the mutation cache (removal runs on a 0 ms timer). */
async function expectCacheFreeOf(page: Page, values: string[], label: string) {
  await expect
    .poll(
      async () => {
        const cache = await mutationCache(page);
        return values.filter((value) => value && cache.includes(value));
      },
      { message: `mutation cache after: ${label}` },
    )
    .toEqual([]);
}

const verifyCount = async (userId: string, path: string) =>
  (await requestsOf(userId)).filter((r) => r.method === "POST" && r.path === path).length;

/** Shifts the page's wall clock (`Date`) by `offset` ms; `performance.now()` is untouched, as on a real device. */
async function shiftWallClock(page: Page, offset: number) {
  await page.addInitScript((shift) => {
    const RealDate = Date;
    class ShiftedDate extends RealDate {
      constructor(...args: unknown[]) {
        if (args.length === 0) super(RealDate.now() + shift);
        else super(...(args as [string]));
      }
      static now() {
        return RealDate.now() + shift;
      }
    }
    window.Date = ShiftedDate as DateConstructor;
  }, offset);
}

for (const locale of LOCALES) {
  const { auth, account, common } = catalogs[locale];
  const { twoFactor } = auth;

  test.describe(`S2.5c corrections: sign-in and enrollment (${locale})`, () => {
    test("M1/L3/L4: enrollment leaves nothing sensitive in the mutation cache; focus and announcement after it", async ({
      page,
    }) => {
      const user = await createUser({ role: "SuperAdmin", preferredLanguage: locale });
      await signInWithPassword(page, locale, user);
      await expect(page.getByRole("heading", { name: twoFactor.setup.title })).toBeVisible();
      // The live region already exists during the step (so its later change is announced).
      const announcer = page.getByTestId("login-announcer");
      await expect(announcer).toHaveText("");
      const announcerHandle = await announcer.elementHandle();
      // 202 received: the password is gone from the sign-in mutation.
      await expectCacheFreeOf(page, [user.password], "the 202 answer");

      await page.getByRole("button", { name: twoFactor.setup.start }).click();
      const secret = (await page.getByTestId("two-factor-key").innerText()).replace(/\s/g, "");
      await expectCacheFreeOf(page, [secret, "otpauth"], "the setup answer (secret in state only)");

      const form = page.getByRole("form", { name: twoFactor.setup.enable });
      const wrong = wrongCode(secret);
      await form.getByLabel(twoFactor.verify.codeLabel).fill(wrong);
      await form.getByRole("button", { name: twoFactor.setup.enable }).click();
      await expect(alertWith(page, twoFactor.errors.codeInvalid)).toBeVisible();
      await expectCacheFreeOf(page, [wrong, secret], "a rejected first code");

      const code = await nextCode(secret);
      await form.getByLabel(twoFactor.verify.codeLabel).fill(code);
      await form.getByRole("button", { name: twoFactor.setup.enable }).click();
      const items = page.getByTestId("recovery-codes").getByRole("listitem");
      await expect(items).toHaveCount(10);
      const codes = await items.allInnerTexts();
      await expectCacheFreeOf(
        page,
        [code, secret, ...codes],
        "the enable answer (codes in state only)",
      );
      // L4: the clipboard hint is next to the copy button.
      await expect(page.getByTestId("clipboard-hint")).toHaveText(twoFactor.recovery.clipboardHint);

      await page.getByLabel(twoFactor.recovery.confirm).check();
      await page.getByRole("button", { name: twoFactor.recovery.continue }).click();

      // L3: focus on the password field; the SAME live region now announces that 2FA is on.
      const password = page
        .getByRole("form", { name: auth.login.formLabel })
        .getByLabel(auth.fields.password);
      await expect(password).toBeFocused();
      await expect(password).toHaveValue("");
      await expect(announcer).toContainText(twoFactor.done.title);
      await expect(announcer).toContainText(twoFactor.done.description);
      expect(await announcerHandle!.evaluate((node) => node.isConnected)).toBe(true);
      await expect(page.getByTestId("recovery-codes")).toHaveCount(0);
      await expectCacheFreeOf(page, [code, secret, ...codes, user.password], "continuing");

      // Signing in again: a rejected verification code is not kept either.
      await password.fill(user.password);
      await page.getByRole("button", { name: auth.login.submit }).click();
      const wrongVerify = wrongCode(secret);
      await submitCode(page, locale, wrongVerify);
      await expect(alertWith(page, twoFactor.errors.codeInvalid)).toBeVisible();
      await expectCacheFreeOf(page, [wrongVerify, user.password], "a rejected verification code");
      await submitCode(page, locale, await nextCode(secret));
      await expect(page).toHaveURL(/\/admin$/);
    });

    for (const [name, offset] of [
      ["fast", 6 * 60_000],
      ["slow", -6 * 60_000],
    ] as const) {
      test(`M2: a device clock 6 minutes ${name} does not end a valid step`, async ({ page }) => {
        await shiftWallClock(page, offset);
        const user = await createUser({
          role: "SuperAdmin",
          preferredLanguage: locale,
          twoFactor: true,
        });
        await signInWithPassword(page, locale, user);
        await expect(page.getByRole("heading", { name: twoFactor.verify.title })).toBeVisible();
        // The old implementation ended the step at once with a fast clock.
        await page.waitForTimeout(1_500);
        await expect(alertWith(page, twoFactor.expired.title)).toHaveCount(0);
        await submitCode(page, locale, await nextCode(user.twoFactor.secret!));
        await expect(page).toHaveURL(/\/admin$/);
      });
    }

    test("M2: the local countdown still ends the step after the 5-minute policy", async ({
      page,
    }) => {
      await page.clock.install();
      const user = await createUser({
        role: "SuperAdmin",
        preferredLanguage: locale,
        twoFactor: true,
      });
      await signInWithPassword(page, locale, user);
      await expect(page.getByRole("heading", { name: twoFactor.verify.title })).toBeVisible();
      await page.clock.fastForward("04:50");
      await expect(alertWith(page, twoFactor.expired.title)).toHaveCount(0);
      await page.clock.fastForward("00:15");
      await expect(alertWith(page, twoFactor.expired.title)).toBeVisible();
      await page.getByRole("button", { name: twoFactor.expired.restart }).click();
      const form = page.getByRole("form", { name: auth.login.formLabel });
      await expect(form.getByLabel(auth.fields.email)).toHaveValue(user.email);
    });

    test("M2: when the API has ended the step first, its answer decides", async ({ page }) => {
      const user = await createUser({
        role: "SuperAdmin",
        preferredLanguage: locale,
        twoFactor: true,
        challengeSeconds: 2,
      });
      await signInWithPassword(page, locale, user);
      await expect(page.getByRole("heading", { name: twoFactor.verify.title })).toBeVisible();
      await page.waitForTimeout(2_500);
      await expect(alertWith(page, twoFactor.expired.title)).toHaveCount(0); // not ended locally
      await submitCode(page, locale, await nextCode(user.twoFactor.secret!));
      await expect(alertWith(page, twoFactor.expired.title)).toBeVisible();
    });

    test("L1: two submissions before the next render send one verification", async ({ page }) => {
      const user = await createUser({
        role: "SuperAdmin",
        preferredLanguage: locale,
        twoFactor: true,
      });
      await signInWithPassword(page, locale, user);
      await codeForm(page, locale)
        .getByLabel(twoFactor.verify.codeLabel)
        .fill(await nextCode(user.twoFactor.secret!));
      await page.evaluate((name) => {
        const form = document.querySelector<HTMLFormElement>(`form[aria-label="${name}"]`)!;
        form.requestSubmit();
        form.requestSubmit();
      }, twoFactor.formLabelCode);
      await expect(page).toHaveURL(/\/admin$/);
      expect(await verifyCount(user.id, VERIFY)).toBe(1);
    });

    test("L1: double activation of setup and enable sends one request each", async ({ page }) => {
      const user = await createUser({ role: "SuperAdmin", preferredLanguage: locale });
      await signInWithPassword(page, locale, user);
      const start = page.getByRole("button", { name: twoFactor.setup.start });
      await expect(start).toBeVisible();
      await start.evaluate((button: HTMLButtonElement) => {
        button.click();
        button.click();
      });
      await expect(page.getByTestId("two-factor-key")).toBeVisible();
      expect(await verifyCount(user.id, SETUP)).toBe(1);

      const secret = (await page.getByTestId("two-factor-key").innerText()).replace(/\s/g, "");
      await page
        .getByRole("form", { name: twoFactor.setup.enable })
        .getByLabel(twoFactor.verify.codeLabel)
        .fill(await nextCode(secret));
      await page.evaluate((name) => {
        const form = document.querySelector<HTMLFormElement>(`form[aria-label="${name}"]`)!;
        form.requestSubmit();
        form.requestSubmit();
      }, twoFactor.setup.enable);
      await expect(page.getByTestId("recovery-codes").getByRole("listitem")).toHaveCount(10);
      expect(await verifyCount(user.id, ENABLE)).toBe(1);
      await expect(alertWith(page, twoFactor.expired.title)).toHaveCount(0);
    });

    test("QR safeguard: a non-ASCII provisioning URI is refused with a safe message", async ({
      page,
    }) => {
      const user = await createUser({ role: "SuperAdmin", preferredLanguage: locale });
      const injected = "otpauth://totp/শিক্ষা:admin";
      let secret = "";
      await page.route(`**${SETUP}`, async (route) => {
        const response = await route.fetch();
        const body = (await response.json()) as { secret: string };
        secret = body.secret;
        await route.fulfill({
          response,
          json: { ...body, otpAuthUri: `${injected}?secret=${body.secret}` },
        });
      });
      await signInWithPassword(page, locale, user);
      await page.getByRole("button", { name: twoFactor.setup.start }).click();
      await expect(alertWith(page, common.apiErrors.client_invalid_response)).toBeVisible();
      await expect(page.getByTestId("two-factor-qr")).toHaveCount(0);
      await expect(page.getByTestId("two-factor-key")).toHaveCount(0);
      const html = await page.content();
      expect(secret).not.toBe("");
      expect(html).not.toContain(secret);
      expect(html).not.toContain("otpauth");
    });

    test("pagehide: the step and the password are cleared; signing in again works", async ({
      page,
    }) => {
      const user = await createUser({
        role: "SuperAdmin",
        preferredLanguage: locale,
        twoFactor: true,
      });
      await signInWithPassword(page, locale, user);
      await expect(page.getByRole("heading", { name: twoFactor.verify.title })).toBeVisible();
      await page.evaluate(() =>
        window.dispatchEvent(new PageTransitionEvent("pagehide", { persisted: true })),
      );
      // Committed synchronously: nothing of the step is left in the DOM.
      await expect(page.getByRole("heading", { name: twoFactor.verify.title })).toHaveCount(0);
      const form = page.getByRole("form", { name: auth.login.formLabel });
      await expect(form.getByLabel(auth.fields.password)).toHaveValue("");
      await expectCacheFreeOf(page, [user.password], "pagehide");

      await form.getByLabel(auth.fields.password).fill(user.password);
      await form.getByRole("button", { name: auth.login.submit }).click();
      await submitCode(page, locale, await nextCode(user.twoFactor.secret!));
      await expect(page).toHaveURL(/\/admin$/);
    });

    test("navigating away during setup and back shows no secret", async ({ page }) => {
      const user = await createUser({ role: "SuperAdmin", preferredLanguage: locale });
      await signInWithPassword(page, locale, user);
      await page.getByRole("button", { name: twoFactor.setup.start }).click();
      const secret = (await page.getByTestId("two-factor-key").innerText()).replace(/\s/g, "");
      await page.goto(`/${locale}`);
      await page.goBack();
      await expect(page.getByRole("form", { name: auth.login.formLabel })).toBeVisible();
      await expect(page.getByTestId("two-factor-key")).toHaveCount(0);
      expect(await page.content()).not.toContain(secret);
    });
  });

  test.describe(`S2.5c corrections: recovery-code regeneration (${locale})`, () => {
    async function openSecurity(page: Page, user: StubUser) {
      const session = await createSession(user.id);
      await page
        .context()
        .addCookies([
          ...sessionCookies(session),
          { name: "lp_locale", value: locale, domain: "localhost", path: "/" },
        ]);
      await page.goto("/admin/security");
      return page.getByRole("form", { name: account.recoveryCodes.formLabel });
    }

    test("L2: an empty password and a rejected password have different messages", async ({
      page,
    }) => {
      const user = await createUser({
        role: "SuperAdmin",
        preferredLanguage: locale,
        twoFactor: true,
      });
      const form = await openSecurity(page, user);
      const password = form.getByLabel(account.recoveryCodes.password);
      const code = form.getByLabel(account.recoveryCodes.code);
      const submit = form.getByRole("button", { name: account.recoveryCodes.submit });

      await code.fill(await nextCode(user.twoFactor.secret!));
      await submit.click();
      await expect(form.getByText(auth.validation.currentPasswordRequired)).toBeVisible();
      await expect(page.getByText(auth.errors.passwordIncorrect)).toHaveCount(0);
      expect(await verifyCount(user.id, "/api/v1/me/2fa/recovery-codes")).toBe(0);

      await password.fill("not-the-password");
      await code.fill(await nextCode(user.twoFactor.secret!));
      await submit.click();
      await expect(alertWith(page, auth.errors.passwordIncorrect)).toBeVisible();
      await expect(form.getByText(auth.validation.currentPasswordRequired)).toHaveCount(0);
    });

    test("M1/L3/L4: no secret kept in the cache; focus and announcement after saving", async ({
      page,
    }) => {
      const user = await createUser({
        role: "SuperAdmin",
        preferredLanguage: locale,
        twoFactor: true,
      });
      const form = await openSecurity(page, user);
      const announcer = page.getByTestId("recovery-codes-announcer");
      await expect(announcer).toHaveText("");
      const announcerHandle = await announcer.elementHandle();

      const code = await nextCode(user.twoFactor.secret!);
      await form.getByLabel(account.recoveryCodes.password).fill(user.password);
      await form.getByLabel(account.recoveryCodes.code).fill(code);
      await form.getByRole("button", { name: account.recoveryCodes.submit }).click();
      const items = page.getByTestId("recovery-codes").getByRole("listitem");
      await expect(items).toHaveCount(10);
      const codes = await items.allInnerTexts();
      await expectCacheFreeOf(page, [user.password, code, ...codes], "the regeneration answer");
      await expect(page.getByTestId("clipboard-hint")).toHaveText(twoFactor.recovery.clipboardHint);

      await page.getByLabel(twoFactor.recovery.confirm).check();
      await page.getByRole("button", { name: account.recoveryCodes.done }).click();
      // L3: focus on the confirmation; the same live region announces it.
      const notice = page
        .locator("div[tabindex='-1']")
        .filter({ hasText: account.recoveryCodes.savedNotice });
      await expect(notice).toBeFocused();
      await expect(announcer).toHaveText(account.recoveryCodes.savedNotice);
      expect(await announcerHandle!.evaluate((node) => node.isConnected)).toBe(true);
      await expect(page.getByTestId("recovery-codes")).toHaveCount(0);
      await expectCacheFreeOf(page, [user.password, code, ...codes], "saving the codes");
      // Keyboard: the next Tab reaches the form again.
      await page.keyboard.press("Tab");
      await expect(page.locator(":focus")).toBeVisible();
    });

    test("pagehide while the new codes are shown removes them", async ({ page }) => {
      const user = await createUser({
        role: "SuperAdmin",
        preferredLanguage: locale,
        twoFactor: true,
      });
      const form = await openSecurity(page, user);
      await form.getByLabel(account.recoveryCodes.password).fill(user.password);
      await form
        .getByLabel(account.recoveryCodes.code)
        .fill(await nextCode(user.twoFactor.secret!));
      await form.getByRole("button", { name: account.recoveryCodes.submit }).click();
      const items = page.getByTestId("recovery-codes").getByRole("listitem");
      await expect(items).toHaveCount(10);
      const codes = await items.allInnerTexts();
      await page.evaluate(() =>
        window.dispatchEvent(new PageTransitionEvent("pagehide", { persisted: true })),
      );
      await expect(page.getByTestId("recovery-codes")).toHaveCount(0);
      const html = await page.content();
      for (const value of codes) expect(html).not.toContain(value);
      await expect(page.getByRole("form", { name: account.recoveryCodes.formLabel })).toBeVisible();
    });
  });
}
