import { z } from "@/lib/zod";

import { EMAIL_MAX_LENGTH, PASSWORD_MAX_LENGTH } from "@/features/auth/schemas/login";

/**
 * The API's password policy (ASP.NET Core Identity, S1.4): at least 10 characters, at most 512
 * (the sign-in bound), no character-class rules. The API stays the authority: its field errors are
 * shown as well.
 */
export const PASSWORD_MIN_LENGTH = 10;

export type ForgotPasswordValidationKey = "emailRequired" | "emailInvalid" | "emailTooLong";

/** Forgot password: the email only. The format check runs in the browser; it reveals nothing. */
export function createForgotPasswordSchema(t: (key: ForgotPasswordValidationKey) => string) {
  return z.object({
    email: z
      .string()
      .trim()
      .min(1, t("emailRequired"))
      .max(EMAIL_MAX_LENGTH, t("emailTooLong"))
      .pipe(z.email(t("emailInvalid"))),
  });
}

export type ForgotPasswordValues = z.infer<ReturnType<typeof createForgotPasswordSchema>>;

export type NewPasswordValidationKey =
  | "newPasswordRequired"
  | "passwordTooShort"
  | "passwordTooLong"
  | "confirmPasswordRequired"
  | "passwordsDoNotMatch";

/** A new password and its confirmation (reset password, invitation acceptance). Never trimmed. */
export function createNewPasswordSchema(t: (key: NewPasswordValidationKey) => string) {
  return z
    .object({
      password: z
        .string()
        .min(1, t("newPasswordRequired"))
        .min(PASSWORD_MIN_LENGTH, t("passwordTooShort"))
        .max(PASSWORD_MAX_LENGTH, t("passwordTooLong")),
      confirmPassword: z.string().min(1, t("confirmPasswordRequired")),
    })
    .refine(
      (values) => values.confirmPassword === "" || values.password === values.confirmPassword,
      {
        path: ["confirmPassword"],
        message: t("passwordsDoNotMatch"),
      },
    );
}

export type NewPasswordValues = z.infer<ReturnType<typeof createNewPasswordSchema>>;
