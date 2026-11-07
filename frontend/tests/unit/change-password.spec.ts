import { expect, test } from "@playwright/test";

import { createChangePasswordSchema } from "@/features/account/schemas";
import { sessionsQueryKey } from "@/features/account/queries";
import { meQueryKey } from "@/features/auth/queries";

const schema = createChangePasswordSchema((key) => key);
const issues = (values: unknown) => {
  const result = schema.safeParse(values);
  return result.success
    ? []
    : result.error.issues.map((issue) => `${issue.path.join(".")}:${issue.message}`);
};

const valid = {
  currentPassword: "old",
  newPassword: "a-new-password",
  confirmPassword: "a-new-password",
};

test.describe("change-password validation (mirrors PUT /api/v1/me/password)", () => {
  test("a valid change passes; nothing is trimmed", () => {
    expect(issues(valid)).toEqual([]);
    expect(schema.parse({ ...valid, currentPassword: " old " }).currentPassword).toBe(" old ");
  });

  test("the current password is required and bounded", () => {
    expect(issues({ ...valid, currentPassword: "" })).toEqual([
      "currentPassword:currentPasswordRequired",
    ]);
    expect(issues({ ...valid, currentPassword: "x".repeat(513) })).toEqual([
      "currentPassword:passwordTooLong",
    ]);
  });

  test("the new password follows the API's policy (10–512)", () => {
    expect(issues({ ...valid, newPassword: "short", confirmPassword: "short" })).toEqual([
      "newPassword:passwordTooShort",
    ]);
    const long = "x".repeat(513);
    expect(issues({ ...valid, newPassword: long, confirmPassword: long })).toEqual([
      "newPassword:passwordTooLong",
    ]);
  });

  test("the confirmation must match", () => {
    expect(issues({ ...valid, confirmPassword: "something-else" })).toEqual([
      "confirmPassword:passwordsDoNotMatch",
    ]);
    expect(issues({ ...valid, confirmPassword: "" })).toEqual([
      "confirmPassword:confirmPasswordRequired",
    ]);
  });

  test("no 'must differ' rule: the API has none", () => {
    expect(
      issues({
        currentPassword: "same-password",
        newPassword: "same-password",
        confirmPassword: "same-password",
      }),
    ).toEqual([]);
  });
});

test("the session list lives under the current-user key (cleared and refreshed with it)", () => {
  expect(sessionsQueryKey.slice(0, meQueryKey.length)).toEqual([...meQueryKey]);
});
