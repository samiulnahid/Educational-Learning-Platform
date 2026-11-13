import { z } from "@/lib/zod";

/** Bounds of the API's sign-in validator (FluentValidation; the API stays the authority). */
export const EMAIL_MAX_LENGTH = 256;
export const PASSWORD_MAX_LENGTH = 512;

export type LoginValidationKey =
  "emailRequired" | "emailInvalid" | "emailTooLong" | "passwordRequired" | "passwordTooLong";

/**
 * Client-side sign-in validation with localized messages (`auth.validation`). The email format check
 * is a convenience only: it runs before any request, so it reveals nothing about accounts. The API
 * has no format rule and answers every real attempt with the same generic failure.
 */
export function createLoginSchema(t: (key: LoginValidationKey) => string) {
  return z.object({
    email: z
      .string()
      .trim()
      .min(1, t("emailRequired"))
      .max(EMAIL_MAX_LENGTH, t("emailTooLong"))
      .pipe(z.email(t("emailInvalid"))),
    // Never trimmed: spaces may be part of a password.
    password: z
      .string()
      .min(1, t("passwordRequired"))
      .max(PASSWORD_MAX_LENGTH, t("passwordTooLong")),
  });
}

export type LoginValues = z.infer<ReturnType<typeof createLoginSchema>>;
