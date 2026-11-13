import { expect, test, type APIRequest, type APIResponse } from "@playwright/test";

import { createSession, createUser, STUB_API_URL, type Role } from "./support/stub";

/**
 * Language routing in src/proxy.ts, tested at the HTTP level (no browser). Redirects are not followed,
 * so status codes, Location and Set-Cookie are checked exactly.
 *
 * The platform default is `bn`: from the (stub) API, otherwise from LOCALE_FALLBACK=bn (set for the
 * e2e server in playwright.config.ts). Both are configured to the same value.
 *
 * Role panels redirect to the login page without the `lp_at` cookie (S1.7b), so the panel routing
 * tests send a real session cookie from the test-only stub API.
 */
const DEFAULT_LOCALE = "bn";
const noRedirect = { maxRedirects: 0 } as const;

/** Accept header of a browser page load (Safari's; Chromium and Firefox also list text/html first). */
const PAGE_ACCEPT = "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8";
/** Headers of a page load in a browser with Fetch Metadata. */
const BROWSER_NAVIGATION = {
  "sec-fetch-mode": "navigate",
  "sec-fetch-dest": "document",
  accept: PAGE_ACCEPT,
};

function location(response: APIResponse): string | undefined {
  return response.headers()["location"];
}

/** One request from a fresh context: no cookie stored by an earlier response is sent along. */
async function getWithoutCookieJar(
  requests: APIRequest,
  baseURL: string | undefined,
  path: string,
  headers: Record<string, string>,
) {
  const context = await requests.newContext({ baseURL });
  const response = await context.get(path, { ...noRedirect, headers });
  return {
    status: response.status(),
    cookie: localeCookie(response),
    dispose: () => context.dispose(),
  };
}

/** `lp_at=…` of a new session of a new user with `role` (stub API). */
async function accessCookie(role: Role): Promise<string> {
  const user = await createUser({ role });
  return `lp_at=${(await createSession(user.id)).accessToken}`;
}

const PANEL_ROLES = {
  "/student": "Student",
  "/admin": "AcademicAdmin",
  "/marketing": "Marketing",
} as const;

function localeCookie(response: APIResponse): string | undefined {
  return response
    .headersArray()
    .filter((header) => header.name.toLowerCase() === "set-cookie")
    .map((header) => header.value)
    .find((value) => value.startsWith("lp_locale="));
}

test.describe("public URLs without a language", () => {
  test("/ redirects to the platform default when nothing else is known", async ({ request }) => {
    const response = await request.get("/", noRedirect);
    expect(response.status()).toBe(307);
    expect(location(response)).toBe(`/${DEFAULT_LOCALE}`);
  });

  for (const [header, expected] of [
    ["en-US,en;q=0.9", "en"],
    ["bn-BD", "bn"],
    ["fr, bn-BD;q=0.5", "bn"],
    ["fr;q=1, en;q=0.4, bn;q=0", "en"],
    ["fr, de", DEFAULT_LOCALE],
    ["*", DEFAULT_LOCALE],
    [`${"x".repeat(5000)}, en`, DEFAULT_LOCALE],
  ] as const) {
    test(`Accept-Language "${header.slice(0, 30)}" → /${expected}`, async ({ request }) => {
      const response = await request.get("/", {
        ...noRedirect,
        headers: { "Accept-Language": header },
      });
      expect(response.status()).toBe(307);
      expect(location(response)).toBe(`/${expected}`);
    });
  }

  test("the cookie wins over Accept-Language; invalid cookie values are ignored", async ({
    request,
  }) => {
    const withCookie = await request.get("/", {
      ...noRedirect,
      headers: { Cookie: "lp_locale=en", "Accept-Language": "bn" },
    });
    expect(location(withCookie)).toBe("/en");

    const invalid = await request.get("/", {
      ...noRedirect,
      headers: { Cookie: "lp_locale=zz", "Accept-Language": "en" },
    });
    expect(location(invalid)).toBe("/en");
  });

  test("path, query string and invalid language prefixes are preserved", async ({ request }) => {
    const login = await request.get("/login?next=%2Fstudent&x=1", noRedirect);
    expect(location(login)).toBe(`/${DEFAULT_LOCALE}/login?next=%2Fstudent&x=1`);

    const foreign = await request.get("/fr/xyz", noRedirect);
    expect(location(foreign)).toBe(`/${DEFAULT_LOCALE}/fr/xyz`);
  });
});

test.describe("prefixed public URLs", () => {
  test("are served directly and remember the language in a secure HttpOnly cookie", async ({
    request,
  }) => {
    const response = await request.get("/en/login", { ...noRedirect, headers: BROWSER_NAVIGATION });
    expect(response.status()).toBe(200);
    expect(await response.text()).toContain('<html lang="en"');

    const cookie = localeCookie(response) ?? "";
    expect(cookie).toMatch(/^lp_locale=en;/);
    expect(cookie).toMatch(/HttpOnly/i);
    expect(cookie).toMatch(/SameSite=lax/i);
    expect(cookie).toMatch(/Path=\//i);
    expect(cookie).toMatch(/Max-Age=31536000/i);
    // The e2e server is a production build: Secure outside Development.
    expect(cookie).toMatch(/Secure/i);
  });

  test("a page load remembers the language, also over another language's cookie", async ({
    playwright,
    baseURL,
  }) => {
    for (const cookie of [undefined, "lp_locale=en"]) {
      const result = await getWithoutCookieJar(playwright.request, baseURL, "/bn", {
        ...BROWSER_NAVIGATION,
        ...(cookie ? { Cookie: cookie } : {}),
      });
      expect(result.status, `cookie ${cookie}`).toBe(200);
      expect(result.cookie ?? "", `cookie ${cookie}`).toMatch(/^lp_locale=bn;/);
      await result.dispose();
    }
  });

  // Older browsers send no Fetch Metadata (e.g. Safari before 16.4): the Accept header decides.
  test("older browsers: a page load (Accept: text/html) still remembers the language", async ({
    playwright,
    baseURL,
  }) => {
    for (const accept of [PAGE_ACCEPT, "TEXT/HTML", "application/xml;q=0.9, text/html;q=0.5"]) {
      for (const cookie of [undefined, "lp_locale=en"]) {
        const label = `Accept "${accept}", cookie ${cookie}`;
        const result = await getWithoutCookieJar(playwright.request, baseURL, "/bn", {
          accept,
          ...(cookie ? { Cookie: cookie } : {}),
        });
        expect(result.status, label).toBe(200);
        expect(result.cookie ?? "", label).toMatch(/^lp_locale=bn;/);
        await result.dispose();
      }
    }
  });

  test("older browsers: a router fetch (Accept: */*) never sets or overwrites the cookie", async ({
    playwright,
    baseURL,
  }) => {
    // The fetch() default, HTML explicitly refused (q=0), and no Accept header at all.
    for (const accept of ["*/*", "Text/HTML;q=0, */*", undefined]) {
      for (const cookie of [undefined, "lp_locale=en"]) {
        const label = `Accept "${accept}", cookie ${cookie}`;
        const result = await getWithoutCookieJar(playwright.request, baseURL, "/bn", {
          rsc: "1",
          "next-router-prefetch": "1",
          ...(accept ? { accept } : {}),
          ...(cookie ? { Cookie: cookie } : {}),
        });
        expect(result.status, label).toBeLessThan(400);
        expect(result.cookie, label).toBeUndefined();
        await result.dispose();
      }
    }
  });

  // Regression: a prefetch started before a language switch finished after it and reverted the
  // cookie (F4.5 switcher investigation). Router fetches must never write the language. The
  // headers are what the browser sends; Next.js strips the router headers before the proxy runs.
  const backgroundFetch = { "sec-fetch-mode": "cors", "sec-fetch-dest": "empty" };
  for (const [kind, routerHeaders] of [
    ["next-router-prefetch", { rsc: "1", "next-router-prefetch": "1" }],
    ["rsc", { rsc: "1" }],
  ] as const) {
    test(`router fetches (${kind}) never set or overwrite the cookie`, async ({
      playwright,
      baseURL,
    }) => {
      for (const cookie of [undefined, "lp_locale=en"]) {
        const result = await getWithoutCookieJar(playwright.request, baseURL, "/bn", {
          ...routerHeaders,
          ...backgroundFetch,
          ...(cookie ? { Cookie: cookie } : {}),
        });
        expect(result.status, `cookie ${cookie}`).toBeLessThan(400);
        expect(result.cookie, `cookie ${cookie}`).toBeUndefined();
        await result.dispose();
      }
    });
  }

  test("do not set the cookie again when it already matches", async ({ request }) => {
    const response = await request.get("/bn", {
      ...noRedirect,
      headers: { Cookie: "lp_locale=bn" },
    });
    expect(response.status()).toBe(200);
    expect(localeCookie(response)).toBeUndefined();
  });

  test("trailing slashes are removed", async ({ request }) => {
    const response = await request.get("/bn/login/", noRedirect);
    expect(response.status()).toBe(308);
    expect(location(response)).toBe("/bn/login");
  });
});

test.describe("panel URLs", () => {
  for (const [panel, role] of Object.entries(PANEL_ROLES)) {
    test(`${panel} stays unprefixed and is rendered in the cookie language`, async ({
      request,
    }) => {
      const session = await accessCookie(role);
      const byDefault = await request.get(panel, { ...noRedirect, headers: { Cookie: session } });
      expect(byDefault.status()).toBe(200);
      expect(await byDefault.text()).toContain(`<html lang="${DEFAULT_LOCALE}"`);

      const english = await request.get(panel, {
        ...noRedirect,
        headers: { Cookie: `${session}; lp_locale=en` },
      });
      expect(english.status()).toBe(200);
      expect(await english.text()).toContain('<html lang="en"');
    });
  }

  test("panels ignore Accept-Language (cookie → platform default only)", async ({ request }) => {
    const response = await request.get("/student", {
      ...noRedirect,
      headers: {
        Cookie: await accessCookie("Student"),
        "Accept-Language": DEFAULT_LOCALE === "bn" ? "en" : "bn",
      },
    });
    expect(await response.text()).toContain(`<html lang="${DEFAULT_LOCALE}"`);
  });

  test("prefixed panel URLs redirect to the unprefixed URL and remember the language", async ({
    request,
  }) => {
    const response = await request.get("/en/marketing?tab=2", {
      ...noRedirect,
      headers: { ...BROWSER_NAVIGATION, Cookie: await accessCookie("Marketing") },
    });
    expect(response.status()).toBe(307);
    expect(location(response)).toBe("/marketing?tab=2");
    expect(localeCookie(response)).toMatch(/^lp_locale=en;/);
  });

  test("trailing slashes are removed", async ({ request }) => {
    const response = await request.get("/student/", noRedirect);
    expect(response.status()).toBe(308);
    expect(location(response)).toBe("/student");
  });
});

test.describe("redirect chains and not-found", () => {
  for (const path of ["/", "/login", "/bn/student", "/en/admin?a=1&b=2", "/fr/x"]) {
    test(`${path} resolves in a single redirect`, async ({ request }) => {
      const first = await request.get(path, noRedirect);
      expect(first.status()).toBe(307);
      const second = await request.get(location(first) ?? "", noRedirect);
      expect([200, 404]).toContain(second.status());
    });
  }

  for (const [path, lang] of [
    ["/bn/does-not-exist", "bn"],
    ["/en/does-not-exist", "en"],
  ] as const) {
    test(`${path} is a localized 404 with noindex`, async ({ request }) => {
      const response = await request.get(path, noRedirect);
      expect(response.status()).toBe(404);
      const html = await response.text();
      expect(html).toContain(`<html lang="${lang}"`);
      expect(html).toMatch(/<meta name="robots" content="noindex"/);
    });
  }

  test("unknown panel sub-paths are 404 in the cookie language", async ({ request }) => {
    const response = await request.get("/student/nope", {
      ...noRedirect,
      headers: { Cookie: `${await accessCookie("Student")}; lp_locale=en` },
    });
    expect(response.status()).toBe(404);
    expect(await response.text()).toContain('<html lang="en"');
  });

  test("files with an extension are not handled by the proxy", async ({ request }) => {
    const response = await request.get("/icon.svg", noRedirect);
    expect(response.status()).toBe(200);
  });
});

test.describe("session redirect (S1.7b: a hint, never authorization)", () => {
  for (const panel of Object.keys(PANEL_ROLES)) {
    test(`${panel} without lp_at goes to the localized login page with returnTo`, async ({
      request,
    }) => {
      const response = await request.get(panel, noRedirect);
      expect(response.status()).toBe(307);
      expect(location(response)).toBe(
        `/${DEFAULT_LOCALE}/login?returnTo=${encodeURIComponent(panel)}`,
      );
    });
  }

  test("the login language follows the cookie, never Accept-Language (panel rules)", async ({
    request,
  }) => {
    const english = await request.get("/admin", {
      ...noRedirect,
      headers: { Cookie: "lp_locale=en", "Accept-Language": "bn" },
    });
    expect(location(english)).toBe("/en/login?returnTo=%2Fadmin");

    const byDefault = await request.get("/admin", {
      ...noRedirect,
      headers: { "Accept-Language": DEFAULT_LOCALE === "bn" ? "en" : "bn" },
    });
    expect(location(byDefault)).toBe(`/${DEFAULT_LOCALE}/login?returnTo=%2Fadmin`);
  });

  test("a prefixed panel URL keeps its language and query, and remembers the language", async ({
    request,
  }) => {
    const response = await request.get("/en/marketing?tab=2&x=a%20b", {
      ...noRedirect,
      headers: BROWSER_NAVIGATION,
    });
    expect(response.status()).toBe(307);
    expect(location(response)).toBe(
      `/en/login?returnTo=${encodeURIComponent("/marketing?tab=2&x=a+b")}`,
    );
    expect(localeCookie(response)).toMatch(/^lp_locale=en;/);
  });

  test("an over-long query string is dropped, the panel path is kept", async ({ request }) => {
    const response = await request.get(`/student?q=${"x".repeat(3000)}`, noRedirect);
    expect(location(response)).toBe(`/${DEFAULT_LOCALE}/login?returnTo=%2Fstudent`);
  });

  test("an empty lp_at is no session hint", async ({ request }) => {
    const response = await request.get("/student", {
      ...noRedirect,
      headers: { Cookie: "lp_at=" },
    });
    expect(response.status()).toBe(307);
  });

  test("a present lp_at passes the proxy even when it is invalid (the API decides)", async ({
    request,
  }) => {
    const response = await request.get("/student", {
      ...noRedirect,
      headers: { Cookie: "lp_at=forged.not.valid" },
    });
    expect(response.status()).not.toBe(307);
    expect(location(response)).toBeUndefined();
  });

  test("after a silent resume without the cookie: the login form, no second resume", async ({
    request,
  }) => {
    const response = await request.get("/student?tab=1&lp_resumed=1", noRedirect);
    expect(location(response)).toBe(
      `/${DEFAULT_LOCALE}/login?returnTo=${encodeURIComponent("/student?tab=1")}&resume=0`,
    );
  });

  test("with the cookie, the resume marker is removed from the panel URL", async ({ request }) => {
    const cookie = await accessCookie("Student");
    const unprefixed = await request.get("/student?tab=1&lp_resumed=1", {
      ...noRedirect,
      headers: { Cookie: cookie },
    });
    expect(unprefixed.status()).toBe(307);
    expect(location(unprefixed)).toBe("/student?tab=1");

    const prefixed = await request.get("/en/student?lp_resumed=1", {
      ...noRedirect,
      headers: { Cookie: cookie },
    });
    expect(location(prefixed)).toBe("/student");
  });

  test("public, auth and dev pages are not affected", async ({ request }) => {
    for (const path of ["/bn", "/en/login", "/bn/register", "/dev/health"]) {
      const response = await request.get(path, noRedirect);
      expect(response.status(), path).toBe(200);
    }
  });

  test("signed-in panel responses are never publicly cacheable", async ({ request }) => {
    const response = await request.get("/student", {
      ...noRedirect,
      headers: { Cookie: await accessCookie("Student") },
    });
    expect(response.status()).toBe(200);
    const cacheControl = response.headers()["cache-control"] ?? "";
    expect(cacheControl).not.toMatch(/public|s-maxage/i);
    expect(cacheControl).toMatch(/private|no-store/i);
  });
});

test.describe("frontend security headers (S1.8; enforced CSP since S2.7 step 3; not the API's set)", () => {
  // The production build enforces ONE full policy (it includes frame-ancestors 'none'); no Report-Only header.
  const ENFORCED_CSP =
    "default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; " +
    `img-src 'self'; font-src 'self'; connect-src 'self' ${new URL(STUB_API_URL).origin}; ` +
    "object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'; " +
    "manifest-src 'self'; worker-src 'none'";
  const EXPECTED: [string, string][] = [
    ["content-security-policy", ENFORCED_CSP],
    ["x-frame-options", "DENY"],
    ["x-content-type-options", "nosniff"],
    ["referrer-policy", "strict-origin-when-cross-origin"],
  ];

  function expectHeadersOnce(response: APIResponse, label: string) {
    const all = response.headersArray();
    for (const [name, value] of EXPECTED) {
      const values = all.filter((h) => h.name.toLowerCase() === name).map((h) => h.value);
      expect(values, `${name} on ${label}`).toEqual([value]);
    }
    const reportOnly = all.filter(
      (h) => h.name.toLowerCase() === "content-security-policy-report-only",
    );
    expect(reportOnly, `no Report-Only header on ${label}`).toEqual([]);
  }

  test("pages, redirects, errors and static files all carry them exactly once", async ({
    request,
  }) => {
    const page = await request.get("/bn", noRedirect);
    expect(page.status()).toBe(200);
    expectHeadersOnce(page, "a page");

    // A static asset of that page (Next.js build output).
    const asset = /\/_next\/static\/[^"']+\.js/.exec(await page.text())?.[0];
    expect(asset).toBeTruthy();
    const assetResponse = await request.get(asset!, noRedirect);
    expect(assetResponse.status()).toBe(200);
    expectHeadersOnce(assetResponse, "a static asset");

    for (const [path, status] of [
      ["/", 307], // the proxy's language redirect
      ["/student", 307], // the proxy's session redirect
      ["/bn/does-not-exist", 404],
      ["/icon.svg", 200],
    ] as const) {
      const response = await request.get(path, noRedirect);
      expect(response.status(), path).toBe(status);
      expectHeadersOnce(response, path);
    }

    const panel = await request.get("/student", {
      ...noRedirect,
      headers: { Cookie: await accessCookie("Student") },
    });
    expect(panel.status()).toBe(200);
    expectHeadersOnce(panel, "a signed-in panel page");
  });
});
