"use client";

import { useState } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { useLocale, useTranslations } from "next-intl";

import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { PageHeader } from "@/components/shared/page-header";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import type { AnchorKind } from "@/features/content/api";
import { ItemStatusBadge, PreviewBadge } from "@/features/content/components/badges";
import { TextNoteEditor } from "@/features/content/components/text-note-editor";
import { type ContentAbilities, contentErrorMessage, itemHref } from "@/features/content/labels";
import { useContentItems, useCreateTextNote } from "@/features/content/queries";
import type { Locale } from "@/i18n/locales";
import { localizeHref } from "@/i18n/paths";
import { formatDate } from "@/lib/format";
import { isApiError } from "@/lib/api/errors";

/**
 * Admin › Learning content of one anchor (C0): the TextNotes anchored to a class, subject, chapter, topic
 * or subtopic that the caller may see (the API applies the read rules and the class scope; an anchor
 * outside the scope is answered as not found), and — with `content.author` — a form for a new TextNote.
 */
export function AnchorContentPage({
  anchorKind,
  anchorId,
  abilities,
  languages,
  defaultLanguage,
}: {
  anchorKind: AnchorKind;
  anchorId: string;
  abilities: ContentAbilities;
  languages: readonly string[];
  defaultLanguage: string;
}) {
  const t = useTranslations("content");
  const tApi = useTranslations("common.apiErrors");
  const locale = useLocale() as Locale;
  const router = useRouter();
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const [error, setError] = useState<string>();
  const items = useContentItems(anchorKind, anchorId, page);
  const create = useCreateTextNote();
  const kindLabel = t(`anchorKinds.${anchorKind}`);

  if (items.isError && !items.data) {
    const notFound = isApiError(items.error) && items.error.status === 404;
    return (
      <ErrorState
        headingLevel="h1"
        title={notFound ? t("view.anchorNotFoundTitle") : t("view.loadErrorTitle")}
        message={contentErrorMessage(items.error, t, (key) => tApi(key))}
        onRetry={notFound ? undefined : () => void items.refetch()}
      />
    );
  }
  if (!items.data) return <LoadingSkeleton variant="page" label={t("view.loading")} />;

  const data = items.data;
  return (
    <div className="grid gap-6">
      <PageHeader
        title={t("anchor.title", { kind: kindLabel })}
        description={t("anchor.description")}
        actions={
          abilities.canAuthor && !creating ? (
            <Button
              type="button"
              onClick={() => setCreating(true)}
              className="focus-visible:ring-ring"
            >
              {t("anchor.newNote")}
            </Button>
          ) : null
        }
      />
      {creating ? (
        <section
          aria-labelledby="new-note-heading"
          className="grid gap-4 rounded-xl border bg-card p-4 sm:p-6"
        >
          <h2 id="new-note-heading" className="text-lg font-semibold">
            {t("anchor.newNoteTitle")}
          </h2>
          <p className="text-sm text-muted-foreground">{t("anchor.newNoteHelp")}</p>
          <TextNoteEditor
            idPrefix="new-note"
            languages={languages}
            defaultLanguage={defaultLanguage}
            submitLabel={t("anchor.createDraft")}
            busy={create.isPending}
            onCancel={() => setCreating(false)}
            onSubmit={async (translations) => {
              setError(undefined);
              try {
                const created = await create.mutateAsync({ anchorKind, anchorId, translations });
                router.push(localizeHref(itemHref(created.item.id), locale));
              } catch (failure) {
                setError(contentErrorMessage(failure, t, (key) => tApi(key)));
              }
            }}
          />
          {error ? (
            <Alert variant="destructive" role="alert">
              <AlertDescription>{error}</AlertDescription>
            </Alert>
          ) : null}
        </section>
      ) : null}
      <section aria-labelledby="items-heading" className="grid gap-3">
        <h2 id="items-heading" className="text-lg font-semibold">
          {t("anchor.itemsHeading")}
        </h2>
        {data.items.length === 0 ? (
          <EmptyState
            title={t("anchor.emptyTitle")}
            description={t("anchor.emptyDescription")}
            headingLevel="h3"
          />
        ) : (
          <ul className="grid gap-2">
            {data.items.map((item) => (
              <li
                key={item.id}
                className="flex flex-wrap items-center justify-between gap-2 rounded-lg border bg-card p-3"
              >
                <div className="grid gap-1">
                  <Link
                    href={localizeHref(itemHref(item.id), locale)}
                    className="font-medium underline-offset-2 hover:underline focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
                  >
                    <span lang={item.titleLanguage ?? undefined}>
                      {item.title ?? t("list.untitled")}
                    </span>
                  </Link>
                  <span className="text-xs text-muted-foreground">
                    {t("list.createdAt", { date: formatDate(item.createdAt, locale, "short") })}
                  </span>
                </div>
                <div className="flex flex-wrap gap-2">
                  <ItemStatusBadge
                    status={item.status}
                    published={Boolean(item.publishedVersionId)}
                  />
                  {item.isPreview ? <PreviewBadge /> : null}
                </div>
              </li>
            ))}
          </ul>
        )}
        {data.totalPages > 1 ? (
          <nav aria-label={t("list.pagination")} className="flex items-center gap-2">
            <Button
              type="button"
              variant="outline"
              disabled={page <= 1 || items.isFetching}
              onClick={() => setPage((value) => value - 1)}
            >
              {t("list.previous")}
            </Button>
            <span className="text-sm">{t("list.pageOf", { page, total: data.totalPages })}</span>
            <Button
              type="button"
              variant="outline"
              disabled={page >= data.totalPages || items.isFetching}
              onClick={() => setPage((value) => value + 1)}
            >
              {t("list.next")}
            </Button>
          </nav>
        ) : null}
      </section>
    </div>
  );
}
