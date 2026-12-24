"use client";

import { type ReactNode, useEffect, useState } from "react";
import {
  BookmarkIcon,
  CalendarClockIcon,
  ClipboardListIcon,
  FileTextIcon,
  ListChecksIcon,
  LockIcon,
  NotebookPenIcon,
  NotebookTextIcon,
  Trash2Icon,
} from "lucide-react";
import { useLocale, useTranslations } from "next-intl";

import { EmptyState } from "@/components/shared/empty-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { PageHeader } from "@/components/shared/page-header";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { ConfirmButton } from "@/features/academic/components/confirm-button";
import { Paging } from "@/features/academic/components/node-list";
import { classLabelKey } from "@/features/academic/labels";
import {
  FallbackNote,
  linkClass,
  LoadFailure,
} from "@/features/student-academic/components/student-academic-pages";
import { useMyClasses } from "@/features/student-academic/queries";
import {
  myClassMistakesHref,
  myMistakesHref,
  revisionAttemptHref,
} from "@/features/student-mistakes/labels";
import { useMyMistakeSummary } from "@/features/student-mistakes/queries";
import { RECENT_SIZE } from "@/features/student-tools/api";
import {
  bookmarkHref,
  myBookmarksHref,
  myNotesHref,
  noteLessonHref,
  notePreview,
  pageAfterEmptyPage,
  studentToolErrorMessage,
} from "@/features/student-tools/labels";
import {
  useDeleteNoteById,
  useMyBookmarks,
  useMyNotes,
  useRemoveBookmark,
} from "@/features/student-tools/queries";
import {
  BOOKMARK_KINDS,
  type Bookmark,
  type BookmarkKind,
  type NoteListItem,
} from "@/features/student-tools/schemas";
import { TestEntry } from "@/features/test/components/student-tests";
import { UPCOMING_DASHBOARD_SIZE } from "@/features/test/api";
import { useMyUpcomingTests } from "@/features/test/queries";
import { Link } from "@/i18n/link";
import type { Locale } from "@/i18n/locales";
import { formatDate, formatNumber } from "@/lib/format";

/**
 * Student › My bookmarks, My notes and the dashboard's sections (L9a). Everything comes from the API: the Student's own
 * bookmarks and notes in the classes it approves now, each target's state now (an Unavailable one keeps its bookmark or
 * note but shows nothing of itself), the upcoming tests (no question, no unreleased result) and the mistakes summary.
 * A link opens the target's own page, which keeps every access check: a bookmark or note grants nothing.
 */

const SELECT_CLASS =
  "h-8 min-w-0 rounded-lg border border-input bg-background px-2 py-1 text-base outline-none focus-visible:border-ring focus-visible:ring-3 focus-visible:ring-ring md:text-sm dark:bg-input/30";

const KIND_ICON = { Lesson: FileTextIcon, Quiz: ListChecksIcon, Test: ClipboardListIcon } as const;

/**
 * Steps back from an empty later page (its last rows deleted) to the last page with rows, or page 1, keeping the
 * filters; true while doing so, so the page shows loading rather than a false "nothing yet".
 */
function useStepBackFromEmptyPage(
  page: number,
  list: Parameters<typeof pageAfterEmptyPage>[1],
  setPage: (page: number) => void,
) {
  const target = pageAfterEmptyPage(page, list);
  useEffect(() => {
    if (target !== null) setPage(target);
  }, [target, setPage]);
  return target !== null;
}

/** The Student's approved classes as a filter (the API decides; a class revoked meanwhile is simply not offered). */
function ClassFilter({
  id,
  value,
  onChange,
}: {
  id: string;
  value: string | null;
  onChange: (classId: string | null) => void;
}) {
  const t = useTranslations("studentTools.filters");
  const tAcademic = useTranslations("academic");
  const classes = useMyClasses();
  const items = classes.data?.items ?? [];
  if (items.length < 2) return null;
  return (
    <div className="flex items-center gap-2">
      <label htmlFor={id} className="text-sm">
        {t("class")}
      </label>
      <select
        id={id}
        className={SELECT_CLASS}
        value={value ?? ""}
        onChange={(event) => onChange(event.target.value || null)}
      >
        <option value="">{t("allClasses")}</option>
        {items.map((schoolClass) => (
          <option key={schoolClass.id} value={schoolClass.id}>
            {tAcademic(classLabelKey(schoolClass.grade))}
          </option>
        ))}
      </select>
    </div>
  );
}

function StateBadge({ state }: { state: Bookmark["state"] }) {
  const t = useTranslations("studentTools.state");
  if (state === "Available") return null;
  return (
    <Badge variant={state === "Locked" ? "outline" : "secondary"}>
      {state === "Locked" ? <LockIcon aria-hidden="true" className="size-3" /> : null}
      {t(state)}
    </Badge>
  );
}

// ---- Bookmarks ------------------------------------------------------------------------------------------

export function MyBookmarksPage() {
  const t = useTranslations("studentTools");
  const [classId, setClassId] = useState<string | null>(null);
  const [kind, setKind] = useState<BookmarkKind | null>(null);
  const [page, setPage] = useState(1);
  const bookmarks = useMyBookmarks({ classId, kind, page });
  const steppingBack = useStepBackFromEmptyPage(page, bookmarks.data, setPage);

  return (
    <div className="grid gap-6">
      <PageHeader title={t("bookmarks.title")} description={t("bookmarks.description")} />
      <div className="flex flex-wrap items-center gap-4">
        <div role="group" aria-label={t("filters.kind")} className="flex flex-wrap gap-2">
          {[null, ...BOOKMARK_KINDS].map((value) => (
            <Button
              key={value ?? "all"}
              type="button"
              size="sm"
              variant={kind === value ? "default" : "outline"}
              aria-pressed={kind === value}
              onClick={() => {
                setKind(value);
                setPage(1);
              }}
            >
              {t(`filters.kinds.${value ?? "all"}`)}
            </Button>
          ))}
        </div>
        <ClassFilter
          id="bookmark-class"
          value={classId}
          onChange={(value) => {
            setClassId(value);
            setPage(1);
          }}
        />
      </div>
      {bookmarks.isError && !bookmarks.data ? (
        <LoadFailure error={bookmarks.error} onRetry={() => void bookmarks.refetch()} />
      ) : !bookmarks.data || steppingBack ? (
        <LoadingSkeleton variant="list" label={t("states.loadingBookmarks")} />
      ) : bookmarks.data.items.length === 0 ? (
        <EmptyState
          icon={BookmarkIcon}
          title={t(kind || classId ? "bookmarks.emptyFilteredTitle" : "bookmarks.emptyTitle")}
          description={t("bookmarks.emptyDescription")}
        />
      ) : (
        <>
          <ul
            aria-label={t("bookmarks.listLabel")}
            aria-busy={bookmarks.isFetching}
            className="grid gap-2"
          >
            {bookmarks.data.items.map((bookmark) => (
              <li key={bookmark.id}>
                <BookmarkRow bookmark={bookmark} removable />
              </li>
            ))}
          </ul>
          <Paging
            page={bookmarks.data.page}
            pages={bookmarks.data.totalPages}
            total={bookmarks.data.totalCount}
            onPage={setPage}
          />
        </>
      )}
    </div>
  );
}

function BookmarkRow({ bookmark, removable = false }: { bookmark: Bookmark; removable?: boolean }) {
  const t = useTranslations("studentTools");
  const tAcademic = useTranslations("academic");
  const tApi = useTranslations("common.apiErrors");
  const locale = useLocale() as Locale;
  const remove = useRemoveBookmark();
  const [error, setError] = useState<string>();
  const href = bookmarkHref(bookmark);
  const Icon = KIND_ICON[bookmark.kind];
  const unavailable = bookmark.state === "Unavailable";
  // A bookmark of a class no longer approved: a bare placeholder (no target, class or title) that can only be removed.
  const placeholder = bookmark.grade === null;
  const name = unavailable || !bookmark.title ? t("bookmarks.unavailableTitle") : bookmark.title;

  return (
    <div
      className="grid gap-1 rounded-lg border bg-card p-3 text-sm"
      data-testid="bookmark"
      data-kind={bookmark.kind}
      data-state={bookmark.state}
    >
      <div className="flex flex-wrap items-center gap-2">
        <Icon aria-hidden="true" className="size-4 text-muted-foreground" />
        <Badge variant="outline">{t(`filters.kinds.${bookmark.kind}`)}</Badge>
        {href ? (
          <Link href={href} className={`font-medium ${linkClass}`}>
            <span lang={bookmark.language ?? undefined}>{name}</span>
          </Link>
        ) : (
          <span className="text-muted-foreground italic">{name}</span>
        )}
        <StateBadge state={bookmark.state} />
        {!unavailable && bookmark.language ? (
          <FallbackNote
            text={{ language: bookmark.language, isFallback: bookmark.isFallback ?? false }}
            inline
          />
        ) : null}
      </div>
      <p className="text-muted-foreground">
        {bookmark.grade === null ? null : <>{tAcademic(classLabelKey(bookmark.grade))} · </>}
        {t("bookmarks.createdAt", { date: formatDate(bookmark.createdAt, locale, "short") })}
      </p>
      {unavailable ? (
        <p className="text-xs text-muted-foreground">
          {placeholder ? t("bookmarks.placeholderNote") : t("bookmarks.unavailableNote")}
        </p>
      ) : null}
      {bookmark.state === "Locked" ? (
        <p className="text-xs text-muted-foreground">{t("bookmarks.lockedNote")}</p>
      ) : null}
      {removable ? (
        <div>
          <Button
            type="button"
            size="sm"
            variant="ghost"
            disabled={remove.isPending}
            aria-label={t("bookmarks.removeNamed", { name })}
            onClick={() => {
              setError(undefined);
              void remove
                .mutateAsync(bookmark.id)
                .catch((failure: unknown) =>
                  setError(studentToolErrorMessage(failure, t, (key) => tApi(key))),
                );
            }}
          >
            <Trash2Icon aria-hidden="true" className="size-4" />
            {t("bookmarks.remove")}
          </Button>
        </div>
      ) : null}
      {error ? (
        <Alert variant="destructive" role="alert">
          <AlertDescription>{error}</AlertDescription>
        </Alert>
      ) : null}
    </div>
  );
}

// ---- Notes ----------------------------------------------------------------------------------------------

export function MyNotesPage() {
  const t = useTranslations("studentTools");
  const [classId, setClassId] = useState<string | null>(null);
  const [page, setPage] = useState(1);
  const notes = useMyNotes({ classId, page });
  const steppingBack = useStepBackFromEmptyPage(page, notes.data, setPage);

  return (
    <div className="grid gap-6">
      <PageHeader title={t("notes.title")} description={t("notes.description")} />
      <ClassFilter
        id="note-class"
        value={classId}
        onChange={(value) => {
          setClassId(value);
          setPage(1);
        }}
      />
      {notes.isError && !notes.data ? (
        <LoadFailure error={notes.error} onRetry={() => void notes.refetch()} />
      ) : !notes.data || steppingBack ? (
        <LoadingSkeleton variant="list" label={t("states.loadingNotes")} />
      ) : notes.data.items.length === 0 ? (
        <EmptyState
          icon={NotebookTextIcon}
          title={t(classId ? "notes.emptyFilteredTitle" : "notes.emptyTitle")}
          description={t("notes.emptyDescription")}
        />
      ) : (
        <>
          <ul aria-label={t("notes.listLabel")} aria-busy={notes.isFetching} className="grid gap-2">
            {notes.data.items.map((note) => (
              <li key={note.id}>
                <NoteRow note={note} full />
              </li>
            ))}
          </ul>
          <Paging
            page={notes.data.page}
            pages={notes.data.totalPages}
            total={notes.data.totalCount}
            onPage={setPage}
          />
        </>
      )}
    </div>
  );
}

function NoteRow({ note, full = false }: { note: NoteListItem; full?: boolean }) {
  const t = useTranslations("studentTools");
  const tAcademic = useTranslations("academic");
  const tApi = useTranslations("common.apiErrors");
  const locale = useLocale() as Locale;
  const remove = useDeleteNoteById();
  const [error, setError] = useState<string>();
  const href = noteLessonHref(note);
  const unavailable = note.lessonState === "Unavailable";
  // A note of a class no longer approved: a bare placeholder (no text, lesson or class) that can only be deleted.
  const placeholder = note.body === null;
  const title = unavailable || !note.lessonTitle ? t("notes.unavailableTitle") : note.lessonTitle;

  return (
    <div
      className="grid gap-1 rounded-lg border bg-card p-3 text-sm"
      data-testid="note"
      data-state={note.lessonState}
    >
      <div className="flex flex-wrap items-center gap-2">
        <NotebookTextIcon aria-hidden="true" className="size-4 text-muted-foreground" />
        {href ? (
          <Link href={href} className={`font-medium ${linkClass}`}>
            <span lang={note.language ?? undefined}>{title}</span>
          </Link>
        ) : (
          <span className="text-muted-foreground italic">{title}</span>
        )}
        <StateBadge state={note.lessonState} />
      </div>
      {note.body === null ? null : (
        <p dir="auto" className={full ? "whitespace-pre-wrap" : "truncate"} data-testid="note-body">
          {full ? note.body : notePreview(note.body)}
        </p>
      )}
      <p className="text-muted-foreground">
        {note.grade === null ? null : <>{tAcademic(classLabelKey(note.grade))} · </>}
        {t("notes.updatedAt", { date: formatDate(note.updatedAt, locale, "short") })}
      </p>
      {unavailable ? (
        <p className="text-xs text-muted-foreground">
          {placeholder ? t("notes.placeholderNote") : t("notes.unavailableNote")}
        </p>
      ) : null}
      {full ? (
        <div>
          <ConfirmButton
            destructive
            icon={<Trash2Icon aria-hidden="true" className="size-4" />}
            label={t("notePanel.delete")}
            title={t("notePanel.deleteTitle")}
            description={t("notePanel.deleteDescription")}
            confirmLabel={t("notePanel.deleteConfirm")}
            disabled={remove.isPending}
            onConfirm={() => {
              setError(undefined);
              void remove
                .mutateAsync({ id: note.id, itemId: note.itemId })
                .catch((failure: unknown) =>
                  setError(studentToolErrorMessage(failure, t, (key) => tApi(key))),
                );
            }}
          />
        </div>
      ) : null}
      {error ? (
        <Alert variant="destructive" role="alert">
          <AlertDescription>{error}</AlertDescription>
        </Alert>
      ) : null}
    </div>
  );
}

// ---- Dashboard ------------------------------------------------------------------------------------------

function DashboardSection({
  id,
  title,
  link,
  children,
}: {
  id: string;
  title: string;
  link?: { href: string; label: string };
  children: ReactNode;
}) {
  return (
    <section aria-labelledby={id} className="grid gap-3" data-testid={id}>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 id={id} className="text-lg font-semibold">
          {title}
        </h2>
        {link ? (
          <Button asChild variant="outline" size="sm">
            <Link href={link.href}>{link.label}</Link>
          </Button>
        ) : null}
      </div>
      {children}
    </section>
  );
}

/** The next tests across the approved classes: open now or opening within 14 days, by opening time (at most five). */
export function DashboardUpcomingTests() {
  const t = useTranslations("studentTools.dashboard");
  const upcoming = useMyUpcomingTests(UPCOMING_DASHBOARD_SIZE);
  return (
    <DashboardSection id="dashboard-upcoming-tests" title={t("upcomingTitle")}>
      {upcoming.isError && !upcoming.data ? (
        <LoadFailure
          headingLevel="h3"
          error={upcoming.error}
          onRetry={() => void upcoming.refetch()}
        />
      ) : !upcoming.data ? (
        <LoadingSkeleton variant="list" count={2} label={t("loadingUpcoming")} />
      ) : upcoming.data.items.length === 0 ? (
        <EmptyState
          headingLevel="h3"
          icon={CalendarClockIcon}
          title={t("upcomingEmptyTitle")}
          description={t("upcomingEmptyDescription")}
        />
      ) : (
        <ul aria-label={t("upcomingTitle")} className="grid gap-3">
          {upcoming.data.items.map((test) => (
            <li key={test.id} className="rounded-lg border bg-card p-3">
              <TestEntry test={test} />
            </li>
          ))}
        </ul>
      )}
    </DashboardSection>
  );
}

/** The L8a mistakes summary per class, with a link to start or resume revision. */
export function DashboardMistakes() {
  const t = useTranslations("studentTools.dashboard");
  const tMistakes = useTranslations("studentMistakes");
  const tAcademic = useTranslations("academic");
  const locale = useLocale() as Locale;
  const summary = useMyMistakeSummary();
  const n = (value: number) => formatNumber(value, locale);
  return (
    <DashboardSection
      id="dashboard-mistakes"
      title={t("mistakesTitle")}
      link={{ href: myMistakesHref, label: t("openMistakes") }}
    >
      {summary.isError && !summary.data ? (
        <LoadFailure
          headingLevel="h3"
          error={summary.error}
          onRetry={() => void summary.refetch()}
        />
      ) : !summary.data ? (
        <LoadingSkeleton variant="list" count={1} label={tMistakes("states.loading")} />
      ) : summary.data.classes.length === 0 ? (
        <EmptyState
          headingLevel="h3"
          icon={NotebookPenIcon}
          title={tMistakes("page.noClassesTitle")}
          description={tMistakes("page.noClassesDescription")}
        />
      ) : (
        <ul className="grid gap-3 lg:grid-cols-2">
          {summary.data.classes.map((summaryClass) => (
            <li
              key={summaryClass.classId}
              className="grid gap-2 rounded-lg border bg-card p-3 text-sm"
              data-testid="dashboard-class-mistakes"
            >
              <h3 className="font-semibold">{tAcademic(classLabelKey(summaryClass.grade))}</h3>
              <dl className="flex flex-wrap gap-x-4 gap-y-1">
                <div className="flex gap-1">
                  <dt className="text-muted-foreground">{tMistakes("counts.open")}</dt>
                  <dd className="font-semibold tabular-nums">{n(summaryClass.open)}</dd>
                </div>
                <div className="flex gap-1">
                  <dt className="text-muted-foreground">{tMistakes("counts.revisable")}</dt>
                  <dd className="font-semibold tabular-nums">{n(summaryClass.revisable)}</dd>
                </div>
              </dl>
              <div>
                {summaryClass.inProgressRevisionAttemptId ? (
                  <Button asChild size="sm">
                    <Link href={revisionAttemptHref(summaryClass.inProgressRevisionAttemptId)}>
                      {tMistakes("revision.resume")}
                    </Link>
                  </Button>
                ) : summaryClass.revisable > 0 ? (
                  <Button asChild size="sm" variant="outline">
                    <Link href={myClassMistakesHref(summaryClass.classId)}>
                      {tMistakes("revision.start")}
                    </Link>
                  </Button>
                ) : (
                  <p className="text-muted-foreground">
                    {summaryClass.open === 0
                      ? tMistakes("revision.nothingOpen")
                      : tMistakes("revision.nothingRevisable")}
                  </p>
                )}
              </div>
            </li>
          ))}
        </ul>
      )}
    </DashboardSection>
  );
}

export function DashboardRecentBookmarks() {
  const t = useTranslations("studentTools");
  const bookmarks = useMyBookmarks({ classId: null, kind: null, page: 1, pageSize: RECENT_SIZE });
  return (
    <DashboardSection
      id="dashboard-bookmarks"
      title={t("dashboard.bookmarksTitle")}
      link={{ href: myBookmarksHref, label: t("dashboard.allBookmarks") }}
    >
      {bookmarks.isError && !bookmarks.data ? (
        <LoadFailure
          headingLevel="h3"
          error={bookmarks.error}
          onRetry={() => void bookmarks.refetch()}
        />
      ) : !bookmarks.data ? (
        <LoadingSkeleton variant="list" count={2} label={t("states.loadingBookmarks")} />
      ) : bookmarks.data.items.length === 0 ? (
        <EmptyState
          headingLevel="h3"
          icon={BookmarkIcon}
          title={t("bookmarks.emptyTitle")}
          description={t("bookmarks.emptyDescription")}
        />
      ) : (
        <ul aria-label={t("dashboard.bookmarksTitle")} className="grid gap-2">
          {bookmarks.data.items.map((bookmark) => (
            <li key={bookmark.id}>
              <BookmarkRow bookmark={bookmark} />
            </li>
          ))}
        </ul>
      )}
    </DashboardSection>
  );
}

export function DashboardRecentNotes() {
  const t = useTranslations("studentTools");
  const notes = useMyNotes({ classId: null, page: 1, pageSize: RECENT_SIZE });
  return (
    <DashboardSection
      id="dashboard-notes"
      title={t("dashboard.notesTitle")}
      link={{ href: myNotesHref, label: t("dashboard.allNotes") }}
    >
      {notes.isError && !notes.data ? (
        <LoadFailure headingLevel="h3" error={notes.error} onRetry={() => void notes.refetch()} />
      ) : !notes.data ? (
        <LoadingSkeleton variant="list" count={2} label={t("states.loadingNotes")} />
      ) : notes.data.items.length === 0 ? (
        <EmptyState
          headingLevel="h3"
          icon={NotebookTextIcon}
          title={t("notes.emptyTitle")}
          description={t("notes.emptyDescription")}
        />
      ) : (
        <ul aria-label={t("dashboard.notesTitle")} className="grid gap-2">
          {notes.data.items.map((note) => (
            <li key={note.id}>
              <NoteRow note={note} />
            </li>
          ))}
        </ul>
      )}
    </DashboardSection>
  );
}
