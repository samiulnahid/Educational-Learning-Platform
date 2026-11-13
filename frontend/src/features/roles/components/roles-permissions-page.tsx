"use client";

import { ShieldUserIcon, TriangleAlertIcon } from "lucide-react";
import { useTranslations } from "next-intl";

import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { PageHeader } from "@/components/shared/page-header";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { RoleCard } from "@/features/roles/components/role-card";
import { groupPermissions } from "@/features/roles/permission-set";
import { usePermissions, useRoles } from "@/features/roles/queries";
import { getUserFacingMessage } from "@/lib/api/errors";

/**
 * Admin › Roles & Permissions (S2.2b, S2.2c). The page route has already checked `roles.manage` on
 * the server, so this renders only for SuperAdmin; the API checks it again for every request.
 *
 * Roles and the permission catalog are fetched in the browser (decision P2). Cards appear only when
 * BOTH loaded with the expected shape (decision P9): a failed, malformed or empty first load shows
 * an error or empty state, never a partial view. When a later reload fails, the cards (and any
 * unsaved edits) stay, a warning offers a retry, and saving is paused until both load again.
 */
export function RolesPermissionsPage() {
  const t = useTranslations("roles");
  return (
    <div className="grid gap-8">
      <PageHeader title={t("page.title")} description={t("page.description")} />
      <RolesContent />
    </div>
  );
}

function RolesContent() {
  const t = useTranslations("roles");
  const tApi = useTranslations("common.apiErrors");
  const tCommon = useTranslations("common");
  const roles = useRoles();
  const permissions = usePermissions();

  const reloadFailed = roles.isError || permissions.isError;
  const retry = () => {
    if (roles.isError) void roles.refetch();
    if (permissions.isError) void permissions.refetch();
  };

  if (reloadFailed && (roles.data === undefined || permissions.data === undefined)) {
    return (
      <ErrorState
        title={t("states.loadErrorTitle")}
        message={getUserFacingMessage(roles.error ?? permissions.error, (key) => tApi(key))}
        onRetry={retry}
      />
    );
  }

  if (roles.data === undefined || permissions.data === undefined) {
    return <LoadingSkeleton variant="cards" label={t("states.loading")} />;
  }

  if (roles.data.length === 0 || permissions.data.length === 0) {
    return (
      <EmptyState
        icon={ShieldUserIcon}
        title={t("states.emptyTitle")}
        description={t("states.emptyDescription")}
      />
    );
  }

  const groups = groupPermissions(permissions.data);
  const canSave = roles.isSuccess && permissions.isSuccess;
  return (
    <div className="grid gap-6">
      {reloadFailed ? (
        <Alert variant="warning" role="alert">
          <TriangleAlertIcon aria-hidden="true" />
          <AlertTitle>{t("states.reloadFailedTitle")}</AlertTitle>
          <AlertDescription className="grid gap-3">
            <p>{t("states.reloadFailedDescription")}</p>
            <div>
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={retry}
                className="scroll-mt-24 focus-visible:ring-ring"
              >
                {tCommon("actions.tryAgain")}
              </Button>
            </div>
          </AlertDescription>
        </Alert>
      ) : null}
      <ul aria-label={t("card.listLabel")} className="grid items-start gap-6 xl:grid-cols-2">
        {roles.data.map((role) => (
          <li key={role.id} className="min-w-0">
            <RoleCard role={role} groups={groups} catalog={permissions.data} canSave={canSave} />
          </li>
        ))}
      </ul>
    </div>
  );
}
