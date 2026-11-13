"use client";

import { useEffect, useMemo, useRef, useState } from "react";
import { useTranslations } from "next-intl";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation } from "@tanstack/react-query";
import { AlertCircleIcon, KeyRoundIcon } from "lucide-react";

import { FormField } from "@/components/shared/form-field";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { QrCode } from "@/features/auth/components/two-factor/qr-code";
import { RecoveryCodesList } from "@/features/auth/components/two-factor/recovery-codes-list";
import { TwoFactorExpired } from "@/features/auth/components/two-factor/two-factor-expired";
import { type ReceivedChallenge, useChallengeExpiry } from "@/features/auth/lib/challenge-timer";
import { SENSITIVE_MUTATION } from "@/features/auth/lib/sensitive-mutation";
import { useSubmitGuard } from "@/features/auth/lib/submit-guard";
import { twoFactorFailure } from "@/features/auth/lib/two-factor-error";
import {
  createTotpCodeSchema,
  normalizeTotpCode,
  type TotpCodeValues,
} from "@/features/auth/schemas/two-factor";
import { apiClient } from "@/lib/api/client";
import {
  enableTwoFactor,
  setupTwoFactor,
  type TwoFactorSetup as SetupData,
} from "@/services/two-factor";

/** The setup key in groups of four, as authenticator apps show it (spaces are ignored when typed). */
function groupKey(secret: string): string {
  return secret.match(/.{1,4}/g)?.join(" ") ?? secret;
}

/**
 * Mandatory SuperAdmin enrollment (S2.5-2, `setup`): one explicit click asks the API for a new secret (the setup
 * challenge is single use, so it is never requested automatically or twice); the secret is shown as a QR code drawn in
 * the browser and as a grouped key; the first code enables 2FA. The API then ends every session and returns the 10
 * recovery codes, shown once; afterwards the user signs in again. The secret, the URI and the codes exist only in this
 * component's state: they are dropped as soon as they are no longer needed and when the component unmounts, and are
 * never stored, put in a URL or logged. The mutations that delivered them are reset as soon as the value is in state
 * (review M1: `gcTime: 0` and `reset()`), so TanStack Query keeps no copy. A synchronous guard (review L1) lets only
 * one setup or enable request start at a time: both consume the single-use challenge.
 */
export function TwoFactorSetup({
  challenge,
  onRestart,
  onEnabled,
}: {
  challenge: ReceivedChallenge;
  onRestart: () => void;
  onEnabled: () => void;
}) {
  const t = useTranslations("auth.twoFactor");
  const tErrors = useTranslations("auth.errors");
  const tApi = useTranslations("common.apiErrors");
  const [setup, setSetup] = useState<SetupData>();
  const [codes, setCodes] = useState<string[]>();
  const [message, setMessage] = useState<string>();
  const [ended, setEnded] = useState(false);
  const expired = useChallengeExpiry(challenge.receivedAt);
  const guard = useSubmitGuard();
  const heading = useRef<HTMLHeadingElement>(null);
  // After a rejected code the field gets focus back, once the form is enabled again.
  const refocus = useRef(false);

  // Focus follows the stage (intro, key and code, recovery codes). The secret, the URI and the codes are component
  // state only: React discards them when this component unmounts (cancel, expiry, completion, leaving the page).
  const stage = codes ? "codes" : setup ? "setup" : "intro";
  useEffect(() => heading.current?.focus(), [stage]);

  const fail = (error: unknown) => {
    const failure = twoFactorFailure(
      error,
      t("errors.codeInvalid"),
      (key) => tErrors(key),
      (key) => tApi(key),
    );
    if (failure.kind === "expired") {
      setSetup(undefined);
      setEnded(true);
      return false;
    }
    setMessage(failure.message);
    return true;
  };

  const start = useMutation({
    ...SENSITIVE_MUTATION,
    mutationFn: () => setupTwoFactor(apiClient),
    onMutate: () => setMessage(undefined),
    onSuccess: (data) => {
      // The secret and URI now live in component state only; the mutation's copy is dropped.
      setSetup(data);
      start.reset();
      guard.release();
    },
    onError: (error) => {
      start.reset();
      guard.release();
      void fail(error);
    },
  });

  const schema = useMemo(() => createTotpCodeSchema((key) => t(`validation.${key}`)), [t]);
  const form = useForm<TotpCodeValues>({
    resolver: zodResolver(schema),
    defaultValues: { code: "" },
  });
  const enable = useMutation({
    ...SENSITIVE_MUTATION,
    mutationFn: (code: string) => enableTwoFactor(apiClient, { code }),
    onMutate: () => setMessage(undefined),
    onSuccess: (recoveryCodes) => {
      // The secret and the entered code are no longer needed once 2FA is on; the codes live in state only.
      setSetup(undefined);
      form.reset({ code: "" });
      setCodes(recoveryCodes);
      enable.reset();
      guard.release();
    },
    onError: (error) => {
      enable.reset();
      guard.release();
      if (fail(error)) {
        form.reset({ code: "" });
        refocus.current = true;
      }
    },
  });

  useEffect(() => {
    if (!refocus.current || enable.isPending) return;
    refocus.current = false;
    form.setFocus("code");
  }, [enable.isPending, message, form]);

  if (codes) {
    return (
      <div className="grid gap-4">
        <h2 ref={heading} tabIndex={-1} className="text-lg font-semibold outline-none">
          {t("done.title")}
        </h2>
        <RecoveryCodesList
          codes={codes}
          confirmLabel={t("recovery.confirm")}
          continueLabel={t("recovery.continue")}
          onContinue={() => {
            setCodes(undefined);
            onEnabled();
          }}
        />
      </div>
    );
  }

  if (ended || expired) return <TwoFactorExpired onRestart={onRestart} />;

  const busy = start.isPending || enable.isPending;
  return (
    <div className="grid gap-5">
      <div className="grid gap-1">
        <h2 ref={heading} tabIndex={-1} className="text-lg font-semibold outline-none">
          {t("setup.title")}
        </h2>
        <p className="text-sm text-muted-foreground">{t("setup.description")}</p>
      </div>
      {message ? (
        <Alert variant="destructive" role="alert">
          <AlertCircleIcon aria-hidden="true" />
          <AlertTitle>{t("errors.title")}</AlertTitle>
          <AlertDescription>{message}</AlertDescription>
        </Alert>
      ) : null}
      {setup === undefined ? (
        <div className="grid gap-4">
          <ol className="grid list-decimal gap-2 ps-5 text-sm">
            <li>{t("setup.step1")}</li>
            <li>{t("setup.step2")}</li>
            <li>{t("setup.step3")}</li>
          </ol>
          <Button
            type="button"
            size="lg"
            disabled={busy}
            onClick={() => {
              if (guard.acquire()) start.mutate();
            }}
            className="w-full focus-visible:ring-ring"
          >
            <KeyRoundIcon data-icon="inline-start" aria-hidden="true" />
            {start.isPending ? t("setup.starting") : t("setup.start")}
          </Button>
        </div>
      ) : (
        <div className="grid gap-5">
          <ol className="grid list-decimal gap-4 ps-5 text-sm">
            <li>{t("setup.step1")}</li>
            <li className="grid gap-3">
              <span>{t("setup.step2")}</span>
              <div className="flex justify-center sm:justify-start">
                <QrCode
                  value={setup.otpAuthUri}
                  label={t("setup.qrLabel")}
                  unavailableLabel={t("setup.qrUnavailable")}
                />
              </div>
              <div className="grid gap-1">
                <span className="font-medium">{t("setup.keyLabel")}</span>
                <code
                  translate="no"
                  lang="en"
                  className="rounded-md bg-muted px-3 py-2 font-mono text-sm tracking-wider break-all"
                  data-testid="two-factor-key"
                >
                  {groupKey(setup.secret)}
                </code>
                <span className="text-muted-foreground">{t("setup.keyHint")}</span>
              </div>
              <p className="font-medium">{t("setup.private")}</p>
            </li>
            <li>{t("setup.step3")}</li>
          </ol>
          <form
            aria-label={t("setup.enable")}
            noValidate
            onSubmit={guard.form(
              form.handleSubmit(
                (values) => enable.mutate(normalizeTotpCode(values.code)!),
                () => guard.release(),
              ),
            )}
          >
            <fieldset disabled={busy} className="grid gap-4">
              <FormField
                id="two-factor-setup-code"
                label={t("verify.codeLabel")}
                description={t("verify.codeHint")}
                error={form.formState.errors.code?.message}
              >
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
              <Button type="submit" size="lg" className="w-full focus-visible:ring-ring">
                {enable.isPending ? t("setup.enabling") : t("setup.enable")}
              </Button>
            </fieldset>
          </form>
        </div>
      )}
      <div className="flex justify-end">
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
