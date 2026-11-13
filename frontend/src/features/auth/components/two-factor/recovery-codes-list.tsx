"use client";

import { useId, useState } from "react";
import { CopyIcon, ShieldAlertIcon } from "lucide-react";
import { useTranslations } from "next-intl";

import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Label } from "@/components/ui/label";

/**
 * One-time display of recovery codes (S2.5-7): the codes live only in the caller's component state, never in storage,
 * URLs or logs, and disappear when the caller drops them (`onContinue`). Copying is an explicit user action; the
 * codes are marked `translate="no"` so no translation service receives them. The user must confirm having saved
 * them before continuing.
 */
export function RecoveryCodesList({
  codes,
  continueLabel,
  confirmLabel,
  onContinue,
}: {
  codes: readonly string[];
  continueLabel: string;
  confirmLabel: string;
  onContinue: () => void;
}) {
  const t = useTranslations("auth.twoFactor.recovery");
  const [saved, setSaved] = useState(false);
  const [copy, setCopy] = useState<"idle" | "copied" | "failed">("idle");
  const confirmId = useId();
  const listId = useId();

  async function copyCodes() {
    try {
      await navigator.clipboard.writeText(codes.join("\n"));
      setCopy("copied");
    } catch {
      setCopy("failed");
    }
  }

  return (
    <div className="grid gap-4">
      <Alert variant="warning" role="note">
        <ShieldAlertIcon aria-hidden="true" />
        <AlertTitle>{t("title")}</AlertTitle>
        <AlertDescription className="grid gap-1">
          <p>{t("description")}</p>
          <p className="font-medium">{t("once")}</p>
        </AlertDescription>
      </Alert>
      <ol
        id={listId}
        aria-label={t("listLabel")}
        translate="no"
        className="grid grid-cols-1 gap-2 rounded-lg border bg-muted p-4 font-mono text-sm sm:grid-cols-2"
        data-testid="recovery-codes"
      >
        {codes.map((code) => (
          <li key={code} lang="en" className="tracking-wider break-all">
            {code}
          </li>
        ))}
      </ol>
      <div className="flex flex-wrap items-center gap-3">
        <Button
          type="button"
          variant="outline"
          onClick={() => void copyCodes()}
          className="focus-visible:ring-ring"
        >
          <CopyIcon data-icon="inline-start" aria-hidden="true" />
          {t("copy")}
        </Button>
        <p role="status" className="text-sm text-muted-foreground">
          {copy === "copied" ? t("copied") : copy === "failed" ? t("copyFailed") : null}
        </p>
        {/* Review L4: the app cannot reliably clear the system clipboard, so it says so. */}
        <p className="basis-full text-sm text-muted-foreground" data-testid="clipboard-hint">
          {t("clipboardHint")}
        </p>
      </div>
      <div className="flex items-start gap-3">
        <Checkbox
          id={confirmId}
          checked={saved}
          onCheckedChange={(value) => setSaved(value === true)}
          className="mt-0.5 focus-visible:ring-ring"
        />
        <Label htmlFor={confirmId} className="leading-snug">
          {confirmLabel}
        </Label>
      </div>
      <Button
        type="button"
        disabled={!saved}
        onClick={onContinue}
        className="focus-visible:ring-ring"
      >
        {continueLabel}
      </Button>
    </div>
  );
}
