"use client";

import { useEffect, useId, useMemo, useRef, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useForm, useWatch } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { useQueryClient } from "@tanstack/react-query";
import { AlertCircleIcon, CircleCheckIcon, InfoIcon, TriangleAlertIcon } from "lucide-react";

import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Label } from "@/components/ui/label";
import { authErrorMessage } from "@/features/auth/lib/auth-error-message";
import type { ClassAccessResponse } from "@/features/class-access/api";
import {
  diff,
  hasChanges,
  needsConfirmation,
  revokesPrimaryClass,
} from "@/features/class-access/class-set";
import {
  classAccessKeys,
  isUncertainOutcome,
  useSaveClassAccess,
} from "@/features/class-access/queries";
import { createClassSetSchema, type ClassSetValues } from "@/features/class-access/schemas";
import { isLeavingEndedSession, isSessionEnded } from "@/lib/auth/session-ended";

/** A full-strength focus ring and room for the sticky top bar (as Roles & Permissions, S2.2d). */
const FOCUS_SAFE = "scroll-mt-24 focus-visible:ring-ring";

export type ClassOption = { id: string; label: string };

type Notice =
  | { kind: "saved" }
  | { kind: "uncertain" }
  | { kind: "invalid" }
  | { kind: "error"; message: string };

/**
 * Editing one account's stored classes (S4.4; the Roles form's model, S2.2c): the assignments of an
 * AcademicAdmin or Marketing account, or a Student's approved classes.
 *
 * - The form's default values are the last server state it accepted. New server data is adopted
 *   when there are no unsaved edits; with unsaved edits the selection is kept and a "changed
 *   elsewhere" warning explains that saving replaces the server's set (last save wins).
 * - Save sends the complete set in grade order, once. A save that removes or revokes a class asks
 *   for confirmation first (owner decision D-5); for a Student the dialog says when the primary
 *   class is cleared. Pure additions save at once. "Clear all" only changes the selection.
 * - After every save the account is reloaded. A failure without a clear answer (network, 5xx) may
 *   still have been committed: the reloaded state decides.
 * - Unsaved edits are protected by `beforeunload`, except when the session ended.
 */
export function ClassAccessEditor({
  access,
  accountName,
  classes,
  canSave,
}: {
  access: ClassAccessResponse;
  accountName: string;
  /** The canonical classes, in grade order. */
  classes: ClassOption[];
  /** Whether the latest loads succeeded (validated); otherwise saving is paused. */
  canSave: boolean;
}) {
  const t = useTranslations("classAccess.editor");
  const tErrors = useTranslations("auth.errors");
  const tApi = useTranslations("common.apiErrors");
  const locale = useLocale();
  const queryClient = useQueryClient();
  const save = useSaveClassAccess();
  const [notice, setNotice] = useState<Notice>();
  const [pending, setPending] = useState<string[]>();
  const noticeRef = useRef<HTMLDivElement>(null);
  const submitting = useRef(false);
  const saveRef = useRef<HTMLButtonElement>(null);
  const confirmed = useRef(false);
  const summaryId = useId();
  const legendId = useId();
  const isStudent = access.role === "Student";

  const ordered = useMemo(() => classes.map((entry) => entry.id), [classes]);
  const labelOf = useMemo(
    () => new Map(classes.map((entry) => [entry.id, entry.label])),
    [classes],
  );
  const schema = useMemo(() => createClassSetSchema(ordered), [ordered]);
  const server = access.classIds;
  const form = useForm<ClassSetValues>({
    resolver: zodResolver(schema),
    defaultValues: { classIds: [...server] },
  });
  const watched = useWatch({ control: form.control, name: "classIds" });
  const selected = useMemo(() => watched ?? [], [watched]);
  const accepted = form.formState.defaultValues?.classIds;
  const base = useMemo(
    () => (accepted ?? []).filter((value): value is string => typeof value === "string"),
    [accepted],
  );

  // New server data: adopt it unless the user has unsaved edits (then the warning below is shown).
  useEffect(() => {
    if (!hasChanges(base, server)) return;
    if (!hasChanges(base, selected) || !hasChanges(server, selected)) {
      form.reset({ classIds: [...server] });
    }
  }, [base, server, selected, form]);

  const dirty = hasChanges(server, selected);
  const changedElsewhere = dirty && hasChanges(base, server);
  const { added, removed } = diff(server, selected, ordered);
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

  const setSelection = (classIds: string[]) => {
    form.setValue("classIds", classIds, { shouldDirty: true });
    if (notice?.kind === "saved") setNotice(undefined);
  };

  const release = () => {
    submitting.current = false;
  };

  const doSave = (values: string[]) => {
    const classIds = ordered.filter((classId) => values.includes(classId));
    const startedAt = Date.now();
    setNotice(undefined);
    save.mutate(
      { userId: access.userId, classIds },
      {
        onSuccess: (committed) => {
          form.reset({ classIds: [...committed.classIds] });
          setNotice({ kind: "saved" });
        },
        onError: (error) => {
          // The query client is already taking the browser to the login page.
          if (isSessionEnded(error)) return;
          if (isUncertainOutcome(error)) {
            const state = queryClient.getQueryState<ClassAccessResponse>(
              classAccessKeys.access(access.userId),
            );
            const reloaded = state?.status === "success" && state.dataUpdatedAt >= startedAt;
            if (reloaded && state.data && !hasChanges(state.data.classIds, classIds)) {
              form.reset({ classIds: [...state.data.classIds] });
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

  const onValid = (values: ClassSetValues) => {
    if (!canSave || !hasChanges(server, values.classIds)) return release();
    if (needsConfirmation(server, values.classIds)) {
      setPending(values.classIds);
      return release();
    }
    doSave(values.classIds);
  };

  const onInvalid = () => {
    setNotice({ kind: "invalid" });
    release();
  };

  const removedLabels = new Intl.ListFormat(locale, { type: "conjunction" }).format(
    removed.map((classId) => labelOf.get(classId) ?? classId),
  );
  const clearsPrimary = isStudent && pending !== undefined && revokesPrimaryClass(access, pending);

  return (
    <form
      aria-label={t(isStudent ? "labelStudent" : "labelStaff", { name: accountName })}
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
      {/* Announced politely without moving focus (WCAG 4.1.3); always present, so updates are read. */}
      <p role="status" className="sr-only">
        {busy
          ? t("saving")
          : changedElsewhere
            ? `${t("changedElsewhereTitle")}. ${t("changedElsewhereDescription")}`
            : ""}
      </p>
      {changedElsewhere ? (
        <Alert variant="warning" role="note">
          <TriangleAlertIcon aria-hidden="true" />
          <AlertTitle>{t("changedElsewhereTitle")}</AlertTitle>
          <AlertDescription>{t("changedElsewhereDescription")}</AlertDescription>
        </Alert>
      ) : null}

      <fieldset disabled={busy} aria-labelledby={legendId} className="grid min-w-0 gap-4">
        <legend id={legendId} className="text-base font-semibold">
          {t(isStudent ? "legendStudent" : "legendStaff")}
        </legend>
        <ul className="grid gap-2 sm:grid-cols-2">
          {classes.map((entry) => {
            const id = `${legendId}-${entry.id}`;
            const checked = selected.includes(entry.id);
            return (
              <li
                key={entry.id}
                className="flex min-h-11 items-center gap-3 rounded-lg border px-3"
              >
                <Checkbox
                  id={id}
                  checked={checked}
                  onCheckedChange={(value) =>
                    setSelection(
                      value === true
                        ? [...selected.filter((classId) => classId !== entry.id), entry.id]
                        : selected.filter((classId) => classId !== entry.id),
                    )
                  }
                  className="focus-visible:ring-ring"
                />
                <Label htmlFor={id} className="flex-1 py-2.5">
                  {entry.label}
                </Label>
              </li>
            );
          })}
        </ul>

        <div className="flex flex-wrap items-center gap-3">
          <Button
            ref={saveRef}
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
              form.reset({ classIds: [...server] });
              setNotice(undefined);
            }}
          >
            {t("reset")}
          </Button>
          <Button
            type="button"
            variant="ghost"
            className={FOCUS_SAFE}
            disabled={selected.length === 0 || busy}
            onClick={() => setSelection([])}
          >
            {t("clearAll")}
          </Button>
          <p id={summaryId} className="text-sm text-muted-foreground">
            {dirty ? (
              <>
                {added.length > 0 ? (
                  <span>{t("summaryAdded", { count: added.length })}</span>
                ) : null}
                {added.length > 0 && removed.length > 0 ? (
                  <span aria-hidden="true">{" · "}</span>
                ) : null}
                {removed.length > 0 ? (
                  <span>{t("summaryRemoved", { count: removed.length })}</span>
                ) : null}
              </>
            ) : (
              t("noChanges")
            )}
          </p>
        </div>
      </fieldset>

      <AlertDialog
        open={pending !== undefined}
        onOpenChange={(open) => !open && setPending(undefined)}
      >
        <AlertDialogContent
          // The dialog has no trigger: focus returns to Save when it is cancelled (Escape, Cancel);
          // after confirming, the save notice takes focus instead.
          onCloseAutoFocus={(event) => {
            event.preventDefault();
            if (!confirmed.current) saveRef.current?.focus();
            confirmed.current = false;
          }}
        >
          <AlertDialogHeader>
            <AlertDialogTitle>
              {t(isStudent ? "confirmStudentTitle" : "confirmStaffTitle")}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {t(isStudent ? "confirmStudentDescription" : "confirmStaffDescription", {
                count: removed.length,
                classes: removedLabels,
              })}
              {clearsPrimary ? <> {t("confirmPrimaryCleared")}</> : null}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t("cancel")}</AlertDialogCancel>
            <AlertDialogAction
              onClick={() => {
                confirmed.current = true;
                const values = pending;
                setPending(undefined);
                if (values) doSave(values);
              }}
            >
              {t(isStudent ? "confirmStudent" : "confirmStaff")}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </form>
  );
}

function SaveNotice({ notice }: { notice: Notice }) {
  const t = useTranslations("classAccess.editor");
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
