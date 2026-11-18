"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";

import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import type { LifecycleOperation, NodeDetail, NodeKind } from "@/features/academic/api";
import { ConfirmButton } from "@/features/academic/components/confirm-button";
import { academicErrorMessage } from "@/features/academic/labels";
import { useDeleteNode, useLifecycle } from "@/features/academic/queries";

/**
 * Publish, unpublish, archive, restore and delete (L1-B §6, Rules A and B). Only the transitions the
 * item's status allows are offered. Publishing and unpublishing, and archiving a Published item, need
 * `academic.publish`: without it they are not offered (the API refuses them anyway). Delete is a soft
 * delete of a never-published Draft; the API also refuses it while children exist. Archiving,
 * unpublishing and deleting ask for confirmation. Every refusal is explained (e.g. an Archived
 * ancestor, missing required translations, a change made elsewhere).
 */
export function LifecycleActions({
  detail,
  canPublish,
  onDeleted,
}: {
  detail: NodeDetail;
  canPublish: boolean;
  onDeleted: () => void;
}) {
  const t = useTranslations("academic");
  const tKinds = useTranslations("academic.kinds");
  const tApi = useTranslations("common.apiErrors");
  const lifecycle = useLifecycle();
  const remove = useDeleteNode();
  const [message, setMessage] = useState<{ tone: "success" | "error"; text: string }>();
  const node = detail.node;
  const kind = node.kind as NodeKind;
  const kindLabel = tKinds(kind);
  const busy = lifecycle.isPending || remove.isPending;

  const run = async (operation: LifecycleOperation) => {
    setMessage(undefined);
    try {
      await lifecycle.mutateAsync({ kind, id: node.id, operation, version: node.version });
      setMessage({ tone: "success", text: t(`lifecycle.done.${operation}`, { kind: kindLabel }) });
    } catch (error) {
      setMessage({ tone: "error", text: academicErrorMessage(error, t, (key) => tApi(key)) });
    }
  };

  const destroy = async () => {
    setMessage(undefined);
    try {
      await remove.mutateAsync({ kind, id: node.id, version: node.version });
      onDeleted();
    } catch (error) {
      setMessage({ tone: "error", text: academicErrorMessage(error, t, (key) => tApi(key)) });
    }
  };

  const status = node.status;
  const deletable = status === "Draft" && !detail.firstPublishedAt;

  return (
    <section
      aria-labelledby="lifecycle-heading"
      className="grid gap-3 rounded-xl border bg-card p-4 sm:p-6"
    >
      <h2 id="lifecycle-heading" className="text-lg font-semibold">
        {t("lifecycle.title")}
      </h2>
      <p className="text-sm text-muted-foreground">{t(`lifecycle.explain.${status}`)}</p>
      <div className="flex flex-wrap gap-2">
        {status === "Draft" && canPublish ? (
          <Button
            type="button"
            disabled={busy}
            onClick={() => void run("publish")}
            className="focus-visible:ring-ring"
          >
            {t("lifecycle.publish")}
          </Button>
        ) : null}
        {status === "Published" && canPublish ? (
          <ConfirmButton
            label={t("lifecycle.unpublish")}
            title={t("lifecycle.confirm.unpublishTitle", { kind: kindLabel })}
            description={t("lifecycle.confirm.unpublishDescription")}
            confirmLabel={t("lifecycle.unpublish")}
            disabled={busy}
            onConfirm={() => void run("unpublish")}
          />
        ) : null}
        {status === "Draft" || (status === "Published" && canPublish) ? (
          <ConfirmButton
            label={t("lifecycle.archive")}
            title={t("lifecycle.confirm.archiveTitle", { kind: kindLabel })}
            description={t("lifecycle.confirm.archiveDescription")}
            confirmLabel={t("lifecycle.archive")}
            disabled={busy}
            onConfirm={() => void run("archive")}
          />
        ) : null}
        {status === "Archived" ? (
          <Button
            type="button"
            variant="outline"
            disabled={busy}
            onClick={() => void run("restore")}
            className="focus-visible:ring-ring"
          >
            {t("lifecycle.restore")}
          </Button>
        ) : null}
        {deletable ? (
          <ConfirmButton
            label={t("lifecycle.delete")}
            title={t("lifecycle.confirm.deleteTitle", { kind: kindLabel })}
            description={t("lifecycle.confirm.deleteDescription")}
            confirmLabel={t("lifecycle.delete")}
            destructive
            disabled={busy}
            onConfirm={() => void destroy()}
          />
        ) : null}
      </div>
      {!canPublish && status !== "Archived" ? (
        <p className="text-sm text-muted-foreground">{t("lifecycle.publishPermissionNeeded")}</p>
      ) : null}
      {message ? (
        <Alert
          variant={message.tone === "success" ? "success" : "destructive"}
          role={message.tone === "success" ? "status" : "alert"}
        >
          <AlertDescription>{message.text}</AlertDescription>
        </Alert>
      ) : null}
    </section>
  );
}
