"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { useTranslations } from "next-intl";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation } from "@tanstack/react-query";
import { z } from "@/lib/zod";
import { AlertCircleIcon, CircleCheckIcon, TriangleAlertIcon } from "lucide-react";

import { FormField } from "@/components/shared/form-field";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { RecoveryCodesList } from "@/features/auth/components/two-factor/recovery-codes-list";
import { authErrorMessage } from "@/features/auth/lib/auth-error-message";
import { usePageHideCleanup } from "@/features/auth/lib/page-hide";
import { SENSITIVE_MUTATION } from "@/features/auth/lib/sensitive-mutation";
import { useSubmitGuard } from "@/features/auth/lib/submit-guard";
import { PASSWORD_MAX_LENGTH } from "@/features/auth/schemas/login";
import { normalizeTotpCode } from "@/features/auth/schemas/two-factor";
import { apiClient } from "@/lib/api/client";
import { isApiError } from "@/lib/api/errors";
import { AUTH_ERROR_CODES } from "@/lib/auth/constants";
import { regenerateRecoveryCodes } from "@/services/two-factor";

type Values = { password: string; code: string };

/**
 * Profile › Security › Recovery codes (S2.5-8), SuperAdmin only (the page shows it for that role; the API decides).
 * Re-authentication with the current password and a current TOTP code; on success the 10 new codes are shown once and
 * every earlier code stops working.
 *
 * Sensitive state (review M1): the password, the code and the new codes are component state only. The fields are
 * cleared after every attempt; the mutation (which carries the password and code, and returns the codes) has
 * `gcTime: 0` and is reset as soon as its answer is consumed; the codes are dropped when the user confirms having
 * saved them, when the page is hidden by a navigation, or when the component unmounts. One submission at a time
 * (review L1). After "I have saved the new codes", focus moves to a short confirmation, which a live region mounted
 * in both states also announces (review L3).
 */
export function RecoveryCodesForm() {
  const t = useTranslations("account.recoveryCodes");
  const tTwoFactor = useTranslations("auth.twoFactor");
  const tErrors = useTranslations("auth.errors");
  const tValidation = useTranslations("auth.validation");
  const tApi = useTranslations("common.apiErrors");
  const [codes, setCodes] = useState<string[]>();
  const [saved, setSaved] = useState(false);
  const [formError, setFormError] = useState<string>();
  const result = useRef<HTMLDivElement>(null);
  const savedNotice = useRef<HTMLDivElement>(null);
  const guard = useSubmitGuard();
  // Where focus goes after an answer, once the form is enabled again (a disabled field cannot take it).
  const focusNext = useRef<"password" | "code" | "result" | "saved" | null>(null);

  const schema = useMemo(
    () =>
      z.object({
        // An empty field is a missing value (review L2); "incorrect" is only the API's answer.
        password: z
          .string()
          .min(1, tValidation("currentPasswordRequired"))
          .max(PASSWORD_MAX_LENGTH),
        code: z
          .string()
          .refine(
            (value) => normalizeTotpCode(value) !== null,
            tTwoFactor("validation.codeFormat"),
          ),
      }),
    [tValidation, tTwoFactor],
  );
  const form = useForm<Values>({
    resolver: zodResolver(schema),
    defaultValues: { password: "", code: "" },
  });

  const regenerate = useMutation({
    ...SENSITIVE_MUTATION,
    mutationFn: (values: Values) =>
      regenerateRecoveryCodes(apiClient, {
        password: values.password,
        code: normalizeTotpCode(values.code)!,
      }),
    onMutate: () => {
      setFormError(undefined);
      setSaved(false);
    },
    onSuccess: (newCodes) => {
      form.reset({ password: "", code: "" });
      focusNext.current = "result";
      setCodes(newCodes);
      regenerate.reset();
      guard.release();
    },
    onError: (error) => {
      form.reset({ password: "", code: "" });
      regenerate.reset();
      guard.release();
      if (isApiError(error) && error.code === AUTH_ERROR_CODES.passwordIncorrect) {
        setFormError(tErrors("passwordIncorrect"));
        focusNext.current = "password";
        return;
      }
      if (
        isApiError(error) &&
        (error.code === AUTH_ERROR_CODES.twoFactorInvalid || error.code === "validation.failed")
      ) {
        setFormError(t("codeInvalid"));
        focusNext.current = "code";
        return;
      }
      focusNext.current = "result";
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
    const target = focusNext.current;
    if (!target || regenerate.isPending) return;
    focusNext.current = null;
    if (target === "result") result.current?.focus();
    else if (target === "saved") savedNotice.current?.focus();
    else form.setFocus(target);
  }, [regenerate.isPending, codes, formError, saved, form]);

  usePageHideCleanup(() => {
    setCodes(undefined);
    regenerate.reset();
    form.reset({ password: "", code: "" });
  });

  // Mounted in both states (same position), so the confirmation after saving is announced.
  const announcer = (
    <p role="status" className="sr-only" data-testid="recovery-codes-announcer">
      {saved && !codes ? t("savedNotice") : null}
    </p>
  );

  if (codes) {
    return (
      <>
        {announcer}
        <div ref={result} tabIndex={-1} className="grid gap-4 outline-none">
          <Alert variant="success" role="status">
            <CircleCheckIcon aria-hidden="true" />
            <AlertTitle>{t("successTitle")}</AlertTitle>
            <AlertDescription>{t("successDescription")}</AlertDescription>
          </Alert>
          <RecoveryCodesList
            codes={codes}
            confirmLabel={tTwoFactor("recovery.confirm")}
            continueLabel={t("done")}
            onContinue={() => {
              setCodes(undefined);
              setSaved(true);
              focusNext.current = "saved";
            }}
          />
        </div>
      </>
    );
  }

  const busy = regenerate.isPending;
  const { errors } = form.formState;
  return (
    <>
      {announcer}
      <div className="grid gap-4">
        {saved ? (
          <div ref={savedNotice} tabIndex={-1} className="outline-none">
            <Alert variant="success" role="note">
              <CircleCheckIcon aria-hidden="true" />
              <AlertDescription>{t("savedNotice")}</AlertDescription>
            </Alert>
          </div>
        ) : null}
        <Alert variant="warning" role="note">
          <TriangleAlertIcon aria-hidden="true" />
          <AlertDescription>{t("warning")}</AlertDescription>
        </Alert>
        {formError ? (
          <div ref={result} tabIndex={-1} className="outline-none">
            <Alert variant="destructive" role="alert">
              <AlertCircleIcon aria-hidden="true" />
              <AlertTitle>{t("errorTitle")}</AlertTitle>
              <AlertDescription>{formError}</AlertDescription>
            </Alert>
          </div>
        ) : null}
        <form
          aria-label={t("formLabel")}
          noValidate
          onSubmit={guard.form(
            form.handleSubmit(
              (values) => regenerate.mutate(values),
              () => guard.release(),
            ),
          )}
        >
          <fieldset disabled={busy} className="grid max-w-md gap-4">
            <FormField
              id="recovery-password"
              label={t("password")}
              error={errors.password?.message}
            >
              {(control) => (
                <Input
                  {...control}
                  {...form.register("password")}
                  type="password"
                  autoComplete="current-password"
                  className="focus-visible:ring-ring"
                />
              )}
            </FormField>
            <FormField id="recovery-code" label={t("code")} error={errors.code?.message}>
              {(control) => (
                <Input
                  {...control}
                  {...form.register("code")}
                  inputMode="numeric"
                  autoComplete="one-time-code"
                  maxLength={9}
                  spellCheck={false}
                  className="font-mono tracking-widest focus-visible:ring-ring"
                />
              )}
            </FormField>
            <div>
              <Button type="submit" className="focus-visible:ring-ring">
                {busy ? t("submitting") : t("submit")}
              </Button>
            </div>
          </fieldset>
        </form>
      </div>
    </>
  );
}
