import { z } from "@/lib/zod";

import { PASSWORD_MAX_LENGTH } from "@/features/auth/schemas/login";
import { PASSWORD_MIN_LENGTH } from "@/features/auth/schemas/password";

export type ChangePasswordValidationKey =
  | "currentPasswordRequired"
  | "passwordTooLong"
  | "newPasswordRequired"
  | "passwordTooShort"
  | "confirmPasswordRequired"
  | "passwordsDoNotMatch";

/**
 * Change password (S1.7d, `PUT /api/v1/me/password`): the current password (required, at most the
 * API's 512), and a new one under the API's policy (10–512) with its confirmation. Never trimmed. No
 * "must differ from the current password" rule: the API has none, and it stays the authority.
 */
export function createChangePasswordSchema(t: (key: ChangePasswordValidationKey) => string) {
  return z
    .object({
      currentPassword: z
        .string()
        .min(1, t("currentPasswordRequired"))
        .max(PASSWORD_MAX_LENGTH, t("passwordTooLong")),
      newPassword: z
        .string()
        .min(1, t("newPasswordRequired"))
        .min(PASSWORD_MIN_LENGTH, t("passwordTooShort"))
        .max(PASSWORD_MAX_LENGTH, t("passwordTooLong")),
      confirmPassword: z.string().min(1, t("confirmPasswordRequired")),
    })
    .refine(
      (values) => values.confirmPassword === "" || values.newPassword === values.confirmPassword,
      { path: ["confirmPassword"], message: t("passwordsDoNotMatch") },
    );
}

export type ChangePasswordValues = z.infer<ReturnType<typeof createChangePasswordSchema>>;
