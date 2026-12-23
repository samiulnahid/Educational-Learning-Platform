"use client";

import { useId, useState } from "react";
import {
  ChevronDownIcon,
  DownloadIcon,
  ExternalLinkIcon,
  FileTextIcon,
  LockIcon,
  PlayCircleIcon,
} from "lucide-react";
import { useLocale, useTranslations } from "next-intl";

import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { PageHeader } from "@/components/shared/page-header";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Paging } from "@/features/academic/components/node-list";
import { classLabelKey } from "@/features/academic/labels";
import type { AnchorKind } from "@/features/content/api";
import { MarkdownPreview } from "@/features/content/components/markdown-preview";
import { formatFileSize } from "@/features/content/components/version-files";
import {
  FallbackNote,
  linkClass,
  LoadFailure,
  StudentTrail,
} from "@/features/student-academic/components/student-academic-pages";
import { myClassesHref } from "@/features/student-academic/labels";
import { useMyClasses } from "@/features/student-academic/queries";
import type { MyContentFile, MyContentItem } from "@/features/student-content/api";
import {
  isOpenablePlayback,
  isSubscriptionRequired,
  myContentItemHref,
  playbackProblem,
} from "@/features/student-content/labels";
import {
  useDownloadMyContentFile,
  useMyContent,
  useMyContentItem,
  usePlayMyVideo,
} from "@/features/student-content/queries";
import type { Locale } from "@/i18n/locales";
import { Link } from "@/i18n/link";
import { formatDate } from "@/lib/format";
import { BookmarkToggle } from "@/features/student-tools/components/bookmark-toggle";
import { LessonNotePanel } from "@/features/student-tools/components/lesson-note-panel";

/**
 * Student lessons (C.2): the published lessons of an academic item, opened on demand, and the reader of one lesson.
 * The API decides every answer (approved class access first, then a subscription for anything that is not a free
 * preview); a locked lesson shows its title and a lock, never its text. Nothing here is authorization.
 * L2.1: lessons come in their authors' order, grouped by kind; a lesson opened through a subscription lists its files.
 * L3.2b-1: video lessons are their own group; one opened through a subscription (never a free preview) shows its
 * description and plays in a new tab through a short-lived address the API gives on request.
 */

/** A lesson's group: its kind, or `Video` for every video lesson (a video has no kind). */
type LessonGroupKey = MyContentItem["kind"] | "Video";
type LessonGroup = { kind: LessonGroupKey; lessons: MyContentItem[] };

const groupKeyOf = (lesson: Pick<MyContentItem, "contentType" | "kind">): LessonGroupKey =>
  lesson.contentType === "Video" ? "Video" : lesson.kind;

/**
 * The lessons of a page grouped by kind: one group per kind (videos are one group), in the order each first appears,
 * each group keeping the authors' order of its lessons.
 */
export function groupLessonsByKind(lessons: readonly MyContentItem[]): LessonGroup[] {
  const groups: LessonGroup[] = [];
  for (const lesson of lessons) {
    const key = groupKeyOf(lesson);
    const group = groups.find((candidate) => candidate.kind === key);
    if (group) group.lessons.push(lesson);
    else groups.push({ kind: key, lessons: [lesson] });
  }
  return groups;
}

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
  const groups = groupLessonsByKind(lessons.data.items);
  // Only Notes (every lesson written before kinds existed): one plain list, as before.
  const plain = groups.length === 1 && groups[0]?.kind === "Note";
  return (
    <div className="grid gap-2">
      {plain ? (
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
      ) : (
        <div
          aria-label={t("listLabel", { name })}
          aria-busy={lessons.isFetching}
          role="group"
          className="grid gap-3 border-s-2 ps-4"
        >
          {groups.map((group) => (
            <section key={group.kind} className="grid gap-2" data-testid="student-lesson-group">
              <h4 className="text-xs font-semibold tracking-wide text-muted-foreground uppercase">
                {t(`kinds.${group.kind}`)}
              </h4>
              <ul aria-label={t(`kinds.${group.kind}`)} className="grid gap-2">
                {group.lessons.map((lesson) => (
                  <li key={lesson.id}>
                    <LessonEntry lesson={lesson} />
                  </li>
                ))}
              </ul>
            </section>
          ))}
        </div>
      )}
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
          {lesson.contentType === "Video" ? (
            <PlayCircleIcon aria-hidden="true" className="size-4 text-muted-foreground" />
          ) : (
            <FileTextIcon aria-hidden="true" className="size-4 text-muted-foreground" />
          )}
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
      // L9a: a Locked lesson may still be bookmarked and noted (neither grants access to it).
      return (
        <div className="grid gap-6">
          <ErrorState
            headingLevel="h1"
            title={t("content.lockedTitle")}
            message={t("content.lockedDescription")}
            actions={
              <>
                <BookmarkToggle kind="Lesson" targetId={itemId} size="default" />
                <Button asChild variant="outline">
                  <Link href={myClassesHref}>{t("states.backToClasses")}</Link>
                </Button>
              </>
            }
          />
          <LessonNotePanel itemId={itemId} />
        </div>
      );
    }
    return <LoadFailure headingLevel="h1" error={item.error} onRetry={() => void item.refetch()} />;
  }
  if (!item.data) return <LoadingSkeleton variant="page" label={t("states.loading")} />;

  const lesson = item.data;
  const isVideo = lesson.contentType === "Video";
  const kindKey = groupKeyOf(lesson);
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
        <Badge
          variant="outline"
          aria-label={`${t("content.kindLabel")}: ${t(`content.kinds.${kindKey}`)}`}
        >
          {t(`content.kinds.${kindKey}`)}
        </Badge>
        {lesson.access === "Preview" ? (
          <Badge variant="success">{t("content.access.Preview")}</Badge>
        ) : null}
        <FallbackNote text={lesson} inline />
        <BookmarkToggle kind="Lesson" targetId={lesson.id} />
      </div>
      {lesson.access === "Preview" ? (
        <p className="text-sm text-muted-foreground">{t("content.previewNote")}</p>
      ) : null}
      {isVideo ? (
        <>
          {lesson.body.trim() ? (
            <section
              className="rounded-xl border bg-card p-4"
              aria-label={t("content.descriptionLabel")}
            >
              <p className="text-sm whitespace-pre-line" lang={lesson.language}>
                {lesson.body}
              </p>
            </section>
          ) : null}
          {lesson.access === "Subscribed" ? <VideoPlayback itemId={lesson.id} /> : null}
        </>
      ) : (
        <article className="rounded-xl border bg-card p-4" aria-label={t("content.textLabel")}>
          <MarkdownPreview markdown={lesson.body} lang={lesson.language} />
        </article>
      )}
      {lesson.access === "Subscribed" && lesson.files.length > 0 ? (
        <LessonFiles itemId={lesson.id} files={lesson.files} />
      ) : null}
      <LessonNotePanel itemId={lesson.id} />
      <div>
        <Button asChild variant="outline">
          <Link href={myClassesHref}>{t("states.backToClasses")}</Link>
        </Button>
      </div>
    </div>
  );
}

/**
 * L3.2b-1: plays a video lesson. "Play video" asks the API for a short-lived address (checked and limited by the API);
 * a real provider's address is then a link that opens the player in a new tab (P3: no embedded player), the
 * development fake's a placeholder. The address lives in this component's memory only. A refusal shows why.
 */
function VideoPlayback({ itemId }: { itemId: string }) {
  const t = useTranslations("studentAcademic.content");
  const locale = useLocale() as Locale;
  const play = usePlayMyVideo();
  const playback = play.data;
  return (
    <section
      aria-labelledby="lesson-video-heading"
      className="grid gap-3"
      data-testid="student-video"
    >
      <h2 id="lesson-video-heading" className="text-lg font-semibold">
        {t("videoHeading")}
      </h2>
      <p className="text-sm text-muted-foreground">{t("playHelp")}</p>
      <div>
        <Button
          type="button"
          disabled={play.isPending}
          aria-busy={play.isPending}
          onClick={() => play.mutate(itemId)}
        >
          <PlayCircleIcon aria-hidden="true" className="size-4" />
          {play.isPending ? t("playPending") : t("play")}
        </Button>
      </div>
      {playback && !play.isPending ? (
        <div className="grid gap-1 rounded-lg border bg-card p-3 text-sm" role="status">
          {isOpenablePlayback(playback) ? (
            <a
              href={playback.url}
              target="_blank"
              rel="noopener noreferrer"
              className="inline-flex items-center gap-1 font-medium text-primary underline-offset-4 hover:underline"
            >
              <ExternalLinkIcon aria-hidden="true" className="size-4" />
              {t("playOpen")}
            </a>
          ) : (
            <p>{t("playPlaceholder")}</p>
          )}
          <p className="text-xs text-muted-foreground">
            {t("playExpires", {
              date: `${formatDate(playback.expiresAt, locale, "long")} ${formatDate(playback.expiresAt, locale, "time")}`,
            })}
          </p>
        </div>
      ) : null}
      {play.isError ? (
        <Alert variant="destructive" role="alert">
          <AlertDescription>{t(`playErrors.${playbackProblem(play.error)}`)}</AlertDescription>
        </Alert>
      ) : null}
    </section>
  );
}

/** L2.1: the files of the published version of a lesson the Student opened through a subscription. */
function LessonFiles({ itemId, files }: { itemId: string; files: readonly MyContentFile[] }) {
  const t = useTranslations("studentAcademic.content");
  const locale = useLocale() as Locale;
  const download = useDownloadMyContentFile();
  const [problem, setProblem] = useState<string>();
  return (
    <section aria-labelledby="lesson-files-heading" className="grid gap-2">
      <h2 id="lesson-files-heading" className="text-lg font-semibold">
        {t("files")}
      </h2>
      <p className="text-sm text-muted-foreground">{t("filesHelp")}</p>
      <ul className="grid gap-2">
        {files.map((file) => (
          <li
            key={file.id}
            className="flex flex-wrap items-center justify-between gap-2 rounded-lg border bg-card p-3"
            data-testid="student-lesson-file"
          >
            <div className="grid gap-0.5">
              <span className="font-medium break-all">{file.fileName}</span>
              <span className="text-xs text-muted-foreground">
                {t(`fileTypes.${file.type as "Pdf" | "Png" | "Jpeg" | "Webp"}`)} ·{" "}
                {formatFileSize(file.sizeBytes, locale, (key, values) =>
                  t(key === "files.sizeKb" ? "sizeKb" : "sizeMb", values),
                )}
              </span>
            </div>
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={download.isPending}
              aria-label={t("download", { name: file.fileName })}
              onClick={() => {
                setProblem(undefined);
                download.mutateAsync({ itemId, fileId: file.id }).then(
                  (present) => {
                    if (!present) setProblem(t("fileGone"));
                  },
                  () => setProblem(t("downloadError")),
                );
              }}
            >
              <DownloadIcon aria-hidden="true" className="size-4" />
              {t("downloadButton")}
            </Button>
          </li>
        ))}
      </ul>
      {problem ? (
        <Alert variant="destructive" role="alert">
          <AlertDescription>{problem}</AlertDescription>
        </Alert>
      ) : null}
    </section>
  );
}
