"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { useTranslations } from "next-intl";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation } from "@tanstack/react-query";
import { AlertCircleIcon } from "lucide-react";

import { FormField } from "@/components/shared/form-field";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { TwoFactorExpired } from "@/features/auth/components/two-factor/two-factor-expired";
import { type ReceivedChallenge, useChallengeExpiry } from "@/features/auth/lib/challenge-timer";
import { SENSITIVE_MUTATION } from "@/features/auth/lib/sensitive-mutation";
import { useSubmitGuard } from "@/features/auth/lib/submit-guard";
import { twoFactorFailure } from "@/features/auth/lib/two-factor-error";
import {
  createRecoveryCodeSchema,
  createTotpCodeSchema,
  normalizeRecoveryCode,
  normalizeTotpCode,
  type RecoveryCodeValues,
  type TotpCodeValues,
} from "@/features/auth/schemas/two-factor";
import { apiClient } from "@/lib/api/client";
import type { CurrentUser } from "@/services/auth";
import { verifyTwoFactor } from "@/services/two-factor";

type Mode = "code" | "recovery";

/**
 * The second step of a SuperAdmin sign-in (S2.5, `verify`): the 6-digit TOTP code, or, as an alternative, one
 * recovery code. Only the HttpOnly challenge cookie authenticates the request; nothing is signed in until the API
 * answers `200`. Codes live only in the form state, are sent once per submit (a synchronous guard, and the fieldset
 * is disabled meanwhile), and are cleared after a failure, together with the mutation that carried them (review M1:
 * `gcTime: 0` and `reset()`, so TanStack Query keeps no copy; on success the component unmounts, which removes it).
 */
export function TwoFactorVerify({
  challenge,
  onSignedIn,
  onRestart,
}: {
  challenge: ReceivedChallenge;
  onSignedIn: (user: CurrentUser) => void;
  onRestart: () => void;
}) {
  const t = useTranslations("auth.twoFactor");
  const tErrors = useTranslations("auth.errors");
  const tApi = useTranslations("common.apiErrors");
  const [mode, setMode] = useState<Mode>("code");
  const [message, setMessage] = useState<string>();
  const [ended, setEnded] = useState(false);
  const expired = useChallengeExpiry(challenge.receivedAt);
  const guard = useSubmitGuard();
  const heading = useRef<HTMLHeadingElement>(null);
  // After a rejected code the field gets focus back, once the form is enabled again.
  const refocus = useRef(false);

  useEffect(() => heading.current?.focus(), []);

  const codeSchema = useMemo(() => createTotpCodeSchema((key) => t(`validation.${key}`)), [t]);
  const recoverySchema = useMemo(
    () => createRecoveryCodeSchema((key) => t(`validation.${key}`)),
    [t],
  );
  const codeForm = useForm<TotpCodeValues>({
    resolver: zodResolver(codeSchema),
    defaultValues: { code: "" },
  });
  const recoveryForm = useForm<RecoveryCodeValues>({
    resolver: zodResolver(recoverySchema),
    defaultValues: { recoveryCode: "" },
  });

  const verify = useMutation({
    ...SENSITIVE_MUTATION,
    mutationFn: (request: { code: string | null; recoveryCode: string | null }) =>
      verifyTwoFactor(apiClient, request),
    onMutate: () => setMessage(undefined),
    // The guard stays taken: the sign-in continues on the next page (or the step is restarted).
    onSuccess: (user) => onSignedIn(user),
    onError: (error) => {
      // The submitted code is no longer needed: drop the mutation (and its variables) right away.
      verify.reset();
      guard.release();
      const failure = twoFactorFailure(
        error,
        mode === "code" ? t("errors.codeInvalid") : t("errors.recoveryInvalid"),
        (key) => tErrors(key),
        (key) => tApi(key),
      );
      if (failure.kind === "expired") {
        setEnded(true);
        return;
      }
      setMessage(failure.message);
      codeForm.reset({ code: "" });
      recoveryForm.reset({ recoveryCode: "" });
      refocus.current = true;
    },
  });

  useEffect(() => {
    if (!refocus.current || verify.isPending) return;
    refocus.current = false;
    if (mode === "code") codeForm.setFocus("code");
    else recoveryForm.setFocus("recoveryCode");
  }, [verify.isPending, message, mode, codeForm, recoveryForm]);

  if (ended || expired) return <TwoFactorExpired onRestart={onRestart} />;

  const busy = verify.isPending || verify.isSuccess;
  const switchMode = (next: Mode) => {
    setMode(next);
    setMessage(undefined);
    codeForm.reset({ code: "" });
    recoveryForm.reset({ recoveryCode: "" });
  };

  return (
    <div className="grid gap-5">
      <div className="grid gap-1">
        <h2 ref={heading} tabIndex={-1} className="text-lg font-semibold outline-none">
          {t("verify.title")}
        </h2>
        <p className="text-sm text-muted-foreground">{t("verify.description")}</p>
      </div>
      {message ? (
        <Alert variant="destructive" role="alert">
          <AlertCircleIcon aria-hidden="true" />
          <AlertTitle>{t("errors.title")}</AlertTitle>
          <AlertDescription>{message}</AlertDescription>
        </Alert>
      ) : null}
      {mode === "code" ? (
        <form
          aria-label={t("formLabelCode")}
          noValidate
          onSubmit={guard.form(
            codeForm.handleSubmit(
              (values) =>
                verify.mutate({ code: normalizeTotpCode(values.code), recoveryCode: null }),
              () => guard.release(),
            ),
          )}
        >
          <fieldset disabled={busy} className="grid gap-4">
            <FormField
              id="two-factor-code"
              label={t("verify.codeLabel")}
              description={t("verify.codeHint")}
              error={codeForm.formState.errors.code?.message}
            >
              {(control) => (
                <Input
                  {...control}
                  {...codeForm.register("code")}
                  inputMode="numeric"
                  autoComplete="one-time-code"
                  maxLength={9}
                  spellCheck={false}
                  className="font-mono tracking-widest focus-visible:ring-ring"
                />
              )}
            </FormField>
            <Button type="submit" size="lg" className="w-full focus-visible:ring-ring">
              {busy ? t("verify.submitting") : t("verify.submit")}
            </Button>
          </fieldset>
        </form>
      ) : (
        <form
          aria-label={t("formLabelRecovery")}
          noValidate
          onSubmit={guard.form(
            recoveryForm.handleSubmit(
              (values) =>
                verify.mutate({
                  code: null,
                  recoveryCode: normalizeRecoveryCode(values.recoveryCode),
                }),
              () => guard.release(),
            ),
          )}
        >
          <fieldset disabled={busy} className="grid gap-4">
            <FormField
              id="two-factor-recovery-code"
              label={t("verify.recoveryLabel")}
              description={t("verify.recoveryHint")}
              error={recoveryForm.formState.errors.recoveryCode?.message}
            >
              {(control) => (
                <Input
                  {...control}
                  {...recoveryForm.register("recoveryCode")}
                  autoComplete="off"
                  autoCapitalize="characters"
                  spellCheck={false}
                  maxLength={40}
                  translate="no"
                  className="font-mono tracking-wider focus-visible:ring-ring"
                />
              )}
            </FormField>
            <Button type="submit" size="lg" className="w-full focus-visible:ring-ring">
              {busy ? t("verify.submitting") : t("verify.submit")}
            </Button>
          </fieldset>
        </form>
      )}
      <div className="flex flex-wrap justify-between gap-2">
        <Button
          type="button"
          variant="link"
          disabled={busy}
          className="h-auto px-0 focus-visible:ring-ring"
          onClick={() => switchMode(mode === "code" ? "recovery" : "code")}
        >
          {mode === "code" ? t("verify.useRecovery") : t("verify.useCode")}
        </Button>
        <Button
          type="button"
          variant="link"
          disabled={busy}
          className="h-auto px-0 focus-visible:ring-ring"
          onClick={onRestart}
        >
          {t("cancel")}
        </Button>
      </div>
    </div>
  );
}
