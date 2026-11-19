"use client";

import { useId } from "react";
import { useTranslations } from "next-intl";

import { Badge } from "@/components/ui/badge";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import type { PermissionResponse, RoleResponse } from "@/features/roles/api";
import { PermissionGroups } from "@/features/roles/components/permission-groups";
import { RolePermissionsForm } from "@/features/roles/components/role-permissions-form";
import { type PermissionGroup, roleKindOf } from "@/features/roles/permission-set";

type RoleCardProps = {
  role: RoleResponse;
  groups: PermissionGroup[];
  catalog: PermissionResponse[];
  /** Whether the latest roles and catalog loads succeeded; otherwise saving is paused. */
  canSave: boolean;
};

/**
 * One role (S2.2b, S2.2c):
 * - SuperAdmin: every permission checked and read-only, with the explanation;
 * - AcademicAdmin, Marketing (`isEditable`): their own edit form; only delegable permissions can be
 *   toggled, SuperAdmin-only ones are disabled, marked and explained;
 * - Student and any other non-editable role: the explanation only, no permission list.
 */
export function RoleCard({ role, groups, catalog, canSave }: RoleCardProps) {
  const t = useTranslations("roles.card");
  const tRoles = useTranslations("auth.roles");
  const headingId = useId();
  const explanationId = useId();
  const kind = roleKindOf(role);
  const known = tRoles.has(role.name);
  const roleLabel = known ? tRoles(role.name) : role.name;

  const explanation =
    kind === "superAdmin"
      ? t("superAdminExplanation")
      : kind === "editable"
        ? t("editableExplanation")
        : t("studentExplanation");

  return (
    <Card role="region" aria-labelledby={headingId}>
      <CardHeader>
        <div className="flex flex-wrap items-center gap-2">
          <CardTitle>
            <h2 id={headingId}>
              {known ? (
                roleLabel
              ) : (
                <span translate="no" lang="en">
                  {roleLabel}
                </span>
              )}
            </h2>
          </CardTitle>
          {kind === "editable" ? null : <Badge variant="outline">{t("readOnly")}</Badge>}
        </div>
        <CardDescription id={explanationId}>{explanation}</CardDescription>
      </CardHeader>
      {kind === "superAdmin" ? (
        <CardContent>
          <PermissionGroups
            roleId={role.id}
            roleName={role.name}
            kind="superAdmin"
            groups={groups}
            held={undefined}
            describedBy={explanationId}
          />
        </CardContent>
      ) : null}
      {kind === "editable" ? (
        <CardContent>
          <RolePermissionsForm
            role={role}
            roleLabel={roleLabel}
            groups={groups}
            catalog={catalog}
            canSave={canSave}
          />
        </CardContent>
      ) : null}
    </Card>
  );
}
