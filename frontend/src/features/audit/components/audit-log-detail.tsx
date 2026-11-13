"use client";

import type { ReactNode } from "react";
import { XIcon } from "lucide-react";
import { useTranslations } from "next-intl";

import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { Button } from "@/components/ui/button";
import {
  Sheet,
  SheetClose,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { AUDIT_ERROR_CODES, type AuditLogDetail } from "@/features/audit/api";
import {
  ActionLabel,
  EntityTypeLabel,
  OutcomeBadge,
  RoleLabel,
  TechnicalValue,
  UtcTime,
} from "@/features/audit/components/audit-values";
import { useAuditLog } from "@/features/audit/queries";
import { getUserFacingMessage, isApiError } from "@/lib/api/errors";

/**
 * One audit event with every recorded field (S2.4; `GET /api/v1/audit-logs/{id}`, decision D1): the
 * summary fields, the IP address, user agent and correlation id, and the `changes` and `metadata`
 * JSON as the API returns them (email addresses already masked by the API). Read-only. A side sheet
 * (a modal dialog): focus moves into it and returns to the "Details" button when it closes.
 */
export function AuditLogDetailSheet({
  id,
  onClose,
  returnFocusTo,
}: {
  /** The event to show; the sheet is closed while this is undefined. */
  id: string | undefined;
  onClose: () => void;
  /** The control that opened the sheet; focus goes back to it on close (there is no Radix trigger). */
  returnFocusTo?: () => HTMLElement | null;
}) {
  const t = useTranslations("audit.detail");
  const tCommon = useTranslations("common.actions");
  return (
    <Sheet open={id !== undefined} onOpenChange={(open) => (open ? undefined : onClose())}>
      <SheetContent
        side="right"
        showCloseButton={false}
        onCloseAutoFocus={(event) => {
          const opener = returnFocusTo?.();
          if (opener?.isConnected) {
            event.preventDefault();
            opener.focus();
          }
        }}
        className="w-full gap-0 overflow-y-auto data-[side=right]:w-full data-[side=right]:sm:max-w-xl"
      >
        <SheetHeader className="flex-row items-start justify-between gap-3 border-b">
          <div className="grid gap-1">
            <SheetTitle className="text-lg font-semibold">{t("title")}</SheetTitle>
            <SheetDescription>{t("description")}</SheetDescription>
          </div>
          <SheetClose asChild>
            <Button
              type="button"
              variant="outline"
              size="sm"
              className="shrink-0 focus-visible:ring-ring"
            >
              <XIcon data-icon="inline-start" aria-hidden="true" />
              {tCommon("close")}
            </Button>
          </SheetClose>
        </SheetHeader>
        <div className="p-4">{id === undefined ? null : <DetailBody id={id} />}</div>
      </SheetContent>
    </Sheet>
  );
}

function DetailBody({ id }: { id: string }) {
  const t = useTranslations("audit.detail");
  const tApi = useTranslations("common.apiErrors");
  const event = useAuditLog(id);

  if (event.isError) {
    const notFound = isApiError(event.error) && event.error.code === AUDIT_ERROR_CODES.notFound;
    return notFound ? (
      <ErrorState headingLevel="h3" title={t("notFoundTitle")} message={t("notFoundDescription")} />
    ) : (
      <ErrorState
        headingLevel="h3"
        title={t("errorTitle")}
        message={getUserFacingMessage(event.error, (key) => tApi(key))}
        onRetry={() => void event.refetch()}
      />
    );
  }
  if (event.data === undefined) {
    return <LoadingSkeleton variant="list" count={6} label={t("loading")} />;
  }
  return <DetailFields event={event.data} />;
}

function DetailFields({ event }: { event: AuditLogDetail }) {
  const t = useTranslations("audit.detail");
  const missing = <span className="text-muted-foreground">{t("notRecorded")}</span>;
  const text = (value: string | null | undefined) =>
    value ? <TechnicalValue className="text-sm">{value}</TechnicalValue> : missing;

  return (
    <dl className="grid gap-4" data-testid="audit-detail">
      <Field label={t("fields.action")}>
        <span className="grid gap-0.5">
          <span className="font-medium">
            <ActionLabel code={event.action} />
          </span>
          <TechnicalValue className="text-muted-foreground">{event.action}</TechnicalValue>
        </span>
      </Field>
      <Field label={t("fields.outcome")}>
        <OutcomeBadge outcome={event.outcome} />
      </Field>
      <Field label={t("fields.occurredAt")}>
        <UtcTime iso={event.occurredAt} />
      </Field>
      <Field label={t("fields.actorRole")}>
        {event.actorRole ? <RoleLabel role={event.actorRole} /> : missing}
      </Field>
      <Field label={t("fields.actorId")}>{text(event.actorUserId)}</Field>
      <Field label={t("fields.entityType")}>
        {event.entityType ? <EntityTypeLabel type={event.entityType} /> : missing}
      </Field>
      <Field label={t("fields.entityId")}>{text(event.entityId)}</Field>
      <Field label={t("fields.ipAddress")}>{text(event.ipAddress)}</Field>
      <Field label={t("fields.userAgent")}>{text(event.userAgent)}</Field>
      <Field label={t("fields.correlationId")}>{text(event.correlationId)}</Field>
      <Field label={t("fields.id")}>{text(event.id)}</Field>
      <Field label={t("fields.changes")}>
        {event.changes == null ? missing : <JsonValue value={event.changes} />}
      </Field>
      <Field label={t("fields.metadata")}>
        {event.metadata == null ? missing : <JsonValue value={event.metadata} />}
      </Field>
    </dl>
  );
}

function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="grid gap-1">
      <dt className="text-sm text-muted-foreground">{label}</dt>
      <dd className="min-w-0 text-sm">{children}</dd>
    </div>
  );
}

/**
 * Stored JSON, pretty-printed and unchanged (the API has already redacted secrets and masked email
 * addresses). Long lines wrap, so the sheet never scrolls sideways. Never interpreted as HTML.
 */
function JsonValue({ value }: { value: unknown }) {
  return (
    <pre
      translate="no"
      lang="en"
      className="rounded-lg bg-muted p-3 font-mono text-xs break-all whitespace-pre-wrap"
    >
      {JSON.stringify(value, null, 2)}
    </pre>
  );
}
