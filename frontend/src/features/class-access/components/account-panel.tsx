"use client";

import { useFormatter, useTranslations } from "next-intl";
import { InfoIcon, TriangleAlertIcon } from "lucide-react";

import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { Alert, AlertDescription, AlertTitle } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { useClasses } from "@/features/academic/queries";
import { classLabelKey } from "@/features/academic/labels";
import type {
  AccountDetail,
  AccountSummary,
  ClassAccessResponse,
} from "@/features/class-access/api";
import {
  accountNotes,
  effectiveLabel,
  inOrder,
  isLockedOut,
} from "@/features/class-access/class-set";
import { AccountBadges } from "@/features/class-access/components/account-picker";
import {
  ClassAccessEditor,
  type ClassOption,
} from "@/features/class-access/components/class-access-editor";
import { useAccount, useClassAccess } from "@/features/class-access/queries";
import { getUserFacingMessage } from "@/lib/api/errors";

/**
 * One account's class access (S4.4): its stored state (`GET /users/{id}`), its stored and effective
 * classes and, for a Student, the declared and primary class (`GET /users/{id}/class-access`), and the
 * editor. The effective classes are the server's answer (owner decision D-2); the notes only explain
 * them from the account's stored fields. Nothing is shown editable until every load succeeded with
 * the expected shape; a failed reload keeps the view and pauses saving.
 */
export function AccountPanel({ account }: { account: AccountSummary }) {
  const t = useTranslations("classAccess");
  const tAcademic = useTranslations("academic");
  const tApi = useTranslations("common.apiErrors");
  const tCommon = useTranslations("common.actions");
  const detail = useAccount(account.id);
  const access = useClassAccess(account.id);
  const classes = useClasses();

  const queries = [detail, access, classes];
  const firstLoadFailed = queries.some((query) => query.isError && query.data === undefined);
  const retry = () =>
    queries.filter((query) => query.isError).forEach((query) => void query.refetch());

  if (firstLoadFailed) {
    return (
      <ErrorState
        headingLevel="h2"
        title={t("account.loadErrorTitle")}
        message={getUserFacingMessage(queries.find((query) => query.isError)?.error, (key) =>
          tApi(key),
        )}
        onRetry={retry}
      />
    );
  }

  if (!detail.data || !access.data || !classes.data) {
    return <LoadingSkeleton variant="cards" count={2} label={t("account.loading")} />;
  }

  const options: ClassOption[] = [...classes.data.items]
    .sort((a, b) => a.grade - b.grade)
    .map((entry) => ({ id: entry.id, label: tAcademic(classLabelKey(entry.grade)) }));
  const reloadFailed = queries.some((query) => query.isError);
  const canSave = queries.every((query) => query.isSuccess);
  const name = detail.data.fullName || detail.data.email;

  return (
    <section aria-labelledby={`account-${account.id}`} className="grid min-w-0 content-start gap-6">
      <header className="grid gap-2">
        <h2 id={`account-${account.id}`} className="text-lg font-semibold break-words">
          {name}
        </h2>
        <p className="text-sm break-all text-muted-foreground">{detail.data.email}</p>
        <AccountBadges account={detail.data} />
      </header>

      {reloadFailed ? (
        <Alert variant="warning" role="alert">
          <TriangleAlertIcon aria-hidden="true" />
          <AlertTitle>{t("account.reloadFailedTitle")}</AlertTitle>
          <AlertDescription className="grid gap-3">
            <span>{t("account.reloadFailedDescription")}</span>
            <span>
              <Button type="button" variant="outline" size="sm" onClick={retry}>
                {tCommon("tryAgain")}
              </Button>
            </span>
          </AlertDescription>
        </Alert>
      ) : null}

      <AccessSummary access={access.data} account={detail.data} options={options} />

      <ClassAccessEditor
        key={account.id}
        access={access.data}
        accountName={name}
        classes={options}
        canSave={canSave}
      />
    </section>
  );
}

function AccessSummary({
  access,
  account,
  options,
}: {
  access: ClassAccessResponse;
  account: AccountDetail;
  options: ClassOption[];
}) {
  const t = useTranslations("classAccess");
  const format = useFormatter();
  const ordered = options.map((entry) => entry.id);
  const labelOf = new Map(options.map((entry) => [entry.id, entry.label]));
  const label = (classId?: string | null) =>
    classId ? (labelOf.get(classId) ?? classId) : t("access.notSet");
  const list = (classIds: readonly string[]) =>
    classIds.length === 0
      ? t("access.none")
      : format.list(
          inOrder(classIds, ordered).map((classId) => label(classId)),
          { type: "conjunction" },
        );
  const isStudent = access.role === "Student";
  const now = new Date();
  const notes = accountNotes(account, now);
  const until = account.suspendedUntil
    ? format.dateTime(new Date(account.suspendedUntil), "short")
    : "";
  // S4.4 follow-ups M1, L1: labels and notes only; the effective classes stay the server's answer.
  const locked = isLockedOut(account, now);
  const lockedUntil =
    locked && account.lockedOutUntil
      ? format.dateTime(new Date(account.lockedOutUntil), "short")
      : "";
  const effectiveKey = effectiveLabel(account, now);
  const noEffective = access.classIds.length > 0 && access.effectiveClassIds.length === 0;

  return (
    <div className="grid gap-4">
      {notes.length > 0 || locked ? (
        <Alert variant="info" role="note">
          <InfoIcon aria-hidden="true" />
          <AlertTitle>{t("account.notesTitle")}</AlertTitle>
          <AlertDescription>
            <ul className="grid list-disc gap-1 ps-5">
              {notes.map((note) => (
                <li key={note}>{t(`account.notes.${note}`, { until })}</li>
              ))}
              {locked ? <li>{t("account.notes.lockedOut", { until: lockedUntil })}</li> : null}
            </ul>
          </AlertDescription>
        </Alert>
      ) : null}

      {noEffective ? (
        <Alert variant="warning" role="note">
          <TriangleAlertIcon aria-hidden="true" />
          <AlertTitle>{t("access.noEffectiveTitle")}</AlertTitle>
          <AlertDescription>{t("access.noEffectiveDescription")}</AlertDescription>
        </Alert>
      ) : null}

      <dl className="grid gap-3 rounded-lg border p-4 sm:grid-cols-2">
        <div className="grid gap-1">
          <dt className="text-sm font-medium">
            {t(isStudent ? "access.storedStudent" : "access.storedStaff")}
          </dt>
          <dd className="text-sm">{list(access.classIds)}</dd>
        </div>
        <div className="grid gap-1">
          <dt className="text-sm font-medium">{t(`access.${effectiveKey}`)}</dt>
          <dd className="grid gap-1 text-sm">
            <span>{list(access.effectiveClassIds)}</span>
            <span className="text-muted-foreground">{t("access.effectiveHint")}</span>
          </dd>
        </div>
      </dl>

      {isStudent && access.student ? (
        <section
          aria-labelledby={`student-${access.userId}`}
          className="grid gap-3 rounded-lg border p-4"
        >
          <h3 id={`student-${access.userId}`} className="text-base font-semibold">
            {t("access.studentTitle")}
          </h3>
          <dl className="grid gap-3 sm:grid-cols-2">
            <div className="grid gap-1">
              <dt className="text-sm font-medium">{t("access.declared")}</dt>
              <dd className="grid gap-1 text-sm">
                <span>{label(access.student.declaredClassId)}</span>
                <span className="text-muted-foreground">{t("access.declaredHint")}</span>
              </dd>
            </div>
            <div className="grid gap-1">
              <dt className="text-sm font-medium">{t("access.primary")}</dt>
              <dd className="grid gap-1 text-sm">
                <span>{label(access.student.primaryClassId)}</span>
                <span className="text-muted-foreground">{t("access.primaryHint")}</span>
              </dd>
            </div>
          </dl>
        </section>
      ) : null}
    </div>
  );
}
