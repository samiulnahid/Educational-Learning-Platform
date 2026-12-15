import { expect, type Page } from "@playwright/test";

import { catalogs, type Locale } from "./i18n";
import { newWorld, requestsOf, signInAs, type Role } from "./stub";

/**
 * Shared helpers for the Admin › Roles & Permissions specs (S2.2), against the TEST-ONLY stub API.
 * Every test uses its own stub world, so parallel runs never share role mappings or faults.
 */

export const ROLES_PATH = "/admin/roles";

/** The catalog as the API defines it (code, group, delegable), in catalog order. Test data. */
/** code, group, delegable at all, the roles it may be granted to (per-role delegation policy, OB-59). */
export const CATALOG = [
  ["users.read", "users", true, ["AcademicAdmin"]],
  ["users.invite", "users", false, []],
  ["users.manage-status", "users", true, ["AcademicAdmin"]],
  ["roles.manage", "roles", false, []],
  ["sessions.manage", "sessions", false, []],
  ["audit.read", "audit", false, []],
  ["marketing.manage", "marketing", true, ["Marketing"]],
  ["settings.manage", "settings", false, []],
  ["academic.manage", "academic", true, ["AcademicAdmin"]],
  ["academic.publish", "academic", true, ["AcademicAdmin"]],
  ["users.manage-class-access", "users", false, []], // S4.1b: SuperAdmin only
  ["content.author", "content", true, ["AcademicAdmin"]], // C0: AcademicAdmin only (OB-59)
  ["content.review", "content", true, ["AcademicAdmin"]],
  ["content.withdraw", "content", true, ["AcademicAdmin"]],
  ["content.preview", "content", true, ["AcademicAdmin"]], // C.2
  ["quiz.manage", "quiz", true, ["AcademicAdmin"]], // L5
  ["exam.manage", "exam", true, ["AcademicAdmin"]], // L6.1
  ["exam.grade", "exam", true, ["AcademicAdmin"]],
] as const;

/** Whether SuperAdmin may grant `code` to `role` (OB-59). */
export function grantable(code: string, role: "AcademicAdmin" | "Marketing"): boolean {
  const entry = CATALOG.find(([candidate]) => candidate === code);
  return entry !== undefined && (entry[3] as readonly string[]).includes(role);
}

export const GROUPS = [
  "users",
  "roles",
  "sessions",
  "audit",
  "marketing",
  "settings",
  "academic",
  "content",
  "quiz",
  "exam",
] as const;
export const NOT_EFFECTIVE_YET = [
  "users.read",
  "users.manage-status",
  "marketing.manage",
  "exam.grade", // L6.1: no endpoint until L6.3
];

/**
 * The catalog as the page shows it: group by group (in `GROUPS` order), catalog order inside each
 * group. Since S4.1b a group is not contiguous in the catalog (`users.manage-class-access` is the
 * last entry but belongs to `users`).
 */
export const CATALOG_IN_PAGE_ORDER = GROUPS.flatMap((group) =>
  CATALOG.filter(([, entryGroup]) => entryGroup === group),
);

export const ROLE_IDS: Record<Role, string> = {
  SuperAdmin: "00000000-0000-7000-8000-000000000001",
  AcademicAdmin: "00000000-0000-7000-8000-000000000002",
  Marketing: "00000000-0000-7000-8000-000000000003",
  Student: "00000000-0000-7000-8000-000000000004",
};

/** `PUT /api/v1/roles/{id}/permissions` of a role. */
export const putPath = (role: Role) => `/api/v1/roles/${ROLE_IDS[role]}/permissions`;

const key = (code: string) => code.replace(/[^A-Za-z0-9]/g, "_");

export const label = (locale: Locale, code: string) =>
  (catalogs[locale].roles.permissions as Record<string, { label: string }>)[key(code)]!.label;

export const roleLabel = (locale: Locale, role: Role) => catalogs[locale].auth.roles[role];

/** Signs in a SuperAdmin of `world` (a new one by default) and opens the page. */
export async function openAsSuperAdmin(page: Page, locale: Locale, world = newWorld()) {
  const signedIn = await signInAs(page.context(), "SuperAdmin", { language: locale, world });
  await page.goto(ROLES_PATH);
  return { ...signedIn, world };
}

export const card = (page: Page, locale: Locale, role: Role) =>
  page.getByRole("region", { name: roleLabel(locale, role), exact: true });

export async function expectCardsLoaded(page: Page, locale: Locale) {
  for (const role of ["SuperAdmin", "AcademicAdmin", "Marketing", "Student"] as const) {
    await expect(card(page, locale, role)).toBeVisible();
  }
}

/** How many requests the user's browser sent to `method path` (the stub's request log). */
export const browserRequests = async (userId: string, method: string, path: string) =>
  (await requestsOf(userId)).filter(
    (entry) => entry.method === method && entry.path === path && entry.source === "browser",
  ).length;
