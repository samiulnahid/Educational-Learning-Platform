import { expect, request as playwrightRequest, test, type Page } from "@playwright/test";

import {
  ACTIONS,
  actionLabel,
  ACTOR,
  AUDIT_PATH,
  auditRow,
  auditRows,
  detailApi,
  detailButtons,
  eventId,
  expectRowCount,
  LIST_API,
  listRequests,
  OTHER_ACTOR,
  openAuditLog,
  results,
  visibleRows,
} from "./support/audit";
import {
  catalogs,
  format,
  isMobile,
  LOCALES,
  trackBrowserErrors,
  type Locale,
} from "./support/i18n";
import { collectPageTexts, escapeRegExp, leftoversFor } from "./support/page-texts";
import {
  createSession,
  createUser,
  injectFault,
  newWorld,
  requestsOf,
  setAuditLogs,
  signInAs,
  STUB_API_URL,
  type Role,
} from "./support/stub";

/**
 * Admin › Audit log (S2.4) against the TEST-ONLY stub API, which mirrors the S2.3 contract. Every test
 * uses its own stub world (audit events and faults), so parallel desktop and mobile runs never
 * interfere. Not a backend integration test: the real API's behaviour is covered by S2.3's tests.
 */

async function panelNavigation(page: Page, locale: Locale) {
  const { navigation } = catalogs[locale];
  if (isMobile(page)) {
    await page.getByRole("button", { name: navigation.panels.openNavigation }).click();
  }
  return page.getByRole("navigation", {
    name: format(navigation.panels.navigationLabel, { panel: navigation.panels.admin }),
  });
}

const filterField = (page: Page, locale: Locale, name: keyof typeof catalogs.en.audit.filters) =>
  page.getByLabel(catalogs[locale].audit.filters[name], { exact: true });

async function applyFilters(page: Page, locale: Locale) {
  await page.getByRole("button", { name: catalogs[locale].audit.filters.apply }).click();
}

/** The visible events' times (the `datetime` attribute), in display order. */
async function rowTimes(page: Page) {
  return visibleRows(page)
    .locator("time")
    .evaluateAll((times) => times.map((time) => time.getAttribute("datetime")));
}

const iso = (n: number) => auditRow(n).occurredAt;

// ---- Access and navigation ---------------------------------------------------------------------

test.describe("access", () => {
  for (const locale of LOCALES) {
    test(`SuperAdmin sees the menu item and the page (${locale})`, async ({ page }) => {
      const errors = trackBrowserErrors(page);
      const { audit, navigation } = catalogs[locale];
      await openAuditLog(page, locale, auditRows(3));

      await expect(page.getByRole("heading", { level: 1 })).toHaveText(audit.page.title);
      await expect(page).toHaveTitle(new RegExp(`^${escapeRegExp(audit.page.metaTitle)} · `));
      await expect(page.locator('meta[name="robots"]')).toHaveAttribute("content", /noindex/);
      await expectRowCount(page, 3);

      const nav = await panelNavigation(page, locale);
      const link = nav.getByRole("link", { name: navigation.panels.audit });
      await expect(link).toHaveAttribute("href", AUDIT_PATH);
      await expect(link).toHaveAttribute("aria-current", "page");
      expect(errors).toEqual([]);
    });
  }

  test("AcademicAdmin sees no menu item", async ({ page }) => {
    await signInAs(page.context(), "AcademicAdmin", { language: "en" });
    await page.goto("/admin");
    const nav = await panelNavigation(page, "en");
    await expect(
      nav.getByRole("link", { name: catalogs.en.navigation.panels.dashboard }),
    ).toBeVisible();
    await expect(nav.getByRole("link", { name: catalogs.en.navigation.panels.audit })).toHaveCount(
      0,
    );
  });

  for (const locale of LOCALES) {
    test(`AcademicAdmin gets the localized 404 page and nothing is fetched (${locale})`, async ({
      page,
    }) => {
      const { common, audit } = catalogs[locale];
      const { user } = await signInAs(page.context(), "AcademicAdmin", { language: locale });

      await page.goto(AUDIT_PATH);

      await expect(page.getByRole("heading", { level: 1 })).toHaveText(common.notFound.title);
      await expect(page).not.toHaveTitle(new RegExp(escapeRegExp(audit.page.metaTitle)));
      await expect(page.getByText(audit.page.description)).toHaveCount(0);
      expect((await requestsOf(user.id)).some((entry) => entry.path.startsWith(LIST_API))).toBe(
        false,
      );
    });
  }

  for (const [role, home] of [
    ["Student", "/student"],
    ["Marketing", "/marketing"],
  ] as const) {
    test(`${role} is sent to their own panel`, async ({ page }) => {
      const { user } = await signInAs(page.context(), role, { language: "en" });
      await page.goto(AUDIT_PATH);
      await expect(page).toHaveURL(new RegExp(`${home}$`));
      expect((await requestsOf(user.id)).some((entry) => entry.path.startsWith(LIST_API))).toBe(
        false,
      );
    });
  }

  test("without a session the request is redirected to the login page", async ({ request }) => {
    const response = await request.get(AUDIT_PATH, {
      maxRedirects: 0,
      headers: { Cookie: "lp_locale=en" },
    });
    expect(response.status()).toBe(307);
    expect(response.headers()["location"]).toMatch(/^\/en\/login\?returnTo=%2Fadmin%2Faudit-logs/);
  });

  test("an API refusal (403) shows the error state, never data", async ({ page }) => {
    const world = newWorld();
    await injectFault(world, {
      method: "GET",
      path: LIST_API,
      action: "respond",
      status: 403,
      body: { status: 403, code: "auth.forbidden", title: "Forbidden", detail: "Forbidden" },
    });
    await openAuditLog(page, "en", auditRows(3), world);
    const alert = page
      .getByRole("alert")
      .filter({ hasText: catalogs.en.audit.states.loadErrorTitle });
    await expect(alert).toContainText("Forbidden");
    await expectRowCount(page, 0);
  });
});

// ---- The list ----------------------------------------------------------------------------------

test.describe("list", () => {
  for (const locale of LOCALES) {
    test(`all 20 action codes have their label (${locale})`, async ({ page }) => {
      const rows = ACTIONS.map((action, index) =>
        auditRow(index + 1, {
          action,
          outcome: index % 2 === 0 ? "Success" : "Failure",
        }),
      );
      await openAuditLog(page, locale, rows);
      const { audit, auth } = catalogs[locale];
      await expectRowCount(page, 20);

      const region = results(page, locale);
      for (const action of ACTIONS) {
        await expect(
          visibleRows(page)
            .filter({ hasText: actionLabel(locale, action) })
            .first(),
        ).toBeVisible();
      }
      // No raw code is shown in the list when a label exists.
      for (const action of ACTIONS) {
        await expect(region.getByText(action, { exact: true })).toHaveCount(0);
      }
      // The outcome badges (Bangla action labels may contain the same word, e.g. "ব্যর্থ").
      const badges = (text: string) =>
        visibleRows(page).locator("[data-slot='badge']").getByText(text, { exact: true });
      await expect(badges(audit.outcomes.Success)).toHaveCount(10);
      await expect(badges(audit.outcomes.Failure)).toHaveCount(10);
      await expect(visibleRows(page).first()).toContainText(auth.roles.SuperAdmin);
      await expect(visibleRows(page).first()).toContainText(audit.entityTypes.user);
      await expect(visibleRows(page).first()).toContainText(ACTOR);
      await expect(
        page.getByRole("button", { name: catalogs[locale].audit.paging.next }),
      ).toBeDisabled();
    });
  }

  test("unknown codes are shown as themselves, marked as English technical text", async ({
    page,
  }) => {
    await openAuditLog(page, "bn", [
      auditRow(1, {
        action: "billing.invoice_paid",
        outcome: "Partial",
        actorRole: "Auditor",
        entityType: "invoice",
        entityId: "inv-1",
      }),
    ]);
    for (const code of ["billing.invoice_paid", "Partial", "Auditor", "invoice"]) {
      const element = visibleRows(page).getByText(code, { exact: true }).first();
      await expect(element).toBeVisible();
      await expect(element).toHaveAttribute("translate", "no");
      await expect(element).toHaveAttribute("lang", "en");
    }
    // The Details button names the event by its code, too.
    await expect(detailButtons(page, "bn")).toHaveAttribute("aria-label", /billing\.invoice_paid/);
  });

  test("newest first; events without a user or item say so; times are UTC", async ({ page }) => {
    await openAuditLog(page, "en", [
      auditRow(1),
      auditRow(3, { actorUserId: null, actorRole: null, entityType: null, entityId: null }),
      auditRow(2),
    ]);
    await expect.poll(() => rowTimes(page)).toEqual([iso(3), iso(2), iso(1)]);
    const first = visibleRows(page).first();
    await expect(first).toContainText(catalogs.en.audit.list.noActor);
    await expect(first).toContainText(catalogs.en.audit.list.noEntity);
    // 2026-11-01 00:03:00 UTC, 24-hour clock, Western digits.
    await expect(first.locator("time")).toHaveText("Nov 1, 2026, 00:03:00 UTC");
  });

  test("Bangla times keep Western digits", async ({ page }) => {
    await openAuditLog(page, "bn", [auditRow(5)]);
    const time = visibleRows(page).first().locator("time");
    await expect(time).toHaveText(/2026.*00:05:00 UTC/);
    await expect(time).not.toHaveText(/[০-৯]/);
  });
});

// ---- Filters -----------------------------------------------------------------------------------

test.describe("filters", () => {
  const ROWS = [
    auditRow(1, { action: "auth.sign_in", outcome: "Success", actorUserId: ACTOR }),
    auditRow(2, {
      action: "auth.sign_in_failed",
      outcome: "Failure",
      actorUserId: null,
      actorRole: null,
    }),
    auditRow(3, {
      action: "identity.role_permissions_changed",
      actorUserId: OTHER_ACTOR,
      entityType: "role",
      entityId: "00000000-0000-7000-8000-000000000002",
    }),
    auditRow(4, {
      action: "auth.sign_in",
      outcome: "Failure",
      occurredAt: "2026-11-03T12:00:00.000Z",
      entityId: OTHER_ACTOR,
    }),
    auditRow(5, { action: "auth.sign_out", occurredAt: "2026-11-05T23:59:59.500Z" }),
  ];

  for (const locale of LOCALES) {
    test(`every filter selects exactly the matching events and sends the API's query (${locale})`, async ({
      page,
    }) => {
      const { user } = await openAuditLog(page, locale, ROWS);
      await expectRowCount(page, 5);

      const expectTimes = async (numbers: string[]) =>
        expect.poll(() => rowTimes(page)).toEqual(numbers);

      await filterField(page, locale, "action").selectOption("auth.sign_in");
      await applyFilters(page, locale);
      await expectTimes([ROWS[3]!.occurredAt, iso(1)]);

      await filterField(page, locale, "outcome").selectOption("Failure");
      await applyFilters(page, locale);
      await expectTimes([ROWS[3]!.occurredAt]);

      await page.getByRole("button", { name: catalogs[locale].audit.filters.clear }).click();
      await expectRowCount(page, 5);

      await filterField(page, locale, "actor").fill(OTHER_ACTOR.toUpperCase());
      await applyFilters(page, locale);
      await expectTimes([iso(3)]);
      await filterField(page, locale, "actor").fill("");

      await filterField(page, locale, "entityType").selectOption("user");
      await filterField(page, locale, "entityId").fill(OTHER_ACTOR);
      await applyFilters(page, locale);
      await expectTimes([ROWS[3]!.occurredAt]);

      await filterField(page, locale, "entityType").selectOption("role");
      await filterField(page, locale, "entityId").fill("");
      await applyFilters(page, locale);
      await expectTimes([iso(3)]);
      await filterField(page, locale, "entityType").selectOption("");

      // Whole UTC days, inclusive: 2026-11-03 to 2026-11-05 holds events 4 and 5 (23:59:59.5).
      await filterField(page, locale, "from").fill("2026-11-03");
      await filterField(page, locale, "to").fill("2026-11-05");
      await applyFilters(page, locale);
      await expectTimes([ROWS[4]!.occurredAt, ROWS[3]!.occurredAt]);

      const last = (await listRequests(user.id)).at(-1)!;
      expect(Object.fromEntries(last)).toEqual({
        from: "2026-11-03T00:00:00.000Z",
        to: "2026-11-05T23:59:59.9999999Z",
        pageSize: "20",
      });

      // Combined: action + outcome + actor + date (AND).
      await filterField(page, locale, "action").selectOption("auth.sign_in");
      await filterField(page, locale, "outcome").selectOption("Failure");
      await filterField(page, locale, "actor").fill(ACTOR);
      await applyFilters(page, locale);
      await expectTimes([ROWS[3]!.occurredAt]);
      expect(Object.fromEntries((await listRequests(user.id)).at(-1)!)).toEqual({
        action: "auth.sign_in",
        outcome: "Failure",
        actorUserId: ACTOR,
        from: "2026-11-03T00:00:00.000Z",
        to: "2026-11-05T23:59:59.9999999Z",
        pageSize: "20",
      });
    });
  }

  test("invalid filters show messages and send nothing", async ({ page }) => {
    const { user } = await openAuditLog(page, "en", ROWS);
    await expectRowCount(page, 5);
    const before = (await listRequests(user.id)).length;
    const { validation } = catalogs.en.audit;

    await filterField(page, "en", "actor").fill("not-a-user-id");
    await filterField(page, "en", "entityId").fill("u1");
    await filterField(page, "en", "from").fill("2026-11-05");
    await filterField(page, "en", "to").fill("2026-11-04");
    await applyFilters(page, "en");

    await expect(filterField(page, "en", "actor")).toHaveAttribute("aria-invalid", "true");
    await expect(filterField(page, "en", "actor")).toHaveAccessibleDescription(
      new RegExp(escapeRegExp(validation.actorInvalid)),
    );
    await expect(page.getByText(validation.entityIdNeedsType)).toBeVisible();
    await expect(page.getByText(validation.toBeforeFrom)).toBeVisible();
    expect((await listRequests(user.id)).length).toBe(before);

    // The nil id is refused like the API does.
    await filterField(page, "en", "actor").fill("00000000-0000-0000-0000-000000000000");
    await applyFilters(page, "en");
    await expect(page.getByText(validation.actorInvalid)).toBeVisible();
    expect((await listRequests(user.id)).length).toBe(before);
  });

  for (const locale of LOCALES) {
    test(`a date typed only partly is reported as invalid, not ignored (${locale})`, async ({
      page,
    }) => {
      // Touch date pickers only ever produce complete dates; a partly typed date (badInput) exists
      // only in the keyboard-editable desktop control.
      test.skip(isMobile(page), "Touch date pickers cannot hold a partly entered date.");
      const { user } = await openAuditLog(page, locale, ROWS);
      await expectRowCount(page, 5);
      const before = (await listRequests(user.id)).length;
      const { validation } = catalogs[locale].audit;

      for (const name of ["from", "to"] as const) {
        const field = filterField(page, locale, name);
        await field.click();
        await page.keyboard.type("11"); // a month only: the browser cannot read it
        expect(await field.evaluate((input: HTMLInputElement) => input.validity.badInput)).toBe(
          true,
        );
        expect(await field.inputValue()).toBe(""); // what would have meant "no filter"
      }
      await applyFilters(page, locale);

      for (const name of ["from", "to"] as const) {
        const field = filterField(page, locale, name);
        await expect(field).toHaveAttribute("aria-invalid", "true");
        await expect(field).toHaveAccessibleDescription(
          new RegExp(escapeRegExp(validation.dateInvalid)),
        );
      }
      await expect(filterField(page, locale, "from")).toBeFocused();
      await expectRowCount(page, 5);
      expect((await listRequests(user.id)).length).toBe(before);

      // A complete date clears it and applies.
      await filterField(page, locale, "from").fill("2026-11-03");
      await filterField(page, locale, "to").fill("2026-11-05");
      await applyFilters(page, locale);
      await expect.poll(() => rowTimes(page)).toEqual([ROWS[4]!.occurredAt, ROWS[3]!.occurredAt]);
      await expect(filterField(page, locale, "from")).not.toHaveAttribute("aria-invalid", "true");
    });
  }

  test("no match shows the filtered empty state; clearing shows everything again", async ({
    page,
  }) => {
    await openAuditLog(page, "en", ROWS);
    await expectRowCount(page, 5);
    await filterField(page, "en", "action").selectOption("identity.invitation_created");
    await applyFilters(page, "en");
    const { states, filters } = catalogs.en.audit;
    await expect(page.getByRole("heading", { name: states.emptyFilteredTitle })).toBeVisible();
    await results(page, "en").getByRole("button", { name: filters.clear }).click();
    await expectRowCount(page, 5);
    await expect(filterField(page, "en", "action")).toHaveValue("");
  });
});

// ---- Cursor paging -----------------------------------------------------------------------------

test.describe("paging", () => {
  test("next and previous follow the API's cursor; focus and summary follow the page", async ({
    page,
  }) => {
    const rows = auditRows(45);
    const { user } = await openAuditLog(page, "en", rows);
    const { paging, list } = catalogs.en.audit;
    const next = page.getByRole("button", { name: paging.next });
    const previous = page.getByRole("button", { name: paging.previous });

    await expectRowCount(page, 20);
    await expect(previous).toBeDisabled();
    expect((await rowTimes(page))[0]).toBe(iso(45));
    await expect(page.getByRole("status").filter({ hasText: "20 events on page 1" })).toBeVisible();

    await next.click();
    await expect(page.getByRole("heading", { name: list.heading })).toBeFocused();
    await expect.poll(async () => (await rowTimes(page))[0]).toBe(iso(25));
    await expectRowCount(page, 20);
    await expect(page.getByText("Page 2", { exact: true })).toBeVisible();

    await next.click();
    await expect.poll(async () => (await rowTimes(page))[0]).toBe(iso(5));
    await expectRowCount(page, 5);
    await expect(next).toBeDisabled();
    await expect(page.getByRole("status").filter({ hasText: "5 events on page 3" })).toBeVisible();

    await previous.click();
    await expect.poll(async () => (await rowTimes(page))[0]).toBe(iso(25));

    // The second page's cursor was sent unchanged, with the same filters and size.
    const requests = await listRequests(user.id);
    expect(requests[0]!.get("cursor")).toBeNull();
    expect(requests[1]!.get("cursor")).toMatch(/\S/);
    expect(requests.every((query) => query.get("pageSize") === "20")).toBe(true);
    const seen = new Set<string>();
    for (const query of requests) seen.add(query.get("cursor") ?? "");
    expect(seen.size).toBe(3); // first page, page 2 and page 3 (going back reused the cache or cursor)
  });

  test("changing the page size starts again at page 1 with the new size", async ({ page }) => {
    const { user } = await openAuditLog(page, "en", auditRows(45));
    await page.getByRole("button", { name: catalogs.en.audit.paging.next }).click();
    await expect.poll(async () => (await rowTimes(page))[0]).toBe(iso(25));

    await page.getByLabel(catalogs.en.audit.paging.pageSize).selectOption("50");
    await expectRowCount(page, 45);
    await expect(page.getByRole("button", { name: catalogs.en.audit.paging.next })).toBeDisabled();
    const last = (await listRequests(user.id)).at(-1)!;
    expect(last.get("pageSize")).toBe("50");
    expect(last.get("cursor")).toBeNull();
  });

  test("applying filters starts again at page 1", async ({ page }) => {
    const { user } = await openAuditLog(page, "en", auditRows(45));
    await page.getByRole("button", { name: catalogs.en.audit.paging.next }).click();
    await expect.poll(async () => (await rowTimes(page))[0]).toBe(iso(25));
    await filterField(page, "en", "outcome").selectOption("Success");
    await applyFilters(page, "en");
    await expect.poll(async () => (await rowTimes(page))[0]).toBe(iso(45));
    const last = (await listRequests(user.id)).at(-1)!;
    expect(last.get("cursor")).toBeNull();
    expect(last.get("outcome")).toBe("Success");
  });

  for (const locale of LOCALES) {
    test(`a refused cursor offers the first page (${locale})`, async ({ page }) => {
      const world = newWorld();
      await openAuditLog(page, locale, auditRows(45), world);
      await expectRowCount(page, 20);
      await injectFault(world, {
        method: "GET",
        path: LIST_API,
        action: "respond",
        status: 400,
        code: "audit.cursor_invalid",
      });
      const { states, paging } = catalogs[locale].audit;
      await page.getByRole("button", { name: paging.next }).click();

      const alert = page.getByRole("alert").filter({ hasText: states.cursorInvalidTitle });
      await expect(alert).toContainText(states.cursorInvalidDescription);
      await expectRowCount(page, 0);
      await alert.getByRole("button", { name: states.firstPage }).click();
      await expect.poll(async () => (await rowTimes(page))[0]).toBe(iso(45));
    });
  }
});

// ---- Detail ------------------------------------------------------------------------------------

test.describe("detail", () => {
  const DETAILED = auditRow(7, {
    action: "identity.user_status_changed",
    actorRole: "SuperAdmin",
    entityType: "user",
    entityId: OTHER_ACTOR,
    ipAddress: "198.51.100.23",
    userAgent: "Mozilla/5.0 (Test) DetailBrowser/2.0",
    correlationId: "corr-detail-7",
    changes: { status: { from: "Active", to: "Blocked" }, contact: "a***@example.com" },
    metadata: { revokedSessions: 2, note: "[REDACTED]" },
  });

  for (const locale of LOCALES) {
    test(`shows every approved field and closes back to its button (${locale})`, async ({
      page,
    }) => {
      const { user } = await openAuditLog(page, locale, [
        DETAILED,
        auditRow(8, { ipAddress: null, userAgent: null, correlationId: null, metadata: null }),
      ]);
      const { detail } = catalogs[locale].audit;
      const button = detailButtons(page, locale).nth(1); // newest first: event 8, then event 7
      await button.click();

      const dialog = page.getByRole("dialog", { name: detail.title });
      await expect(dialog).toBeVisible();
      const body = dialog.getByTestId("audit-detail");
      await expect(body).toContainText(actionLabel(locale, DETAILED.action));
      for (const value of [
        DETAILED.action,
        DETAILED.id,
        ACTOR,
        OTHER_ACTOR,
        "198.51.100.23",
        "Mozilla/5.0 (Test) DetailBrowser/2.0",
        "corr-detail-7",
        '"to": "Blocked"',
        "a***@example.com",
        '"revokedSessions": 2',
        "[REDACTED]",
      ]) {
        await expect(body).toContainText(value);
      }
      await expect(body.locator("time")).toHaveAttribute("datetime", DETAILED.occurredAt);
      for (const label of Object.values(detail.fields)) {
        await expect(body.getByText(label, { exact: true })).toBeVisible();
      }
      expect(
        (await requestsOf(user.id)).filter((e) => e.path === detailApi(DETAILED.id)).length,
      ).toBe(1);

      await dialog.getByRole("button", { name: catalogs[locale].common.actions.close }).click();
      await expect(dialog).toHaveCount(0);
      await expect(button).toBeFocused();

      // Escape closes too; missing values say "Not recorded".
      await detailButtons(page, locale).first().click();
      await expect(dialog.getByTestId("audit-detail")).toContainText(detail.notRecorded);
      await page.keyboard.press("Escape");
      await expect(dialog).toHaveCount(0);
      await expect(detailButtons(page, locale).first()).toBeFocused();
    });
  }

  test("an event that no longer exists shows 'not found'", async ({ page }) => {
    const world = newWorld();
    await openAuditLog(page, "en", [auditRow(1)], world);
    await expectRowCount(page, 1);
    await setAuditLogs(world, []); // gone between the list and the details (test only)
    await detailButtons(page, "en").first().click();
    const { detail } = catalogs.en.audit;
    await expect(page.getByRole("dialog").getByRole("alert")).toContainText(detail.notFoundTitle);
  });

  test("a failed detail read offers a retry that loads it", async ({ page }) => {
    const world = newWorld();
    await injectFault(world, {
      method: "GET",
      path: detailApi(eventId(1)),
      action: "respond",
      status: 500,
      times: 3,
    });
    await openAuditLog(page, "en", [auditRow(1)], world);
    await detailButtons(page, "en").first().click();
    const dialog = page.getByRole("dialog");
    const alert = dialog.getByRole("alert");
    await expect(alert).toContainText(catalogs.en.audit.detail.errorTitle, { timeout: 15_000 });
    await expect(alert).toContainText(catalogs.en.common.apiErrors.server_error);
    await alert.getByRole("button", { name: catalogs.en.common.actions.tryAgain }).click();
    await expect(dialog.getByTestId("audit-detail")).toContainText(eventId(1));
  });

  test("a malformed detail answer fails safely and is not retried", async ({ page }) => {
    const world = newWorld();
    await injectFault(world, {
      method: "GET",
      path: detailApi(eventId(1)),
      action: "respond",
      status: 200,
      body: { id: eventId(1), action: 5 },
    });
    const { user } = await openAuditLog(page, "en", [auditRow(1)], world);
    await detailButtons(page, "en").first().click();
    await expect(page.getByRole("dialog").getByRole("alert")).toContainText(
      catalogs.en.common.apiErrors.client_invalid_response,
    );
    expect((await requestsOf(user.id)).filter((e) => e.path === detailApi(eventId(1))).length).toBe(
      1,
    );
  });
});

// ---- Loading, error and empty states -----------------------------------------------------------

test.describe("loading, error and empty states", () => {
  test("while loading, an announced skeleton is shown", async ({ page }) => {
    const world = newWorld();
    await injectFault(world, { method: "GET", path: LIST_API, action: "delay", delayMs: 2_500 });
    await openAuditLog(page, "en", auditRows(2), world);
    const loading = page.getByRole("status").filter({ hasText: catalogs.en.audit.states.loading });
    await expect(loading).toBeVisible();
    await expectRowCount(page, 2);
    await expect(loading).toHaveCount(0);
  });

  for (const locale of LOCALES) {
    test(`no events shows the empty state (${locale})`, async ({ page }) => {
      await openAuditLog(page, locale, []);
      await expect(
        page.getByRole("heading", { name: catalogs[locale].audit.states.emptyTitle }),
      ).toBeVisible();
      await expect(
        page.getByRole("navigation", { name: catalogs[locale].audit.paging.label }),
      ).toHaveCount(0);
    });
  }

  test("a server error shows the error state; retry loads the list", async ({ page }) => {
    const world = newWorld();
    await injectFault(world, {
      method: "GET",
      path: LIST_API,
      action: "respond",
      status: 500,
      times: 3,
    });
    await openAuditLog(page, "en", auditRows(2), world);
    const { audit, common } = catalogs.en;
    const alert = page.getByRole("alert").filter({ hasText: audit.states.loadErrorTitle });
    await expect(alert).toBeVisible({ timeout: 15_000 });
    await expect(alert).toContainText(common.apiErrors.server_error);
    await alert.getByRole("button", { name: common.actions.tryAgain }).click();
    await expectRowCount(page, 2);
  });

  test("a network failure shows the network message (bn)", async ({ page }) => {
    const world = newWorld();
    await injectFault(world, { method: "GET", path: LIST_API, action: "drop", times: 20 });
    await openAuditLog(page, "bn", auditRows(2), world);
    const { audit, common } = catalogs.bn;
    const alert = page.getByRole("alert").filter({ hasText: audit.states.loadErrorTitle });
    await expect(alert).toBeVisible({ timeout: 15_000 });
    await expect(alert).toContainText(common.apiErrors.client_network_error);
    await expectRowCount(page, 0);
  });

  for (const [name, fault] of [
    ["a non-JSON answer", { action: "invalid" }],
    [
      "items of the wrong shape",
      { action: "respond", status: 200, body: { items: [{ id: 1 }], pageSize: 20 } },
    ],
    [
      "a page larger than requested",
      {
        action: "respond",
        status: 200,
        body: {
          items: auditRows(21).map(({ id, occurredAt, action, outcome }) => ({
            id,
            occurredAt,
            action,
            outcome,
          })),
          nextCursor: null,
          pageSize: 20,
        },
      },
    ],
    [
      "another page size",
      { action: "respond", status: 200, body: { items: [], nextCursor: null, pageSize: 50 } },
    ],
  ] as const) {
    test(`${name} fails safely: invalid-response error, no events, not retried`, async ({
      page,
    }) => {
      const errors = trackBrowserErrors(page, { allowFailedResources: true });
      const world = newWorld();
      await injectFault(world, { method: "GET", path: LIST_API, ...fault } as Parameters<
        typeof injectFault
      >[1]);
      const { user } = await openAuditLog(page, "en", auditRows(2), world);
      const alert = page
        .getByRole("alert")
        .filter({ hasText: catalogs.en.audit.states.loadErrorTitle });
      await expect(alert).toContainText(catalogs.en.common.apiErrors.client_invalid_response);
      await expectRowCount(page, 0);
      expect((await listRequests(user.id)).length).toBe(1);
      expect(errors).toEqual([]);
    });
  }
});

// ---- Localization, requests, layout ------------------------------------------------------------

test.describe("quality", () => {
  for (const locale of LOCALES) {
    test(`no text of the other language is left on the page or in the details (${locale})`, async ({
      page,
    }) => {
      await openAuditLog(page, locale, [
        ...ACTIONS.map((action, index) => auditRow(index + 1, { action })),
        auditRow(30, { actorUserId: null, actorRole: null, entityType: "role" }),
      ]);
      await expectRowCount(page, 20);
      expect(leftoversFor(locale, AUDIT_PATH, await collectPageTexts(page, locale))).toEqual([]);
      await detailButtons(page, locale).first().click();
      await expect(page.getByRole("dialog").getByTestId("audit-detail")).toBeVisible();
      expect(leftoversFor(locale, AUDIT_PATH, await collectPageTexts(page, locale))).toEqual([]);
    });
  }

  test("the page reads the list once and no details until asked", async ({ page }) => {
    const { user } = await openAuditLog(page, "en", auditRows(3));
    await expectRowCount(page, 3);
    const log = await requestsOf(user.id);
    expect(log.filter((e) => e.path === LIST_API && e.source === "browser").length).toBe(1);
    expect(log.some((e) => e.path.startsWith(`${LIST_API}/`))).toBe(false);
    // Read-only: only GETs, never a state-changing request.
    expect(log.every((e) => e.method === "GET" || e.path.startsWith("/api/v1/auth/"))).toBe(true);
  });

  for (const width of [360, 390, 768, 1024, 1280]) {
    for (const locale of LOCALES) {
      test(`layout at ${width} px (${locale}): no horizontal scrolling or clipped text`, async ({
        page,
      }) => {
        await page.setViewportSize({ width, height: 900 });
        await openAuditLog(page, locale, [
          auditRow(1, {
            action: "identity.superadmin_bootstrap_refused",
            entityId: "a-very-long-entity-identifier-0123456789-abcdefghijklmnopqrstuvwxyz",
          }),
          ...auditRows(4).slice(1),
        ]);
        await expectRowCount(page, 4);
        // A validation message too, so the crowded form is checked.
        await filterField(page, locale, "actor").fill("x");
        await applyFilters(page, locale);
        await expect(filterField(page, locale, "actor")).toHaveAttribute("aria-invalid", "true");

        const report = await page.evaluate(() => {
          const main = document.querySelector("main")!;
          const viewport = document.documentElement.clientWidth;
          const outside: string[] = [];
          for (const element of main.querySelectorAll(
            "button, label, p, td, th, dt, dd, input, select, code, time",
          )) {
            const rect = element.getBoundingClientRect();
            if (rect.width === 0 || element.closest(".sr-only")) continue;
            if (rect.left < -0.5 || rect.right > viewport + 0.5)
              outside.push(`${element.tagName}:${element.textContent?.trim().slice(0, 25) ?? ""}`);
          }
          return {
            overflow: document.documentElement.scrollWidth - document.documentElement.clientWidth,
            outside,
          };
        });
        expect(report).toEqual({ overflow: 0, outside: [] });

        await detailButtons(page, locale).first().click();
        const dialog = page.getByRole("dialog");
        await expect(dialog.getByTestId("audit-detail")).toBeVisible();
        // Measured once the slide-in animation has finished.
        await dialog.evaluate((element) =>
          Promise.all(
            element.getAnimations({ subtree: true }).map((animation) => animation.finished),
          ),
        );
        const sheet = await dialog.evaluate((element) => ({
          sideways: element.scrollWidth - element.clientWidth,
          right: element.getBoundingClientRect().right,
          viewport: document.documentElement.clientWidth,
        }));
        expect(sheet.sideways).toBeLessThanOrEqual(0);
        expect(sheet.right).toBeLessThanOrEqual(sheet.viewport + 0.5);
      });
    }
  }
});

// ---- The stub's audit endpoints mirror the S2.3 contract (used by the tests above) -------------

test.describe("stub contract: audit endpoints", () => {
  test("authorization, validation, ordering, cursor binding and 404", async () => {
    const world = newWorld();
    await setAuditLogs(world, auditRows(3));
    const api = await playwrightRequest.newContext();
    const as = async (role: Role) => {
      const user = await createUser({ role, preferredLanguage: "en", world });
      return `lp_at=${(await createSession(user.id)).accessToken}`;
    };
    const get = (path: string, cookie?: string) =>
      api.get(`${STUB_API_URL}${path}`, { headers: cookie ? { Cookie: cookie } : {} });

    expect((await get(LIST_API)).status()).toBe(401);
    for (const role of ["AcademicAdmin", "Marketing", "Student"] as const) {
      expect((await get(LIST_API, await as(role))).status()).toBe(403);
    }
    const admin = await as("SuperAdmin");
    for (const query of [
      "pageSize=0",
      "pageSize=101",
      "outcome=success",
      "entityId=1",
      "from=2026-11-02T00:00:00%2B06:00",
    ]) {
      expect((await get(`${LIST_API}?${query}`, admin)).status(), query).toBe(400);
    }
    const first = await (await get(`${LIST_API}?pageSize=2`, admin)).json();
    expect(first.items.map((item: { id: string }) => item.id)).toEqual([eventId(3), eventId(2)]);
    expect(Object.keys(first.items[0]).sort()).toEqual([
      "action",
      "actorRole",
      "actorUserId",
      "entityId",
      "entityType",
      "id",
      "occurredAt",
      "outcome",
    ]);
    const cursor = encodeURIComponent(first.nextCursor);
    const second = await (await get(`${LIST_API}?pageSize=2&cursor=${cursor}`, admin)).json();
    expect(second.items.map((item: { id: string }) => item.id)).toEqual([eventId(1)]);
    expect(second.nextCursor).toBeNull();
    const refused = await get(`${LIST_API}?pageSize=2&outcome=Success&cursor=${cursor}`, admin);
    expect([refused.status(), (await refused.json()).code]).toEqual([400, "audit.cursor_invalid"]);
    expect((await get(detailApi(eventId(9)), admin)).status()).toBe(404);
    expect(Object.keys(await (await get(detailApi(eventId(1)), admin)).json())).toHaveLength(13);
    await api.dispose();
  });
});
