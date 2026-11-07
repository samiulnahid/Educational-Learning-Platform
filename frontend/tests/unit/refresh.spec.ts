import { expect, test } from "@playwright/test";

import { isApiError } from "@/lib/api/errors";
import { REFRESH_LOCK_NAME, REFRESH_RETRY_DELAYS_MS, type LockRequester } from "@/lib/auth/refresh";

import {
  MAX_FAKE_REQUESTS,
  problem,
  type Reply,
  RunawayRequestError,
  setup,
} from "./support/fake-api";

const CSRF = "/api/v1/auth/csrf";
const REFRESH = "/api/v1/auth/refresh";
const ME = "/api/v1/me";

/** A fake API whose session is "expired" until a refresh succeeds. */
function expiringSession(refreshReplies: Reply[] = [{ status: 204 }]) {
  let refreshed = false;
  let refreshes = 0;
  return (call: { method: string; path: string }): Reply => {
    if (call.path === REFRESH) {
      const reply = refreshReplies[Math.min(refreshes, refreshReplies.length - 1)] ?? {
        status: 204,
      };
      refreshes += 1;
      if (reply.status === 204) refreshed = true;
      return reply;
    }
    return refreshed ? { status: 200, body: { id: "user" } } : problem(401, "auth.unauthenticated");
  };
}

test.describe("refresh on 401", () => {
  test("a 401 refreshes once (with a CSRF token) and retries the request once", async () => {
    const api = setup(expiringSession());

    await expect(api.client.get(ME)).resolves.toEqual({ id: "user" });

    expect(api.calls.map((call) => `${call.method} ${call.path}`)).toEqual([
      `GET ${ME}`,
      `GET ${CSRF}`,
      `POST ${REFRESH}`,
      `GET ${ME}`,
    ]);
    expect(api.calls[2]?.csrf).toBe("token-1");
  });

  test("a 401 after a successful refresh is final: no second refresh, no loop", async () => {
    const api = setup((call) => (call.path === REFRESH ? { status: 204 } : problem(401, "x")));

    const error = await api.client.get(ME).catch((e) => e);

    expect(isApiError(error) && error.status).toBe(401);
    expect(api.count("POST", REFRESH)).toBe(1);
    expect(api.count("GET", ME)).toBe(2);
  });

  test("a failed refresh (401 auth.session_invalid) returns the original 401 without retrying", async () => {
    const api = setup(expiringSession([problem(401, "auth.session_invalid")]));

    const error = await api.client.get(ME).catch((e) => e);

    expect(isApiError(error) && error.status).toBe(401);
    expect(api.count("GET", ME)).toBe(1);
    expect(api.count("POST", REFRESH)).toBe(1);
  });

  test("the session outcome is reported to the silent-refresh caller", async () => {
    expect(await setup(expiringSession()).auth.session.refresh()).toBe("refreshed");
    expect(
      await setup(expiringSession([problem(401, "auth.session_invalid")])).auth.session.refresh(),
    ).toBe("session_invalid");
    expect(
      await setup(expiringSession([problem(429, "rate_limited")])).auth.session.refresh(),
    ).toBe("failed");
    expect(await setup(expiringSession([problem(500, "server")])).auth.session.refresh()).toBe(
      "failed",
    );
  });

  for (const path of [
    "/api/v1/auth/login",
    "/api/v1/auth/logout",
    REFRESH,
    "/api/v1/auth/reset-password",
  ]) {
    test(`a 401 from ${path} never triggers a refresh`, async () => {
      const api = setup(() => problem(401, "auth.invalid_credentials"));

      await api.client.post(path).catch(() => undefined);

      expect(api.count("POST", REFRESH)).toBe(path === REFRESH ? 1 : 0);
      expect(api.count("POST", path)).toBe(1);
    });
  }

  test("a 401 on a state-changing request refreshes and resends with a new CSRF token", async () => {
    const api = setup(expiringSession());

    await api.client.post("/api/v1/me/sessions/revoke-others");

    const posts = api.calls.filter((call) => call.path === "/api/v1/me/sessions/revoke-others");
    expect(posts.map((call) => call.csrf)).toEqual(["token-1", "token-2"]);
    expect(api.count("POST", REFRESH)).toBe(1);
  });

  test("parallel 401s share one refresh", async () => {
    const api = setup(expiringSession());

    await Promise.all([1, 2, 3, 4].map(() => api.client.get(ME)));

    expect(api.count("POST", REFRESH)).toBe(1);
    expect(api.count("GET", ME)).toBe(8);
  });

  test("an aborted request is never retried", async () => {
    const controller = new AbortController();
    const api = setup(() => {
      controller.abort();
      return problem(401, "x");
    });

    await api.client.get(ME, { signal: controller.signal }).catch(() => undefined);

    expect(api.count("POST", REFRESH)).toBe(0);
  });

  test("a network failure is not retried by the client", async () => {
    const api = setup(() => {
      throw new TypeError("fetch failed");
    });

    const error = await api.client.get(ME).catch((e) => e);

    expect(isApiError(error) && error.code).toBe("client.network_error");
    expect(api.calls).toHaveLength(1);
  });
});

test.describe("runaway-loop guard (test infrastructure)", () => {
  test("an unbounded retry loop fails promptly with a clear error instead of hanging", async () => {
    const api = setup(() => problem(401, "auth.unauthenticated"));
    // A deliberately broken caller that retries every 401 forever: the behavior of a client whose
    // retry limit was lost (the "unbounded retry" mutation).
    async function retryForever(): Promise<unknown> {
      try {
        return await api.client.get(ME);
      } catch (error) {
        if (isApiError(error) && error.status === 401) return retryForever();
        throw error;
      }
    }

    await expect(retryForever()).rejects.toThrow(RunawayRequestError);
    expect(api.calls).toHaveLength(MAX_FAKE_REQUESTS);
  });

  test("every later request fails the same way once the limit was hit", async () => {
    const api = setup(() => ({ status: 200, body: {} }));
    for (let i = 0; i < MAX_FAKE_REQUESTS; i++) await api.client.get(ME);

    await expect(api.client.get(ME)).rejects.toThrow(/more than 50 requests/);
    await expect(api.auth.session.refresh()).rejects.toThrow(RunawayRequestError);
  });
});

test.describe("refresh coordination", () => {
  test("409 auth.refresh_in_progress is retried with bounded delays, then succeeds", async () => {
    const waits: number[] = [];
    const api = setup(
      expiringSession([
        problem(409, "auth.refresh_in_progress"),
        problem(409, "auth.refresh_in_progress"),
        { status: 204 },
      ]),
      { waits },
    );

    await expect(api.client.get(ME)).resolves.toEqual({ id: "user" });

    expect(api.count("POST", REFRESH)).toBe(3);
    expect(waits).toEqual([...REFRESH_RETRY_DELAYS_MS]);
  });

  test("a persistent 409 stops after the bounded retries", async () => {
    const waits: number[] = [];
    const api = setup(expiringSession([problem(409, "auth.refresh_in_progress")]), { waits });

    const error = await api.client.get(ME).catch((e) => e);

    expect(isApiError(error) && error.status).toBe(401);
    expect(api.count("POST", REFRESH)).toBe(1 + REFRESH_RETRY_DELAYS_MS.length);
    expect(waits).toHaveLength(REFRESH_RETRY_DELAYS_MS.length);
  });

  test("a refresh rejected with auth.csrf_invalid gets one new token, then gives up", async () => {
    const once = setup(expiringSession([problem(403, "auth.csrf_invalid"), { status: 204 }]));
    expect(await once.auth.session.refresh()).toBe("refreshed");
    expect(once.calls.filter((call) => call.path === REFRESH).map((call) => call.csrf)).toEqual([
      "token-1",
      "token-2",
    ]);

    const always = setup(expiringSession([problem(403, "auth.csrf_invalid")]));
    expect(await always.auth.session.refresh()).toBe("failed");
    expect(always.count("POST", REFRESH)).toBe(2);
  });

  test("the CSRF token is dropped after a refresh (the caller changed)", async () => {
    const api = setup(expiringSession());

    await api.auth.session.refresh();
    await api.client.post("/api/v1/me/sessions/revoke-others");

    expect(api.calls.at(-1)?.csrf).toBe("token-2");
  });

  test("refreshes run under the cross-tab Web Lock", async () => {
    const requested: string[] = [];
    const locks: LockRequester = {
      request: async (name, callback) => {
        requested.push(name);
        return callback();
      },
    };
    const api = setup(expiringSession(), { locks });

    await api.client.get(ME);

    expect(requested).toEqual([REFRESH_LOCK_NAME]);
    expect(api.count("POST", REFRESH)).toBe(1);
  });

  test("without a working lock manager the in-tab fallback refreshes once", async () => {
    const locks: LockRequester = {
      request: async () => {
        throw new Error("SecurityError");
      },
    };
    const api = setup(expiringSession(), { locks });

    await expect(api.client.get(ME)).resolves.toEqual({ id: "user" });
    expect(api.count("POST", REFRESH)).toBe(1);
  });

  test("a lock manager failing after the refresh ran never sends a second refresh", async () => {
    const locks: LockRequester = {
      request: async (_name, callback) => {
        await callback();
        throw new Error("lock released abnormally");
      },
    };
    const api = setup(expiringSession(), { locks });

    expect(await api.auth.session.refresh()).toBe("failed");
    expect(api.count("POST", REFRESH)).toBe(1);
  });

  test("a later 401 can refresh again (the shared refresh is not cached forever)", async () => {
    const api = setup(() => ({ status: 204 }));

    await api.auth.session.refresh();
    await api.auth.session.refresh();

    expect(api.count("POST", REFRESH)).toBe(2);
  });
});
