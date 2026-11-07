"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { useTranslations } from "next-intl";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation } from "@tanstack/react-query";
import { AlertCircleIcon, MailCheckIcon } from "lucide-react";

import { FormField } from "@/components/shared/form-field";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { authErrorMessage } from "@/features/auth/lib/auth-error-message";
import {
  createForgotPasswordSchema,
  type ForgotPasswordValues,
} from "@/features/auth/schemas/password";
import { apiClient } from "@/lib/api/client";
import { isApiError } from "@/lib/api/errors";
import { requestPasswordReset } from "@/services/auth";

/**
 * Forgot password (S1.7c): `POST /auth/forgot-password`. The API answers `202` whether or not the
 * address belongs to an account, so the page shows ONE confirmation for every accepted request and
 * never says whether an account exists. `503 auth.email_unavailable` (emails cannot be sent) is the
 * same for every request as well.
 */
export function ForgotPasswordForm() {
  const t = useTranslations("auth");
  const tValidation = useTranslations("auth.validation");
  const tErrors = useTranslations("auth.errors");
  const tApi = useTranslations("common.apiErrors");
  const [sent, setSent] = useState(false);
  const [formError, setFormError] = useState<string>();
  const result = useRef<HTMLDivElement>(null);

  const schema = useMemo(
    () => createForgotPasswordSchema((key) => tValidation(key)),
    [tValidation],
  );
  const form = useForm<ForgotPasswordValues>({
    resolver: zodResolver(schema),
    defaultValues: { email: "" },
  });

  const request = useMutation({
    mutationFn: (values: ForgotPasswordValues) => requestPasswordReset(apiClient, values),
    onMutate: () => setFormError(undefined),
    onSuccess: () => setSent(true),
    onError: (error) => {
      const message = isApiError(error) ? error.fieldErrors.email?.[0] : undefined;
      if (message) form.setError("email", { message });
      setFormError(
        authErrorMessage(
          error,
          (key) => tErrors(key),
          (key) => tApi(key),
        ),
      );
    },
  });

  // Results are announced and receive focus, so keyboard and screen-reader users notice them.
  useEffect(() => {
    if (sent || formError) result.current?.focus();
  }, [sent, formError]);

  if (sent) {
    return (
      <div className="grid gap-4">
        <div ref={result} tabIndex={-1} className="outline-none">
          <Alert variant="success" role="status">
            <MailCheckIcon aria-hidden="true" />
            <AlertTitle>{t("forgotPassword.sentTitle")}</AlertTitle>
            <AlertDescription>{t("forgotPassword.sentDescription")}</AlertDescription>
          </Alert>
        </div>
        <Button
          variant="outline"
          onClick={() => {
            request.reset();
            form.reset();
            setSent(false);
          }}
        >
          {t("forgotPassword.anotherEmail")}
        </Button>
      </div>
    );
  }

  const busy = request.isPending;
  return (
    <div className="grid gap-6">
      {formError ? (
        <div ref={result} tabIndex={-1} className="outline-none">
          <Alert variant="destructive" role="alert">
            <AlertCircleIcon aria-hidden="true" />
            <AlertTitle>{t("forgotPassword.errorTitle")}</AlertTitle>
            <AlertDescription>{formError}</AlertDescription>
          </Alert>
        </div>
      ) : null}
      <form
        aria-label={t("forgotPassword.formLabel")}
        noValidate
        onSubmit={form.handleSubmit((values) => {
          if (!request.isPending) request.mutate(values);
        })}
      >
        <fieldset disabled={busy} className="grid gap-4">
          <FormField
            id="email"
            label={t("fields.email")}
            error={form.formState.errors.email?.message}
          >
            {(control) => (
              <Input type="email" autoComplete="email" {...control} {...form.register("email")} />
            )}
          </FormField>
          <Button type="submit" size="lg" className="w-full">
            {busy ? t("forgotPassword.submitting") : t("forgotPassword.submit")}
          </Button>
        </fieldset>
      </form>
    </div>
  );
}
