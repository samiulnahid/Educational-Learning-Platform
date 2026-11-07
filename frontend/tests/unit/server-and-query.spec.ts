import { expect, test } from "@playwright/test";

import { ApiError, CLIENT_ERROR_CODES } from "@/lib/api/errors";
import { accessTokenCookieHeader } from "@/lib/auth/forwarded-cookie";
import { createQueryClient, QUERY_MAX_RETRIES } from "@/lib/query-client";

// A syntactically valid compact JWS (not a real token).
const JWS = "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ0ZXN0In0.c2lnbmF0dXJl";

test.describe("server cookie forwarding", () => {
  test("forwards a well-formed access token as the only cookie", () => {
    expect(accessTokenCookieHeader(JWS)).toBe(`lp_at=${JWS}`);
  });

  test("forwards nothing without a token", () => {
    expect(accessTokenCookieHeader(undefined)).toBeUndefined();
    expect(accessTokenCookieHeader("")).toBeUndefined();
  });

  for (const [name, value] of [
    ["a second cookie", `${JWS}; lp_rt=stolen`],
    ["a header injection", `${JWS}\r\nX-Injected: 1`],
    ["a comma", `${JWS},other`],
    ["no dots", "not-a-jwt"],
    ["two parts", "a.b"],
    ["four parts", `${JWS}.extra`],
    ["an oversized value", `${"a".repeat(3000)}.${"b".repeat(1000)}.${"c".repeat(100)}`],
  ]) {
    test(`rejects ${name}`, () => {
      expect(accessTokenCookieHeader(value)).toBeUndefined();
    });
  }
});

test.describe("query defaults", () => {
  const retry = createQueryClient().getDefaultOptions().queries?.retry;
  const shouldRetry = (count: number, error: unknown) =>
    typeof retry === "function" ? retry(count, error as Error) : false;
  const apiError = (status: number, code = `http.${status}`) =>
    new ApiError({ status, code, title: code });

  test("4xx (including 401 after its one refresh) is never retried", () => {
    for (const status of [400, 401, 403, 404, 409, 422, 429]) {
      expect(shouldRetry(0, apiError(status))).toBe(false);
    }
  });

  test("network failures and 5xx are retried a bounded number of times", () => {
    for (const error of [apiError(0, CLIENT_ERROR_CODES.network), apiError(503)]) {
      expect(shouldRetry(0, error)).toBe(true);
      expect(shouldRetry(QUERY_MAX_RETRIES, error)).toBe(false);
    }
  });

  test("aborted requests and unknown errors are not retried", () => {
    expect(shouldRetry(0, apiError(0, CLIENT_ERROR_CODES.aborted))).toBe(false);
    expect(shouldRetry(0, new Error("boom"))).toBe(false);
  });

  test("mutations are never retried automatically", () => {
    expect(createQueryClient().getDefaultOptions().mutations?.retry).toBe(false);
  });
});
