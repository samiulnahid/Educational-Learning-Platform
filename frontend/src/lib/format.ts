import { formats } from "@/i18n/formats";
import type { Locale } from "@/i18n/locales";

/**
 * Number and date formatting for code that does not use next-intl's `useFormatter` (which already
 * applies `src/i18n/formats.ts`). Always Western digits (0–9), also for Bangla: the `-u-nu-latn`
 * locale extension plus `numberingSystem: "latn"` in the named formats.
 */
function intlLocale(locale: Locale): string {
  return `${locale}-u-nu-latn`;
}

export function formatNumber(
  value: number,
  locale: Locale,
  format: keyof typeof formats.number = "decimal",
): string {
  return new Intl.NumberFormat(intlLocale(locale), formats.number[format]).format(value);
}

export function formatDate(
  value: Date | string | number,
  locale: Locale,
  format: keyof typeof formats.dateTime = "short",
): string {
  return new Intl.DateTimeFormat(intlLocale(locale), formats.dateTime[format]).format(
    new Date(value),
  );
}
