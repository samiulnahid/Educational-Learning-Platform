"use client";

import { useEffect, useRef } from "react";
import { ClockAlertIcon } from "lucide-react";
import { useTranslations } from "next-intl";

import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";

/**
 * The two-factor step can no longer continue (S2.5): its 5 minutes passed, it was used or superseded, or the account
 * is locked. One message for every case (it never says which), and a way back to the login form. Focus moves here.
 */
export function TwoFactorExpired({ onRestart }: { onRestart: () => void }) {
  const t = useTranslations("auth.twoFactor.expired");
  const container = useRef<HTMLDivElement>(null);
  useEffect(() => container.current?.focus(), []);

  return (
    <div ref={container} tabIndex={-1} className="grid gap-4 outline-none">
      <Alert variant="warning" role="alert">
        <ClockAlertIcon aria-hidden="true" />
        <AlertTitle>{t("title")}</AlertTitle>
        <AlertDescription>{t("description")}</AlertDescription>
      </Alert>
      <Button
        type="button"
        size="lg"
        onClick={onRestart}
        className="w-full focus-visible:ring-ring"
      >
        {t("restart")}
      </Button>
    </div>
  );
}
