"use client";

import { useSyncExternalStore } from "react";
import { useLocale, useTranslations } from "next-intl";

import { viewerTimeZone } from "@/features/test/test-form";
import type { Locale } from "@/i18n/locales";
import { formatDate } from "@/lib/format";

const subscribe = () => () => {};

/**
 * The viewer's time zone, known only in the browser (`undefined` while rendering on the server and hydrating), so a
 * time is never printed in the server's zone.
 */
export function useViewerTimeZone(): string | undefined {
  return useSyncExternalStore(subscribe, viewerTimeZone, () => undefined);
}

/** An instant in the viewer's time zone, with the zone's short name (e.g. "20 Dec 2026, 10:00 GMT+6"). */
export function LocalTime({ value }: { value: string }) {
  const locale = useLocale() as Locale;
  const zone = useViewerTimeZone();
  return (
    <time dateTime={value} suppressHydrationWarning>
      {zone ? formatDate(value, locale, "zoned") : "…"}
    </time>
  );
}

/** "Times are shown in your time zone: Asia/Dhaka." */
export function TimeZoneNote({ className }: { className?: string }) {
  const t = useTranslations("test");
  const zone = useViewerTimeZone();
  return (
    <p className={className ?? "text-xs text-muted-foreground"} data-testid="time-zone-note">
      {t("timeZoneNote", { zone: zone ?? "…" })}
    </p>
  );
}
