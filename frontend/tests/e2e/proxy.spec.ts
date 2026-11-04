import { expect, test, type APIResponse } from "@playwright/test";

/**
 * Language routing in src/proxy.ts, tested at the HTTP level (no browser). Redirects are not followed,
 * so status codes, Location and Set-Cookie are checked exactly.
 *
 * The platform default is `bn`: from the API when it runs, otherwise from LOCALE_FALLBACK=bn
 * (set for the e2e server in playwright.config.ts). Both are configured to the same value.
 */
const DEFAULT_LOCALE = "bn";
const noRedirect = { maxRedirects: 0 } as const;

function location(response: APIResponse): string | undefined {
  return response.headers()["location"];
}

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
    const response = await request.get("/en/login", noRedirect);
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
  for (const panel of ["/student", "/admin", "/marketing"]) {
    test(`${panel} stays unprefixed and is rendered in the cookie language`, async ({
      request,
    }) => {
      const byDefault = await request.get(panel, noRedirect);
      expect(byDefault.status()).toBe(200);
      expect(await byDefault.text()).toContain(`<html lang="${DEFAULT_LOCALE}"`);

      const english = await request.get(panel, {
        ...noRedirect,
        headers: { Cookie: "lp_locale=en" },
      });
      expect(english.status()).toBe(200);
      expect(await english.text()).toContain('<html lang="en"');
    });
  }

  test("panels ignore Accept-Language (cookie → platform default only)", async ({ request }) => {
    const response = await request.get("/student", {
      ...noRedirect,
      headers: { "Accept-Language": DEFAULT_LOCALE === "bn" ? "en" : "bn" },
    });
    expect(await response.text()).toContain(`<html lang="${DEFAULT_LOCALE}"`);
  });

  test("prefixed panel URLs redirect to the unprefixed URL and remember the language", async ({
    request,
  }) => {
    const response = await request.get("/en/marketing?tab=2", noRedirect);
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
      headers: { Cookie: "lp_locale=en" },
    });
    expect(response.status()).toBe(404);
    expect(await response.text()).toContain('<html lang="en"');
  });

  test("files with an extension are not handled by the proxy", async ({ request }) => {
    const response = await request.get("/icon.svg", noRedirect);
    expect(response.status()).toBe(200);
  });
});
