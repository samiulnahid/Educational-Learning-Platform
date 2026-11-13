import { expect, test } from "@playwright/test";

import { type A11yTools, focusContrast, installColorTools, setTheme, tabTo } from "./support/a11y";
import {
  ACTIONS,
  auditRow,
  auditRows,
  detailButtons,
  expectRowCount,
  LIST_API,
  openAuditLog,
} from "./support/audit";
import { catalogs, LOCALES } from "./support/i18n";
import { injectFault, newWorld } from "./support/stub";

/**
 * Admin › Audit log accessibility (S2.4, WCAG 2.2 AA target), against the TEST-ONLY stub API:
 * keyboard operation of filters, paging and the detail sheet; names, descriptions and announcements;
 * text and focus-indicator contrast (light and dark, both languages); target size; reduced motion.
 */

test("the whole page works with the keyboard: filter, page, open and close details", async ({
  page,
}) => {
  test.slow(); // many single Tab presses, as the S2.2d keyboard tests
  await openAuditLog(page, "en", auditRows(25));
  await expectRowCount(page, 20);
  const { filters, paging, detail, list } = catalogs.en.audit;

  // Filters: choose an outcome and apply with Enter.
  const outcome = page.getByLabel(filters.outcome, { exact: true });
  await tabTo(page, outcome);
  await page.keyboard.press("ArrowDown"); // "Succeeded"
  await tabTo(page, page.getByRole("button", { name: filters.apply }));
  await page.keyboard.press("Enter");
  await expect(outcome).toHaveValue("Success");

  // Paging: Next with the keyboard moves focus to the results heading.
  await tabTo(page, page.getByRole("button", { name: paging.next }));
  await page.keyboard.press("Enter");
  await expect(page.getByRole("heading", { name: list.heading })).toBeFocused();
  await expectRowCount(page, 5);

  // Details: Enter opens the sheet with focus inside; Tab stays inside; Escape returns focus.
  const button = detailButtons(page, "en").first();
  await tabTo(page, button);
  await page.keyboard.press("Enter");
  const dialog = page.getByRole("dialog", { name: detail.title });
  await expect(dialog).toBeVisible();
  for (let index = 0; index < 6; index++) {
    await page.keyboard.press("Tab");
    expect(await dialog.evaluate((element) => element.contains(document.activeElement))).toBe(true);
  }
  await page.keyboard.press("Escape");
  await expect(dialog).toHaveCount(0);
  await expect(button).toBeFocused();
});

test("focus returns to the exact Details button, even when clicking does not focus it", async ({
  page,
}) => {
  await openAuditLog(page, "en", auditRows(5));
  await expectRowCount(page, 5);
  const { detail, list } = catalogs.en.audit;
  const dialog = page.getByRole("dialog", { name: detail.title });

  for (const index of [3, 0]) {
    const button = detailButtons(page, "en").nth(index);
    // Like Safari and Firefox on macOS: a click event without focusing the button first.
    await page.getByRole("heading", { name: list.heading }).focus();
    await button.dispatchEvent("click");
    await expect(dialog).toBeVisible();
    await page.keyboard.press("Escape");
    await expect(dialog).toHaveCount(0);
    await expect(button).toBeFocused();
  }

  // Also after closing with the Close button.
  const third = detailButtons(page, "en").nth(2);
  await third.dispatchEvent("click");
  await dialog.getByRole("button", { name: catalogs.en.common.actions.close }).click();
  await expect(third).toBeFocused();
});

for (const locale of LOCALES) {
  test(`one summary status stays mounted while pages load and changes its text (${locale})`, async ({
    page,
  }) => {
    const world = newWorld();
    await openAuditLog(page, locale, auditRows(25), world);
    await expectRowCount(page, 20);
    const { paging, states } = catalogs[locale].audit;
    const summary = page.getByTestId("audit-summary");
    await expect(summary).toHaveAttribute("role", "status");
    await expect(summary).toHaveText(/20/);
    // Mark the element itself: the same node must be there after the next page loaded.
    await summary.evaluate((element) => element.setAttribute("data-marker", "kept"));

    await injectFault(world, { method: "GET", path: LIST_API, action: "delay", delayMs: 1_500 });
    await page.getByRole("button", { name: paging.next }).click();
    await expect(page.getByRole("status").filter({ hasText: states.loading })).toBeVisible();
    await expect(summary).toHaveCount(1); // still mounted during the skeleton
    await expect(summary).toHaveAttribute("data-marker", "kept");

    await expectRowCount(page, 5);
    await expect(summary).toHaveText(/5/);
    await expect(summary).toHaveText(/2/);
    await expect(summary).toHaveAttribute("data-marker", "kept");
    await expect(page.getByTestId("audit-summary")).toHaveCount(1);
  });
}

for (const locale of LOCALES) {
  test(`names, descriptions, structure and announcements (${locale})`, async ({ page }) => {
    await openAuditLog(page, locale, auditRows(25));
    await expectRowCount(page, 20);
    const { audit } = catalogs[locale];

    await expect(page.getByRole("form", { name: audit.filters.formLabel })).toBeVisible();
    for (const control of await page.locator("main form input, main form select").all()) {
      await expect(control).toHaveAccessibleName(/\S/);
    }
    for (const name of ["actor", "entityId", "from", "to"] as const) {
      await expect(
        page.getByLabel(audit.filters[name], { exact: true }),
      ).toHaveAccessibleDescription(/\S/);
    }
    await expect(page.getByLabel(audit.paging.pageSize)).toHaveValue("20");
    await expect(page.getByRole("region", { name: audit.list.heading })).toBeVisible();
    await expect(page.getByRole("navigation", { name: audit.paging.label })).toBeVisible();
    await expect(page.getByRole("status").filter({ hasText: /20/ })).toBeVisible();

    // Every "Details" button has a distinct name that starts with its visible text (WCAG 2.5.3).
    const names = await detailButtons(page, locale).evaluateAll((buttons) =>
      buttons.map((button) => button.getAttribute("aria-label") ?? ""),
    );
    expect(names).toHaveLength(20);
    expect(new Set(names).size).toBe(20);
    expect(names.every((name) => name.startsWith(audit.list.viewDetails))).toBe(true);

    // The sheet is a named, described modal dialog.
    await detailButtons(page, locale).first().click();
    const dialog = page.getByRole("dialog", { name: audit.detail.title });
    await expect(dialog).toHaveAccessibleDescription(audit.detail.description);
    // Modal: the rest of the page is hidden from assistive technology while it is open.
    await expect(page.getByRole("main")).toHaveCount(0);
  });
}

for (const theme of ["light", "dark"] as const) {
  test(`focus indicators reach 3:1 (${theme})`, async ({ page }) => {
    await page.emulateMedia({ reducedMotion: "reduce" });
    await installColorTools(page);
    await openAuditLog(page, "en", auditRows(25));
    await expectRowCount(page, 20);
    await setTheme(page, theme);
    const { filters, paging } = catalogs.en.audit;

    for (const target of [
      page.getByLabel(filters.action, { exact: true }),
      page.getByLabel(filters.actor, { exact: true }),
      page.getByLabel(filters.from, { exact: true }),
      page.getByRole("button", { name: filters.apply }),
      page.getByRole("button", { name: filters.clear }),
      page.getByLabel(paging.pageSize),
      detailButtons(page, "en").first(),
      page.getByRole("button", { name: paging.next }),
    ]) {
      await tabTo(page, target);
      expect(await focusContrast(target)).toBeGreaterThanOrEqual(3);
    }
  });

  for (const locale of LOCALES) {
    test(`every text reaches the AA contrast minimum (${theme}, ${locale})`, async ({ page }) => {
      await page.emulateMedia({ reducedMotion: "reduce" });
      await installColorTools(page);
      await openAuditLog(page, locale, [
        ...ACTIONS.map((action, index) =>
          auditRow(index + 1, { action, outcome: index % 3 === 0 ? "Failure" : "Success" }),
        ),
        auditRow(40, { actorUserId: null, actorRole: null }),
      ]);
      await expectRowCount(page, 20);
      // A validation message in the form.
      await page.getByLabel(catalogs[locale].audit.filters.actor, { exact: true }).fill("x");
      await page.getByRole("button", { name: catalogs[locale].audit.filters.apply }).click();
      await page.mouse.move(0, 0);
      await setTheme(page, theme);

      const measure = (selector: string) =>
        page
          .locator(selector)
          .evaluate((root) =>
            (window as unknown as { __a11y: A11yTools }).__a11y.textContrasts(root),
          );
      const main = await measure("main");
      expect(main.length).toBeGreaterThan(60);
      expect(main.filter((result) => result.ratio < result.needed)).toEqual([]);

      await detailButtons(page, locale).first().click();
      await expect(page.getByRole("dialog").getByTestId("audit-detail")).toBeVisible();
      const sheet = await measure("[role='dialog']");
      expect(sheet.length).toBeGreaterThan(15);
      expect(sheet.filter((result) => result.ratio < result.needed)).toEqual([]);
    });
  }
}

test("controls have targets of at least 24 × 24 px", async ({ page }) => {
  await openAuditLog(page, "en", auditRows(25));
  await expectRowCount(page, 20);
  const small = await page
    .locator("main button:visible, main select:visible, main input:visible")
    .evaluateAll((elements) =>
      elements
        .map((element) => {
          const { width, height } = element.getBoundingClientRect();
          return { name: element.getAttribute("aria-label") ?? element.id, width, height };
        })
        .filter(({ width, height }) => width < 24 || height < 24),
    );
  expect(small).toEqual([]);
});

test("with reduced motion the loading skeleton does not animate", async ({ page }) => {
  await page.emulateMedia({ reducedMotion: "reduce" });
  const world = newWorld();
  await injectFault(world, { method: "GET", path: LIST_API, action: "delay", delayMs: 2_500 });
  await openAuditLog(page, "en", auditRows(2), world);
  const loading = page.getByRole("status").filter({ hasText: catalogs.en.audit.states.loading });
  await expect(loading).toBeVisible();
  const durations = await loading
    .locator(".animate-pulse")
    .evaluateAll((elements) =>
      elements.map((element) => parseFloat(getComputedStyle(element).animationDuration)),
    );
  expect(durations.length).toBeGreaterThan(0);
  expect(durations.every((seconds) => seconds <= 0.001)).toBe(true);
});
