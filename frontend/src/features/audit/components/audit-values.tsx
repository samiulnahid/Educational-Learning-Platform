"use client";

import type { ReactNode } from "react";
import { CircleCheckIcon, CircleXIcon } from "lucide-react";
import { useFormatter, useTranslations } from "next-intl";
import { cn } from "cn";

import { Badge } from "@/components/ui/badge";
import { auditMessageKey } from "@/features/audit/labels";
import { isRole } from "@/lib/auth/roles";

/**
 * How the audit log's values are shown (S2.4, decision D5). Codes are translated through the `audit`
 * catalogs; a code without a label is shown as itself, marked `translate="no"` and `lang="en"` (it
 * is an English technical identifier). Ids, addresses and JSON are technical values in the same way.
 */

/** A technical value: never translated, in English, wrapped anywhere. */
export function TechnicalValue({
  children,
  className,
}: {
  children: ReactNode;
  className?: string;
}) {
  return (
    <code translate="no" lang="en" className={cn("font-mono text-xs break-all", className)}>
      {children}
    </code>
  );
}

function Raw({ value }: { value: string }) {
  return (
    <span translate="no" lang="en">
      {value}
    </span>
  );
}

/** The label of an action code, as text (for accessible names); the code itself when unknown. */
export function useActionText() {
  const t = useTranslations("audit.actions");
  return (code: string) => {
    const key = auditMessageKey(code);
    return t.has(key) ? t(key) : code;
  };
}

export function ActionLabel({ code }: { code: string }) {
  const t = useTranslations("audit.actions");
  const key = auditMessageKey(code);
  return t.has(key) ? <>{t(key)}</> : <Raw value={code} />;
}

/**
 * The outcome as an outline badge: the text keeps the foreground color (the shared tinted success
 * and destructive badges measure about 4.3:1 in the light theme, below 4.5:1), and a colored icon
 * marks success or failure (decorative: the text carries the meaning).
 */
export function OutcomeBadge({ outcome }: { outcome: string }) {
  const t = useTranslations("audit.outcomes");
  const known = t.has(outcome);
  const Icon = outcome === "Success" ? CircleCheckIcon : outcome === "Failure" ? CircleXIcon : null;
  return (
    <Badge variant="outline">
      {Icon ? (
        <Icon
          data-icon="inline-start"
          aria-hidden="true"
          className={outcome === "Success" ? "text-success" : "text-destructive"}
        />
      ) : null}
      {known ? t(outcome) : <Raw value={outcome} />}
    </Badge>
  );
}

export function RoleLabel({ role }: { role: string }) {
  const t = useTranslations("auth.roles");
  return isRole(role) ? <>{t(role)}</> : <Raw value={role} />;
}

export function EntityTypeLabel({ type }: { type: string }) {
  const t = useTranslations("audit.entityTypes");
  return t.has(type) ? <>{t(type)}</> : <Raw value={type} />;
}

/** Date and time to the second, always in UTC, with Western digits (formats.ts). */
export function useUtcDateTime() {
  const format = useFormatter();
  return (iso: string) =>
    format.dateTime(new Date(iso), {
      day: "numeric",
      month: "short",
      year: "numeric",
      hour: "2-digit",
      minute: "2-digit",
      second: "2-digit",
      hourCycle: "h23",
      timeZone: "UTC",
      numberingSystem: "latn",
    });
}

export function UtcTime({ iso }: { iso: string }) {
  const t = useTranslations("audit.list");
  const formatUtc = useUtcDateTime();
  return (
    <time dateTime={iso} className="whitespace-nowrap tabular-nums">
      {formatUtc(iso)}{" "}
      <span translate="no" lang="en" className="text-muted-foreground">
        {t("utc")}
      </span>
    </time>
  );
}
