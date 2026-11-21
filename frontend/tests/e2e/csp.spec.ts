import { readFileSync } from "node:fs";
import path from "node:path";

import { expect, test, type Page } from "@playwright/test";

import { auditRows, AUDIT_PATH, detailButtons } from "./support/audit";
import { catalogs, LOCALES, useLocale, type Locale } from "./support/i18n";
import { card, expectCardsLoaded, label, openAsSuperAdmin } from "./support/roles";
import {
  createSession,
  createUser,
  injectFault,
  issueToken,
  newWorld,
  sessionCookies,
  setAuditLogs,
  signInAs,
  STUB_API_URL,
  type Role,
  type StubUser,
} from "./support/stub";
import { nextCode } from "./support/totp";

/**
 * S2.7 step 3: the frontend Content Security Policy ENFORCED in the production build (`src/config/security-headers.ts`,
 * one `Content-Security-Policy` header, no Report-Only). Every page and state below is visited in both languages, on
 * desktop and mobile, while the browser reports each violation (`securitypolicyviolation` events, forwarded across
 * navigations) and every CSP console message: the expected result is none at all. Enforcement tests prove that the
 * prohibited resources are really blocked (a data: image, eval, a request to another origin, an object, a <base>, a
 * form post to another origin, framing) and reported with the `enforce` disposition. The rollback mode
 * (`FRONTEND_CSP_MODE=report-only`) has its own build and spec: tests/e2e-csp-rollback. Against the TEST-ONLY stub
 * API (fake users, tokens and secrets).
 */

const NEW_PASSWORD = "a-brand-new-password";

type Violation = {
  url: string;
  directive: string;
  blocked: string;
  disposition: string;
  sample: string;
  source: string;
};

async function collectCsp(page: Page) {
  const violations: Violation[] = [];
  const consoleMessages: string[] = [];
  await page.exposeBinding(
    "__lpCspViolation",
    ({ page: from }, violation: Omit<Violation, "url">) => {
      violations.push({ url: from.url(), ...violation });
    },
  );
  await page.addInitScript(() => {
    document.addEventListener("securitypolicyviolation", (event) => {
      void (
        window as unknown as { __lpCspViolation: (value: Record<string, string>) => Promise<void> }
      ).__lpCspViolation({
        directive: event.effectiveDirective,
        blocked: event.blockedURI,
        disposition: event.disposition,
        sample: event.sample,
        source: `${event.sourceFile}:${event.lineNumber}`,
      });
    });
  });
  page.on("console", (message) => {
    if (/content.security.policy|report.only|refused to/i.test(message.text())) {
      consoleMessages.push(`${message.type()}: ${message.text()}`);
    }
  });
  return { violations, consoleMessages };
}

async function expectNoCspReports(
  page: Page,
  collected: { violations: Violation[]; consoleMessages: string[] },
) {
  // Let late reports (lazy chunks, prefetches) arrive before judging.
  await page.waitForLoadState("networkidle").catch(() => undefined);
  await page.waitForTimeout(300);
  expect(collected.violations, "CSP violations").toEqual([]);
  expect(collected.consoleMessages, "CSP console messages").toEqual([]);
}

async function signInWithPassword(page: Page, locale: Locale, user: StubUser) {
  const { auth } = catalogs[locale];
  await page.goto(`/${locale}/login`);
  const form = page.getByRole("form", { name: auth.login.formLabel });
  await form.getByLabel(auth.fields.email).fill(user.email);
  await form.getByLabel(auth.fields.password).fill(user.password);
  await form.getByRole("button", { name: auth.login.submit }).click();
}

async function openAs(page: Page, role: Role, locale: Locale, path: string, world?: string) {
  await signInAs(page.context(), role, { language: locale, world });
  await page.goto(path);
  await expect(page.locator("h1").first()).toBeVisible();
}

const ENFORCED_CSP =
  "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
  `img-src 'self'; font-src 'self'; connect-src 'self' ${new URL(STUB_API_URL).origin}; ` +
  "object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'; " +
  "manifest-src 'self'; worker-src 'none'";

/** An origin that is neither the site nor the API (nothing listens there; requests must never be sent). */
const FOREIGN = "http://127.0.0.1:9";

const reportsOf = (collected: { violations: Violation[] }) =>
  collected.violations.map((v) => `${v.directive}:${v.disposition}`);

test.describe("enforced headers (S2.7 step 3)", () => {
  test("one enforced CSP with the full policy, no Report-Only header", async ({ request }) => {
    for (const path of ["/bn", "/en/login", "/en/no-such-page"]) {
      const response = await request.get(path, { maxRedirects: 0 });
      const headers = response.headersArray();
      const values = (name: string) =>
        headers.filter((h) => h.name.toLowerCase() === name).map((h) => h.value);
      expect(values("content-security-policy"), path).toEqual([ENFORCED_CSP]);
      expect(values("content-security-policy-report-only"), path).toEqual([]);
      expect(values("x-frame-options"), path).toEqual(["DENY"]);
      expect(values("x-content-type-options"), path).toEqual(["nosniff"]);
      expect(values("referrer-policy"), path).toEqual(["strict-origin-when-cross-origin"]);
    }
  });
});

test.describe("enforcement blocks prohibited resources (S2.7 step 3)", () => {
  test("a data: image is blocked and reported (img-src)", async ({ page }) => {
    const collected = await collectCsp(page);
    await page.goto("/en");
    const loaded = await page.evaluate(
      () =>
        new Promise<boolean>((resolve) => {
          const image = new Image();
          image.onload = () => resolve(image.naturalWidth > 0);
          image.onerror = () => resolve(false);
          image.src =
            "data:image/gif;base64,R0lGODlhAQABAIAAAP///wAAACH5BAEAAAAALAAAAAABAAEAAAICRAEAOw==";
        }),
    );
    expect(loaded, "the image must not load").toBe(false);
    await expect.poll(() => reportsOf(collected)).toContain("img-src:enforce");
  });

  test("eval is blocked and reported (script-src)", async ({ page }) => {
    const collected = await collectCsp(page);
    await page.goto("/en");
    // A same-origin script file inserted by the page itself (as the app's own chunks are) that generates code.
    // Scripts injected by Playwright itself were observed to be exempt from the page's CSP, so the probe is served by
    // the test and loaded through the page's DOM.
    await page.route("**/__csp-eval-probe.js", (route) =>
      route.fulfill({
        contentType: "text/javascript",
        body:
          "try { new Function('return 41 + 1')(); window.__lpEval = 'ran'; }" +
          " catch (error) { window.__lpEval = error.name; }",
      }),
    );
    await page.evaluate(
      () =>
        new Promise<void>((resolve, reject) => {
          const script = document.createElement("script");
          script.src = "/__csp-eval-probe.js";
          script.onload = () => resolve();
          script.onerror = () => reject(new Error("probe script did not load"));
          document.head.append(script);
        }),
    );
    expect(await page.evaluate(() => (window as { __lpEval?: string }).__lpEval)).toBe("EvalError");
    await expect
      .poll(() => collected.violations.map((v) => `${v.directive}:${v.blocked}:${v.disposition}`))
      .toContain("script-src:eval:enforce");
  });

  test("a request to another origin is blocked before it is sent (connect-src)", async ({
    page,
  }) => {
    const collected = await collectCsp(page);
    const sent: string[] = [];
    page.on("request", (request) => {
      if (request.url().startsWith(FOREIGN)) sent.push(request.url());
    });
    await page.goto("/en");
    const outcome = await page.evaluate(
      (url) =>
        fetch(url).then(
          () => "fetched",
          (error: Error) => error.name,
        ),
      `${FOREIGN}/csp-probe`,
    );
    expect(outcome).toBe("TypeError");
    await expect.poll(() => reportsOf(collected)).toContain("connect-src:enforce");
    expect(sent, "no request may leave the browser").toEqual([]);
  });

  test("an object is blocked (object-src)", async ({ page }) => {
    const collected = await collectCsp(page);
    await page.goto("/en");
    await page.evaluate(() => {
      const object = document.createElement("object");
      object.type = "image/svg+xml";
      object.data = "/icon.svg";
      document.body.append(object);
    });
    await expect.poll(() => reportsOf(collected)).toContain("object-src:enforce");
  });

  test("a <base> element is ignored (base-uri)", async ({ page, baseURL }) => {
    const collected = await collectCsp(page);
    await page.goto("/en");
    const baseUri = await page.evaluate((foreign) => {
      const base = document.createElement("base");
      base.href = `${foreign}/`;
      document.head.prepend(base);
      return document.baseURI;
    }, FOREIGN);
    expect(baseUri.startsWith(baseURL!)).toBe(true);
    await expect.poll(() => reportsOf(collected)).toContain("base-uri:enforce");
  });

  test("a form post to another origin is blocked (form-action)", async ({ page }) => {
    const collected = await collectCsp(page);
    const sent: string[] = [];
    page.on("request", (request) => {
      if (request.url().startsWith(FOREIGN)) sent.push(request.url());
    });
    await page.goto("/en");
    const before = page.url();
    await page.evaluate((foreign) => {
      const form = document.createElement("form");
      form.method = "post";
      form.action = `${foreign}/submit`;
      document.body.append(form);
      form.submit();
    }, FOREIGN);
    await expect.poll(() => reportsOf(collected)).toContain("form-action:enforce");
    expect(page.url()).toBe(before);
    expect(sent, "the form must not be sent").toEqual([]);
  });

  test("another origin cannot frame the pages (frame-ancestors, X-Frame-Options)", async ({
    page,
    baseURL,
  }) => {
    // A page on another origin (127.0.0.1 instead of localhost), served by the test, embeds a real page of the site.
    const target = `${baseURL}/en`;
    const host = `${baseURL!.replace("localhost", "127.0.0.1")}/__csp-frame-host`;
    await page.route(host, (route) =>
      route.fulfill({
        contentType: "text/html",
        body: `<!doctype html><title>frame host</title><iframe id="victim" src="${target}"></iframe>`,
      }),
    );
    await page.goto(host);
    await page.waitForTimeout(1_500);
    const framed = page.frames().find((frame) => frame !== page.mainFrame());
    expect(framed, "the iframe exists").toBeTruthy();
    // The browser refuses to render the framed page: no document of the site loads inside the frame.
    expect(framed!.url()).not.toBe(target);
    expect(await framed!.locator("h1").count()).toBe(0);
  });
});

test("the root global-error document (served as built, with the real headers)", async ({
  page,
  request,
}) => {
  // The root layout cannot be made to fail from a test (no test hook exists in the application), so the prerendered
  // global-error document of THIS build (`.next/server/app/_global-error.html`, Next.js's root-error document) is
  // served at a probe URL with the headers of a real page response; its own scripts and styles then load from the
  // server under the real policy. The bilingual `app/global-error.tsx` content itself only renders after a real
  // root-layout failure; it adds no CSP-relevant resource (plain elements, the app stylesheet).
  const html = readFileSync(
    path.resolve(__dirname, "../../.next/server/app/_global-error.html"),
    "utf8",
  );
  const real = await request.get("/en");
  const headers: Record<string, string> = { "content-type": "text/html; charset=utf-8" };
  for (const name of [
    "content-security-policy",
    "x-frame-options",
    "x-content-type-options",
    "referrer-policy",
  ]) {
    headers[name] = real.headers()[name]!;
  }
  expect(headers["content-security-policy"]).toBe(ENFORCED_CSP);
  expect(real.headers()["content-security-policy-report-only"]).toBeUndefined();
  const collected = await collectCsp(page);
  await page.route("**/__csp-global-error-probe", (route) =>
    route.fulfill({ status: 500, headers, body: html }),
  );
  await page.goto("/__csp-global-error-probe");
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  await expectNoCspReports(page, collected);
});

for (const locale of LOCALES) {
  const { auth, account, common, audit, roles, dev } = catalogs[locale];
  const { twoFactor } = auth;

  test.describe(`CSP enforced, no violations (${locale})`, () => {
    test("public, auth and 404 pages", async ({ page }) => {
      const collected = await collectCsp(page);
      for (const path of [
        "",
        "/login",
        "/register",
        "/forgot-password",
        "/reset-password",
        "/accept-invitation",
        "/no-such-page",
      ]) {
        await page.goto(`/${locale}${path}`);
        await page.waitForLoadState("networkidle");
      }
      await expect(page.getByRole("heading", { level: 1 })).toHaveText(common.notFound.title);
      await expectNoCspReports(page, collected);
    });

    test("2FA verification, then Roles & Permissions, Audit log and Security (SuperAdmin)", async ({
      page,
    }) => {
      const collected = await collectCsp(page);
      const world = newWorld();
      await setAuditLogs(world, auditRows(3));
      const user = await createUser({
        role: "SuperAdmin",
        preferredLanguage: locale,
        twoFactor: true,
        world,
      });

      await signInWithPassword(page, locale, user);
      await expect(page.getByRole("heading", { name: twoFactor.verify.title })).toBeVisible();
      await page.getByRole("button", { name: twoFactor.verify.useRecovery }).click();
      await page.getByRole("button", { name: twoFactor.verify.useCode }).click();
      const form = page.getByRole("form", { name: twoFactor.formLabelCode });
      await form
        .getByLabel(twoFactor.verify.codeLabel)
        .fill(await nextCode(user.twoFactor.secret!));
      await form.getByRole("button", { name: twoFactor.verify.submit }).click();
      await expect(page).toHaveURL(/\/admin$/);
      await expect(page.locator("h1").first()).toBeVisible();

      await page.goto("/admin/roles");
      await expect(page.locator("h1").first()).toBeVisible();
      await page.waitForLoadState("networkidle");

      // S4.4: Admin › Class access, with the account list loaded.
      await page.goto("/admin/class-access");
      await expect(page.locator("h1").first()).toBeVisible();
      await page.waitForLoadState("networkidle");

      await page.goto(AUDIT_PATH);
      await detailButtons(page, locale).first().click();
      await expect(page.getByRole("dialog")).toBeVisible();
      await page.keyboard.press("Escape");
      await expect(page.getByRole("heading", { name: audit.page.title })).toBeVisible();

      await page.goto("/admin/security");
      const regenerate = page.getByRole("form", { name: account.recoveryCodes.formLabel });
      await regenerate.getByLabel(account.recoveryCodes.password).fill(user.password);
      await regenerate
        .getByLabel(account.recoveryCodes.code)
        .fill(await nextCode(user.twoFactor.secret!));
      await regenerate.getByRole("button", { name: account.recoveryCodes.submit }).click();
      await expect(page.getByTestId("recovery-codes").getByRole("listitem")).toHaveCount(10);

      await expectNoCspReports(page, collected);
    });

    test("2FA enrollment: QR code, setup key and recovery codes", async ({ page }) => {
      const collected = await collectCsp(page);
      const user = await createUser({ role: "SuperAdmin", preferredLanguage: locale });
      await signInWithPassword(page, locale, user);
      await page.getByRole("button", { name: twoFactor.setup.start }).click();
      await expect(page.getByRole("img", { name: twoFactor.setup.qrLabel })).toBeVisible();
      const secret = (await page.getByTestId("two-factor-key").innerText()).replace(/\s/g, "");
      const enable = page.getByRole("form", { name: twoFactor.setup.enable });
      await enable.getByLabel(twoFactor.verify.codeLabel).fill(await nextCode(secret));
      await enable.getByRole("button", { name: twoFactor.setup.enable }).click();
      await expect(page.getByTestId("recovery-codes").getByRole("listitem")).toHaveCount(10);
      await page.getByLabel(twoFactor.recovery.confirm).check();
      await page.getByRole("button", { name: twoFactor.recovery.continue }).click();
      await expect(page.getByTestId("login-announcer")).toContainText(twoFactor.done.title);
      await expectNoCspReports(page, collected);
    });

    test("the other panels and their Security pages", async ({ page }) => {
      const collected = await collectCsp(page);
      await openAs(page, "AcademicAdmin", locale, "/admin");
      await page.goto("/admin/security");
      await expect(page.locator("h1").first()).toBeVisible();
      await openAs(page, "Student", locale, "/student");
      await page.goto("/student/security");
      await expect(page.locator("h1").first()).toBeVisible();
      await openAs(page, "Marketing", locale, "/marketing");
      await page.goto("/marketing/security");
      await expect(page.locator("h1").first()).toBeVisible();
      await expectNoCspReports(page, collected);
    });

    test("forgot password, password reset and invitation acceptance", async ({ page }) => {
      const collected = await collectCsp(page);
      const user = await createUser({ role: "Student", preferredLanguage: locale });

      await page.goto(`/${locale}/forgot-password`);
      const forgot = page.getByRole("form", { name: auth.forgotPassword.formLabel });
      await forgot.getByLabel(auth.fields.email).fill(user.email);
      await forgot.getByRole("button", { name: auth.forgotPassword.submit }).click();
      await expect(
        page.getByRole("status").filter({ hasText: auth.forgotPassword.sentTitle }),
      ).toBeVisible();

      await page.goto(`/${locale}/reset-password#token=${await issueToken(user.id, "reset")}`);
      const reset = page.getByRole("form", { name: auth.resetPassword.formLabel });
      await reset.getByLabel(auth.fields.newPassword, { exact: true }).fill(NEW_PASSWORD);
      await reset.getByLabel(auth.fields.confirmPassword, { exact: true }).fill(NEW_PASSWORD);
      await reset.getByRole("button", { name: auth.resetPassword.submit }).click();
      await expect(page.getByRole("status")).toContainText(auth.resetPassword.successTitle);

      const invited = await createUser({
        role: "Student",
        preferredLanguage: locale,
        invited: true,
      });
      await page.goto(
        `/${locale}/accept-invitation#token=${await issueToken(invited.id, "invitation")}`,
      );
      const accept = page.getByRole("form", { name: auth.acceptInvitation.formLabel });
      await accept.getByLabel(auth.fields.newPassword, { exact: true }).fill(NEW_PASSWORD);
      await accept.getByLabel(auth.fields.confirmPassword, { exact: true }).fill(NEW_PASSWORD);
      await accept.getByRole("button", { name: auth.acceptInvitation.submit }).click();
      await expect(page.getByRole("status")).toContainText(auth.acceptInvitation.successTitle);

      await expectNoCspReports(page, collected);
    });

    test("language switching, sign-out and the session-ended login state", async ({ page }) => {
      const collected = await collectCsp(page);
      const other: Locale = locale === "bn" ? "en" : "bn";

      await page.goto(`/${locale}/login`);
      await page
        .getByRole("navigation", { name: common.languageSwitcher.label })
        .getByRole("link", { name: other === "bn" ? "বাংলা" : "English" })
        .click();
      await expect(page).toHaveURL(new RegExp(`/${other}/login$`));
      await expect(page.locator("html")).toHaveAttribute("lang", other);

      await openAs(page, "Student", locale, "/student");
      await page.getByRole("button", { name: new RegExp(auth.userMenu.label) }).click();
      await page.getByRole("menu").getByRole("menuitem", { name: auth.userMenu.signOut }).click();
      await expect(page).toHaveURL(/\/login/);

      await page.goto(`/${locale}/login?resume=0`);
      await expect(page.getByText(auth.login.sessionEndedTitle)).toBeVisible();

      await expectNoCspReports(page, collected);
    });

    test("the sessions list confirmation dialog", async ({ page }) => {
      const collected = await collectCsp(page);
      const { user } = await signInAs(page.context(), "Student", { language: locale });
      await createSession(user.id, { ipAddress: "203.0.113.9", userAgent: "OtherBrowser/1.0" });
      await page.goto("/student/security");
      const other = page
        .getByTestId("session-item")
        .filter({ has: page.getByRole("button", { name: account.sessions.end }) })
        .first();
      await other.getByRole("button", { name: account.sessions.end }).click();
      const dialog = page.getByRole("alertdialog", { name: account.sessions.endConfirmTitle });
      await expect(dialog).toBeVisible();
      await dialog.getByRole("button", { name: account.sessions.endConfirm }).click();
      await expect(
        page.getByRole("status").filter({ hasText: account.sessions.ended }),
      ).toBeVisible();
      await expectNoCspReports(page, collected);
    });

    test("Roles & Permissions editing and saving", async ({ page }) => {
      const collected = await collectCsp(page);
      await openAsSuperAdmin(page, locale);
      await expectCardsLoaded(page, locale);
      const target = card(page, locale, "AcademicAdmin").getByRole("checkbox", {
        name: label(locale, "users.read"),
        exact: true,
      });
      await target.check();
      await card(page, locale, "AcademicAdmin")
        .getByRole("button", { name: roles.form.save, exact: true })
        .click();
      await expect(
        card(page, locale, "AcademicAdmin")
          .getByRole("status")
          .filter({ hasText: roles.form.savedTitle }),
      ).toBeVisible();
      await expectNoCspReports(page, collected);
    });

    test("Audit log filters", async ({ page }) => {
      const collected = await collectCsp(page);
      const world = newWorld();
      await setAuditLogs(world, auditRows(5));
      await openAs(page, "SuperAdmin", locale, AUDIT_PATH, world);
      const field = (name: keyof typeof audit.filters) =>
        page.getByLabel(audit.filters[name], { exact: true });
      await field("action").selectOption("auth.sign_in");
      await field("outcome").selectOption("Success");
      await field("from").fill("2026-01-01");
      await field("to").fill("2026-12-31");
      await page.getByRole("button", { name: audit.filters.apply }).click();
      await page.waitForLoadState("networkidle");
      await page.getByRole("button", { name: audit.filters.clear }).click();
      await expect(page.getByRole("heading", { name: audit.page.title })).toBeVisible();
      await expectNoCspReports(page, collected);
    });

    test("the developer health page", async ({ page, context, baseURL }) => {
      const collected = await collectCsp(page);
      await useLocale(context, baseURL, locale);
      await page.goto("/dev/health");
      await expect(page.getByRole("heading", { name: dev.health.title })).toBeVisible();
      await page.waitForLoadState("networkidle");
      await expectNoCspReports(page, collected);
    });

    test("the localized error page", async ({ page }) => {
      const collected = await collectCsp(page);
      const world = newWorld();
      const user = await createUser({ role: "AcademicAdmin", preferredLanguage: locale, world });
      const session = await createSession(user.id);
      await page
        .context()
        .addCookies([
          ...sessionCookies(session),
          { name: "lp_locale", value: locale, domain: "localhost", path: "/" },
        ]);
      // The panel's server-side session read fails with a 5xx: the route's error boundary.
      await injectFault(world, {
        method: "GET",
        path: "/api/v1/me",
        action: "respond",
        status: 500,
        times: 20,
      });
      await page.goto("/admin");
      await expect(page.getByRole("heading", { name: common.routeError.title })).toBeVisible();
      await expectNoCspReports(page, collected);
    });
  });
}
