"use client";

import { useEffect, useId, useMemo, useRef, useState } from "react";
import { useRouter } from "next/navigation";
import { useQueryClient } from "@tanstack/react-query";
import {
  CheckIcon,
  ChevronDownIcon,
  ClipboardListIcon,
  LockIcon,
  TimerIcon,
  XIcon,
} from "lucide-react";
import { useLocale, useTranslations } from "next-intl";

import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { PageHeader } from "@/components/shared/page-header";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { ConfirmButton } from "@/features/academic/components/confirm-button";
import { Paging } from "@/features/academic/components/node-list";
import type { AnchorKind } from "@/features/content/api";
import {
  FallbackNote,
  LoadFailure,
} from "@/features/student-academic/components/student-academic-pages";
import { myClassesHref } from "@/features/student-academic/labels";
import { isSubscriptionRequired } from "@/features/student-content/labels";
import { saveTestAnswer } from "@/features/test/api";
import {
  CqQuestionFields,
  CqQuestionResult,
  initialCqTexts,
  isCqAnswered,
  useCqAutosave,
} from "@/features/test/components/cq-answering";
import { LocalTime, TimeZoneNote } from "@/features/test/components/local-time";
import { isAttemptFinished, testAttemptHref, testErrorMessage } from "@/features/test/labels";
import {
  testKeys,
  useMyTests,
  useStartTestAttempt,
  useSubmitTestAttempt,
  useTestAttempt,
} from "@/features/test/queries";
import type { StudentTest, TestAttempt, TestAttemptQuestion } from "@/features/test/schemas";
import {
  createAutosaver,
  formatRemaining,
  remainingMs,
  type SaveStatus,
  serverOffset,
  URGENT_MS,
} from "@/features/test/timing";
import type { Locale } from "@/i18n/locales";
import { Link } from "@/i18n/link";
import { localizeHref } from "@/i18n/paths";
import { apiClient } from "@/lib/api/client";
import { BookmarkToggle } from "@/features/student-tools/components/bookmark-toggle";

/**
 * Student timed tests (L6.1): the published tests of an academic item, opened on demand, with their window in the
 * Student's time zone; starting (after the instructions) or resuming an attempt; answering with each answer saved as it
 * is chosen; a countdown that only displays the server's deadline; and the result only once the window has closed. The
 * API decides everything — approved class access first, then a subscription for anything that is not a free preview;
 * the window, the attempt limit, the deadline (no grace period), grading and the release of results — and never sends
 * the score, the key or the explanations before the window closes. Nothing here is authorization, timing or grading.
 *
 * L6.3: a test may also hold CQ questions (typed answers per sub-question, autosaved). Its results come only once the
 * teachers have graded every answer and released them; MCQ results and CQ marks are shown separately, never combined.
 */

/** A "Tests" toggle that loads the published tests of one academic item when it is opened. */
export function AnchorTestsForStudent({
  anchorKind,
  anchorId,
  name,
}: {
  anchorKind: AnchorKind;
  anchorId: string;
  name: string;
}) {
  const t = useTranslations("test.student");
  const [open, setOpen] = useState(false);
  const regionId = useId();
  return (
    <div className="grid gap-2" data-testid="student-tests">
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
          <ClipboardListIcon aria-hidden="true" className="size-4" />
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
        {open ? <TestList anchorKind={anchorKind} anchorId={anchorId} name={name} /> : null}
      </div>
    </div>
  );
}

function TestList({
  anchorKind,
  anchorId,
  name,
}: {
  anchorKind: AnchorKind;
  anchorId: string;
  name: string;
}) {
  const t = useTranslations("test.student");
  const [page, setPage] = useState(1);
  const tests = useMyTests(anchorKind, anchorId, page);

  if (tests.isError && !tests.data) {
    return (
      <LoadFailure
        headingLevel="h3"
        title={t("listErrorTitle")}
        error={tests.error}
        onRetry={() => void tests.refetch()}
      />
    );
  }
  if (!tests.data) return <LoadingSkeleton variant="list" label={t("loading")} />;
  if (tests.data.items.length === 0)
    return <p className="text-sm text-muted-foreground">{t("empty")}</p>;

  const anyLocked = tests.data.items.some((test) => test.access === "Locked");
  return (
    <div className="grid gap-2">
      <TimeZoneNote />
      <ul
        aria-label={t("listLabel", { name })}
        aria-busy={tests.isFetching}
        className="grid gap-3 border-s-2 ps-4"
      >
        {tests.data.items.map((test) => (
          <li key={test.id}>
            <TestEntry test={test} />
          </li>
        ))}
      </ul>
      {anyLocked ? <p className="text-xs text-muted-foreground">{t("lockedNote")}</p> : null}
      <Paging
        page={tests.data.page}
        pages={tests.data.totalPages}
        total={tests.data.totalCount}
        onPage={setPage}
      />
    </div>
  );
}

const STATE_VARIANT = { Upcoming: "outline", Open: "success", Closed: "secondary" } as const;

/** One test of a Student list (an anchor's tests, or the dashboard's upcoming tests, L9a). */
export function TestEntry({ test }: { test: StudentTest }) {
  const t = useTranslations("test.student");
  const tApi = useTranslations("common.apiErrors");
  const tTest = useTranslations("test");
  const locale = useLocale() as Locale;
  const router = useRouter();
  const start = useStartTestAttempt();
  const [error, setError] = useState<string>();
  const locked = test.access === "Locked";
  const canResume = Boolean(test.inProgressAttemptId) && test.state === "Open";
  const canStart =
    !locked &&
    test.state === "Open" &&
    !test.inProgressAttemptId &&
    test.attemptsUsed < test.maxAttempts;
  const go = () => {
    setError(undefined);
    void start.mutateAsync(test.id).then(
      (attempt) => router.push(localizeHref(testAttemptHref(attempt.id), locale)),
      (failure: unknown) => setError(testErrorMessage(failure, tTest, (key) => tApi(key))),
    );
  };

  return (
    <div
      className="grid gap-1 text-sm"
      data-testid="student-test"
      data-access={test.access}
      data-state={test.state}
    >
      <div className="flex flex-wrap items-center gap-2">
        {locked ? (
          <LockIcon aria-hidden="true" className="size-4 text-muted-foreground" />
        ) : (
          <ClipboardListIcon aria-hidden="true" className="size-4 text-muted-foreground" />
        )}
        <span lang={test.language} className={locked ? "text-muted-foreground" : "font-medium"}>
          {test.title}
        </span>
        <Badge variant={STATE_VARIANT[test.state]}>{t(`state.${test.state}`)}</Badge>
        <Badge variant={test.access === "Preview" ? "success" : "outline"}>
          {t(`access.${test.access}`)}
        </Badge>
        <FallbackNote text={test} inline />
        <BookmarkToggle kind="Test" targetId={test.id} name={test.title} />
      </div>
      {test.description ? (
        <p lang={test.language} className="text-muted-foreground">
          {test.description}
        </p>
      ) : null}
      <p className="text-muted-foreground">
        {t("window")} <LocalTime value={test.opensAt} /> – <LocalTime value={test.closesAt} />
      </p>
      <p className="text-muted-foreground">
        {t("facts", {
          questions: test.questionCount,
          minutes: test.durationMinutes,
          used: test.attemptsUsed,
          max: test.maxAttempts,
        })}
      </p>
      {test.lastResult ? (
        <p>
          <Link
            href={testAttemptHref(test.lastResult.attemptId)}
            className="underline underline-offset-2"
            data-testid="test-last-result"
          >
            {test.hasCqQuestions
              ? [
                  test.lastResult.mcqQuestionCount > 0
                    ? t("lastResultMcq", {
                        correct: test.lastResult.correctCount,
                        total: test.lastResult.mcqQuestionCount,
                      })
                    : null,
                  t("lastResultCq", {
                    marks: test.lastResult.cqMarks ?? 0,
                    max: test.lastResult.cqMaxMarks ?? 0,
                  }),
                ]
                  .filter(Boolean)
                  .join(" · ")
              : t("lastResult", {
                  correct: test.lastResult.correctCount,
                  total: test.lastResult.questionCount,
                })}
          </Link>
        </p>
      ) : test.attemptsUsed > 0 && !test.resultsReleased ? (
        <p className="text-muted-foreground" data-testid="test-results-pending">
          {test.hasCqQuestions ? (
            t("resultsAfterGrading")
          ) : (
            <>
              {t("resultsAfter")} <LocalTime value={test.closesAt} />
            </>
          )}
        </p>
      ) : null}
      {canResume ? (
        <div>
          <Button type="button" size="sm" variant="outline" disabled={start.isPending} onClick={go}>
            {t("resume")}
          </Button>
        </div>
      ) : canStart ? (
        <div>
          <ConfirmButton
            label={t("start")}
            title={t("instructionsTitle")}
            description={
              <span className="grid gap-2">
                <span>
                  {t("instructionsDuration", {
                    minutes: test.durationMinutes,
                    questions: test.questionCount,
                  })}
                </span>
                <span>{t("instructionsDeadline")}</span>
                <span>{t("instructionsAutosave")}</span>
                {test.hasCqQuestions ? <span>{t("instructionsCq")}</span> : null}
                <span>
                  {test.hasCqQuestions ? t("instructionsResultsCq") : t("instructionsResults")}
                </span>
              </span>
            }
            confirmLabel={t("startNow")}
            disabled={start.isPending}
            onConfirm={go}
          />
        </div>
      ) : !locked && test.state === "Open" && test.attemptsUsed >= test.maxAttempts ? (
        <p className="text-muted-foreground">{t("noAttemptsLeft")}</p>
      ) : null}
      {error ? (
        <Alert variant="destructive" role="alert">
          <AlertDescription>{error}</AlertDescription>
        </Alert>
      ) : null}
    </div>
  );
}

// ---- One attempt -------------------------------------------------------------------------------------

export function TestAttemptPage({ attemptId }: { attemptId: string }) {
  const t = useTranslations("test.student");
  const tStudent = useTranslations("studentAcademic");
  const query = useTestAttempt(attemptId);

  if (query.isError && !query.data) {
    if (isSubscriptionRequired(query.error)) {
      return (
        <ErrorState
          headingLevel="h1"
          title={t("lockedTitle")}
          message={t("lockedDescription")}
          actions={
            <Button asChild variant="outline">
              <Link href={myClassesHref}>{tStudent("states.backToClasses")}</Link>
            </Button>
          }
        />
      );
    }
    return (
      <LoadFailure headingLevel="h1" error={query.error} onRetry={() => void query.refetch()} />
    );
  }
  if (!query.data) return <LoadingSkeleton variant="page" label={t("loading")} />;

  const { attempt, receivedAt } = query.data;
  return attempt.status === "InProgress" ? (
    // Keyed by attempt so a new attempt never inherits another's selections.
    <AttemptForm key={attempt.id} attempt={attempt} receivedAt={receivedAt} />
  ) : attempt.resultsReleased ? (
    <AttemptResult attempt={attempt} />
  ) : (
    <AttemptFinished attempt={attempt} />
  );
}

/** The display-only countdown: the server's deadline, corrected for the browser clock; at zero the server is asked. */
function Countdown({
  deadlineAt,
  offset,
  onElapsed,
}: {
  deadlineAt: string;
  offset: number;
  onElapsed: () => void;
}) {
  const t = useTranslations("test.student");
  const [now, setNow] = useState(() => Date.now());
  const elapsedRef = useRef(onElapsed);
  useEffect(() => {
    elapsedRef.current = onElapsed;
  });
  const left = remainingMs(deadlineAt, offset, now);
  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), 1000);
    return () => window.clearInterval(timer);
  }, []);
  const done = left <= 0;
  // At zero the server decides: it is asked now, and again every few seconds until it reports the attempt finished
  // (the browser's estimate may run slightly ahead of the server's clock).
  useEffect(() => {
    if (!done) return;
    elapsedRef.current();
    const retry = window.setInterval(() => elapsedRef.current(), 5000);
    return () => window.clearInterval(retry);
  }, [done]);
  const urgent = left <= URGENT_MS;
  return (
    <div
      className={
        urgent
          ? "flex items-center gap-2 rounded-lg border border-destructive p-3 text-destructive"
          : "flex items-center gap-2 rounded-lg border p-3"
      }
      data-testid="test-countdown"
    >
      <TimerIcon aria-hidden="true" className="size-5" />
      <span className="text-sm">{t("timeLeft")}</span>
      {/* Read out only at the minute so screen readers are not flooded every second. */}
      <span className="font-mono text-lg font-semibold tabular-nums" aria-hidden="true">
        {formatRemaining(left)}
      </span>
      <span className="sr-only" aria-live="polite">
        {t("minutesLeft", { count: Math.ceil(left / 60000) })}
      </span>
      <span className="ms-auto text-xs text-muted-foreground">
        {t("deadline")} <LocalTime value={deadlineAt} />
      </span>
    </div>
  );
}

function AttemptForm({ attempt, receivedAt }: { attempt: TestAttempt; receivedAt: number }) {
  const t = useTranslations("test.student");
  const tTest = useTranslations("test");
  const tApi = useTranslations("common.apiErrors");
  const queryClient = useQueryClient();
  const submit = useSubmitTestAttempt();
  const [selected, setSelected] = useState<Record<number, string[]>>(() =>
    Object.fromEntries(
      attempt.questions.map((question) => [question.position, question.selectedOptionIds]),
    ),
  );
  const [status, setStatus] = useState<Record<number, SaveStatus>>({});
  const [error, setError] = useState<string>();
  const offset = useMemo(
    () => serverOffset(attempt.serverNow, receivedAt),
    [attempt.serverNow, receivedAt],
  );
  const reload = () => queryClient.invalidateQueries({ queryKey: testKeys.attempt(attempt.id) });
  const [texts, setTexts] = useState<Record<string, string>>(() =>
    initialCqTexts(attempt.questions),
  );
  const cq = useCqAutosave(attempt.id);

  const saver = useMemo(
    () =>
      createAutosaver(
        async (position, optionIds) => {
          await saveTestAnswer(apiClient, attempt.id, position, optionIds);
        },
        (position, next, failure) => {
          setStatus((current) => ({ ...current, [position]: next }));
          // The deadline passed or the attempt was finished elsewhere: the server's state is shown.
          if (next === "failed" && isAttemptFinished(failure))
            void queryClient.invalidateQueries({ queryKey: testKeys.attempt(attempt.id) });
        },
      ),
    [attempt.id, queryClient],
  );
  // Stopped on unmount, resumed on (re)mount: React's development Strict Mode unmounts and mounts once more.
  useEffect(() => {
    saver.resume();
    return () => saver.stop();
  }, [saver]);

  const answered = attempt.questions.filter((question) =>
    question.contentType === "CqQuestion"
      ? isCqAnswered(texts, question)
      : (selected[question.position] ?? []).length > 0,
  ).length;
  const failed = Object.values(status).some((value) => value === "failed") || cq.failed;
  const saving = Object.values(status).some((value) => value === "saving");

  const choose = (question: TestAttemptQuestion, optionId: string, checked: boolean) => {
    const now = selected[question.position] ?? [];
    const next = question.selectMultiple
      ? checked
        ? [...now, optionId]
        : now.filter((id) => id !== optionId)
      : [optionId];
    setSelected((current) => ({ ...current, [question.position]: next }));
    saver.change(question.position, next);
  };
  const clear = (question: TestAttemptQuestion) => {
    setSelected((current) => ({ ...current, [question.position]: [] }));
    saver.change(question.position, []);
  };

  const send = () => {
    setError(undefined);
    // Typed answers waiting for their pause are saved first (the server keeps only what reached it in time).
    void cq
      .settle()
      .then(() => submit.mutateAsync(attempt.id))
      .catch((failure: unknown) => setError(testErrorMessage(failure, tTest, (key) => tApi(key))));
  };

  return (
    <div className="grid gap-6">
      <PageHeader
        title={attempt.testTitle}
        description={t("attemptDescription", {
          count: attempt.questionCount,
          number: attempt.attemptNumber,
        })}
      />
      <div className="sticky top-2 z-10 bg-background">
        <Countdown
          deadlineAt={attempt.deadlineAt}
          offset={offset}
          onElapsed={() => void reload()}
        />
      </div>
      <form
        noValidate
        className="grid gap-4"
        onSubmit={(event) => {
          event.preventDefault();
          send();
        }}
      >
        <ol className="grid gap-4">
          {attempt.questions.map((question) => {
            if (question.contentType === "CqQuestion")
              return (
                <li key={question.position}>
                  <CqQuestionFields
                    question={question}
                    texts={texts}
                    autosave={cq}
                    onText={(key, text) => setTexts((current) => ({ ...current, [key]: text }))}
                  />
                </li>
              );
            const mine = selected[question.position] ?? [];
            const state = status[question.position];
            return (
              <li key={question.position}>
                <fieldset
                  className="grid gap-3 rounded-xl border bg-card p-4"
                  data-testid="test-question"
                  data-save={state ?? "idle"}
                >
                  <legend className="sr-only">
                    {t("questionNumber", { number: question.position })}
                  </legend>
                  <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                    <span>
                      {t("questionNumber", { number: question.position })}
                      {question.selectMultiple
                        ? ` · ${t("selectMultiple")}`
                        : ` · ${t("selectOne")}`}
                    </span>
                    <span className="ms-auto" aria-live="polite" data-testid="save-status">
                      {state === "saving"
                        ? t("saving")
                        : state === "saved"
                          ? t("saved")
                          : state === "failed"
                            ? t("saveFailed")
                            : null}
                    </span>
                  </div>
                  <p lang={question.language} className="font-medium whitespace-pre-wrap">
                    {question.stem}
                  </p>
                  <FallbackNote text={question} inline />
                  <div className="grid gap-2">
                    {question.options.map((option) => (
                      <label key={option.id} className="flex items-start gap-2 text-sm">
                        <input
                          type={question.selectMultiple ? "checkbox" : "radio"}
                          name={`question-${question.position}`}
                          className="mt-0.5 size-4"
                          checked={mine.includes(option.id)}
                          onChange={(event) => choose(question, option.id, event.target.checked)}
                        />
                        <span lang={question.language}>{option.text}</span>
                      </label>
                    ))}
                  </div>
                  {mine.length > 0 ? (
                    <div>
                      <Button
                        type="button"
                        variant="ghost"
                        size="sm"
                        onClick={() => clear(question)}
                      >
                        {t("clearAnswer")}
                      </Button>
                    </div>
                  ) : null}
                </fieldset>
              </li>
            );
          })}
        </ol>
        {failed ? (
          <Alert variant="destructive" role="alert">
            <AlertDescription>{t("saveFailedHelp")}</AlertDescription>
          </Alert>
        ) : null}
        {error ? (
          <Alert variant="destructive" role="alert">
            <AlertDescription>{error}</AlertDescription>
          </Alert>
        ) : null}
        <p className="text-sm text-muted-foreground" aria-live="polite">
          {t("answered", { answered, total: attempt.questionCount })}
        </p>
        <div>
          <ConfirmButton
            label={t("submit")}
            title={t("confirmSubmitTitle")}
            description={
              answered < attempt.questionCount
                ? t("confirmUnansweredDescription", { count: attempt.questionCount - answered })
                : t("confirmSubmitDescription")
            }
            confirmLabel={t("submit")}
            disabled={submit.isPending || saving}
            onConfirm={send}
          />
        </div>
      </form>
    </div>
  );
}

/** Submitted or expired, before the window closes: no score and no questions until the results are released. */
function AttemptFinished({ attempt }: { attempt: TestAttempt }) {
  const t = useTranslations("test.student");
  const tStudent = useTranslations("studentAcademic");
  return (
    <div className="grid gap-6">
      <PageHeader title={attempt.testTitle} />
      <Alert variant={attempt.status === "Expired" ? "destructive" : "success"} role="status">
        <AlertDescription data-testid="attempt-finished">
          {attempt.status === "Expired" ? t("expiredMessage") : t("submittedMessage")}
        </AlertDescription>
      </Alert>
      <p className="text-sm" data-testid="results-available-at">
        {attempt.hasCqQuestions ? (
          t("resultsAfterGrading")
        ) : (
          <>
            {t("resultsAfter")} <LocalTime value={attempt.resultsAvailableAt} />
          </>
        )}
      </p>
      <TimeZoneNote />
      <div>
        <Button asChild variant="outline">
          <Link href={myClassesHref}>{tStudent("states.backToClasses")}</Link>
        </Button>
      </div>
    </div>
  );
}

function AttemptResult({ attempt }: { attempt: TestAttempt }) {
  const t = useTranslations("test.student");
  const tStudent = useTranslations("studentAcademic");
  return (
    <div className="grid gap-6">
      <PageHeader title={attempt.testTitle} />
      <p className="text-sm text-muted-foreground">
        {attempt.status === "Expired" ? t("finishedExpired") : t("finishedSubmitted")}{" "}
        {attempt.finishedAt ? <LocalTime value={attempt.finishedAt} /> : null}
      </p>
      {attempt.hasCqQuestions ? (
        // L6-D19: the MCQ result and the CQ marks are reported separately, never combined.
        <div className="grid gap-1" data-testid="test-score">
          {attempt.mcqQuestionCount > 0 ? (
            <p className="text-lg font-semibold" data-testid="test-score-mcq">
              {t("scoreMcq", {
                correct: attempt.correctCount ?? 0,
                total: attempt.mcqQuestionCount,
              })}
            </p>
          ) : null}
          <p className="text-lg font-semibold" data-testid="test-score-cq">
            {t("scoreCq", { marks: attempt.cqMarks ?? 0, max: attempt.cqMaxMarks ?? 0 })}
          </p>
          <p className="text-sm text-muted-foreground">{t("separateResults")}</p>
        </div>
      ) : (
        <p className="text-lg font-semibold" data-testid="test-score">
          {t("score", { correct: attempt.correctCount ?? 0, total: attempt.questionCount })}
        </p>
      )}
      <ol className="grid gap-4">
        {attempt.questions.map((question) => {
          if (question.contentType === "CqQuestion")
            return (
              <li key={question.position}>
                <CqQuestionResult question={question} />
              </li>
            );
          const selected = new Set(question.selectedOptionIds);
          const correct = new Set(question.correctOptionIds ?? []);
          return (
            <li key={question.position}>
              <article
                className="grid gap-3 rounded-xl border bg-card p-4"
                data-testid="test-result-question"
                data-correct={question.isCorrect ? "true" : "false"}
              >
                <div className="flex flex-wrap items-center gap-2">
                  <span className="text-xs text-muted-foreground">
                    {t("questionNumber", { number: question.position })}
                  </span>
                  <Badge variant={question.isCorrect ? "success" : "destructive"}>
                    {question.isCorrect
                      ? t("correct")
                      : selected.size === 0
                        ? t("unanswered")
                        : t("incorrect")}
                  </Badge>
                </div>
                <p lang={question.language} className="font-medium whitespace-pre-wrap">
                  {question.stem}
                </p>
                <ul className="grid gap-1 text-sm">
                  {question.options.map((option) => (
                    <li key={option.id} className="flex items-start gap-2">
                      {correct.has(option.id) ? (
                        <CheckIcon aria-hidden="true" className="mt-0.5 size-4 text-success" />
                      ) : selected.has(option.id) ? (
                        <XIcon aria-hidden="true" className="mt-0.5 size-4 text-destructive" />
                      ) : (
                        <span aria-hidden="true" className="size-4" />
                      )}
                      <span
                        lang={question.language}
                        className={correct.has(option.id) ? "font-medium" : undefined}
                      >
                        {option.text}
                      </span>
                      <span className="sr-only">
                        {[
                          correct.has(option.id) ? t("correctOption") : null,
                          selected.has(option.id) ? t("yourAnswer") : null,
                        ]
                          .filter(Boolean)
                          .join(", ")}
                      </span>
                      {selected.has(option.id) ? (
                        <span className="text-xs text-muted-foreground">({t("yourAnswer")})</span>
                      ) : null}
                    </li>
                  ))}
                </ul>
                {question.explanation ? (
                  <p lang={question.language} className="text-sm">
                    <span className="font-medium">{t("explanation")}: </span>
                    <span className="whitespace-pre-wrap">{question.explanation}</span>
                  </p>
                ) : null}
              </article>
            </li>
          );
        })}
      </ol>
      <div>
        <Button asChild variant="outline">
          <Link href={myClassesHref}>{tStudent("states.backToClasses")}</Link>
        </Button>
      </div>
    </div>
  );
}
