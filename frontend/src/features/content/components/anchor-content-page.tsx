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
import {
  allowsVideo,
  type AnchorKind,
  type LessonKind,
  LESSON_KINDS,
} from "@/features/content/api";
import {
  ItemStatusBadge,
  LessonKindBadge,
  PreviewBadge,
} from "@/features/content/components/badges";
import { LessonOrderPanel } from "@/features/content/components/lesson-order";
import { CqQuestionEditor } from "@/features/content/components/cq-question-editor";
import { QuestionEditor } from "@/features/content/components/question-editor";
import { TextNoteEditor } from "@/features/content/components/text-note-editor";
import { emptyQuestionForm } from "@/features/content/question-form";
import { emptyCqForm } from "@/features/content/cq-question-form";
import { AnchorQuizzes } from "@/features/quiz/components/anchor-quizzes";
import { AnchorTests } from "@/features/test/components/anchor-tests";
import { type ContentAbilities, contentErrorMessage, itemHref } from "@/features/content/labels";
import {
  useContentItems,
  useCreateCqQuestion,
  useCreateQuestion,
  useCreateTextNote,
  useCreateVideo,
} from "@/features/content/queries";
import { Badge } from "@/components/ui/badge";
import type { Locale } from "@/i18n/locales";
import { localizeHref } from "@/i18n/paths";
import { formatDate } from "@/lib/format";
import { isApiError } from "@/lib/api/errors";

/**
 * Admin › Learning content of one anchor (C0): the TextNotes, MCQ questions (L4) and CQs (L6.2) anchored to a class, subject,
 * chapter, topic or subtopic that the caller may see (the API applies the read rules and the class scope; an anchor
 * outside the scope is answered as not found), and — with `content.author` — forms for a new TextNote, MCQ or CQ.
 * L5: the anchor's practice quizzes, for holders of `quiz.manage` or `content.preview`. L6.1: its timed tests, for holders
 * of `exam.manage` or `content.preview`. L2.1: the kind of each lesson, a kind filter, and the lesson order Students see.
 * L3.1: on a Topic or Subtopic only, a form for a new video lesson (its video is uploaded on the item page).
 */
export function AnchorContentPage(props: {
  anchorKind: AnchorKind;
  anchorId: string;
  abilities: ContentAbilities;
  languages: readonly string[];
  defaultLanguage: string;
}) {
  const t = useTranslations("content");
  const { abilities } = props;
  return (
    <div className="grid gap-8">
      {abilities.canReadContent ? (
        <AnchorItems {...props} />
      ) : (
        <PageHeader
          title={t("anchor.title", { kind: t(`anchorKinds.${props.anchorKind}`) })}
          description={t(
            abilities.canManageTests || abilities.canGrade
              ? abilities.canManageQuizzes
                ? "anchor.quizAndTestOnlyDescription"
                : "anchor.testOnlyDescription"
              : "anchor.quizOnlyDescription",
          )}
        />
      )}
      {abilities.canManageQuizzes || abilities.canPreview ? <AnchorQuizzes {...props} /> : null}
      {abilities.canManageTests || abilities.canPreview || abilities.canGrade ? (
        <AnchorTests {...props} />
      ) : null}
    </div>
  );
}

function AnchorItems({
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
  const [creating, setCreating] = useState<"note" | "question" | "cq" | "video">();
  const [error, setError] = useState<string>();
  const [kind, setKind] = useState<LessonKind>();
  const items = useContentItems(anchorKind, anchorId, page, kind);
  const create = useCreateTextNote();
  const createQuestion = useCreateQuestion();
  const createCq = useCreateCqQuestion();
  const createVideo = useCreateVideo();
  const videoAllowed = allowsVideo(anchorKind);
  const ordered = [
    defaultLanguage,
    ...languages.filter((language) => language !== defaultLanguage),
  ];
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
            <div className="flex flex-wrap gap-2">
              <Button
                type="button"
                onClick={() => setCreating("note")}
                className="focus-visible:ring-ring"
              >
                {t("anchor.newNote")}
              </Button>
              <Button
                type="button"
                variant="outline"
                onClick={() => setCreating("question")}
                className="focus-visible:ring-ring"
              >
                {t("anchor.newQuestion")}
              </Button>
              <Button
                type="button"
                variant="outline"
                onClick={() => setCreating("cq")}
                className="focus-visible:ring-ring"
              >
                {t("anchor.newCq")}
              </Button>
              {videoAllowed ? (
                <Button
                  type="button"
                  variant="outline"
                  onClick={() => setCreating("video")}
                  className="focus-visible:ring-ring"
                >
                  {t("anchor.newVideo")}
                </Button>
              ) : null}
            </div>
          ) : null
        }
      />
      {creating === "question" ? (
        <section
          aria-labelledby="new-question-heading"
          className="grid gap-4 rounded-xl border bg-card p-4 sm:p-6"
        >
          <h2 id="new-question-heading" className="text-lg font-semibold">
            {t("anchor.newQuestionTitle")}
          </h2>
          <p className="text-sm text-muted-foreground">{t("anchor.newQuestionHelp")}</p>
          <QuestionEditor
            idPrefix="new-question"
            languages={languages}
            defaultLanguage={defaultLanguage}
            initial={emptyQuestionForm([
              defaultLanguage,
              ...languages.filter((language) => language !== defaultLanguage),
            ])}
            submitLabel={t("anchor.createDraft")}
            busy={createQuestion.isPending}
            onCancel={() => setCreating(undefined)}
            onSubmit={async (input) => {
              setError(undefined);
              try {
                const created = await createQuestion.mutateAsync({
                  anchorKind,
                  anchorId,
                  ...input,
                });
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
      {creating === "cq" ? (
        <section
          aria-labelledby="new-cq-heading"
          className="grid gap-4 rounded-xl border bg-card p-4 sm:p-6"
        >
          <h2 id="new-cq-heading" className="text-lg font-semibold">
            {t("anchor.newCqTitle")}
          </h2>
          <p className="text-sm text-muted-foreground">{t("anchor.newCqHelp")}</p>
          <CqQuestionEditor
            idPrefix="new-cq"
            languages={languages}
            defaultLanguage={defaultLanguage}
            initial={emptyCqForm(ordered)}
            submitLabel={t("anchor.createDraft")}
            busy={createCq.isPending}
            onCancel={() => setCreating(undefined)}
            onSubmit={async (input) => {
              setError(undefined);
              try {
                const created = await createCq.mutateAsync({ anchorKind, anchorId, ...input });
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
      {creating === "video" && videoAllowed ? (
        <section
          aria-labelledby="new-video-heading"
          className="grid gap-4 rounded-xl border bg-card p-4 sm:p-6"
        >
          <h2 id="new-video-heading" className="text-lg font-semibold">
            {t("anchor.newVideoTitle")}
          </h2>
          <p className="text-sm text-muted-foreground">{t("anchor.newVideoHelp")}</p>
          <TextNoteEditor
            idPrefix="new-video"
            variant="video"
            languages={languages}
            defaultLanguage={defaultLanguage}
            submitLabel={t("anchor.createDraft")}
            busy={createVideo.isPending}
            onCancel={() => setCreating(undefined)}
            onSubmit={async (translations) => {
              setError(undefined);
              try {
                const created = await createVideo.mutateAsync({
                  anchorKind,
                  anchorId,
                  translations,
                });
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
      {creating === "note" ? (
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
            onCancel={() => setCreating(undefined)}
            onSubmit={async (translations, lessonKind) => {
              setError(undefined);
              try {
                const created = await create.mutateAsync({
                  anchorKind,
                  anchorId,
                  translations,
                  // The API's default is Note; only another kind is sent.
                  kind: lessonKind !== "Note" ? lessonKind : undefined,
                });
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
        <div className="grid max-w-xs gap-1">
          <label htmlFor="content-kind-filter" className="text-sm font-medium">
            {t("anchor.kindFilter")}
          </label>
          <select
            id="content-kind-filter"
            value={kind ?? ""}
            onChange={(event) => {
              setPage(1);
              setKind(event.target.value ? (event.target.value as LessonKind) : undefined);
            }}
            className="h-9 rounded-md border bg-background px-3 text-sm focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
          >
            <option value="">{t("anchor.allKinds")}</option>
            {LESSON_KINDS.map((value) => (
              <option key={value} value={value}>
                {t(`kinds.${value}`)}
              </option>
            ))}
          </select>
        </div>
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
                  {item.contentType !== "TextNote" ? (
                    <Badge variant="outline">{t(`contentTypes.${item.contentType}`)}</Badge>
                  ) : item.kind ? (
                    <LessonKindBadge kind={item.kind} />
                  ) : null}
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
      <LessonOrderPanel
        anchorKind={anchorKind}
        anchorId={anchorId}
        canAuthor={abilities.canAuthor}
      />
    </div>
  );
}
