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
    // 24-hour clock (S1.7d): CLDR's Bangla day periods are the Latin "AM"/"PM", so a 12-hour time
    // would put English text on Bangla pages. "23:24" is digits only and unambiguous in both.
    time: { hour: "2-digit", minute: "2-digit", hourCycle: "h23", numberingSystem: "latn" },
    // L6.1 test schedules and deadlines: date, 24-hour time and the viewer's time zone (e.g. "GMT+6"), shown in the
    // browser's zone so the time a Student or administrator reads is always labelled.
    zoned: {
      day: "numeric",
      month: "short",
      year: "numeric",
      hour: "2-digit",
      minute: "2-digit",
      hourCycle: "h23",
      timeZoneName: "short",
      numberingSystem: "latn",
    },
  },
} satisfies Formats;
