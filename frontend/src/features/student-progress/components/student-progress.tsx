"use client";

import { useState } from "react";
import { TrendingUpIcon, HistoryIcon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";
import { useSearchParams } from "next/navigation";

import { EmptyState } from "@/components/shared/empty-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { PageHeader } from "@/components/shared/page-header";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Paging } from "@/features/academic/components/node-list";
import { classLabelKey } from "@/features/academic/labels";
import {
  FallbackNote,
  linkClass,
  LoadFailure,
} from "@/features/student-academic/components/student-academic-pages";
import type { AttemptKindFilter } from "@/features/student-progress/api";
import {
  historyItemHref,
  myProgressHref,
  practiceAccuracy,
  practiceCoverage,
  historyResult,
  showsMcqAccuracy,
  testCoverage,
  testMcqAccuracy,
} from "@/features/student-progress/labels";
import {
  useMyAttempts,
  useMyClassProgress,
  useMyProgress,
} from "@/features/student-progress/queries";
import type {
  AttemptHistoryItem,
  ProgressSummary,
  ProgressTotals,
} from "@/features/student-progress/schemas";
import { Link } from "@/i18n/link";
import type { Locale } from "@/i18n/locales";
import { formatDate, formatNumber } from "@/lib/format";

/**
 * Student › Dashboard and Student › My progress (L7a). The API decides every number: the Student's own latest results
 * in the classes it currently approves, test scores only once released, MCQ counts and CQ marks apart. These views only
 * display them, with coverage and accuracy computed from the raw counts (no mastery labels or thresholds). No question
 * text, option or answer key is ever shown here; an attempt opens on its own page, which keeps its own access checks.
 */

// ---- Totals ---------------------------------------------------------------------------------------------

function Percent({ value }: { value: number | null }) {
  const locale = useLocale() as Locale;
  const t = useTranslations("studentProgress");
  return value === null ? null : (
    <span className="font-semibold tabular-nums">
      {t("percent", { value: formatNumber(value, locale) })}
    </span>
  );
}

/**
 * One scope's practice and test totals. `labelLevel` is the heading level of its "Practice quizzes" and "Tests" labels,
 * one below the heading of the scope it sits under; `compact` (the rows of the subject tree, whose names are already
 * headings or the disclosure's label) shows them as plain labels, never headings.
 */
export function ProgressTotalsView({
  totals,
  compact = false,
  labelLevel = "h3",
}: {
  totals: ProgressTotals;
  compact?: boolean;
  labelLevel?: "h3" | "h4";
}) {
  const t = useTranslations("studentProgress.totals");
  const locale = useLocale() as Locale;
  const n = (value: number) => formatNumber(value, locale);
  const { practice, tests } = totals;
  const hasCq = tests.cqMaxMarks > 0;
  const Label = compact ? "p" : labelLevel;

  return (
    <div
      className={compact ? "grid gap-2 text-sm sm:grid-cols-2" : "grid gap-4 sm:grid-cols-2"}
      data-testid="progress-totals"
    >
      <section className="grid gap-1" data-testid="progress-practice">
        <Label
          className={
            compact ? "text-xs font-medium text-muted-foreground" : "text-sm font-semibold"
          }
        >
          {t("practiceTitle")}
        </Label>
        {practice.available === 0 ? (
          <p className="text-sm text-muted-foreground">{t("noQuizzes")}</p>
        ) : (
          <dl className="grid gap-1 text-sm">
            <div className="flex flex-wrap items-baseline gap-x-2">
              <dt className="text-muted-foreground">{t("coverage")}</dt>
              <dd className="flex flex-wrap items-baseline gap-x-2">
                <Percent value={practiceCoverage(practice)} />
                <span>
                  {t("quizzesAttempted", {
                    attempted: n(practice.attempted),
                    available: n(practice.available),
                  })}
                </span>
              </dd>
            </div>
            <div className="flex flex-wrap items-baseline gap-x-2">
              <dt className="text-muted-foreground">{t("accuracy")}</dt>
              <dd className="flex flex-wrap items-baseline gap-x-2">
                {practice.questionCount === 0 ? (
                  <span className="text-muted-foreground">{t("noResultsYet")}</span>
                ) : (
                  <>
                    <Percent value={practiceAccuracy(practice)} />
                    <span>
                      {t("correctOf", {
                        correct: n(practice.correctCount),
                        total: n(practice.questionCount),
                      })}
                    </span>
                  </>
                )}
              </dd>
            </div>
          </dl>
        )}
      </section>

      <section className="grid gap-1" data-testid="progress-tests">
        <Label
          className={
            compact ? "text-xs font-medium text-muted-foreground" : "text-sm font-semibold"
          }
        >
          {t("testsTitle")}
        </Label>
        {tests.available === 0 ? (
          <p className="text-sm text-muted-foreground">{t("noTests")}</p>
        ) : (
          <dl className="grid gap-1 text-sm">
            <div className="flex flex-wrap items-baseline gap-x-2">
              <dt className="text-muted-foreground">{t("coverage")}</dt>
              <dd className="flex flex-wrap items-baseline gap-x-2">
                <Percent value={testCoverage(tests)} />
                <span>
                  {t("testsAttempted", {
                    attempted: n(tests.attempted),
                    available: n(tests.available),
                  })}
                </span>
              </dd>
            </div>
            {showsMcqAccuracy(tests) ? (
              <div className="flex flex-wrap items-baseline gap-x-2" data-testid="progress-mcq">
                <dt className="text-muted-foreground">{t("mcqAccuracy")}</dt>
                <dd className="flex flex-wrap items-baseline gap-x-2">
                  {tests.mcqQuestionCount === 0 ? (
                    <span className="text-muted-foreground">{t("noReleasedResults")}</span>
                  ) : (
                    <>
                      <Percent value={testMcqAccuracy(tests)} />
                      <span>
                        {t("correctOf", {
                          correct: n(tests.mcqCorrectCount),
                          total: n(tests.mcqQuestionCount),
                        })}
                      </span>
                    </>
                  )}
                </dd>
              </div>
            ) : null}
            {hasCq ? (
              <div className="flex flex-wrap items-baseline gap-x-2" data-testid="progress-cq">
                <dt className="text-muted-foreground">{t("cqMarks")}</dt>
                <dd>{t("marksOf", { marks: n(tests.cqMarks), max: n(tests.cqMaxMarks) })}</dd>
              </div>
            ) : null}
            {tests.awaitingResults > 0 ? (
              <div
                className="flex flex-wrap items-baseline gap-x-2"
                data-testid="progress-awaiting"
              >
                <dt className="text-muted-foreground">{t("awaitingResults")}</dt>
                <dd>{t("testsAwaiting", { shown: n(tests.awaitingResults) })}</dd>
              </div>
            ) : null}
          </dl>
        )}
      </section>
    </div>
  );
}

// ---- Dashboard ------------------------------------------------------------------------------------------

/** The dashboard's progress: one card per approved class with its totals and a link to the details. */
export function DashboardProgress() {
  const t = useTranslations("studentProgress");
  const tAcademic = useTranslations("academic");
  const summary = useMyProgress();

  if (summary.isError && !summary.data)
    return <LoadFailure error={summary.error} onRetry={() => void summary.refetch()} />;
  if (!summary.data)
    return <LoadingSkeleton variant="cards" count={2} label={t("states.loading")} />;
  if (summary.data.classes.length === 0) {
    return (
      <EmptyState
        icon={TrendingUpIcon}
        title={t("dashboard.emptyTitle")}
        description={t("dashboard.emptyDescription")}
      />
    );
  }

  return (
    <section aria-labelledby="dashboard-progress-heading" className="grid gap-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 id="dashboard-progress-heading" className="text-lg font-semibold">
          {t("dashboard.title")}
        </h2>
        <Button asChild variant="outline" size="sm">
          <Link href={myProgressHref}>{t("dashboard.openProgress")}</Link>
        </Button>
      </div>
      <ul className="grid gap-4 lg:grid-cols-2">
        {summary.data.classes.map((summaryClass) => {
          const label = tAcademic(classLabelKey(summaryClass.grade));
          return (
            <li key={summaryClass.classId}>
              <article
                className="grid gap-3 rounded-xl border bg-card p-4"
                data-testid="dashboard-class-progress"
              >
                <h3 className="text-base font-semibold">
                  <Link
                    href={`${myProgressHref}?class=${encodeURIComponent(summaryClass.classId)}`}
                    className={linkClass}
                  >
                    {label}
                  </Link>
                </h3>
                <ProgressTotalsView totals={summaryClass.totals} labelLevel="h4" />
              </article>
            </li>
          );
        })}
      </ul>
    </section>
  );
}

// ---- My progress ----------------------------------------------------------------------------------------

export function MyProgressPage() {
  const t = useTranslations("studentProgress");
  const summary = useMyProgress();
  const requested = useSearchParams().get("class");
  const [chosen, setChosen] = useState<string | null>(null);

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
          icon={TrendingUpIcon}
          title={t("dashboard.emptyTitle")}
          description={t("dashboard.emptyDescription")}
        />
      </div>
    );
  }

  // Only a class the API returned can be chosen; anything else falls back to the first one.
  const ids = summary.data.classes.map((summaryClass) => summaryClass.classId);
  const classId =
    [chosen, requested].find((id): id is string => id !== null && ids.includes(id)) ?? ids[0]!;

  return (
    <div className="grid gap-6">
      {header}
      <ClassChooser summary={summary.data} classId={classId} onChoose={setChosen} />
      <ClassProgressView classId={classId} />
      <AttemptHistory classId={classId} />
    </div>
  );
}

function ClassChooser({
  summary,
  classId,
  onChoose,
}: {
  summary: ProgressSummary;
  classId: string;
  onChoose: (classId: string) => void;
}) {
  const t = useTranslations("studentProgress");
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

function ClassProgressView({ classId }: { classId: string }) {
  const t = useTranslations("studentProgress");
  const tAcademic = useTranslations("academic");
  const progress = useMyClassProgress(classId);

  if (progress.isError && !progress.data)
    return <LoadFailure error={progress.error} onRetry={() => void progress.refetch()} />;
  if (!progress.data) return <LoadingSkeleton variant="list" label={t("states.loading")} />;
  const data = progress.data;

  return (
    <section
      aria-labelledby="class-progress-heading"
      className="grid gap-4"
      data-testid="class-progress"
    >
      <div className="grid gap-3 rounded-xl border bg-card p-4">
        <h2 id="class-progress-heading" className="text-lg font-semibold">
          {tAcademic(classLabelKey(data.grade))}
        </h2>
        <ProgressTotalsView totals={data.totals} />
      </div>
      {data.subjects.length === 0 ? (
        <EmptyState
          headingLevel="h3"
          title={t("tree.emptyTitle")}
          description={t("tree.emptyDescription")}
        />
      ) : (
        <ul aria-label={t("tree.subjectsLabel")} className="grid gap-3">
          {data.subjects.map((subject) => (
            <li key={subject.id} className="rounded-xl border bg-card p-4">
              {/* The summary is only the subject's name (its accessible label); the subject's totals follow the
                  disclosure, still shown while it is closed, as a group named after the subject. */}
              <details className="group" data-testid="subject-progress">
                <summary className="cursor-pointer text-base font-semibold focus-visible:rounded-sm focus-visible:ring-3 focus-visible:ring-ring focus-visible:outline-none">
                  <span lang={subject.text.language}>{subject.text.name}</span>
                  <FallbackNote text={subject.text} inline />
                </summary>
                {subject.chapters.length === 0 ? (
                  <p className="mt-3 text-sm text-muted-foreground">{t("tree.noChapters")}</p>
                ) : (
                  <ul
                    aria-label={t("tree.chaptersLabel")}
                    className="mt-4 grid gap-3 border-s ps-4"
                  >
                    {subject.chapters.map((chapter) => (
                      <li key={chapter.id} className="grid gap-2" data-testid="chapter-progress">
                        <h3 className="text-sm font-semibold">
                          <span lang={chapter.text.language}>{chapter.text.name}</span>
                          <FallbackNote text={chapter.text} inline />
                        </h3>
                        <ProgressTotalsView totals={chapter.totals} compact />
                        {chapter.topics.length > 0 ? (
                          <ul
                            aria-label={t("tree.topicsLabel")}
                            className="grid gap-2 border-s ps-4"
                          >
                            {chapter.topics.map((topic) => (
                              <li
                                key={topic.id}
                                className="grid gap-1"
                                data-testid="topic-progress"
                              >
                                <h4 className="text-sm font-medium">
                                  <span lang={topic.text.language}>{topic.text.name}</span>
                                  <FallbackNote text={topic.text} inline />
                                </h4>
                                <ProgressTotalsView totals={topic.totals} compact />
                              </li>
                            ))}
                          </ul>
                        ) : null}
                      </li>
                    ))}
                  </ul>
                )}
              </details>
              <div
                role="group"
                aria-label={subject.text.name}
                className="mt-2"
                data-testid="subject-totals"
              >
                <ProgressTotalsView totals={subject.totals} compact />
              </div>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

// ---- History --------------------------------------------------------------------------------------------

const KIND_FILTERS: { value: AttemptKindFilter; key: "all" | "quizzes" | "tests" }[] = [
  { value: null, key: "all" },
  { value: "Quiz", key: "quizzes" },
  { value: "Test", key: "tests" },
];

function AttemptHistory({ classId }: { classId: string }) {
  const t = useTranslations("studentProgress.history");
  const tStates = useTranslations("studentProgress.states");
  const [kind, setKind] = useState<AttemptKindFilter>(null);
  const [page, setPage] = useState(1);
  const [forClass, setForClass] = useState(classId);
  // A new class starts the history at its first page.
  if (forClass !== classId) {
    setForClass(classId);
    setPage(1);
  }
  const attempts = useMyAttempts(kind, classId, page);

  return (
    <section aria-labelledby="history-heading" className="grid gap-4" data-testid="attempt-history">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 id="history-heading" className="text-lg font-semibold">
          {t("title")}
        </h2>
        <div role="group" aria-label={t("filterLabel")} className="flex flex-wrap gap-2">
          {KIND_FILTERS.map((filter) => (
            <Button
              key={filter.key}
              type="button"
              size="sm"
              variant={kind === filter.value ? "default" : "outline"}
              aria-pressed={kind === filter.value}
              onClick={() => {
                setKind(filter.value);
                setPage(1);
              }}
            >
              {t(`filters.${filter.key}`)}
            </Button>
          ))}
        </div>
      </div>
      {attempts.isError && !attempts.data ? (
        <LoadFailure
          headingLevel="h3"
          error={attempts.error}
          onRetry={() => void attempts.refetch()}
        />
      ) : !attempts.data ? (
        <LoadingSkeleton variant="list" label={tStates("loading")} />
      ) : attempts.data.items.length === 0 ? (
        <EmptyState
          headingLevel="h3"
          icon={HistoryIcon}
          title={t("emptyTitle")}
          description={t("emptyDescription")}
        />
      ) : (
        <>
          <ul aria-label={t("listLabel")} className="grid gap-2">
            {attempts.data.items.map((item) => (
              <HistoryRow key={item.attemptId} item={item} />
            ))}
          </ul>
          <Paging
            page={attempts.data.page}
            pages={attempts.data.totalPages}
            total={attempts.data.totalCount}
            onPage={setPage}
          />
        </>
      )}
    </section>
  );
}

function HistoryRow({ item }: { item: AttemptHistoryItem }) {
  const t = useTranslations("studentProgress.history");
  const locale = useLocale() as Locale;
  const n = (value: number) => formatNumber(value, locale);
  const result = historyResult(item);

  return (
    <li
      className="grid gap-1 rounded-lg border bg-card p-3 text-sm"
      data-testid="history-item"
      data-kind={item.kind}
      data-results={item.resultsAvailable ? "available" : "hidden"}
    >
      <div className="flex flex-wrap items-center gap-2">
        <Badge variant="outline">{t(`kinds.${item.kind}`)}</Badge>
        <Link href={historyItemHref(item)} className={`font-medium ${linkClass}`}>
          <span lang={item.language}>{item.title}</span>
        </Link>
        <FallbackNote text={item} inline />
        {item.attemptNumber ? (
          <span className="text-muted-foreground">
            {t("attemptNumber", { number: n(item.attemptNumber) })}
          </span>
        ) : null}
      </div>
      <p className="text-muted-foreground">
        {t("startedAt", { date: formatDate(item.startedAt, locale, "short") })}
        {item.finishedAt
          ? ` · ${t("finishedAt", { date: formatDate(item.finishedAt, locale, "short") })}`
          : null}
      </p>
      <p data-testid="history-result">
        {item.status === "InProgress" ? (
          t("inProgress")
        ) : !item.resultsAvailable ? (
          <span className="text-muted-foreground">{t("awaitingRelease")}</span>
        ) : (
          [
            result.mcq
              ? t("mcqResult", { correct: n(result.mcq.correct), total: n(result.mcq.total) })
              : null,
            result.cq ? t("cqResult", { marks: n(result.cq.marks), max: n(result.cq.max) }) : null,
          ]
            .filter((part) => part !== null)
            .join(" · ")
        )}
        {item.status === "Expired" ? (
          <span className="ms-2 text-muted-foreground">({t("expired")})</span>
        ) : null}
      </p>
    </li>
  );
}
