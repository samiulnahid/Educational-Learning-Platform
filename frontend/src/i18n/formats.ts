import type { Formats } from "next-intl";

/**
 * Named formats for messages and `useFormatter`. All of them force Western digits (0–9): without
 * `numberingSystem: "latn"`, Intl would print Bengali digits (০–৯) for `bn`. Messages must use these
 * named formats (`{count, number, integer}`); `npm run i18n:check` rejects unnamed number/date
 * arguments. Bengali numerals can be enabled later by changing only this file.
 */
export const formats = {
  number: {
    integer: { maximumFractionDigits: 0, numberingSystem: "latn" },
    decimal: { maximumFractionDigits: 2, numberingSystem: "latn" },
    percent: { style: "percent", maximumFractionDigits: 0, numberingSystem: "latn" },
  },
  dateTime: {
    short: { day: "numeric", month: "short", year: "numeric", numberingSystem: "latn" },
    long: { day: "numeric", month: "long", year: "numeric", numberingSystem: "latn" },
    time: { hour: "numeric", minute: "2-digit", numberingSystem: "latn" },
  },
} satisfies Formats;
