import { expect, test } from "@playwright/test";

import { formatDate } from "@/lib/format";

// 17:24 UTC; the expected local time depends on the machine's time zone, so only the shape is checked.
const date = new Date(Date.UTC(2026, 10, 6, 17, 24));

test("times use the 24-hour clock with Western digits, no Latin day period, in both languages", () => {
  for (const locale of ["bn", "en"] as const) {
    const time = formatDate(date, locale, "time");
    expect(time, locale).toMatch(/^\d{2}:\d{2}$/);
    expect(time, locale).not.toMatch(/[A-Za-z]|[০-৯]/);
  }
});
