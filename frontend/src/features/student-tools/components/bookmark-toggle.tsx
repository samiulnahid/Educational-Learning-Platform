"use client";

import { useState } from "react";
import { BookmarkCheckIcon, BookmarkIcon } from "lucide-react";
import { useTranslations } from "next-intl";

import { Button } from "@/components/ui/button";
import { studentToolErrorMessage } from "@/features/student-tools/labels";
import { useBookmarkStatus, useToggleBookmark } from "@/features/student-tools/queries";
import type { BookmarkKind } from "@/features/student-tools/schemas";

/**
 * L9a: bookmarks a lesson, practice quiz or test for the signed-in Student, or removes the bookmark. Shown on the
 * target's own page or row, also when it is Locked (a bookmark grants nothing: opening the target keeps every access
 * check). The API decides whether it may be bookmarked; its refusal (the limit, a target no longer visible) is shown
 * next to the button. `name` names the target for screen readers when several toggles share a page.
 */
export function BookmarkToggle({
  kind,
  targetId,
  name,
  size = "sm",
}: {
  kind: BookmarkKind;
  targetId: string;
  name?: string;
  size?: "sm" | "default";
}) {
  const t = useTranslations("studentTools.bookmark");
  const tTools = useTranslations("studentTools");
  const tApi = useTranslations("common.apiErrors");
  const status = useBookmarkStatus(kind, targetId);
  const toggle = useToggleBookmark(kind, targetId);
  const [error, setError] = useState<string>();

  // The status could not be read: no button rather than a wrong one (the page itself keeps working).
  if (status.isError && !status.data) return null;
  const bookmarked = status.data?.bookmarked ?? false;
  const label = bookmarked ? t("remove") : t("add");

  return (
    <span
      className="inline-flex flex-wrap items-center gap-2"
      data-testid="bookmark-toggle"
      data-kind={kind}
    >
      <Button
        type="button"
        variant={bookmarked ? "secondary" : "outline"}
        size={size}
        aria-pressed={bookmarked}
        aria-label={name ? `${label}: ${name}` : label}
        disabled={!status.data || toggle.isPending}
        onClick={() => {
          setError(undefined);
          void toggle
            .mutateAsync(bookmarked)
            .catch((failure: unknown) =>
              setError(studentToolErrorMessage(failure, tTools, (key) => tApi(key))),
            );
        }}
      >
        {bookmarked ? (
          <BookmarkCheckIcon aria-hidden="true" className="size-4" />
        ) : (
          <BookmarkIcon aria-hidden="true" className="size-4" />
        )}
        {bookmarked ? t("bookmarked") : t("bookmark")}
      </Button>
      {error ? (
        <span role="alert" className="text-xs text-destructive" data-testid="bookmark-error">
          {error}
        </span>
      ) : null}
    </span>
  );
}
