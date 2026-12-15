import type { PermissionResponse, RoleResponse } from "@/features/roles/api";
import { isDelegableTo } from "@/features/roles/schemas";

/**
 * Pure helpers for editing a role's permission set (S2.2). The API stays the authority: it accepts
 * only catalog codes delegable to the role (per-role delegation policy, OB-59) and rejects
 * everything else.
 */

/**
 * Delegable permissions that grant nothing visible yet (owner decision D2): only SuperAdmin sees
 * accounts until the scope rules arrive (S3/S4) and no marketing endpoint exists before S3. The
 * academic permissions are effective since L1.3 (Admin › Academic structure). `exam.grade` (L6.1) has no endpoint
 * until manual grading (L6.3).
 */
export const NOT_EFFECTIVE_YET: readonly string[] = [
  "users.read",
  "users.manage-status",
  "marketing.manage",
  "exam.grade",
];

export function isNotEffectiveYet(code: string): boolean {
  return NOT_EFFECTIVE_YET.includes(code);
}

/**
 * The request body's permission list: the selected codes that are catalog entries delegable to the
 * role, once each, in catalog order. Unknown, SuperAdmin-only and other roles' codes are left out.
 */
export function buildPermissionSet(
  selected: Iterable<string>,
  catalog: readonly PermissionResponse[],
  roleName: string,
): string[] {
  const chosen = new Set(selected);
  return catalog
    .filter((permission) => isDelegableTo(permission, roleName) && chosen.has(permission.code))
    .map((permission) => permission.code);
}

/** Whether the selection differs from the stored set (order and duplicates do not matter). */
export function hasChanges(stored: Iterable<string>, selected: Iterable<string>): boolean {
  const before = new Set(stored);
  const after = new Set(selected);
  if (before.size !== after.size) return true;
  for (const code of before) {
    if (!after.has(code)) return true;
  }
  return false;
}

/** How many permissions a save would add and remove (the summary beside Save, decision P7). */
export function changeCounts(
  stored: Iterable<string>,
  selected: Iterable<string>,
): { added: number; removed: number } {
  const before = new Set(stored);
  const after = new Set(selected);
  return {
    added: [...after].filter((code) => !before.has(code)).length,
    removed: [...before].filter((code) => !after.has(code)).length,
  };
}

/** How a role card shows its permissions: all held and fixed, or the role's own set. */
export type RoleKind = "superAdmin" | "editable";

/**
 * How a role is shown (decisions D6, P5), from the API's data: SuperAdmin by its stable name; the
 * others by the API's `isEditable`. A role that is neither (Student) shows no permission list.
 */
export function roleKindOf(role: Pick<RoleResponse, "name" | "isEditable">): RoleKind | "none" {
  if (role.name === "SuperAdmin") return "superAdmin";
  return role.isEditable ? "editable" : "none";
}

export type PermissionGroup = {
  /** Stable group identifier, e.g. `users`; the interface translates it. */
  group: string;
  permissions: PermissionResponse[];
};

/** The catalog grouped by `group`: groups in order of first appearance, entries in catalog order. */
export function groupPermissions(catalog: readonly PermissionResponse[]): PermissionGroup[] {
  const groups = new Map<string, PermissionResponse[]>();
  for (const permission of catalog) {
    const entries = groups.get(permission.group);
    if (entries) entries.push(permission);
    else groups.set(permission.group, [permission]);
  }
  return [...groups].map(([group, permissions]) => ({ group, permissions }));
}
