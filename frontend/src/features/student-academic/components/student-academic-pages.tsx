"use client";

import { useId, useState, type ReactNode } from "react";
import { BookOpenIcon, ChevronDownIcon, GraduationCapIcon, LibraryBigIcon } from "lucide-react";
import { useTranslations } from "next-intl";

import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { PageHeader } from "@/components/shared/page-header";
import {
  Breadcrumb,
  BreadcrumbItem,
  BreadcrumbLink,
  BreadcrumbList,
  BreadcrumbPage,
  BreadcrumbSeparator,
} from "@/components/ui/breadcrumb";
import { Button } from "@/components/ui/button";
import { Paging } from "@/features/academic/components/node-list";
import { classLabelKey } from "@/features/academic/labels";
import type { MyChapter, MySubject, MyText, MyTopic } from "@/features/student-academic/api";
import {
  isForbidden,
  isNotAvailable,
  loadErrorMessage,
  myClassesHref,
  myClassHref,
  mySubjectHref,
} from "@/features/student-academic/labels";
import {
  useMyChapters,
  useMyClasses,
  useMySubject,
  useMySubjects,
  useMyTopics,
} from "@/features/student-academic/queries";
import { AnchorLessons } from "@/features/student-content/components/student-content";
import { AnchorQuizzesForStudent } from "@/features/quiz/components/student-quizzes";
import { AnchorTestsForStudent } from "@/features/test/components/student-tests";
import { Link } from "@/i18n/link";

/**
 * Student › My classes (C.1c; API C.1a). The Student's approved classes → a class's published
 * subjects → a subject's chapters, each opening its topics and their subtopics on demand. The panel
 * layout has already checked the session and the Student role on the server; the API checks every
 * request (class scope, published items only), and these pages only display its answers. Every level
 * can open its published lessons on demand (C.2, `AnchorLessons`).
 */

export const linkClass =
  "underline-offset-4 hover:underline focus-visible:rounded-sm focus-visible:ring-3 focus-visible:ring-ring focus-visible:outline-none";

// ---- My classes --------------------------------------------------------------------------------------

export function MyClassesPage() {
  const t = useTranslations("studentAcademic");
  const tAcademic = useTranslations("academic");
  const classes = useMyClasses();

  return (
    <div className="grid gap-6">
      <PageHeader title={t("classes.title")} description={t("classes.description")} />
      {classes.isError && !classes.data ? (
        <LoadFailure error={classes.error} onRetry={() => void classes.refetch()} />
      ) : !classes.data ? (
        <LoadingSkeleton variant="cards" label={t("states.loading")} />
      ) : classes.data.items.length === 0 ? (
        <EmptyState
          icon={GraduationCapIcon}
          title={t("classes.emptyTitle")}
          description={t("classes.emptyDescription")}
        />
      ) : (
        <ul
          aria-label={t("classes.listLabel")}
          className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4"
        >
          {classes.data.items.map((schoolClass) => (
            <li key={schoolClass.id}>
              <article
                className="grid gap-2 rounded-xl border bg-card p-4"
                data-testid="student-class"
              >
                <h2 className="text-base font-semibold">
                  <Link href={myClassHref(schoolClass.id)} className={linkClass}>
                    {tAcademic(classLabelKey(schoolClass.grade))}
                  </Link>
                </h2>
                <p className="text-sm text-muted-foreground">{t("classes.open")}</p>
              </article>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}

// ---- One class: its subjects --------------------------------------------------------------------------

export function MyClassPage({ classId }: { classId: string }) {
  const t = useTranslations("studentAcademic");
  const tAcademic = useTranslations("academic");
  const [page, setPage] = useState(1);
  const classes = useMyClasses();
  const subjects = useMySubjects(classId, page);

  const failure =
    (classes.isError && !classes.data ? classes.error : undefined) ??
    (subjects.isError && !subjects.data ? subjects.error : undefined);
  if (failure !== undefined) {
    return (
      <LoadFailure
        headingLevel="h1"
        error={failure}
        onRetry={() => {
          void classes.refetch();
          void subjects.refetch();
        }}
      />
    );
  }
  if (!classes.data || !subjects.data)
    return <LoadingSkeleton variant="page" label={t("states.loading")} />;

  // The API decides the class scope; a class missing from the Student's list is not available.
  const schoolClass = classes.data.items.find((candidate) => candidate.id === classId);
  if (!schoolClass) return <NotAvailable />;
  const classLabel = tAcademic(classLabelKey(schoolClass.grade));

  return (
    <div className="grid gap-6">
      <StudentTrail current={classLabel} />
      <PageHeader title={classLabel} description={t("class.description")} />
      <AnchorLessons anchorKind="Class" anchorId={classId} name={classLabel} />
      <AnchorQuizzesForStudent anchorKind="Class" anchorId={classId} name={classLabel} />
      <AnchorTestsForStudent anchorKind="Class" anchorId={classId} name={classLabel} />
      <section aria-labelledby="subjects-heading" className="grid gap-4">
        <h2 id="subjects-heading" className="text-lg font-semibold">
          {t("class.subjectsHeading")}
        </h2>
        {subjects.data.items.length === 0 ? (
          <EmptyState
            icon={LibraryBigIcon}
            headingLevel="h3"
            title={t("class.emptyTitle")}
            description={t("class.emptyDescription")}
          />
        ) : (
          <>
            <ul
              aria-label={t("class.subjectsLabel", { class: classLabel })}
              aria-busy={subjects.isFetching}
              className="grid gap-3 sm:grid-cols-2"
            >
              {subjects.data.items.map((subject) => (
                <li key={subject.id}>
                  <SubjectCard subject={subject} />
                </li>
              ))}
            </ul>
            <Paging
              page={subjects.data.page}
              pages={subjects.data.totalPages}
              total={subjects.data.totalCount}
              onPage={setPage}
            />
          </>
        )}
      </section>
    </div>
  );
}

function SubjectCard({ subject }: { subject: MySubject }) {
  const t = useTranslations("studentAcademic");
  const tAcademic = useTranslations("academic");
  return (
    <article className="grid gap-1 rounded-xl border bg-card p-4" data-testid="student-subject">
      <h3 className="text-base font-semibold">
        <Link href={mySubjectHref(subject.id)} className={linkClass}>
          <ContentName text={subject.text} />
        </Link>
      </h3>
      <FallbackNote text={subject.text} />
      {subject.groups.length > 0 ? (
        <p className="text-sm text-muted-foreground">
          {t("groups", {
            groups: subject.groups
              .map((group) =>
                tAcademic.has(`groups.${group}`) ? tAcademic(`groups.${group}`) : group,
              )
              .join(", "),
          })}
        </p>
      ) : null}
    </article>
  );
}

// ---- One subject: its chapters, topics and subtopics --------------------------------------------------

export function MySubjectPage({ subjectId }: { subjectId: string }) {
  const t = useTranslations("studentAcademic");
  const tAcademic = useTranslations("academic");
  const [page, setPage] = useState(1);
  const subject = useMySubject(subjectId);
  const chapters = useMyChapters(subjectId, page);

  if (subject.isError && !subject.data) {
    return (
      <LoadFailure
        headingLevel="h1"
        error={subject.error}
        onRetry={() => {
          void subject.refetch();
          void chapters.refetch();
        }}
      />
    );
  }
  if (!subject.data) return <LoadingSkeleton variant="page" label={t("states.loading")} />;

  const detail = subject.data;
  const classLabel = tAcademic(classLabelKey(detail.classGrade));
  return (
    <div className="grid gap-6">
      <StudentTrail
        schoolClass={{ id: detail.classId, label: classLabel }}
        current={<ContentName text={detail.text} />}
      />
      <PageHeader
        title={<ContentName text={detail.text} />}
        description={
          <>
            {t("subject.description")}
            {detail.text.isFallback ? (
              <>
                {" "}
                <FallbackNote text={detail.text} inline />
              </>
            ) : null}
          </>
        }
      />
      <AnchorLessons anchorKind="Subject" anchorId={subjectId} name={detail.text.name} />
      <AnchorQuizzesForStudent anchorKind="Subject" anchorId={subjectId} name={detail.text.name} />
      <AnchorTestsForStudent anchorKind="Subject" anchorId={subjectId} name={detail.text.name} />
      <section aria-labelledby="chapters-heading" className="grid gap-4">
        <h2 id="chapters-heading" className="text-lg font-semibold">
          {t("subject.chaptersHeading")}
        </h2>
        {chapters.isError && !chapters.data ? (
          <LoadFailure
            headingLevel="h3"
            error={chapters.error}
            onRetry={() => void chapters.refetch()}
          />
        ) : !chapters.data ? (
          <LoadingSkeleton variant="list" label={t("states.loading")} />
        ) : chapters.data.items.length === 0 ? (
          <EmptyState
            icon={BookOpenIcon}
            headingLevel="h3"
            title={t("subject.emptyTitle")}
            description={t("subject.emptyDescription")}
          />
        ) : (
          <>
            <ul
              aria-label={t("subject.chaptersLabel", { subject: detail.text.name })}
              aria-busy={chapters.isFetching}
              className="grid gap-3"
            >
              {chapters.data.items.map((chapter) => (
                <li key={chapter.id}>
                  <ChapterItem chapter={chapter} />
                </li>
              ))}
            </ul>
            <Paging
              page={chapters.data.page}
              pages={chapters.data.totalPages}
              total={chapters.data.totalCount}
              onPage={setPage}
            />
          </>
        )}
      </section>
    </div>
  );
}

/** A chapter that opens its topics in place; the topics are loaded only when it is opened. */
function ChapterItem({ chapter }: { chapter: MyChapter }) {
  const t = useTranslations("studentAcademic");
  const [open, setOpen] = useState(false);
  const regionId = useId();
  return (
    <article className="grid gap-3 rounded-xl border bg-card p-4" data-testid="student-chapter">
      <h3 className="text-base font-semibold">
        <button
          type="button"
          aria-expanded={open}
          aria-controls={regionId}
          onClick={() => setOpen((value) => !value)}
          className="flex w-full items-center justify-between gap-3 rounded-sm text-start focus-visible:ring-3 focus-visible:ring-ring focus-visible:outline-none"
        >
          <ContentName text={chapter.text} />
          <span className="flex shrink-0 items-center gap-1 text-sm font-normal text-muted-foreground">
            {open ? t("subject.hideTopics") : t("subject.showTopics")}
            <ChevronDownIcon
              aria-hidden="true"
              className={
                open ? "size-4 rotate-180 transition-transform" : "size-4 transition-transform"
              }
            />
          </span>
        </button>
      </h3>
      <FallbackNote text={chapter.text} />
      <div id={regionId} hidden={!open} className="grid gap-3">
        {open ? (
          <>
            <AnchorLessons anchorKind="Chapter" anchorId={chapter.id} name={chapter.text.name} />
            <AnchorQuizzesForStudent
              anchorKind="Chapter"
              anchorId={chapter.id}
              name={chapter.text.name}
            />
            <AnchorTestsForStudent
              anchorKind="Chapter"
              anchorId={chapter.id}
              name={chapter.text.name}
            />
            <ChapterTopics chapter={chapter} />
          </>
        ) : null}
      </div>
    </article>
  );
}

function ChapterTopics({ chapter }: { chapter: MyChapter }) {
  const t = useTranslations("studentAcademic");
  const [page, setPage] = useState(1);
  const topics = useMyTopics(chapter.id, page, true);

  if (topics.isError && !topics.data) {
    return (
      <LoadFailure
        headingLevel="h3"
        title={t("subject.topicsErrorTitle")}
        error={topics.error}
        onRetry={() => void topics.refetch()}
      />
    );
  }
  if (!topics.data) return <LoadingSkeleton variant="list" label={t("subject.topicsLoading")} />;
  if (topics.data.items.length === 0)
    return <p className="text-sm text-muted-foreground">{t("subject.topicsEmpty")}</p>;

  return (
    <div className="grid gap-3">
      <ul
        aria-label={t("subject.topicsLabel", { chapter: chapter.text.name })}
        aria-busy={topics.isFetching}
        className="grid gap-3 border-s-2 ps-4"
      >
        {topics.data.items.map((topic) => (
          <li key={topic.id}>
            <TopicItem topic={topic} />
          </li>
        ))}
      </ul>
      <Paging
        page={topics.data.page}
        pages={topics.data.totalPages}
        total={topics.data.totalCount}
        onPage={setPage}
      />
    </div>
  );
}

function TopicItem({ topic }: { topic: MyTopic }) {
  const t = useTranslations("studentAcademic");
  return (
    <div className="grid gap-1" data-testid="student-topic">
      <p className="font-medium">
        <ContentName text={topic.text} />
      </p>
      <FallbackNote text={topic.text} />
      <AnchorLessons anchorKind="Topic" anchorId={topic.id} name={topic.text.name} />
      <AnchorQuizzesForStudent anchorKind="Topic" anchorId={topic.id} name={topic.text.name} />
      <AnchorTestsForStudent anchorKind="Topic" anchorId={topic.id} name={topic.text.name} />
      {topic.subtopics.length > 0 ? (
        <ul
          aria-label={t("subject.subtopicsLabel", { topic: topic.text.name })}
          className="grid list-disc gap-1 ps-6 text-sm"
        >
          {topic.subtopics.map((subtopic) => (
            <li key={subtopic.id} data-testid="student-subtopic">
              <ContentName text={subtopic.text} />
              <FallbackNote text={subtopic.text} inline />
              <AnchorLessons
                anchorKind="Subtopic"
                anchorId={subtopic.id}
                name={subtopic.text.name}
              />
              <AnchorQuizzesForStudent
                anchorKind="Subtopic"
                anchorId={subtopic.id}
                name={subtopic.text.name}
              />
              <AnchorTestsForStudent
                anchorKind="Subtopic"
                anchorId={subtopic.id}
                name={subtopic.text.name}
              />
            </li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}

// ---- Shared parts -------------------------------------------------------------------------------------

/** A name in the language the API chose; `lang` lets screen readers pronounce it correctly. */
function ContentName({ text }: { text: MyText }) {
  return <span lang={text.language}>{text.name}</span>;
}

/** Says which language a name or text is shown in when it is not the interface language (`isFallback`). */
export function FallbackNote({
  text,
  inline = false,
}: {
  text: Pick<MyText, "language" | "isFallback">;
  inline?: boolean;
}) {
  const t = useTranslations("studentAcademic");
  const tAcademic = useTranslations("academic");
  if (!text.isFallback) return null;
  const language = tAcademic.has(`languages.${text.language}`)
    ? tAcademic(`languages.${text.language}`)
    : text.language;
  const note = t("fallback", { language });
  return inline ? (
    <span className="ms-2 text-xs text-muted-foreground" data-testid="fallback-note">
      ({note})
    </span>
  ) : (
    <p className="text-xs text-muted-foreground" data-testid="fallback-note">
      {note}
    </p>
  );
}

/** My classes › Class › current page. */
export function StudentTrail({
  schoolClass,
  current,
}: {
  schoolClass?: { id: string; label: string };
  current: ReactNode;
}) {
  const t = useTranslations("studentAcademic");
  const tNav = useTranslations("navigation.panels");
  return (
    <Breadcrumb aria-label={t("trail.label")}>
      <BreadcrumbList>
        <BreadcrumbItem>
          <BreadcrumbLink asChild>
            <Link href={myClassesHref}>{tNav("myClasses")}</Link>
          </BreadcrumbLink>
        </BreadcrumbItem>
        {schoolClass ? (
          <>
            <BreadcrumbSeparator />
            <BreadcrumbItem>
              <BreadcrumbLink asChild>
                <Link href={myClassHref(schoolClass.id)}>{schoolClass.label}</Link>
              </BreadcrumbLink>
            </BreadcrumbItem>
          </>
        ) : null}
        <BreadcrumbSeparator />
        <BreadcrumbItem>
          <BreadcrumbPage>{current}</BreadcrumbPage>
        </BreadcrumbItem>
      </BreadcrumbList>
    </Breadcrumb>
  );
}

function BackToClasses() {
  const t = useTranslations("studentAcademic");
  return (
    <Button asChild variant="outline">
      <Link href={myClassesHref}>{t("states.backToClasses")}</Link>
    </Button>
  );
}

export function NotAvailable({ headingLevel = "h1" }: { headingLevel?: "h1" | "h2" | "h3" }) {
  const t = useTranslations("studentAcademic");
  return (
    <ErrorState
      headingLevel={headingLevel}
      title={t("states.notFoundTitle")}
      message={t("states.notFoundDescription")}
      actions={<BackToClasses />}
    />
  );
}

/**
 * The failure state of a view: not available (`404`: missing, hidden or outside the Student's
 * classes, all answered alike), not for this role (`403`), or any other failure with a retry. A
 * `401` that survives the refresh never gets here: it ends the session and returns to sign-in.
 */
export function LoadFailure({
  error,
  onRetry,
  title,
  headingLevel = "h2",
}: {
  error: unknown;
  onRetry: () => void;
  title?: string;
  headingLevel?: "h1" | "h2" | "h3";
}) {
  const t = useTranslations("studentAcademic");
  const tApi = useTranslations("common.apiErrors");
  if (isNotAvailable(error)) return <NotAvailable headingLevel={headingLevel} />;
  if (isForbidden(error)) {
    return (
      <ErrorState
        headingLevel={headingLevel}
        title={title ?? t("states.loadErrorTitle")}
        message={t("states.forbiddenDescription")}
      />
    );
  }
  return (
    <ErrorState
      headingLevel={headingLevel}
      title={title ?? t("states.loadErrorTitle")}
      message={loadErrorMessage(error, (key) => tApi(key))}
      onRetry={onRetry}
    />
  );
}
