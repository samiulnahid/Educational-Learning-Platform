"use client";

import { useId, useState } from "react";
import { ChevronDownIcon, FileTextIcon, LockIcon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";

import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { PageHeader } from "@/components/shared/page-header";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Paging } from "@/features/academic/components/node-list";
import { classLabelKey } from "@/features/academic/labels";
import type { AnchorKind } from "@/features/content/api";
import { MarkdownPreview } from "@/features/content/components/markdown-preview";
import {
  FallbackNote,
  linkClass,
  LoadFailure,
  StudentTrail,
} from "@/features/student-academic/components/student-academic-pages";
import { myClassesHref } from "@/features/student-academic/labels";
import { useMyClasses } from "@/features/student-academic/queries";
import type { MyContentItem } from "@/features/student-content/api";
import { isSubscriptionRequired, myContentItemHref } from "@/features/student-content/labels";
import { useMyContent, useMyContentItem } from "@/features/student-content/queries";
import type { Locale } from "@/i18n/locales";
import { Link } from "@/i18n/link";
import { formatDate } from "@/lib/format";

/**
 * Student lessons (C.2): the published lessons of an academic item, opened on demand, and the reader of one lesson.
 * The API decides every answer (approved class access first, then a subscription for anything that is not a free
 * preview); a locked lesson shows its title and a lock, never its text. Nothing here is authorization.
 */

/** A "Lessons" toggle that loads the published lessons of one academic item when it is opened. */
export function AnchorLessons({
  anchorKind,
  anchorId,
  name,
}: {
  anchorKind: AnchorKind;
  anchorId: string;
  name: string;
}) {
  const t = useTranslations("studentAcademic.content");
  const [open, setOpen] = useState(false);
  const regionId = useId();
  return (
    <div className="grid gap-2" data-testid="student-lessons">
      <div>
        <Button
          type="button"
          variant="ghost"
          size="sm"
          aria-expanded={open}
          aria-controls={regionId}
          aria-label={open ? t("hideFor", { name }) : t("showFor", { name })}
          onClick={() => setOpen((value) => !value)}
        >
          <FileTextIcon aria-hidden="true" className="size-4" />
          {open ? t("hide") : t("show")}
          <ChevronDownIcon
            aria-hidden="true"
            className={
              open ? "size-4 rotate-180 transition-transform" : "size-4 transition-transform"
            }
          />
        </Button>
      </div>
      <div id={regionId} hidden={!open}>
        {open ? <LessonList anchorKind={anchorKind} anchorId={anchorId} name={name} /> : null}
      </div>
    </div>
  );
}

function LessonList({
  anchorKind,
  anchorId,
  name,
}: {
  anchorKind: AnchorKind;
  anchorId: string;
  name: string;
}) {
  const t = useTranslations("studentAcademic.content");
  const [page, setPage] = useState(1);
  const lessons = useMyContent(anchorKind, anchorId, page);

  if (lessons.isError && !lessons.data) {
    return (
      <LoadFailure
        headingLevel="h3"
        title={t("listErrorTitle")}
        error={lessons.error}
        onRetry={() => void lessons.refetch()}
      />
    );
  }
  if (!lessons.data) return <LoadingSkeleton variant="list" label={t("loading")} />;
  if (lessons.data.items.length === 0)
    return <p className="text-sm text-muted-foreground">{t("empty")}</p>;

  const anyLocked = lessons.data.items.some((lesson) => lesson.access === "Locked");
  return (
    <div className="grid gap-2">
      <ul
        aria-label={t("listLabel", { name })}
        aria-busy={lessons.isFetching}
        className="grid gap-2 border-s-2 ps-4"
      >
        {lessons.data.items.map((lesson) => (
          <li key={lesson.id}>
            <LessonEntry lesson={lesson} />
          </li>
        ))}
      </ul>
      {anyLocked ? <p className="text-xs text-muted-foreground">{t("lockedNote")}</p> : null}
      <Paging
        page={lessons.data.page}
        pages={lessons.data.totalPages}
        total={lessons.data.totalCount}
        onPage={setPage}
      />
    </div>
  );
}

function LessonEntry({ lesson }: { lesson: MyContentItem }) {
  const t = useTranslations("studentAcademic.content");
  const title = <span lang={lesson.text.language}>{lesson.text.title}</span>;
  return (
    <div
      className="flex flex-wrap items-center gap-2 text-sm"
      data-testid="student-lesson"
      data-access={lesson.access}
    >
      {lesson.access === "Locked" ? (
        <>
          <LockIcon aria-hidden="true" className="size-4 text-muted-foreground" />
          <span className="text-muted-foreground">{title}</span>
          <Badge variant="outline">{t("access.Locked")}</Badge>
        </>
      ) : (
        <>
          <FileTextIcon aria-hidden="true" className="size-4 text-muted-foreground" />
          <Link href={myContentItemHref(lesson.id)} className={linkClass}>
            {title}
          </Link>
          {lesson.access === "Preview" ? (
            <Badge variant="success">{t("access.Preview")}</Badge>
          ) : null}
        </>
      )}
      <FallbackNote text={lesson.text} inline />
    </div>
  );
}

// ---- The reader of one lesson ------------------------------------------------------------------------

export function MyContentItemPage({ itemId }: { itemId: string }) {
  const t = useTranslations("studentAcademic");
  const tAcademic = useTranslations("academic");
  const locale = useLocale() as Locale;
  const item = useMyContentItem(itemId);
  const classes = useMyClasses();

  if (item.isError && !item.data) {
    if (isSubscriptionRequired(item.error)) {
      return (
        <ErrorState
          headingLevel="h1"
          title={t("content.lockedTitle")}
          message={t("content.lockedDescription")}
          actions={
            <Button asChild variant="outline">
              <Link href={myClassesHref}>{t("states.backToClasses")}</Link>
            </Button>
          }
        />
      );
    }
    return <LoadFailure headingLevel="h1" error={item.error} onRetry={() => void item.refetch()} />;
  }
  if (!item.data) return <LoadingSkeleton variant="page" label={t("states.loading")} />;

  const lesson = item.data;
  const schoolClass = classes.data?.items.find((candidate) => candidate.id === lesson.classId);
  return (
    <div className="grid gap-6">
      <StudentTrail
        schoolClass={
          schoolClass
            ? { id: schoolClass.id, label: tAcademic(classLabelKey(schoolClass.grade)) }
            : undefined
        }
        current={<span lang={lesson.language}>{lesson.title}</span>}
      />
      <PageHeader
        title={<span lang={lesson.language}>{lesson.title}</span>}
        description={
          lesson.publishedAt
            ? t("content.publishedAt", { date: formatDate(lesson.publishedAt, locale, "short") })
            : undefined
        }
      />
      <div className="flex flex-wrap items-center gap-2">
        {lesson.access === "Preview" ? (
          <Badge variant="success">{t("content.access.Preview")}</Badge>
        ) : null}
        <FallbackNote text={lesson} inline />
      </div>
      {lesson.access === "Preview" ? (
        <p className="text-sm text-muted-foreground">{t("content.previewNote")}</p>
      ) : null}
      <article className="rounded-xl border bg-card p-4" aria-label={t("content.textLabel")}>
        <MarkdownPreview markdown={lesson.body} lang={lesson.language} />
      </article>
      <div>
        <Button asChild variant="outline">
          <Link href={myClassesHref}>{t("states.backToClasses")}</Link>
        </Button>
      </div>
    </div>
  );
}
