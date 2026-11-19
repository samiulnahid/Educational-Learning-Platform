"use client";

import { useTranslations } from "next-intl";

import { Badge } from "@/components/ui/badge";
import { Checkbox } from "@/components/ui/checkbox";
import { Label } from "@/components/ui/label";
import type { PermissionResponse } from "@/features/roles/api";
import { permissionMessageKey } from "@/features/roles/labels";
import { isDelegableTo } from "@/features/roles/schemas";
import {
  isNotEffectiveYet,
  type PermissionGroup,
  type RoleKind,
} from "@/features/roles/permission-set";

type PermissionGroupsProps = {
  roleId: string;
  /** The role's stable name, for the per-role delegation policy (OB-59). */
  roleName: string;
  kind: RoleKind;
  groups: PermissionGroup[];
  /** The checked permissions; `undefined` for SuperAdmin, who always holds every permission. */
  held: ReadonlySet<string> | undefined;
  /** Editing (S2.2c): called when a delegable permission is toggled. Without it, all are read-only. */
  onToggle?: (code: string, checked: boolean) => void;
  /** An element that also describes every checkbox, e.g. why SuperAdmin's are read-only (S2.2d). */
  describedBy?: string;
};

/**
 * The permission catalog of one role, one `<fieldset>` per group (S2.2b, S2.2c). SuperAdmin's
 * permissions are fixed (all checked, disabled). For AcademicAdmin and Marketing, only permissions
 * delegable to that role can be toggled (OB-59); SuperAdmin-only ones and those reserved for the
 * other role are always disabled and unchecked. Labels come
 * from the catalogs, keyed by the stable code; the code itself is shown as a small technical
 * identifier (decision P4).
 */
export function PermissionGroups({
  roleId,
  roleName,
  kind,
  groups,
  held,
  onToggle,
  describedBy,
}: PermissionGroupsProps) {
  const t = useTranslations("roles");
  return (
    <div className="grid gap-6">
      {groups.map(({ group, permissions }) => (
        <fieldset key={group} className="min-w-0">
          <legend className="mb-3 text-sm font-semibold">
            {t.has(`groups.${group}`) ? (
              t(`groups.${group}`)
            ) : (
              <span translate="no" lang="en">
                {group}
              </span>
            )}
          </legend>
          <ul className="grid gap-4">
            {permissions.map((permission) => (
              <li key={permission.code}>
                <PermissionRow
                  roleId={roleId}
                  kind={kind}
                  permission={permission}
                  grantable={isDelegableTo(permission, roleName)}
                  checked={
                    kind === "superAdmin" ||
                    (isDelegableTo(permission, roleName) && (held?.has(permission.code) ?? false))
                  }
                  onToggle={
                    kind === "editable" && isDelegableTo(permission, roleName)
                      ? onToggle
                      : undefined
                  }
                  describedBy={describedBy}
                />
              </li>
            ))}
          </ul>
        </fieldset>
      ))}
    </div>
  );
}

function PermissionRow({
  roleId,
  kind,
  permission,
  grantable,
  checked,
  onToggle,
  describedBy,
}: {
  roleId: string;
  kind: RoleKind;
  permission: PermissionResponse;
  /** Whether the permission may be granted to this role (OB-59). */
  grantable: boolean;
  checked: boolean;
  /** Set only for a delegable permission of an editable role. */
  onToggle?: (code: string, checked: boolean) => void;
  describedBy?: string;
}) {
  const t = useTranslations("roles");
  const key = `permissions.${permissionMessageKey(permission.code)}`;
  const known = t.has(`${key}.label`);
  const id = `permission-${roleId}-${permissionMessageKey(permission.code)}`;
  const descriptionId = `${id}-description`;
  const superAdminOnly = kind === "editable" && !permission.isDelegable;
  const notForRole = kind === "editable" && permission.isDelegable && !grantable;
  const notEffectiveYet = kind === "editable" && grantable && isNotEffectiveYet(permission.code);

  return (
    <div className="flex items-start gap-3">
      <Checkbox
        id={id}
        checked={checked}
        disabled={!onToggle}
        onCheckedChange={
          onToggle ? (value) => onToggle(permission.code, value === true) : undefined
        }
        aria-describedby={describedBy ? `${describedBy} ${descriptionId}` : descriptionId}
        // S2.2d: a full-strength focus ring (WCAG 1.4.11: the default 50 % ring is below 3:1).
        className="mt-0.5 focus-visible:ring-ring"
      />
      <div className="grid min-w-0 gap-1">
        <div className="flex flex-wrap items-center gap-x-2 gap-y-1">
          <Label htmlFor={id} className="leading-snug">
            {known ? (
              t(`${key}.label`)
            ) : (
              <span translate="no" lang="en">
                {permission.code}
              </span>
            )}
          </Label>
          {known ? (
            <code translate="no" lang="en" className="text-xs break-all text-muted-foreground">
              {permission.code}
            </code>
          ) : null}
          {superAdminOnly ? <Badge variant="secondary">{t("badges.superAdminOnly")}</Badge> : null}
          {notForRole ? <Badge variant="secondary">{t("badges.notForRole")}</Badge> : null}
          {notEffectiveYet ? <Badge variant="warning">{t("badges.notEffectiveYet")}</Badge> : null}
        </div>
        <div id={descriptionId} className="grid gap-1 text-sm text-muted-foreground">
          {known ? <p>{t(`${key}.description`)}</p> : null}
          {superAdminOnly ? <p>{t("explanations.superAdminOnly")}</p> : null}
          {notForRole ? <p>{t("explanations.notForRole")}</p> : null}
          {notEffectiveYet ? <p>{t("explanations.notEffectiveYet")}</p> : null}
        </div>
      </div>
    </div>
  );
}
