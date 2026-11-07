import { expect, test } from "@playwright/test";

import { authErrorMessage } from "@/features/auth/lib/auth-error-message";
import { readTokenFromHash } from "@/features/auth/lib/fragment-token";
import {
  createForgotPasswordSchema,
  createNewPasswordSchema,
  PASSWORD_MIN_LENGTH,
} from "@/features/auth/schemas/password";
import { ApiError } from "@/lib/api/errors";

const TOKEN = "Abc_def-1234567890ABCDEFGHIJKLMNOPQRSTUVWXy"; // 43 base64url characters

test.describe("readTokenFromHash (account tokens from the URL fragment)", () => {
  for (const [hash, expected] of [
    [`#token=${TOKEN}`, TOKEN],
    [`#x=1&token=${TOKEN}`, TOKEN],
    [`#token=${"a".repeat(128)}`, "a".repeat(128)],
  ] as const) {
    test(`reads ${hash.slice(0, 20)}…`, () => {
      expect(readTokenFromHash(hash)).toBe(expected);
    });
  }

  for (const [name, hash] of [
    ["empty", ""],
    ["no hash sign", `token=${TOKEN}`],
    ["empty token", "#token="],
    ["other parameter", "#code=abc"],
    ["over 128 characters", `#token=${"a".repeat(129)}`],
    ["markup", "#token=%3Cscript%3E"],
    ["space", "#token=a%20b"],
    ["padding (not base64url)", "#token=abc="],
    ["plus sign", "#token=a+b"],
    ["slash", "#token=a/b"],
  ] as const) {
    test(`rejects ${name}`, () => {
      expect(readTokenFromHash(hash)).toBeUndefined();
    });
  }
});

test.describe("password forms", () => {
  const issues = (schema: { safeParse: (v: unknown) => unknown }, values: unknown) => {
    const result = schema.safeParse(values) as {
      success: boolean;
      error?: { issues: { path: PropertyKey[]; message: string }[] };
    };
    return result.success
      ? []
      : (result.error?.issues ?? []).map((issue) => `${issue.path.join(".")}:${issue.message}`);
  };

  test("forgot password: required, format and length", () => {
    const schema = createForgotPasswordSchema((key) => key);
    expect(issues(schema, { email: "" })).toEqual(["email:emailRequired"]);
    expect(issues(schema, { email: "nope" })).toEqual(["email:emailInvalid"]);
    expect(issues(schema, { email: `${"a".repeat(250)}@example.test` })).toEqual([
      "email:emailTooLong",
    ]);
    expect(issues(schema, { email: " a@example.test " })).toEqual([]);
  });

  test("new password: the API's minimum and maximum, a matching confirmation", () => {
    const schema = createNewPasswordSchema((key) => key);
    expect(issues(schema, { password: "", confirmPassword: "" })).toEqual([
      "password:newPasswordRequired",
      "password:passwordTooShort",
      "confirmPassword:confirmPasswordRequired",
    ]);
    const short = "a".repeat(PASSWORD_MIN_LENGTH - 1);
    expect(issues(schema, { password: short, confirmPassword: short })).toEqual([
      "password:passwordTooShort",
    ]);
    const long = "a".repeat(513);
    expect(issues(schema, { password: long, confirmPassword: long })).toEqual([
      "password:passwordTooLong",
    ]);
    const valid = "a".repeat(PASSWORD_MIN_LENGTH);
    expect(issues(schema, { password: valid, confirmPassword: `${valid}x` })).toEqual([
      "confirmPassword:passwordsDoNotMatch",
    ]);
    expect(issues(schema, { password: valid, confirmPassword: valid })).toEqual([]);
    // Spaces count: passwords are never trimmed.
    expect(issues(schema, { password: " ".repeat(10), confirmPassword: " ".repeat(10) })).toEqual(
      [],
    );
  });

  test("email unavailable has its own message", () => {
    expect(
      authErrorMessage(
        new ApiError({ status: 503, code: "auth.email_unavailable", title: "x" }),
        (key) => key,
        (key) => `api:${key}`,
      ),
    ).toBe("emailUnavailable");
  });
});
