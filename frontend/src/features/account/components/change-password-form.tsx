"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { useTranslations } from "next-intl";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AlertCircleIcon, CircleCheckIcon } from "lucide-react";

import { FormField } from "@/components/shared/form-field";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { type ChangePasswordValues, createChangePasswordSchema } from "@/features/account/schemas";
import { authErrorMessage } from "@/features/auth/lib/auth-error-message";
import { meQueryKey } from "@/features/auth/queries";
import { PASSWORD_MIN_LENGTH } from "@/features/auth/schemas/password";
import { apiClient } from "@/lib/api/client";
import { isApiError } from "@/lib/api/errors";
import { AUTH_ERROR_CODES } from "@/lib/auth/constants";
import { changeMyPassword } from "@/services/me";

/**
 * Change password (S1.7d, `PUT /api/v1/me/password`).
 *
 * On `204` the API has ended every session (this one included) and set new `lp_at`/`lp_rt` cookies
 * for a replacement session; the API client dropped the CSRF token (the next request fetches a new
 * one). The page then refreshes the current user (new session id) and the session list (the others
 * are gone), so nothing stale is shown. The user stays signed in here.
 *
 * - `400 auth.password_incorrect`: one generic message on the current-password field (also for a
 *   locked-out account; failures count toward the lockout).
 * - `400 validation.failed` on `newPassword`: the API's policy message on the new-password field.
 * - `429`, CSRF and network failures: the shared messages. `401` (the session ended): the login page.
 */
export function ChangePasswordForm() {
  const t = useTranslations("account.password");
  const tAuth = useTranslations("auth");
  const tValidation = useTranslations("auth.validation");
  const tErrors = useTranslations("auth.errors");
  const tApi = useTranslations("common.apiErrors");
  const queryClient = useQueryClient();
  const [changed, setChanged] = useState(false);
  const [formError, setFormError] = useState<string>();
  const result = useRef<HTMLDivElement>(null);

  const schema = useMemo(
    () =>
      createChangePasswordSchema((key) =>
        key === "passwordTooShort"
          ? tValidation(key, { min: PASSWORD_MIN_LENGTH })
          : tValidation(key),
      ),
    [tValidation],
  );
  const form = useForm<ChangePasswordValues>({
    resolver: zodResolver(schema),
    defaultValues: { currentPassword: "", newPassword: "", confirmPassword: "" },
  });

  const change = useMutation({
    mutationFn: (values: ChangePasswordValues) =>
      changeMyPassword(apiClient, {
        currentPassword: values.currentPassword,
        newPassword: values.newPassword,
      }),
    onMutate: () => {
      setFormError(undefined);
      setChanged(false);
    },
    onSuccess: async () => {
      form.reset();
      setChanged(true);
      // The current user (new session) and the session list (the others ended), from the server.
      await queryClient.invalidateQueries({ queryKey: meQueryKey });
    },
    onError: (error) => {
      if (isApiError(error) && error.code === AUTH_ERROR_CODES.passwordIncorrect) {
        form.setError("currentPassword", { message: tErrors("passwordIncorrect") });
        form.resetField("currentPassword", { keepError: true });
        form.setFocus("currentPassword");
        return;
      }
      const policyMessage = isApiError(error) ? error.fieldErrors.newPassword?.[0] : undefined;
      if (policyMessage) {
        form.setError("newPassword", { message: policyMessage });
        form.setFocus("newPassword");
        return;
      }
      setFormError(
        authErrorMessage(
          error,
          (key) => tErrors(key),
          (key) => tApi(key),
        ),
      );
    },
  });

  useEffect(() => {
    if (changed || formError) result.current?.focus();
  }, [changed, formError]);

  const busy = change.isPending;
  const { errors } = form.formState;
  return (
    <div className="grid gap-4">
      {changed || formError ? (
        <div ref={result} tabIndex={-1} className="outline-none">
          {changed ? (
            <Alert variant="success" role="status">
              <CircleCheckIcon aria-hidden="true" />
              <AlertTitle>{t("successTitle")}</AlertTitle>
              <AlertDescription>{t("successDescription")}</AlertDescription>
            </Alert>
          ) : (
            <Alert variant="destructive" role="alert">
              <AlertCircleIcon aria-hidden="true" />
              <AlertTitle>{t("errorTitle")}</AlertTitle>
              <AlertDescription>{formError}</AlertDescription>
            </Alert>
          )}
        </div>
      ) : null}
      <form
        aria-label={t("formLabel")}
        noValidate
        onSubmit={form.handleSubmit((values) => {
          if (!change.isPending) change.mutate(values);
        })}
      >
        <fieldset disabled={busy} className="grid max-w-md gap-4">
          <FormField
            id="currentPassword"
            label={t("current")}
            error={errors.currentPassword?.message}
          >
            {(control) => (
              <Input
                type="password"
                autoComplete="current-password"
                {...control}
                {...form.register("currentPassword")}
              />
            )}
          </FormField>
          <FormField
            id="newPassword"
            label={tAuth("fields.newPassword")}
            description={tAuth("shared.passwordHint", { min: PASSWORD_MIN_LENGTH })}
            error={errors.newPassword?.message}
          >
            {(control) => (
              <Input
                type="password"
                autoComplete="new-password"
                {...control}
                {...form.register("newPassword")}
              />
            )}
          </FormField>
          <FormField
            id="confirmPassword"
            label={tAuth("fields.confirmPassword")}
            error={errors.confirmPassword?.message}
          >
            {(control) => (
              <Input
                type="password"
                autoComplete="new-password"
                {...control}
                {...form.register("confirmPassword")}
              />
            )}
          </FormField>
          <Button type="submit" className="justify-self-start">
            {busy ? t("submitting") : t("submit")}
          </Button>
        </fieldset>
      </form>
    </div>
  );
}
