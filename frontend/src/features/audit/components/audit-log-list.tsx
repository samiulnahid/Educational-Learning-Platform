"use client";

import { EyeIcon } from "lucide-react";
import { useTranslations } from "next-intl";

import { Button } from "@/components/ui/button";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import type { AuditLogSummary } from "@/features/audit/api";
import {
  ActionLabel,
  EntityTypeLabel,
  OutcomeBadge,
  RoleLabel,
  TechnicalValue,
  useActionText,
  UtcTime,
  useUtcDateTime,
} from "@/features/audit/components/audit-values";

/**
 * One page of audit events (S2.4): the summary fields only (decision D1). A table from 768 px, a
 * list of cards below it (the same content, one of them is displayed). Every event has a "Details"
 * button whose accessible name says which event it opens.
 */
export function AuditLogList({
  items,
  onOpen,
}: {
  items: readonly AuditLogSummary[];
  onOpen: (id: string, opener: HTMLElement) => void;
}) {
  const t = useTranslations("audit.list");
  return (
    <>
      <div className="hidden overflow-hidden rounded-xl border md:block">
        <Table aria-label={t("tableLabel")}>
          <TableHeader>
            <TableRow>
              <TableHead scope="col">{t("columns.time")}</TableHead>
              <TableHead scope="col">{t("columns.action")}</TableHead>
              <TableHead scope="col">{t("columns.outcome")}</TableHead>
              <TableHead scope="col">{t("columns.actor")}</TableHead>
              <TableHead scope="col">{t("columns.entity")}</TableHead>
              <TableHead scope="col">
                <span className="sr-only">{t("columns.details")}</span>
              </TableHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {items.map((item) => (
              <TableRow key={item.id} data-testid="audit-row">
                <TableCell className="align-top">
                  <UtcTime iso={item.occurredAt} />
                </TableCell>
                <TableCell className="align-top whitespace-normal">
                  <ActionLabel code={item.action} />
                </TableCell>
                <TableCell className="align-top">
                  <OutcomeBadge outcome={item.outcome} />
                </TableCell>
                <TableCell className="max-w-56 align-top whitespace-normal">
                  <Actor item={item} />
                </TableCell>
                <TableCell className="max-w-56 align-top whitespace-normal">
                  <Entity item={item} />
                </TableCell>
                <TableCell className="text-right align-top">
                  <DetailsButton item={item} onOpen={onOpen} />
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </div>
      <ul aria-label={t("tableLabel")} className="grid gap-3 md:hidden">
        {items.map((item) => (
          <li key={item.id} data-testid="audit-card" className="rounded-xl border bg-card p-4">
            <div className="flex flex-wrap items-start justify-between gap-2">
              <p className="min-w-0 font-medium">
                <ActionLabel code={item.action} />
              </p>
              <OutcomeBadge outcome={item.outcome} />
            </div>
            <dl className="mt-3 grid gap-2 text-sm">
              <Row label={t("columns.time")}>
                <UtcTime iso={item.occurredAt} />
              </Row>
              <Row label={t("columns.actor")}>
                <Actor item={item} />
              </Row>
              <Row label={t("columns.entity")}>
                <Entity item={item} />
              </Row>
            </dl>
            <div className="mt-3">
              <DetailsButton item={item} onOpen={onOpen} />
            </div>
          </li>
        ))}
      </ul>
    </>
  );
}

function Row({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <div className="grid gap-0.5">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="min-w-0">{children}</dd>
    </div>
  );
}

/** The actor by role and id (decision D1: no name or email lookups). */
export function Actor({ item }: { item: AuditLogSummary }) {
  const t = useTranslations("audit.list");
  if (!item.actorUserId && !item.actorRole) {
    return <span className="text-muted-foreground">{t("noActor")}</span>;
  }
  return (
    <span className="grid gap-0.5">
      {item.actorRole ? (
        <span>
          <RoleLabel role={item.actorRole} />
        </span>
      ) : null}
      {item.actorUserId ? (
        <TechnicalValue className="text-muted-foreground">{item.actorUserId}</TechnicalValue>
      ) : null}
    </span>
  );
}

export function Entity({ item }: { item: AuditLogSummary }) {
  const t = useTranslations("audit.list");
  if (!item.entityType && !item.entityId) {
    return <span className="text-muted-foreground">{t("noEntity")}</span>;
  }
  return (
    <span className="grid gap-0.5">
      {item.entityType ? (
        <span>
          <EntityTypeLabel type={item.entityType} />
        </span>
      ) : null}
      {item.entityId ? (
        <TechnicalValue className="text-muted-foreground">{item.entityId}</TechnicalValue>
      ) : null}
    </span>
  );
}

function DetailsButton({
  item,
  onOpen,
}: {
  item: AuditLogSummary;
  onOpen: (id: string, opener: HTMLElement) => void;
}) {
  const t = useTranslations("audit.list");
  const actionText = useActionText();
  const formatUtc = useUtcDateTime();
  return (
    <Button
      type="button"
      variant="outline"
      size="sm"
      className="focus-visible:ring-ring"
      aria-label={t("viewDetailsLabel", {
        action: actionText(item.action),
        time: `${formatUtc(item.occurredAt)} ${t("utc")}`,
      })}
      aria-haspopup="dialog"
      onClick={(event) => onOpen(item.id, event.currentTarget)}
    >
      <EyeIcon data-icon="inline-start" aria-hidden="true" />
      {t("viewDetails")}
    </Button>
  );
}
