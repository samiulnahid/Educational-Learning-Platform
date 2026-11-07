import { expect, test } from "@playwright/test";

import { createApiClient } from "@/lib/api/client";
import { isApiError } from "@/lib/api/errors";
import { createBrowserAuth } from "@/lib/auth/browser-auth";
import { createCsrfTokenStore } from "@/lib/auth/csrf";

import { BASE_URL, createFakeFetch, problem, setup } from "./support/fake-api";

const CSRF = "/api/v1/auth/csrf";

test.describe("anti-forgery token on browser requests", () => {
  test("reads carry no token and fetch none", async () => {
    const api = setup(() => ({ status: 200, body: { ok: true } }));

    await api.client.get("/api/v1/me");

    expect(api.calls).toEqual([{ method: "GET", path: "/api/v1/me", csrf: null, cookie: null }]);
  });

  test("state-changing requests fetch the token once and reuse it", async () => {
    const api = setup(() => ({ status: 204 }));

    await api.client.post("/api/v1/me/sessions/revoke-others");
    await api.client.put("/api/v1/me/language", { preferredLanguage: "bn" });
    await api.client.patch("/api/v1/anything");
    await api.client.delete("/api/v1/anything");

    expect(api.count("GET", CSRF)).toBe(1);
    expect(api.calls.filter((call) => call.path !== CSRF).map((call) => call.csrf)).toEqual([
      "token-1",
      "token-1",
      "token-1",
      "token-1",
    ]);
  });

  test("concurrent requests share one token fetch", async () => {
    const api = setup(() => ({ status: 204 }));

    await Promise.all([1, 2, 3].map(() => api.client.post("/api/v1/me/sessions/revoke-others")));

    expect(api.count("GET", CSRF)).toBe(1);
  });

  test("auth.csrf_invalid fetches a new token and retries exactly once", async () => {
    const api = setup((call) =>
      call.csrf === "token-1" ? problem(403, "auth.csrf_invalid") : { status: 204 },
    );

    await api.client.post("/api/v1/me/sessions/revoke-others");

    expect(api.calls.map((call) => `${call.method} ${call.path} ${call.csrf ?? ""}`)).toEqual([
      `GET ${CSRF} `,
      "POST /api/v1/me/sessions/revoke-others token-1",
      `GET ${CSRF} `,
      "POST /api/v1/me/sessions/revoke-others token-2",
    ]);
  });

  test("a second auth.csrf_invalid is returned to the caller, not retried again", async () => {
    const api = setup(() => problem(403, "auth.csrf_invalid"));

    const error = await api.client.post("/api/v1/me/sessions/revoke-others").catch((e) => e);

    expect(isApiError(error) && error.code).toBe("auth.csrf_invalid");
    expect(api.count("POST", "/api/v1/me/sessions/revoke-others")).toBe(2);
    expect(api.count("GET", CSRF)).toBe(2);
  });

  test("a csrf_invalid on a read is never retried", async () => {
    const api = setup(() => problem(403, "auth.csrf_invalid"));

    await api.client.get("/api/v1/anything").catch(() => undefined);

    expect(api.calls).toHaveLength(1);
  });

  test("other 403 responses (auth.origin_invalid, forbidden) are not retried", async () => {
    for (const code of ["auth.origin_invalid", "auth.forbidden"]) {
      const api = setup(() => problem(403, code));

      await api.client.post("/api/v1/me/sessions/revoke-others").catch(() => undefined);

      expect(api.count("POST", "/api/v1/me/sessions/revoke-others")).toBe(1);
    }
  });

  for (const [method, path] of [
    ["POST", "/api/v1/auth/login"],
    ["POST", "/api/v1/auth/logout"],
    ["POST", "/api/v1/auth/reset-password"],
    ["POST", "/api/v1/auth/accept-invitation"],
    ["PUT", "/api/v1/me/password"],
    ["DELETE", "/api/v1/me/sessions/0b5f0e5e-0000-4000-8000-000000000001"],
  ] as const) {
    test(`the token is dropped after a successful ${method} ${path}`, async () => {
      const api = setup(() => ({ status: 204 }));

      await api.client.request(path, { method });
      await api.client.post("/api/v1/me/sessions/revoke-others");

      expect(api.count("GET", CSRF)).toBe(2);
      expect(api.calls.at(-1)?.csrf).toBe("token-2");
    });
  }

  test("the token is kept after a failed sign-in (the caller did not change)", async () => {
    const api = setup((call) =>
      call.path === "/api/v1/auth/login"
        ? problem(401, "auth.invalid_credentials")
        : { status: 204 },
    );

    await api.client
      .post("/api/v1/auth/login", { email: "a@b.c", password: "x" })
      .catch(() => undefined);
    await api.client.post("/api/v1/me/sessions/revoke-others");

    expect(api.count("GET", CSRF)).toBe(1);
  });

  test("outside the browser no token is fetched and nothing is sent", async () => {
    const api = setup(() => ({ status: 204 }), { isBrowser: () => false });

    const error = await api.client.post("/api/v1/me/sessions/revoke-others").catch((e) => e);

    expect(error).toBeInstanceOf(Error);
    expect(api.calls).toHaveLength(0);
  });

  test("an empty token response is rejected and the request is not sent", async () => {
    const api = createFakeFetch((call) =>
      call.path === CSRF ? { status: 200, body: { token: "" } } : { status: 204 },
    );
    const auth = createBrowserAuth({
      client: createApiClient({ baseUrl: () => BASE_URL, fetch: api.fetch }),
      isBrowser: () => true,
    });
    const client = createApiClient({
      baseUrl: () => BASE_URL,
      fetch: api.fetch,
      policy: auth.policy,
    });

    const error = await client.post("/api/v1/me/sessions/revoke-others").catch((e) => e);

    expect(isApiError(error) && error.code).toBe("client.invalid_response");
    expect(api.calls.map((call) => call.path)).toEqual([CSRF]);
  });
});

test.describe("token store", () => {
  test("a token fetched before clear() is not kept", async () => {
    let release: (value: string) => void = () => undefined;
    let fetches = 0;
    const store = createCsrfTokenStore(() => {
      fetches += 1;
      return fetches === 1
        ? new Promise<string>((resolve) => (release = resolve))
        : Promise.resolve("fresh");
    });

    const stale = store.get();
    store.clear();
    release("stale");

    expect(await stale).toBe("stale");
    expect(await store.get()).toBe("fresh");
    expect(await store.get()).toBe("fresh");
    expect(fetches).toBe(2);
  });

  test("a failed fetch is not cached", async () => {
    let fetches = 0;
    const store = createCsrfTokenStore(async () => {
      fetches += 1;
      if (fetches === 1) throw new Error("network");
      return "ok";
    });

    await expect(store.get()).rejects.toThrow("network");
    expect(await store.get()).toBe("ok");
  });
});
