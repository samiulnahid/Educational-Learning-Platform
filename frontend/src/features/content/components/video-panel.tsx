"use client";

import { useEffect, useId, useRef, useState } from "react";
import { useLocale, useTranslations } from "next-intl";

import { Button } from "@/components/ui/button";
import { ConfirmButton } from "@/features/academic/components/confirm-button";
import { UnsupportedVideoUploadError } from "@/features/content/api";
import type { ActionMessage } from "@/features/content/components/text-note-editor";
import { formatFileSize } from "@/features/content/components/version-files";
import {
  usePreviewVideo,
  useRefreshVideo,
  useRemoveVideo,
  useUploadVideo,
} from "@/features/content/queries";
import type { ContentVersion, ContentVideo, ContentVideoPreview } from "@/features/content/schemas";
import type { Locale } from "@/i18n/locales";
import { CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";
import { formatDate, formatNumber } from "@/lib/format";

/** How often a processing video's status is checked again while this page is open. */
export const VIDEO_POLL_MS = 5000;
/** At most this many automatic checks per visit (then the author checks by hand). */
const VIDEO_POLL_LIMIT = 60;

const PENDING: readonly ContentVideo["status"][] = ["Reserved", "AwaitingUpload", "Processing"];

/**
 * L3.1: the video of one version of a video lesson. Everyone who can see the version sees its status (uploading,
 * processing, ready, failed), size, duration and the platform's limits; the author of the Draft (with
 * `content.author`) uploads a video (an upload address is reserved for the Draft, then the file goes straight to it,
 * with progress and cancel), replaces or removes it; anyone who can see a ready video may open a short-lived staff
 * preview (reviewers preview exactly what was submitted). The provider's own ids never reach this page. A processing
 * video is checked again every few seconds while the page is open. The API decides every request.
 */
export function VideoPanel({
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
  const upload = useUploadVideo();
  const refresh = useRefreshVideo();
  const remove = useRemoveVideo();
  const preview = usePreviewVideo();
  const [progress, setProgress] = useState<{ name: string; percent: number }>();
  const [problem, setProblem] = useState<string>();
  const [shown, setShown] = useState<ContentVideoPreview>();
  const controller = useRef<AbortController | undefined>(undefined);
  const input = useRef<HTMLInputElement>(null);
  const polls = useRef(0);
  const baseId = useId();
  const video = version.video ?? undefined;
  const uploading = progress !== undefined;
  const busy = uploading || remove.isPending || refresh.isPending;
  const status = video?.status;

  // A processing video is checked again while the page is open: one check VIDEO_POLL_MS after the previous one has
  // settled (and the item has been reloaded), never two at once, at most VIDEO_POLL_LIMIT per video. Each automatic
  // check re-arms the timer explicitly when it settles (`settledChecks`; its own callbacks do not run after unmount),
  // not by watching `refresh.isPending`, whose short true state may never render. While any check (a manual one too)
  // is running, no timer is set. A failed check counts too (no error is shown; the manual check reports errors), so
  // errors cannot loop. Unmounting, another video or another status clears the pending timer.
  const refreshMutate = refresh.mutate;
  const refreshing = refresh.isPending;
  const [settledChecks, setSettledChecks] = useState(0);
  const videoId = video?.id;
  const polledVideo = useRef(videoId);
  useEffect(() => {
    if (polledVideo.current !== videoId) {
      polledVideo.current = videoId;
      polls.current = 0;
    }
    if (status !== "Processing" || uploading || refreshing || polls.current >= VIDEO_POLL_LIMIT) {
      return;
    }
    const timer = window.setTimeout(() => {
      polls.current += 1;
      refreshMutate(
        { itemId, versionId: version.id },
        { onSettled: () => setSettledChecks((count) => count + 1) },
      );
    }, VIDEO_POLL_MS);
    return () => window.clearTimeout(timer);
  }, [status, uploading, refreshing, settledChecks, videoId, itemId, version.id, refreshMutate]);

  async function choose(file: File | undefined) {
    setProblem(undefined);
    setShown(undefined);
    if (!file) return;
    if (file.size === 0) {
      setProblem(t("video.problems.empty", { name: file.name }));
      clearInput();
      return;
    }
    // The limit of the current video, if any (the platform's limit; the API checks again).
    if (video && file.size > video.maxBytes) {
      setProblem(
        t("video.problems.tooLarge", {
          name: file.name,
          max: formatFileSize(video.maxBytes, locale, t),
        }),
      );
      clearInput();
      return;
    }

    const abort = new AbortController();
    controller.current = abort;
    setProgress({ name: file.name, percent: 0 });
    polls.current = 0;
    try {
      await upload.mutateAsync({
        itemId,
        versionId: version.id,
        version: version.version,
        file,
        signal: abort.signal,
        onProgress: ({ loaded, total }) => {
          const percent = total > 0 ? Math.min(100, Math.floor((loaded * 100) / total)) : 0;
          setProgress((current) =>
            current && current.percent !== percent ? { ...current, percent } : current,
          );
        },
      });
      onDone({ tone: "success", text: t("video.uploaded", { name: file.name }) });
    } catch (error) {
      if (isApiError(error) && error.code === CLIENT_ERROR_CODES.aborted) {
        setProblem(t("video.cancelled", { name: file.name }));
      } else if (error instanceof UnsupportedVideoUploadError) {
        setProblem(t("video.problems.unsupportedUpload"));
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
        {t("video.heading")}
      </p>
      {!video ? (
        <p className="text-sm text-muted-foreground">{t("video.none")}</p>
      ) : (
        <div className="grid gap-1 rounded-lg border p-3 text-sm" data-testid="video-status">
          <p>
            <span className="font-medium">{t("video.status")}: </span>
            <span>{t(`video.statuses.${video.status}`)}</span>
            {video.failureCode ? (
              <span className="text-destructive">
                {" "}
                · {t(`video.failures.${video.failureCode}`)}
              </span>
            ) : null}
          </p>
          {video.sizeBytes ? (
            <p className="text-muted-foreground">
              {t("video.size", { size: formatFileSize(video.sizeBytes, locale, t) })}
            </p>
          ) : null}
          {video.durationSeconds != null ? (
            <p className="text-muted-foreground">
              {t("video.duration", { duration: formatDuration(video.durationSeconds, locale) })}
            </p>
          ) : null}
          {video.uploadExpiresAt ? (
            <p className="text-muted-foreground">
              {t("video.uploadExpires", {
                date: `${formatDate(video.uploadExpiresAt, locale, "long")} ${formatDate(video.uploadExpiresAt, locale, "time")}`,
              })}
            </p>
          ) : null}
          <p className="text-xs text-muted-foreground">
            {t("video.limits", {
              size: formatFileSize(video.maxBytes, locale, t),
              duration: formatDuration(video.maxDurationSeconds, locale),
            })}
          </p>
          {status === "Ready" ? null : (
            <p className="text-xs text-muted-foreground">{t("video.notReadyHelp")}</p>
          )}
          <div className="flex flex-wrap gap-2 pt-1">
            {status && PENDING.includes(status) ? (
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={busy}
                onClick={() =>
                  void refresh.mutateAsync({ itemId, versionId: version.id }).then(
                    (current) =>
                      onDone({
                        tone: "success",
                        text: t("video.refreshed", {
                          status: t(`video.statuses.${current.status}`),
                        }),
                      }),
                    onError,
                  )
                }
                className="focus-visible:ring-ring"
              >
                {t("video.refresh")}
              </Button>
            ) : null}
            {status === "Ready" ? (
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={preview.isPending}
                onClick={() =>
                  void preview
                    .mutateAsync({ itemId, versionId: version.id })
                    .then(setShown, onError)
                }
                className="focus-visible:ring-ring"
              >
                {t("video.preview")}
              </Button>
            ) : null}
            {canManage ? (
              <ConfirmButton
                label={t("video.remove")}
                title={t("video.confirmRemoveTitle")}
                description={t("video.confirmRemoveDescription")}
                confirmLabel={t("video.remove")}
                destructive
                disabled={busy}
                onConfirm={() =>
                  void remove
                    .mutateAsync({ itemId, versionId: version.id })
                    .then(() => onDone({ tone: "success", text: t("video.removed") }), onError)
                }
              />
            ) : null}
          </div>
          {shown ? <VideoPreview preview={shown} locale={locale} /> : null}
        </div>
      )}

      {canManage ? (
        <div className="grid gap-2 rounded-lg border border-dashed p-3">
          <label htmlFor={`${baseId}-input`} className="text-sm font-medium">
            {video ? t("video.replace") : t("video.add")}
          </label>
          <p id={hintId} className="text-xs text-muted-foreground">
            {t("video.hint")}
          </p>
          <input
            ref={input}
            id={`${baseId}-input`}
            type="file"
            accept="video/*"
            aria-describedby={hintId}
            disabled={busy}
            onChange={(event) => void choose(event.currentTarget.files?.[0])}
            className="text-sm file:mr-3 file:rounded-md file:border file:bg-background file:px-3 file:py-1 disabled:opacity-60"
          />
          {progress ? (
            <div className="flex flex-wrap items-center gap-2" role="status">
              <progress
                value={progress.percent}
                max={100}
                aria-label={t("video.uploading", { name: progress.name })}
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

/**
 * The staff preview. The development provider has nothing to play, so it shows a placeholder; a real provider's player
 * (an https address, opened in a new tab without the page's context) comes with L3.2. Nothing else is ever opened.
 */
function VideoPreview({ preview, locale }: { preview: ContentVideoPreview; locale: Locale }) {
  const t = useTranslations("content.video");
  const expires = `${formatDate(preview.expiresAt, locale, "long")} ${formatDate(preview.expiresAt, locale, "time")}`;
  const secure = /^https:\/\//.test(preview.url);
  return (
    <div role="status" className="mt-2 grid gap-1 rounded-md border bg-muted/40 p-3">
      {preview.provider === "Fake" || !secure ? (
        <p>{t("previewPlaceholder")}</p>
      ) : (
        <a
          href={preview.url}
          target="_blank"
          rel="noopener noreferrer"
          className="font-medium text-primary underline underline-offset-2 focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
        >
          {t("previewOpen")}
        </a>
      )}
      <p className="text-xs text-muted-foreground">{t("previewExpires", { date: expires })}</p>
    </div>
  );
}

/** "10:05" (minutes and seconds) or "1:02:03", Western digits in both languages. */
export function formatDuration(totalSeconds: number, locale: Locale): string {
  const hours = Math.floor(totalSeconds / 3600);
  const minutes = Math.floor((totalSeconds % 3600) / 60);
  const seconds = totalSeconds % 60;
  const two = (value: number) => formatNumber(value, locale, "integer").padStart(2, "0");
  return hours > 0
    ? `${formatNumber(hours, locale, "integer")}:${two(minutes)}:${two(seconds)}`
    : `${formatNumber(minutes, locale, "integer")}:${two(seconds)}`;
}
