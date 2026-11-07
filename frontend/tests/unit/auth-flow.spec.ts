import { expect, test } from "@playwright/test";

import { createLoginSchema } from "@/features/auth/schemas/login";
import { authErrorMessage } from "@/features/auth/lib/auth-error-message";
import { ApiError, CLIENT_ERROR_CODES } from "@/lib/api/errors";
import { isSessionEnded } from "@/lib/auth/session-ended";
import { createQueryClient } from "@/lib/query-client";

const apiError = (status: number, code: string) => new ApiError({ status, code, title: code });

test.describe("login validation", () => {
  const schema = createLoginSchema((key) => key);
  const issues = (values: unknown) => {
    const result = schema.safeParse(values);
    return result.success ? [] : result.error.issues.map((issue) => issue.message);
  };

  test("requires both fields, with the catalog keys as messages", () => {
    expect(issues({ email: "", password: "" })).toEqual(["emailRequired", "passwordRequired"]);
    expect(issues({ email: "   ", password: "x" })).toEqual(["emailRequired"]);
  });

  test("checks the email format and the API's length bounds", () => {
    expect(issues({ email: "not-an-email", password: "x" })).toEqual(["emailInvalid"]);
    expect(issues({ email: `${"a".repeat(250)}@example.test`, password: "x" })).toEqual([
      "emailTooLong",
    ]);
    expect(issues({ email: "a@example.test", password: "x".repeat(513) })).toEqual([
      "passwordTooLong",
    ]);
  });

  test("trims the email but never the password", () => {
    const result = schema.parse({ email: "  a@example.test ", password: " secret " });
    expect(result).toEqual({ email: "a@example.test", password: " secret " });
  });
});

test.describe("authentication error messages", () => {
  const message = (error: unknown) =>
    authErrorMessage(
      error,
      (key) => `auth:${key}`,
      (key) => `api:${key}`,
    );

  test("every sign-in failure is the same generic message", () => {
    expect(message(apiError(401, "auth.invalid_credentials"))).toBe("auth:invalidCredentials");
  });

  test("rate limits, security checks and transport failures have their own messages", () => {
    expect(message(apiError(429, "rate_limit.exceeded"))).toBe("auth:tooManyAttempts");
    expect(message(apiError(403, "auth.csrf_invalid"))).toBe("auth:verificationFailed");
    expect(message(apiError(403, "auth.origin_invalid"))).toBe("auth:verificationFailed");
    expect(message(apiError(0, CLIENT_ERROR_CODES.network))).toBe("api:client_network_error");
    expect(message(apiError(503, "server.unavailable"))).toBe("api:server_error");
    expect(message(new Error("x"))).toBe("api:fallback");
  });
});

test.describe("session ended", () => {
  test("a 401 after the refresh ends the session; a failed sign-in does not", () => {
    expect(isSessionEnded(apiError(401, "auth.unauthenticated"))).toBe(true);
    expect(isSessionEnded(apiError(401, "auth.session_invalid"))).toBe(true);
    expect(isSessionEnded(apiError(401, "auth.invalid_credentials"))).toBe(false);
    expect(isSessionEnded(apiError(403, "auth.forbidden"))).toBe(false);
    expect(isSessionEnded(new Error("401"))).toBe(false);
  });

  test("the query client reports ended sessions from queries and mutations, once each", async () => {
    let ended = 0;
    const client = createQueryClient({ onSessionEnded: () => (ended += 1) });

    await client
      .fetchQuery({ queryKey: ["me"], queryFn: () => Promise.reject(apiError(401, "x")) })
      .catch(() => undefined);
    expect(ended).toBe(1);

    await client
      .getMutationCache()
      .build(client, { mutationFn: () => Promise.reject(apiError(401, "auth.session_invalid")) })
      .execute(undefined)
      .catch(() => undefined);
    expect(ended).toBe(2);

    await client
      .getMutationCache()
      .build(client, {
        mutationFn: () => Promise.reject(apiError(401, "auth.invalid_credentials")),
      })
      .execute(undefined)
      .catch(() => undefined);
    await client
      .fetchQuery({ queryKey: ["x"], queryFn: () => Promise.reject(apiError(404, "x")) })
      .catch(() => undefined);
    expect(ended).toBe(2);
  });
});
