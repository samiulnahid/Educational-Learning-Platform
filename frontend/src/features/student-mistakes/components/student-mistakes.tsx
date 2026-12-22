"use client";

import { useState } from "react";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { CircleCheckIcon, NotebookPenIcon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";

import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { PageHeader } from "@/components/shared/page-header";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Paging } from "@/features/academic/components/node-list";
import { classLabelKey } from "@/features/academic/labels";
import { AttemptAnswerForm, GradedAttempt } from "@/features/quiz/components/student-quizzes";
import {
  FallbackNote,
  linkClass,
  LoadFailure,
} from "@/features/student-academic/components/student-academic-pages";
import { myClassesHref } from "@/features/student-academic/labels";
import { isSubscriptionRequired } from "@/features/student-content/labels";
import type { MistakeStatusFilter } from "@/features/student-mistakes/api";
import {
  defaultRevisionSize,
  lastWrongHref,
  mistakeErrorMessage,
  myClassMistakesHref,
  revisionAttemptHref,
  revisionSizes,
} from "@/features/student-mistakes/labels";
import {
  useMyMistakes,
  useMyMistakeSummary,
  useRevision,
  useStartRevision,
  useSubmitRevision,
} from "@/features/student-mistakes/queries";
import type {
  ClassMistakeSummary,
  Mistake,
  MistakeSummary,
  RevisionAttempt,
} from "@/features/student-mistakes/schemas";
import { Link } from "@/i18n/link";
import type { Locale } from "@/i18n/locales";
import { localizeHref } from "@/i18n/paths";
import { formatDate, formatNumber } from "@/lib/format";

/**
 * Student › My mistakes (L8a): the signed-in Student's own MCQ mistakes per approved class, one per question version,
 * open or resolved, and revision practice of the open ones. The API decides everything: which answers count (a test's
 * only once its results are released), whether a mistake can be practised now (never a question reserved for tests; a
 * subscription or the free-preview exception), the questions of a revision and its grading. The log shows only the
 * question text: options, the key and explanations appear only in a submitted attempt's own result.
 */

const SELECT_CLASS =
  "h-8 min-w-0 rounded-lg border border-input bg-background px-2 py-1 text-base outline-none focus-visible:border-ring focus-visible:ring-3 focus-visible:ring-ring md:text-sm dark:bg-input/30";

export function MyMistakesPage() {
  const t = useTranslations("studentMistakes");
  const summary = useMyMistakeSummary();
  const requested = useSearchParams().get("class");
  const router = useRouter();
  const pathname = usePathname();

  const header = <PageHeader title={t("page.title")} description={t("page.description")} />;
  if (summary.isError && !summary.data) {
    return (
      <div className="grid gap-6">
        {header}
        <LoadFailure error={summary.error} onRetry={() => void summary.refetch()} />
      </div>
    );
  }
  if (!summary.data) return <LoadingSkeleton variant="page" label={t("states.loading")} />;
  if (summary.data.classes.length === 0) {
    return (
      <div className="grid gap-6">
        {header}
        <EmptyState
          icon={NotebookPenIcon}
          title={t("page.noClassesTitle")}
          description={t("page.noClassesDescription")}
        />
      </div>
    );
  }

  // Only a class the API returned can be chosen; anything else falls back to the first one.
  const ids = summary.data.classes.map((summaryClass) => summaryClass.classId);
  const classId = requested !== null && ids.includes(requested) ? requested : ids[0]!;
  const current = summary.data.classes.find((summaryClass) => summaryClass.classId === classId)!;

  return (
    <div className="grid gap-6">
      {header}
      <ClassChooser
        summary={summary.data}
        classId={classId}
        onChoose={(id) =>
          router.replace(`${pathname}?class=${encodeURIComponent(id)}`, { scroll: false })
        }
      />
      {/* Keyed by class so the filter and page start again for another class. */}
      <ClassMistakes key={classId} summary={current} />
    </div>
  );
}

function ClassChooser({
  summary,
  classId,
  onChoose,
}: {
  summary: MistakeSummary;
  classId: string;
  onChoose: (classId: string) => void;
}) {
  const t = useTranslations("studentMistakes");
  const tAcademic = useTranslations("academic");
  if (summary.classes.length < 2) return null;
  return (
    <div role="group" aria-label={t("page.chooseClass")} className="flex flex-wrap gap-2">
      {summary.classes.map((summaryClass) => (
        <Button
          key={summaryClass.classId}
          type="button"
          size="sm"
          variant={summaryClass.classId === classId ? "default" : "outline"}
          aria-pressed={summaryClass.classId === classId}
          onClick={() => onChoose(summaryClass.classId)}
        >
          {tAcademic(classLabelKey(summaryClass.grade))}
        </Button>
      ))}
    </div>
  );
}

function ClassMistakes({ summary }: { summary: ClassMistakeSummary }) {
  const t = useTranslations("studentMistakes");
  const tAcademic = useTranslations("academic");
  const locale = useLocale() as Locale;
  const n = (value: number) => formatNumber(value, locale);
  return (
    <>
      <section
        aria-labelledby="class-mistakes-heading"
        className="grid gap-4 rounded-xl border bg-card p-4"
        data-testid="class-mistakes"
      >
        <h2 id="class-mistakes-heading" className="text-lg font-semibold">
          {tAcademic(classLabelKey(summary.grade))}
        </h2>
        <dl className="flex flex-wrap gap-x-6 gap-y-1 text-sm" data-testid="mistake-counts">
          <div className="flex gap-2">
            <dt className="text-muted-foreground">{t("counts.open")}</dt>
            <dd className="font-semibold tabular-nums">{n(summary.open)}</dd>
          </div>
          <div className="flex gap-2">
            <dt className="text-muted-foreground">{t("counts.resolved")}</dt>
            <dd className="font-semibold tabular-nums">{n(summary.resolved)}</dd>
          </div>
          <div className="flex gap-2">
            <dt className="text-muted-foreground">{t("counts.revisable")}</dt>
            <dd className="font-semibold tabular-nums">{n(summary.revisable)}</dd>
          </div>
        </dl>
        <RevisionStarter summary={summary} />
      </section>
      <MistakeLog classId={summary.classId} />
    </>
  );
}

function RevisionStarter({ summary }: { summary: ClassMistakeSummary }) {
  const t = useTranslations("studentMistakes");
  const tApi = useTranslations("common.apiErrors");
  const locale = useLocale() as Locale;
  const router = useRouter();
  const start = useStartRevision();
  const sizes = revisionSizes(summary.revisable);
  const [size, setSize] = useState(() => defaultRevisionSize(summary.revisable));
  const [error, setError] = useState<string>();
  const chosen = sizes.includes(size) ? size : (sizes.at(-1) ?? 1);

  if (summary.inProgressRevisionAttemptId) {
    return (
      <div className="grid gap-2" data-testid="revision-starter">
        <p className="text-sm text-muted-foreground">{t("revision.inProgressNote")}</p>
        <div>
          <Button asChild>
            <Link href={revisionAttemptHref(summary.inProgressRevisionAttemptId)}>
              {t("revision.resume")}
            </Link>
          </Button>
        </div>
      </div>
    );
  }

  if (summary.revisable === 0) {
    return (
      <p className="text-sm text-muted-foreground" data-testid="revision-starter">
        {summary.open === 0 ? t("revision.nothingOpen") : t("revision.nothingRevisable")}
      </p>
    );
  }

  return (
    <form
      noValidate
      className="grid gap-2"
      data-testid="revision-starter"
      onSubmit={(event) => {
        event.preventDefault();
        setError(undefined);
        void start.mutateAsync({ classId: summary.classId, questionCount: chosen }).then(
          (attempt) => router.push(localizeHref(revisionAttemptHref(attempt.id), locale)),
          (failure: unknown) => setError(mistakeErrorMessage(failure, t, (key) => tApi(key))),
        );
      }}
    >
      <div className="flex flex-wrap items-center gap-2">
        <label htmlFor="revision-size" className="text-sm">
          {t("revision.sizeLabel")}
        </label>
        <select
          id="revision-size"
          className={SELECT_CLASS}
          value={chosen}
          onChange={(event) => setSize(Number(event.target.value))}
        >
          {sizes.map((option) => (
            <option key={option} value={option}>
              {t("revision.sizeOption", { count: option, shown: formatNumber(option, locale) })}
            </option>
          ))}
        </select>
        <Button type="submit" disabled={start.isPending}>
          {t("revision.start")}
        </Button>
      </div>
      {error ? (
        <Alert variant="destructive" role="alert">
          <AlertDescription>{error}</AlertDescription>
        </Alert>
      ) : null}
    </form>
  );
}

const STATUS_FILTERS: { value: MistakeStatusFilter; key: "open" | "resolved" | "all" }[] = [
  { value: "Open", key: "open" },
  { value: "Resolved", key: "resolved" },
  { value: null, key: "all" },
];

function MistakeLog({ classId }: { classId: string }) {
  const t = useTranslations("studentMistakes");
  const [status, setStatus] = useState<MistakeStatusFilter>("Open");
  const [page, setPage] = useState(1);
  const mistakes = useMyMistakes(classId, status, page);

  return (
    <section aria-labelledby="mistake-log-heading" className="grid gap-4" data-testid="mistake-log">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 id="mistake-log-heading" className="text-lg font-semibold">
          {t("log.title")}
        </h2>
        <div role="group" aria-label={t("log.filterLabel")} className="flex flex-wrap gap-2">
          {STATUS_FILTERS.map((filter) => (
            <Button
              key={filter.key}
              type="button"
              size="sm"
              variant={status === filter.value ? "default" : "outline"}
              aria-pressed={status === filter.value}
              onClick={() => {
                setStatus(filter.value);
                setPage(1);
              }}
            >
              {t(`log.filters.${filter.key}`)}
            </Button>
          ))}
        </div>
      </div>
      {mistakes.isError && !mistakes.data ? (
        <LoadFailure
          headingLevel="h3"
          error={mistakes.error}
          onRetry={() => void mistakes.refetch()}
        />
      ) : !mistakes.data ? (
        <LoadingSkeleton variant="list" label={t("states.loading")} />
      ) : mistakes.data.items.length === 0 ? (
        <EmptyState
          headingLevel="h3"
          icon={status === "Open" ? CircleCheckIcon : NotebookPenIcon}
          title={t(
            `log.empty.${status === null ? "all" : status === "Open" ? "open" : "resolved"}.title`,
          )}
          description={t(
            `log.empty.${status === null ? "all" : status === "Open" ? "open" : "resolved"}.description`,
          )}
        />
      ) : (
        <>
          <ul
            aria-label={t("log.listLabel")}
            aria-busy={mistakes.isFetching}
            className="grid gap-2"
          >
            {mistakes.data.items.map((mistake) => (
              <MistakeRow key={mistake.versionId} mistake={mistake} />
            ))}
          </ul>
          <Paging
            page={mistakes.data.page}
            pages={mistakes.data.totalPages}
            total={mistakes.data.totalCount}
            onPage={setPage}
          />
        </>
      )}
    </section>
  );
}

function MistakeRow({ mistake }: { mistake: Mistake }) {
  const t = useTranslations("studentMistakes");
  const locale = useLocale() as Locale;
  const open = mistake.status === "Open";

  return (
    <li
      className="grid gap-2 rounded-lg border bg-card p-3 text-sm"
      data-testid="mistake"
      data-status={mistake.status}
      data-revision={mistake.revision ?? "none"}
    >
      <div className="flex flex-wrap items-center gap-2">
        <Badge variant={open ? "destructive" : "success"}>{t(`status.${mistake.status}`)}</Badge>
        {open && mistake.revision ? (
          <Badge variant={mistake.revision === "Available" ? "outline" : "secondary"}>
            {t(`revisionState.${mistake.revision}`)}
          </Badge>
        ) : null}
        <span className="text-muted-foreground">
          {t("log.wrongCount", {
            count: mistake.wrongCount,
            shown: formatNumber(mistake.wrongCount, locale),
          })}
        </span>
      </div>
      <p lang={mistake.language} className="font-medium whitespace-pre-wrap">
        {mistake.stem}
      </p>
      <FallbackNote text={mistake} inline />
      <p className="text-muted-foreground">
        <Link href={lastWrongHref(mistake)} className={linkClass}>
          {t(`log.lastWrong.${mistake.lastWrongKind}`, {
            date: formatDate(mistake.lastWrongAt, locale, "short"),
          })}
        </Link>
        {mistake.resolvedAt
          ? ` · ${t("log.resolvedAt", { date: formatDate(mistake.resolvedAt, locale, "short") })}`
          : null}
      </p>
      {open && mistake.revision && mistake.revision !== "Available" ? (
        <p className="text-xs text-muted-foreground">{t(`revisionNote.${mistake.revision}`)}</p>
      ) : null}
    </li>
  );
}

// ---- One revision attempt -----------------------------------------------------------------------------

export function RevisionAttemptPage({ attemptId }: { attemptId: string }) {
  const t = useTranslations("studentMistakes");
  const tStudent = useTranslations("studentAcademic");
  const revision = useRevision(attemptId);

  if (revision.isError && !revision.data) {
    if (isSubscriptionRequired(revision.error)) {
      return (
        <ErrorState
          headingLevel="h1"
          title={t("attempt.lockedTitle")}
          message={t("attempt.lockedDescription")}
          actions={
            <Button asChild variant="outline">
              <Link href={myClassesHref}>{tStudent("states.backToClasses")}</Link>
            </Button>
          }
        />
      );
    }
    return (
      <LoadFailure
        headingLevel="h1"
        error={revision.error}
        onRetry={() => void revision.refetch()}
      />
    );
  }
  if (!revision.data) return <LoadingSkeleton variant="page" label={t("attempt.loading")} />;

  return revision.data.status === "Submitted" ? (
    <RevisionResult attempt={revision.data} />
  ) : (
    // Keyed by attempt so a new attempt never inherits another's selections.
    <RevisionForm key={revision.data.id} attempt={revision.data} />
  );
}

function useRevisionTitle(attempt: RevisionAttempt) {
  const t = useTranslations("studentMistakes");
  const tAcademic = useTranslations("academic");
  return t("attempt.title", { class: tAcademic(classLabelKey(attempt.grade)) });
}

function RevisionForm({ attempt }: { attempt: RevisionAttempt }) {
  const t = useTranslations("studentMistakes");
  const tApi = useTranslations("common.apiErrors");
  const submit = useSubmitRevision();
  const [error, setError] = useState<string>();
  return (
    <AttemptAnswerForm
      title={useRevisionTitle(attempt)}
      questionCount={attempt.questionCount}
      questions={attempt.questions}
      pending={submit.isPending}
      error={error}
      onSubmit={(answers) => {
        setError(undefined);
        void submit
          .mutateAsync({ id: attempt.id, answers })
          .catch((failure: unknown) =>
            setError(mistakeErrorMessage(failure, t, (key) => tApi(key))),
          );
      }}
    />
  );
}

function RevisionResult({ attempt }: { attempt: RevisionAttempt }) {
  const t = useTranslations("studentMistakes");
  return (
    <GradedAttempt
      title={useRevisionTitle(attempt)}
      submittedAt={attempt.submittedAt}
      correctCount={attempt.correctCount}
      questionCount={attempt.questionCount}
      questions={attempt.questions}
      actions={
        <Button asChild variant="outline">
          <Link href={myClassMistakesHref(attempt.classId)}>{t("attempt.backToMistakes")}</Link>
        </Button>
      }
    />
  );
}
