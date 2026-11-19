"use client";

import { useEffect, useId, useMemo, useRef, useState } from "react";
import { useTranslations } from "next-intl";
import { useForm, useWatch } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useQueryClient } from "@tanstack/react-query";
import { AlertCircleIcon, CircleCheckIcon, InfoIcon, TriangleAlertIcon } from "lucide-react";

import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import type { PermissionResponse, RoleResponse } from "@/features/roles/api";
import { PermissionGroups } from "@/features/roles/components/permission-groups";
import { authErrorMessage } from "@/features/auth/lib/auth-error-message";
import {
  buildPermissionSet,
  changeCounts,
  hasChanges,
  type PermissionGroup,
} from "@/features/roles/permission-set";
import {
  isUncertainOutcome,
  rolesQueryKey,
  useSaveRolePermissions,
} from "@/features/roles/queries";
import { createPermissionSetSchema, type PermissionSetValues } from "@/features/roles/schemas";
import { isLeavingEndedSession, isSessionEnded } from "@/lib/auth/session-ended";

/**
 * S2.2d: a full-strength focus ring (WCAG 1.4.11) and room for the sticky top bar when a button is
 * scrolled into view by keyboard focus (WCAG 2.4.11; elements with an id get it globally).
 */
const FOCUS_SAFE = "scroll-mt-24 focus-visible:ring-ring";

type Notice =
  | { kind: "saved" }
  | { kind: "uncertain" }
  | { kind: "invalid" }
  | { kind: "error"; message: string };

type RolePermissionsFormProps = {
  role: RoleResponse;
  roleLabel: string;
  groups: PermissionGroup[];
  catalog: PermissionResponse[];
  /** Whether the latest roles and catalog loads succeeded (validated); otherwise saving is paused. */
  canSave: boolean;
};

/**
 * Editing one role's permissions (S2.2c; decisions D5, P3, P6, P7, P8): one independent form per
 * editable role, React Hook Form + Zod, controlled checkboxes for the delegable permissions only.
 *
 * - The form's default values are the last server state it accepted. New server data (a reload, a
 *   focus refetch, another card's save) is adopted when there are no unsaved edits; with unsaved
 *   edits the selection is kept and a "changed elsewhere" warning explains that saving replaces the
 *   current server set (last save wins: the API has no version check).
 * - Save sends the complete set in catalog order, once (double submits are ignored), only when it
 *   differs from the server's set and the latest loads succeeded. The mutation reloads the roles
 *   afterwards, whatever the outcome.
 * - A failure without a clear answer (network, 5xx) may still have been committed: the reloaded set
 *   decides. Equal to the attempt: saved. Otherwise the selection is kept for a retry.
 * - Unsaved edits are protected by `beforeunload`, except when the session ended.
 */
export function RolePermissionsForm({
  role,
  roleLabel,
  groups,
  catalog,
  canSave,
}: RolePermissionsFormProps) {
  const t = useTranslations("roles.form");
  const tErrors = useTranslations("auth.errors");
  const tApi = useTranslations("common.apiErrors");
  const queryClient = useQueryClient();
  const save = useSaveRolePermissions();
  const [notice, setNotice] = useState<Notice>();
  const noticeRef = useRef<HTMLDivElement>(null);
  const submitting = useRef(false);
  const summaryId = useId();

  const schema = useMemo(() => createPermissionSetSchema(catalog, role.name), [catalog, role.name]);
  const server = role.permissions;
  const form = useForm<PermissionSetValues>({
    resolver: zodResolver(schema),
    defaultValues: { permissions: [...server] },
  });
  const watched = useWatch({ control: form.control, name: "permissions" });
  const selected = useMemo(() => watched ?? [], [watched]);
  const accepted = form.formState.defaultValues?.permissions;
  const base = useMemo(
    () => (accepted ?? []).filter((code): code is string => typeof code === "string"),
    [accepted],
  );

  // New server data: adopt it unless the user has unsaved edits (then the warning below is shown).
  useEffect(() => {
    if (!hasChanges(base, server)) return;
    if (!hasChanges(base, selected) || !hasChanges(server, selected)) {
      form.reset({ permissions: [...server] });
    }
  }, [base, server, selected, form]);

  const dirty = hasChanges(server, selected);
  const changedElsewhere = dirty && hasChanges(base, server);
  const { added, removed } = changeCounts(server, selected);
  const busy = save.isPending;

  useEffect(() => {
    if (!dirty) return;
    const warn = (event: BeforeUnloadEvent) => {
      if (isLeavingEndedSession()) return;
      event.preventDefault();
    };
    window.addEventListener("beforeunload", warn);
    return () => window.removeEventListener("beforeunload", warn);
  }, [dirty]);

  useEffect(() => {
    if (notice) noticeRef.current?.focus();
  }, [notice]);

  const toggle = (code: string, checked: boolean) => {
    const others = selected.filter((entry) => entry !== code);
    form.setValue("permissions", checked ? [...others, code] : others, { shouldDirty: true });
    if (notice?.kind === "saved") setNotice(undefined);
  };

  const release = () => {
    submitting.current = false;
  };

  const onValid = (values: PermissionSetValues) => {
    if (!canSave || !hasChanges(server, values.permissions)) return release();
    const permissions = buildPermissionSet(values.permissions, catalog, role.name);
    const startedAt = Date.now();
    setNotice(undefined);
    save.mutate(
      { roleId: role.id, permissions },
      {
        onSuccess: (committed) => {
          form.reset({ permissions: [...committed.permissions] });
          setNotice({ kind: "saved" });
        },
        onError: (error) => {
          // The query client is already taking the browser to the login page.
          if (isSessionEnded(error)) return;
          if (isUncertainOutcome(error)) {
            const state = queryClient.getQueryState<RoleResponse[]>(rolesQueryKey);
            const now = state?.data?.find((entry) => entry.id === role.id)?.permissions;
            const reloaded = state?.status === "success" && state.dataUpdatedAt >= startedAt;
            if (reloaded && now && !hasChanges(now, permissions)) {
              form.reset({ permissions: [...now] });
              setNotice({ kind: "saved" });
            } else {
              setNotice({ kind: "uncertain" });
            }
            return;
          }
          setNotice({
            kind: "error",
            message: authErrorMessage(
              error,
              (key) => tErrors(key),
              (key) => tApi(key),
            ),
          });
        },
        onSettled: release,
      },
    );
  };

  const onInvalid = () => {
    setNotice({ kind: "invalid" });
    release();
  };

  return (
    <form
      aria-label={t("label", { role: roleLabel })}
      aria-busy={busy || undefined}
      noValidate
      className="grid gap-6"
      onSubmit={(event) => {
        event.preventDefault();
        // A second submit while the first is still validating or saving is ignored.
        if (submitting.current || busy) return;
        submitting.current = true;
        void form.handleSubmit(onValid, onInvalid)(event);
      }}
    >
      {notice ? (
        <div ref={noticeRef} tabIndex={-1} className="outline-none">
          <SaveNotice notice={notice} />
        </div>
      ) : null}
      {/* Announced politely without moving focus (WCAG 4.1.3): saving, and a change made elsewhere,
          which can appear without any action of the user. Always present, so updates are read. */}
      <p role="status" className="sr-only">
        {busy
          ? t("saving")
          : changedElsewhere
            ? `${t("changedElsewhereTitle")}. ${t("changedElsewhereDescription")}`
            : ""}
      </p>
      {changedElsewhere ? (
        // `note`: shown, not a live region (the status above announces it once; Alert defaults to
        // role="alert", which would interrupt and announce it twice).
        <Alert variant="warning" role="note">
          <TriangleAlertIcon aria-hidden="true" />
          <AlertTitle>{t("changedElsewhereTitle")}</AlertTitle>
          <AlertDescription>{t("changedElsewhereDescription")}</AlertDescription>
        </Alert>
      ) : null}

      <fieldset disabled={busy} className="grid min-w-0 gap-6">
        <PermissionGroups
          roleId={role.id}
          roleName={role.name}
          kind="editable"
          groups={groups}
          held={new Set(selected)}
          onToggle={toggle}
        />

        <div className="flex flex-wrap items-center gap-3">
          <Button
            type="submit"
            disabled={!canSave || !dirty || busy}
            aria-describedby={summaryId}
            className={FOCUS_SAFE}
          >
            {busy ? t("saving") : t("save")}
          </Button>
          <Button
            type="button"
            variant="outline"
            className={FOCUS_SAFE}
            disabled={!dirty || busy}
            onClick={() => {
              form.reset({ permissions: [...server] });
              setNotice(undefined);
            }}
          >
            {t("reset")}
          </Button>
          <p id={summaryId} className="text-sm text-muted-foreground">
            {dirty ? (
              <>
                {added > 0 ? <span>{t("summaryAdded", { count: added })}</span> : null}
                {added > 0 && removed > 0 ? <span aria-hidden="true">{" · "}</span> : null}
                {removed > 0 ? <span>{t("summaryRemoved", { count: removed })}</span> : null}
              </>
            ) : (
              t("noChanges")
            )}
          </p>
        </div>
      </fieldset>
    </form>
  );
}

function SaveNotice({ notice }: { notice: Notice }) {
  const t = useTranslations("roles.form");
  if (notice.kind === "saved") {
    return (
      <Alert variant="success" role="status">
        <CircleCheckIcon aria-hidden="true" />
        <AlertTitle>{t("savedTitle")}</AlertTitle>
        <AlertDescription>{t("savedDescription")}</AlertDescription>
      </Alert>
    );
  }
  if (notice.kind === "uncertain") {
    return (
      <Alert variant="info" role="alert">
        <InfoIcon aria-hidden="true" />
        <AlertTitle>{t("uncertainTitle")}</AlertTitle>
        <AlertDescription>{t("uncertainDescription")}</AlertDescription>
      </Alert>
    );
  }
  return (
    <Alert variant="destructive" role="alert">
      <AlertCircleIcon aria-hidden="true" />
      <AlertTitle>{t("errorTitle")}</AlertTitle>
      <AlertDescription>
        {notice.kind === "invalid" ? t("invalidSelection") : notice.message}
      </AlertDescription>
    </Alert>
  );
}
