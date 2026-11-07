"use client";

import { type RefObject, useEffect, useMemo, useRef, useState } from "react";
import { useTranslations } from "next-intl";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { AlertCircleIcon, CircleCheckIcon, LinkIcon } from "lucide-react";

import { FormField } from "@/components/shared/form-field";
import { LoadingState } from "@/components/shared/loading-state";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { authErrorMessage } from "@/features/auth/lib/auth-error-message";
import { type FragmentTokenStatus, useFragmentToken } from "@/features/auth/lib/fragment-token";
import {
  createNewPasswordSchema,
  type NewPasswordValues,
  PASSWORD_MIN_LENGTH,
} from "@/features/auth/schemas/password";
import { Link } from "@/i18n/link";
import { apiClient } from "@/lib/api/client";
import { isApiError } from "@/lib/api/errors";
import { AUTH_ERROR_CODES } from "@/lib/auth/constants";
import { acceptInvitation, resetPassword } from "@/services/auth";

/** The two flows that set a password with an account token from an email link. */
export type TokenFlow = "resetPassword" | "acceptInvitation";

/** The API field that carries the password in each flow (for its validation errors). */
const PASSWORD_FIELD: Record<TokenFlow, string> = {
  resetPassword: "newPassword",
  acceptInvitation: "password",
};

function submit(flow: TokenFlow, token: string, password: string): Promise<void> {
  return flow === "resetPassword"
    ? resetPassword(apiClient, { token, newPassword: password })
    : acceptInvitation(apiClient, { token, password });
}

/**
 * Sets a password with the token of a reset or invitation link (S1.7c).
 *
 * - The token is read once from the URL fragment, which is then removed from the address bar; it is
 *   kept in a ref only and sent only in the POST body (`useFragmentToken`).
 * - `400 auth.token_invalid` (unknown, expired, used, superseded: never distinguished) shows the
 *   "link cannot be used" state. A password the API rejects is shown on the field; the token stays
 *   usable, as the API keeps it.
 * - Success never signs the user in: a password reset revokes every session (the API clears the
 *   cookies), an accepted invitation creates none. The page offers the login.
 * - Another link opened in the same tab starts the flow over (a fresh form for the new token).
 */
export function TokenPasswordForm({ flow }: { flow: TokenFlow }) {
  const { state, tokenRef } = useFragmentToken();
  return (
    <TokenPasswordFlow
      key={state.generation}
      flow={flow}
      status={state.status}
      tokenRef={tokenRef}
    />
  );
}

function TokenPasswordFlow({
  flow,
  status,
  tokenRef,
}: {
  flow: TokenFlow;
  status: FragmentTokenStatus;
  tokenRef: RefObject<string | undefined>;
}) {
  const t = useTranslations(`auth.${flow}`);
  const tAuth = useTranslations("auth");
  const tValidation = useTranslations("auth.validation");
  const tErrors = useTranslations("auth.errors");
  const tApi = useTranslations("common.apiErrors");
  const queryClient = useQueryClient();
  const [outcome, setOutcome] = useState<"done" | "invalid">();
  const [formError, setFormError] = useState<string>();
  const result = useRef<HTMLDivElement>(null);

  const schema = useMemo(
    () =>
      createNewPasswordSchema((key) =>
        key === "passwordTooShort"
          ? tValidation(key, { min: PASSWORD_MIN_LENGTH })
          : tValidation(key),
      ),
    [tValidation],
  );
  const form = useForm<NewPasswordValues>({
    resolver: zodResolver(schema),
    defaultValues: { password: "", confirmPassword: "" },
  });

  const save = useMutation({
    mutationFn: (values: NewPasswordValues) =>
      submit(flow, tokenRef.current ?? "", values.password),
    onMutate: () => setFormError(undefined),
    onSuccess: () => {
      // A reset ended every session (and cleared this browser's cookies): no client state survives.
      queryClient.clear();
      tokenRef.current = undefined; // used up
      setOutcome("done");
    },
    onError: (error) => {
      if (isApiError(error) && error.code === AUTH_ERROR_CODES.tokenInvalid) {
        tokenRef.current = undefined;
        setOutcome("invalid");
        return;
      }
      const fieldMessage = isApiError(error)
        ? error.fieldErrors[PASSWORD_FIELD[flow]]?.[0]
        : undefined;
      if (fieldMessage) form.setError("password", { message: fieldMessage });
      // Shape errors on the token mean the link itself is unusable.
      if (isApiError(error) && error.fieldErrors.token) {
        tokenRef.current = undefined;
        setOutcome("invalid");
        return;
      }
      setFormError(
        fieldMessage ??
          authErrorMessage(
            error,
            (key) => tErrors(key),
            (key) => tApi(key),
          ),
      );
    },
  });

  useEffect(() => {
    if (outcome || formError) result.current?.focus();
  }, [outcome, formError]);

  if (status === "reading") return <LoadingState label={tAuth("shared.checkingLink")} />;

  if (outcome === "done") {
    return (
      <div className="grid gap-4">
        <div ref={result} tabIndex={-1} className="outline-none">
          <Alert variant="success" role="status">
            <CircleCheckIcon aria-hidden="true" />
            <AlertTitle>{t("successTitle")}</AlertTitle>
            <AlertDescription>{t("successDescription")}</AlertDescription>
          </Alert>
        </div>
        <Button asChild size="lg" className="w-full">
          <Link href="/login">{tAuth("shared.goToLogin")}</Link>
        </Button>
      </div>
    );
  }

  if (status === "missing" || outcome === "invalid") {
    const missing = status === "missing";
    return (
      <div className="grid gap-4">
        <div ref={result} tabIndex={-1} className="outline-none">
          <Alert variant={missing ? "info" : "destructive"} role={missing ? "status" : "alert"}>
            <LinkIcon aria-hidden="true" />
            <AlertTitle>{missing ? t("missingTitle") : t("invalidTitle")}</AlertTitle>
            <AlertDescription>
              {missing ? t("missingDescription") : t("invalidDescription")}
            </AlertDescription>
          </Alert>
        </div>
        {flow === "resetPassword" ? (
          <Button asChild size="lg" className="w-full">
            <Link href="/forgot-password">{t("requestNewLink")}</Link>
          </Button>
        ) : null}
      </div>
    );
  }

  const busy = save.isPending;
  const { errors } = form.formState;
  return (
    <div className="grid gap-6">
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
        onSubmit={form.handleSubmit((values) => {
          if (!save.isPending) save.mutate(values);
        })}
      >
        <fieldset disabled={busy} className="grid gap-4">
          <FormField
            id="password"
            label={tAuth("fields.newPassword")}
            description={tAuth("shared.passwordHint", { min: PASSWORD_MIN_LENGTH })}
            error={errors.password?.message}
          >
            {(control) => (
              <Input
                type="password"
                autoComplete="new-password"
                {...control}
                {...form.register("password")}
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
          <Button type="submit" size="lg" className="w-full">
            {busy ? t("submitting") : t("submit")}
          </Button>
        </fieldset>
      </form>
    </div>
  );
}
