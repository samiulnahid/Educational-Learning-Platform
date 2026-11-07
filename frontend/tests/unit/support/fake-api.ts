import { type ApiClient, type ApiRequestOptions, createApiClient } from "@/lib/api/client";
import { createBrowserAuth } from "@/lib/auth/browser-auth";
import type { LockRequester } from "@/lib/auth/refresh";

/**
 * An in-memory API for client tests: a fake `fetch` that records every request and answers through
 * the test's handler. Nothing leaves the process.
 */

export type RecordedCall = {
  method: string;
  path: string;
  csrf: string | null;
  cookie: string | null;
};

export type Reply = { status: number; body?: unknown };

export type Handler = (
  call: RecordedCall,
  calls: readonly RecordedCall[],
) => Reply | Promise<Reply>;

export const BASE_URL = "http://api.test";

export function problem(status: number, code: string): Reply {
  return { status, body: { status, title: code, code } };
}

/** No test needs more requests than this; more means an unbounded retry or refresh loop. */
export const MAX_FAKE_REQUESTS = 50;

/** Thrown once a test exceeds `MAX_FAKE_REQUESTS`, so a runaway loop fails at once instead of hanging. */
export class RunawayRequestError extends Error {
  constructor() {
    super(
      `Runaway request loop: the fake API received more than ${MAX_FAKE_REQUESTS} requests ` +
        "in one test (a retry or refresh is not bounded).",
    );
    this.name = "RunawayRequestError";
  }
}

export function createFakeFetch(handler: Handler) {
  const calls: RecordedCall[] = [];
  let exceeded = false;
  const fakeFetch: typeof fetch = async (input, init) => {
    // Every further call fails too (deterministic), which also ends recursion through the client:
    // the client reports it as a network error, and network errors are never retried.
    if (exceeded || calls.length >= MAX_FAKE_REQUESTS) {
      exceeded = true;
      throw new RunawayRequestError();
    }
    const url = new URL(String(input));
    const headers = new Headers(init?.headers);
    const call: RecordedCall = {
      method: init?.method ?? "GET",
      path: url.pathname,
      csrf: headers.get("X-CSRF-TOKEN"),
      cookie: headers.get("Cookie"),
    };
    calls.push(call);
    const reply = await handler(call, calls);
    if (reply.status === 204 || reply.body === undefined) {
      return new Response(null, { status: reply.status });
    }
    return new Response(JSON.stringify(reply.body), {
      status: reply.status,
      headers: {
        "Content-Type": reply.status >= 400 ? "application/problem+json" : "application/json",
      },
    });
  };
  return { fetch: fakeFetch, calls, exceeded: () => exceeded };
}

/**
 * Once the limit was hit, the API client reports the fake's error as a network failure; this
 * replaces whatever the call resolved or rejected with by the clear `RunawayRequestError`.
 */
function failOnRunaway<T>(promise: Promise<T>, exceeded: () => boolean): Promise<T> {
  return promise.then(
    (value) => {
      if (exceeded()) throw new RunawayRequestError();
      return value;
    },
    (error: unknown) => {
      throw exceeded() ? new RunawayRequestError() : error;
    },
  );
}

function guardClient(client: ApiClient, exceeded: () => boolean): ApiClient {
  const guard = <T>(promise: Promise<T>) => failOnRunaway(promise, exceeded);
  return {
    request: <T>(path: string, options?: ApiRequestOptions) =>
      guard(client.request<T>(path, options)),
    get: (path, options) => guard(client.get(path, options)),
    post: (path, body, options) => guard(client.post(path, body, options)),
    put: (path, body, options) => guard(client.put(path, body, options)),
    patch: (path, body, options) => guard(client.patch(path, body, options)),
    delete: (path, options) => guard(client.delete(path, options)),
  };
}

/** Issues `token-1`, `token-2`, … from `GET /api/v1/auth/csrf`; other paths go to `handler`. */
export function withCsrfEndpoint(handler: Handler): Handler {
  let issued = 0;
  return (call, calls) => {
    if (call.method === "GET" && call.path === "/api/v1/auth/csrf") {
      issued += 1;
      return { status: 200, body: { token: `token-${issued}` } };
    }
    return handler(call, calls);
  };
}

export type SetupOptions = {
  locks?: LockRequester;
  isBrowser?: () => boolean;
  waits?: number[];
};

/** The browser wiring of `@/lib/api/client`, against the fake API. */
export function setup(handler: Handler, options: SetupOptions = {}) {
  const api = createFakeFetch(withCsrfEndpoint(handler));
  const auth = createBrowserAuth({
    client: createApiClient({ baseUrl: () => BASE_URL, fetch: api.fetch }),
    locks: () => options.locks,
    isBrowser: options.isBrowser ?? (() => true),
    wait: async (milliseconds) => {
      options.waits?.push(milliseconds);
    },
  });
  const client = createApiClient({
    baseUrl: () => BASE_URL,
    fetch: api.fetch,
    policy: auth.policy,
  });
  const count = (method: string, path: string) =>
    api.calls.filter((call) => call.method === method && call.path === path).length;
  const session = {
    refresh: () => failOnRunaway(auth.session.refresh(), api.exceeded),
  };
  return {
    client: guardClient(client, api.exceeded),
    auth: { ...auth, session },
    calls: api.calls,
    count,
  };
}
