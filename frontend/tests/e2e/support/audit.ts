import { expect, type Page } from "@playwright/test";

import { catalogs, type Locale } from "./i18n";
import { newWorld, requestsOf, setAuditLogs, signInAs, type StubAuditLog } from "./stub";

/**
 * Shared helpers for the Admin › Audit log specs (S2.4), against the TEST-ONLY stub API. Every test
 * uses its own stub world (audit events and faults), so parallel runs never share data.
 */

export const AUDIT_PATH = "/admin/audit-logs";
export const LIST_API = "/api/v1/audit-logs";
export const detailApi = (id: string) => `${LIST_API}/${id}`;

/** The 20 action codes of PROJECT_STATUS.md (S2.3), sorted. Test data. */
export const ACTIONS = [
  "auth.lockout",
  "auth.other_sessions_revoked",
  "auth.password_changed",
  "auth.password_reset_completed",
  "auth.password_reset_failed",
  "auth.password_reset_requested",
  "auth.refresh_token_reused",
  "auth.session_revoked",
  "auth.sign_in",
  "auth.sign_in_failed",
  "auth.sign_out",
  "identity.invitation_accept_failed",
  "identity.invitation_accepted",
  "identity.invitation_created",
  "identity.invitation_resent",
  "identity.role_permissions_changed",
  "identity.superadmin_bootstrap_refused",
  "identity.superadmin_bootstrapped",
  "identity.user_sessions_revoked",
  "identity.user_status_changed",
] as const;

export const ACTOR = "0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";
export const OTHER_ACTOR = "0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5c";

const key = (code: string) => code.replace(/[^A-Za-z0-9]/g, "_");

export const actionLabel = (locale: Locale, code: string) =>
  (catalogs[locale].audit.actions as Record<string, string>)[key(code)]!;

/** A deterministic event id: `00000000-0000-7000-8000-<n, 12 digits>`. */
export const eventId = (n: number) => `00000000-0000-7000-8000-${String(n).padStart(12, "0")}`;

/** An event `minutes` after 2026-11-01T00:00:00Z with sensible defaults. */
export function auditRow(n: number, overrides: Partial<StubAuditLog> = {}): StubAuditLog {
  return {
    id: eventId(n),
    occurredAt: new Date(Date.UTC(2026, 10, 1, 0, n)).toISOString(),
    action: "auth.sign_in",
    outcome: "Success",
    actorUserId: ACTOR,
    actorRole: "SuperAdmin",
    entityType: "user",
    entityId: ACTOR,
    ipAddress: "203.0.113.10",
    userAgent: "StubBrowser/1.0",
    correlationId: `corr-${n}`,
    changes: null,
    metadata: { sessionId: `s-${n}` },
    ...overrides,
  };
}

/** `count` events, the newest last-numbered (n = 1 … count). */
export const auditRows = (count: number, overrides: Partial<StubAuditLog> = {}) =>
  Array.from({ length: count }, (_, index) => auditRow(index + 1, overrides));

/** Signs in a SuperAdmin of a new world holding `rows` and opens the page. */
export async function openAuditLog(
  page: Page,
  locale: Locale,
  rows: StubAuditLog[] = [],
  world = newWorld(),
) {
  await setAuditLogs(world, rows);
  const signedIn = await signInAs(page.context(), "SuperAdmin", { language: locale, world });
  await page.goto(AUDIT_PATH);
  return { ...signedIn, world };
}

/** The visible events (table rows from 768 px, cards below). */
export const visibleRows = (page: Page) =>
  page.locator("[data-testid='audit-row']:visible, [data-testid='audit-card']:visible");

export async function expectRowCount(page: Page, count: number) {
  await expect(visibleRows(page)).toHaveCount(count);
}

/** The "Details" buttons of the visible events, in order. */
export const detailButtons = (page: Page, locale: Locale) =>
  page.getByRole("button", { name: new RegExp(`^${catalogs[locale].audit.list.viewDetails}: `) });

/** The browser's list requests of a user, with their query strings, oldest first. */
export async function listRequests(userId: string) {
  return (await requestsOf(userId))
    .filter(
      (entry) => entry.method === "GET" && entry.path === LIST_API && entry.source === "browser",
    )
    .map((entry) => new URLSearchParams(entry.query));
}

export const results = (page: Page, locale: Locale) =>
  page.getByRole("region", { name: catalogs[locale].audit.list.heading });
