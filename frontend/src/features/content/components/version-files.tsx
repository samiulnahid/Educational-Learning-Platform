"use client";

import { useId, useRef, useState } from "react";
import { useLocale, useTranslations } from "next-intl";

import { Button } from "@/components/ui/button";
import { ConfirmButton } from "@/features/academic/components/confirm-button";
import {
  ASSET_ACCEPT,
  ASSET_MAX_BYTES,
  ASSET_MAX_PER_VERSION,
  checkAssetFile,
} from "@/features/content/api";
import type { ActionMessage } from "@/features/content/components/text-note-editor";
import { useDeleteAsset, useDownloadAsset, useUploadAsset } from "@/features/content/queries";
import type { ContentAsset, ContentVersion } from "@/features/content/schemas";
import type { Locale } from "@/i18n/locales";
import { CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";
import { formatDate, formatNumber } from "@/lib/format";

const MEGABYTE = 1024 * 1024;

/** "820 KB" or "2.5 MB", Western digits in both languages; never "0 KB" for a non-empty file. */
export function formatFileSize(
  bytes: number,
  locale: Locale,
  t: (key: "files.sizeKb" | "files.sizeMb", values: { size: string }) => string,
): string {
  return bytes < MEGABYTE
    ? t("files.sizeKb", {
        size: formatNumber(Math.max(1, Math.round(bytes / 1024)), locale, "integer"),
      })
    : t("files.sizeMb", {
        size: formatNumber(Math.round((bytes / MEGABYTE) * 10) / 10, locale, "decimal"),
      });
}

/**
 * The files of one version (OB-61): name, type, size and upload time from the item's own answer (metadata only),
 * a download for everyone who can see the version, and upload and delete only where the API allows them (the
 * caller's own Draft, with `content.author`). The API checks every request again; the checks here only explain a
 * problem early. An upload shows its progress and can be cancelled; the page stays usable meanwhile.
 */
export function VersionFiles({
  itemId,
  version,
  canManage,
  onDone,
  onError,
}: {
  itemId: string;
  version: ContentVersion;
  canManage: boolean;
  onDone: (message: ActionMessage) => void;
  onError: (error: unknown) => void;
}) {
  const t = useTranslations("content");
  const locale = useLocale() as Locale;
  const upload = useUploadAsset();
  const remove = useDeleteAsset();
  const download = useDownloadAsset();
  const [progress, setProgress] = useState<{ name: string; percent: number }>();
  const [problem, setProblem] = useState<string>();
  const controller = useRef<AbortController | undefined>(undefined);
  const input = useRef<HTMLInputElement>(null);
  const baseId = useId();
  const assets = version.assets;
  const full = assets.length >= ASSET_MAX_PER_VERSION;
  const uploading = progress !== undefined;
  const busy = uploading || remove.isPending;

  async function choose(file: File | undefined) {
    setProblem(undefined);
    if (!file) return;
    const issue = await checkAssetFile(file, assets.length);
    if (issue) {
      setProblem(t(`files.problems.${issue}`, { name: file.name }));
      clearInput();
      return;
    }

    const abort = new AbortController();
    controller.current = abort;
    setProgress({ name: file.name, percent: 0 });
    try {
      await upload.mutateAsync({
        itemId,
        versionId: version.id,
        file,
        signal: abort.signal,
        onProgress: ({ loaded, total }) => {
          const percent = total > 0 ? Math.min(100, Math.floor((loaded * 100) / total)) : 0;
          // Re-render only when the shown percentage changes.
          setProgress((current) =>
            current && current.percent !== percent ? { ...current, percent } : current,
          );
        },
      });
      onDone({ tone: "success", text: t("files.uploaded", { name: file.name }) });
    } catch (error) {
      if (isApiError(error) && error.code === CLIENT_ERROR_CODES.aborted) {
        setProblem(t("files.cancelled", { name: file.name }));
      } else {
        onError(error);
      }
    } finally {
      controller.current = undefined;
      setProgress(undefined);
      clearInput();
    }
  }

  function clearInput() {
    if (input.current) input.current.value = "";
  }

  const headingId = `${baseId}-heading`;
  const hintId = `${baseId}-hint`;
  return (
    <section aria-labelledby={headingId} className="grid gap-2">
      <p id={headingId} className="text-sm font-medium">
        {t("files.heading", {
          count: formatNumber(assets.length, locale, "integer"),
          max: formatNumber(ASSET_MAX_PER_VERSION, locale, "integer"),
        })}
      </p>
      {assets.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t("files.empty")}</p>
      ) : (
        <ul className="grid gap-2" aria-labelledby={headingId}>
          {assets.map((asset) => (
            <FileRow
              key={asset.id}
              asset={asset}
              locale={locale}
              canDelete={canManage}
              busy={busy}
              downloading={download.isPending && download.variables?.assetId === asset.id}
              onDownload={() =>
                void download
                  .mutateAsync({ itemId, versionId: version.id, assetId: asset.id })
                  .then((present) => {
                    if (!present)
                      onDone({ tone: "error", text: t("errors.content_asset_not_found") });
                  }, onError)
              }
              onDelete={() =>
                void remove
                  .mutateAsync({ itemId, versionId: version.id, assetId: asset.id })
                  .then(
                    () =>
                      onDone({
                        tone: "success",
                        text: t("files.deleted", { name: asset.fileName }),
                      }),
                    onError,
                  )
              }
            />
          ))}
        </ul>
      )}

      {canManage ? (
        <div className="grid gap-2 rounded-lg border border-dashed p-3">
          <label htmlFor={`${baseId}-input`} className="text-sm font-medium">
            {t("files.add")}
          </label>
          <p id={hintId} className="text-xs text-muted-foreground">
            {t("files.hint", {
              maxMb: formatNumber(ASSET_MAX_BYTES / MEGABYTE, locale, "integer"),
              max: formatNumber(ASSET_MAX_PER_VERSION, locale, "integer"),
            })}
          </p>
          <input
            ref={input}
            id={`${baseId}-input`}
            type="file"
            accept={ASSET_ACCEPT}
            aria-describedby={hintId}
            disabled={busy || full}
            onChange={(event) => void choose(event.currentTarget.files?.[0])}
            className="text-sm file:mr-3 file:rounded-md file:border file:bg-background file:px-3 file:py-1 disabled:opacity-60"
          />
          {full ? <p className="text-xs text-muted-foreground">{t("files.full")}</p> : null}
          {progress ? (
            <div className="flex flex-wrap items-center gap-2" role="status">
              <progress
                value={progress.percent}
                max={100}
                aria-label={t("files.uploading", { name: progress.name })}
                className="h-2 w-48"
              />
              <span className="text-xs">
                {t("files.progress", {
                  percent: formatNumber(progress.percent, locale, "integer"),
                })}
              </span>
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => controller.current?.abort()}
                className="focus-visible:ring-ring"
              >
                {t("files.cancel")}
              </Button>
            </div>
          ) : null}
          {problem ? (
            <p role="alert" className="text-sm text-destructive">
              {problem}
            </p>
          ) : null}
        </div>
      ) : null}
    </section>
  );
}

function FileRow({
  asset,
  locale,
  canDelete,
  busy,
  downloading,
  onDownload,
  onDelete,
}: {
  asset: ContentAsset;
  locale: Locale;
  canDelete: boolean;
  busy: boolean;
  downloading: boolean;
  onDownload: () => void;
  onDelete: () => void;
}) {
  const t = useTranslations("content");
  const uploadedAt = `${formatDate(asset.createdAt, locale, "long")} ${formatDate(asset.createdAt, locale, "time")}`;
  return (
    <li className="flex flex-wrap items-center gap-x-3 gap-y-1 rounded-lg border p-2 text-sm">
      <span className="min-w-0 font-medium break-all">{asset.fileName}</span>
      <span className="text-xs text-muted-foreground">
        {t(`files.kinds.${asset.kind}`)} · {formatFileSize(asset.sizeBytes, locale, t)} ·{" "}
        {t("files.uploadedAt", { date: uploadedAt })}
      </span>
      <span className="ms-auto flex gap-2">
        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={downloading}
          aria-label={t("files.downloadNamed", { name: asset.fileName })}
          onClick={onDownload}
          className="focus-visible:ring-ring"
        >
          {t("files.download")}
        </Button>
        {canDelete ? (
          <ConfirmButton
            label={t("files.delete")}
            title={t("files.confirmDeleteTitle")}
            description={t("files.confirmDeleteDescription", { name: asset.fileName })}
            confirmLabel={t("files.delete")}
            destructive
            disabled={busy}
            onConfirm={onDelete}
          />
        ) : null}
      </span>
    </li>
  );
}
