"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { useSearchParams } from "next/navigation";
import { useLocale, useTranslations } from "next-intl";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AlertCircleIcon, InfoIcon } from "lucide-react";

import { FormField } from "@/components/shared/form-field";
import { LoadingState } from "@/components/shared/loading-state";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { authErrorMessage } from "@/features/auth/lib/auth-error-message";
import { meQueryKey } from "@/features/auth/queries";
import { createLoginSchema, type LoginValues } from "@/features/auth/schemas/login";
import { Link } from "@/i18n/link";
import { isLocale, type Locale } from "@/i18n/locales";
import { apiClient, browserAuth } from "@/lib/api/client";
import { isApiError } from "@/lib/api/errors";
import {
  landingPathFor,
  RESUME_PARAM,
  RETURN_TO_PARAM,
  signedInUrl,
  validateReturnTo,
} from "@/lib/auth/return-to";
import { isRole } from "@/lib/auth/roles";
import { type CurrentUser, login } from "@/services/auth";
import { getMe } from "@/services/me";

type Phase = "resuming" | "form" | "leaving";

/**
 * The login form (S1.7b).
 *
 * Silent resume: reached with a valid panel `returnTo` (the proxy sends users here when the access
 * cookie expired), it first tries ONE coordinated refresh. Success: the user goes straight back.
 * Failure: the form. `resume=0` (the session ended, or a resume did not stick) skips the attempt.
 *
 * Sign-in: React Hook Form + Zod, then `POST /auth/login`. The API answers every failure with the
 * same `auth.invalid_credentials`, shown as one generic message. On success the query cache is
 * replaced (the CSRF token is dropped by the API client) and the browser loads the landing page in
 * the user's `effectiveLanguage`: a full page load, so the server renders with the new cookie.
 * Tokens only ever travel in HttpOnly cookies; nothing is stored in the browser.
 */
export function LoginForm() {
  const t = useTranslations("auth");
  const tValidation = useTranslations("auth.validation");
  const tErrors = useTranslations("auth.errors");
  const tApi = useTranslations("common.apiErrors");
  const locale = useLocale() as Locale;
  const queryClient = useQueryClient();
  const searchParams = useSearchParams();

  const returnTo = validateReturnTo(searchParams.get(RETURN_TO_PARAM));
  const sessionEnded = searchParams.get(RESUME_PARAM) === "0";
  const [phase, setPhase] = useState<Phase>(returnTo && !sessionEnded ? "resuming" : "form");
  const [formError, setFormError] = useState<string>();
  const resumeStarted = useRef(false);

  /** Replaces the client state with the new user and loads the landing page in their language. */
  function enter(user: CurrentUser, resumed: boolean): boolean {
    if (!isRole(user.role)) return false;
    queryClient.clear();
    queryClient.setQueryData(meQueryKey, user);
    const language = isLocale(user.effectiveLanguage) ? user.effectiveLanguage : locale;
    setPhase("leaving");
    window.location.assign(signedInUrl(landingPathFor(user.role, returnTo), language, { resumed }));
    return true;
  }

  // Silent resume: at most once per page load (the ref also covers React's development double effect).
  useEffect(() => {
    if (phase !== "resuming" || resumeStarted.current) return;
    resumeStarted.current = true;
    void (async () => {
      if ((await browserAuth.session.refresh()) === "refreshed") {
        try {
          if (enter(await getMe(apiClient), true)) return;
        } catch {
          // The session could not be read after all: fall through to the form.
        }
      }
      setPhase("form");
    })();
    // `enter` only reads values fixed for this page load.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [phase]);

  const schema = useMemo(() => createLoginSchema((key) => tValidation(key)), [tValidation]);
  const form = useForm<LoginValues>({
    resolver: zodResolver(schema),
    defaultValues: { email: "", password: "" },
  });

  const signIn = useMutation({
    mutationFn: (values: LoginValues) => login(apiClient, values),
    onMutate: () => setFormError(undefined),
    onSuccess: (user) => {
      if (!enter(user, false)) setFormError(tApi("fallback"));
    },
    onError: (error) => {
      // Field errors from the API (already localized by Accept-Language), then a generic message.
      if (isApiError(error) && error.isValidationError) {
        for (const field of ["email", "password"] as const) {
          const message = error.fieldErrors[field]?.[0];
          if (message) form.setError(field, { message });
        }
      }
      setFormError(
        authErrorMessage(
          error,
          (key) => tErrors(key),
          (key) => tApi(key),
        ),
      );
      form.resetField("password");
      form.setFocus("password");
    },
  });

  if (phase === "resuming") return <LoadingState label={t("login.resuming")} />;

  const busy = signIn.isPending || phase === "leaving";
  const { errors } = form.formState;

  return (
    <div className="grid gap-6">
      {sessionEnded && !formError ? (
        <Alert variant="info">
          <InfoIcon aria-hidden="true" />
          <AlertTitle>{t("login.sessionEndedTitle")}</AlertTitle>
          <AlertDescription>{t("login.sessionEndedDescription")}</AlertDescription>
        </Alert>
      ) : null}
      {formError ? (
        <Alert variant="destructive" role="alert">
          <AlertCircleIcon aria-hidden="true" />
          <AlertTitle>{t("login.errorTitle")}</AlertTitle>
          <AlertDescription>{formError}</AlertDescription>
        </Alert>
      ) : null}
      <form
        aria-label={t("login.formLabel")}
        noValidate
        onSubmit={form.handleSubmit((values) => signIn.mutate(values))}
      >
        <fieldset disabled={busy} className="grid gap-4">
          <FormField id="email" label={t("fields.email")} error={errors.email?.message}>
            {(control) => (
              <Input type="email" autoComplete="email" {...control} {...form.register("email")} />
            )}
          </FormField>
          <FormField id="password" label={t("fields.password")} error={errors.password?.message}>
            {(control) => (
              <Input
                type="password"
                autoComplete="current-password"
                {...control}
                {...form.register("password")}
              />
            )}
          </FormField>
          <div className="flex justify-end">
            <Link
              href="/forgot-password"
              className="text-sm font-medium text-primary hover:underline"
            >
              {t("login.forgotPassword")}
            </Link>
          </div>
          <Button type="submit" size="lg" className="w-full">
            {busy ? t("login.submitting") : t("login.submit")}
          </Button>
        </fieldset>
      </form>
    </div>
  );
}
