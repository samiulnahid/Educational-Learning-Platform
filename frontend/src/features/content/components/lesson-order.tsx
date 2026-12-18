"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";

import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { LESSON_ORDER_MAX_ITEMS, type AnchorKind } from "@/features/content/api";
import {
  ItemStatusBadge,
  LessonKindBadge,
  PreviewBadge,
} from "@/features/content/components/badges";
import type { ActionMessage } from "@/features/content/components/text-note-editor";
import { contentErrorMessage } from "@/features/content/labels";
import { useLessonOrder, useReorderLessons } from "@/features/content/queries";
import type { ContentItemSummary } from "@/features/content/schemas";

/** Moves the entry at `index` one place up (`-1`) or down (`+1`); the same list when it cannot move. */
export function moveEntry<T>(entries: readonly T[], index: number, step: -1 | 1): T[] {
  const target = index + step;
  if (index < 0 || index >= entries.length || target < 0 || target >= entries.length) {
    return [...entries];
  }
  const next = [...entries];
  const moved = next[index] as T;
  next[index] = next[target] as T;
  next[target] = moved;
  return next;
}

/**
 * Whether an order of `count` lessons can be saved: the API takes at most {@link LESSON_ORDER_MAX_ITEMS} ids, so a
 * longer list is never sent (nor cut short, which the API would refuse as a different set of lessons).
 */
export function canSaveLessonOrder(count: number): boolean {
  return count <= LESSON_ORDER_MAX_ITEMS;
}

/**
 * L2.1: the order in which Students see the lessons (TextNotes) of one anchor. Everyone with a content permission sees
 * it (as far as they may see the lessons); holders of `content.author` move lessons up or down and save the whole new
 * order at once. Saving is not reviewed and is always audited; the API refuses a stale order (another change since this
 * list was loaded) with `content.order.conflict`, after which the list is reloaded. Lessons the caller cannot see keep
 * their places (the API moves only the listed ones among the positions they already hold).
 */
export function LessonOrderPanel({
  anchorKind,
  anchorId,
  canAuthor,
}: {
  anchorKind: AnchorKind;
  anchorId: string;
  canAuthor: boolean;
}) {
  const t = useTranslations("content");
  const tApi = useTranslations("common.apiErrors");
  const order = useLessonOrder(anchorKind, anchorId);
  const reorder = useReorderLessons();
  // The author's unsaved arrangement, with the token of the order it was made from; `undefined` when unchanged.
  const [draft, setDraft] = useState<{ version: string; ids: string[] }>();
  const [message, setMessage] = useState<ActionMessage>();

  const heading = (
    <h2 id="lesson-order-heading" className="text-lg font-semibold">
      {t("order.title")}
    </h2>
  );
  if (order.isError && !order.data) {
    return (
      <section aria-labelledby="lesson-order-heading" className="grid gap-3">
        {heading}
        <ErrorState
          headingLevel="h3"
          title={t("order.loadErrorTitle")}
          message={contentErrorMessage(order.error, t, (key) => tApi(key))}
          onRetry={() => void order.refetch()}
        />
      </section>
    );
  }
  if (!order.data) {
    return (
      <section aria-labelledby="lesson-order-heading" className="grid gap-3">
        {heading}
        <LoadingSkeleton variant="list" label={t("order.loading")} />
      </section>
    );
  }

  const data = order.data;
  // An arrangement made from an older order is dropped: the list it was made from is gone.
  const pending = draft && draft.version === data.version ? draft : undefined;
  const byId = new Map(data.items.map((item) => [item.id, item]));
  const shown: ContentItemSummary[] = pending
    ? pending.ids.flatMap((id) => {
        const item = byId.get(id);
        return item ? [item] : [];
      })
    : data.items;
  const busy = reorder.isPending;
  const saveable = canSaveLessonOrder(data.items.length);

  const move = (index: number, step: -1 | 1) => {
    setMessage(undefined);
    const next = moveEntry(
      shown.map((item) => item.id),
      index,
      step,
    );
    const unchanged = next.every((id, position) => id === data.items[position]?.id);
    setDraft(unchanged ? undefined : { version: data.version, ids: next });
  };

  const save = async () => {
    if (!pending || !saveable) return;
    setMessage(undefined);
    try {
      await reorder.mutateAsync({
        anchorKind,
        anchorId,
        itemIds: pending.ids,
        version: pending.version,
      });
      setDraft(undefined);
      setMessage({ tone: "success", text: t("order.saved") });
    } catch (failure) {
      setDraft(undefined);
      setMessage({ tone: "error", text: contentErrorMessage(failure, t, (key) => tApi(key)) });
    }
  };

  return (
    <section aria-labelledby="lesson-order-heading" className="grid gap-3">
      {heading}
      <p className="text-sm text-muted-foreground">
        {t("order.description", { kind: t(`anchorKinds.${anchorKind}`) })}
      </p>
      {!canAuthor ? <p className="text-sm text-muted-foreground">{t("order.readOnly")}</p> : null}
      {canAuthor && !saveable ? (
        <Alert data-testid="lesson-order-too-many">
          <AlertDescription>
            {t("order.tooMany", { count: data.items.length, max: LESSON_ORDER_MAX_ITEMS })}
          </AlertDescription>
        </Alert>
      ) : null}
      {shown.length === 0 ? (
        <EmptyState title={t("order.empty")} headingLevel="h3" />
      ) : (
        <ol aria-label={t("order.listLabel")} className="grid gap-2">
          {shown.map((item, index) => {
            const title = item.title ?? t("list.untitled");
            return (
              <li
                key={item.id}
                className="flex flex-wrap items-center justify-between gap-2 rounded-lg border bg-card p-3"
              >
                <div className="flex flex-wrap items-center gap-2">
                  <span className="w-8 text-sm text-muted-foreground tabular-nums">
                    {t("order.position", { position: index + 1 })}
                  </span>
                  <span className="font-medium" lang={item.titleLanguage ?? undefined}>
                    {title}
                  </span>
                  {item.kind ? <LessonKindBadge kind={item.kind} /> : null}
                  {item.publishedVersionId ? null : (
                    <ItemStatusBadge status={item.status} published={false} />
                  )}
                  {item.isPreview ? <PreviewBadge /> : null}
                </div>
                {canAuthor ? (
                  <div className="flex gap-2">
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      disabled={busy || index === 0}
                      aria-label={t("order.moveUpLabel", { title })}
                      onClick={() => move(index, -1)}
                      className="focus-visible:ring-ring"
                    >
                      {t("order.moveUp")}
                    </Button>
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      disabled={busy || index === shown.length - 1}
                      aria-label={t("order.moveDownLabel", { title })}
                      onClick={() => move(index, 1)}
                      className="focus-visible:ring-ring"
                    >
                      {t("order.moveDown")}
                    </Button>
                  </div>
                ) : null}
              </li>
            );
          })}
        </ol>
      )}
      {canAuthor && pending ? (
        <div className="flex flex-wrap items-center gap-2">
          <p className="text-sm" role="status">
            {t("order.unsaved")}
          </p>
          <Button
            type="button"
            disabled={busy || !saveable}
            onClick={() => void save()}
            className="focus-visible:ring-ring"
          >
            {t("order.save")}
          </Button>
          <Button
            type="button"
            variant="outline"
            disabled={busy}
            onClick={() => setDraft(undefined)}
            className="focus-visible:ring-ring"
          >
            {t("order.reset")}
          </Button>
        </div>
      ) : null}
      {message ? (
        message.tone === "error" ? (
          <Alert variant="destructive" role="alert">
            <AlertDescription>{message.text}</AlertDescription>
          </Alert>
        ) : (
          <p role="status" className="text-sm">
            {message.text}
          </p>
        )
      ) : null}
    </section>
  );
}
