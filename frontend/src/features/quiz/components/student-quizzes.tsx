"use client";

import { type ReactNode, useId, useState } from "react";
import { useRouter } from "next/navigation";
import { CheckIcon, ChevronDownIcon, ListChecksIcon, LockIcon, XIcon } from "lucide-react";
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
import { attemptHref, quizErrorMessage } from "@/features/quiz/labels";
import {
  useAttempt,
  useMyQuizzes,
  useStartAttempt,
  useSubmitAttempt,
} from "@/features/quiz/queries";
import type { QuizAttempt, QuizAttemptQuestion, StudentQuiz } from "@/features/quiz/schemas";
import type { Locale } from "@/i18n/locales";
import { Link } from "@/i18n/link";
import { localizeHref } from "@/i18n/paths";
import { formatDate } from "@/lib/format";
import { BookmarkToggle } from "@/features/student-tools/components/bookmark-toggle";

/**
 * Student practice quizzes (L5): the published quizzes of an academic item, opened on demand; starting or resuming an
 * attempt; answering every question and submitting once; the graded result. The API decides everything — approved
 * class access first, then a subscription for anything that is not a free preview — and never sends the answer key or
 * the explanations before the attempt is submitted. Nothing here is authorization or grading.
 */

/** A "Practice quizzes" toggle that loads the published quizzes of one academic item when it is opened. */
export function AnchorQuizzesForStudent({
  anchorKind,
  anchorId,
  name,
}: {
  anchorKind: AnchorKind;
  anchorId: string;
  name: string;
}) {
  const t = useTranslations("quiz.student");
  const [open, setOpen] = useState(false);
  const regionId = useId();
  return (
    <div className="grid gap-2" data-testid="student-quizzes">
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
          <ListChecksIcon aria-hidden="true" className="size-4" />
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
        {open ? <QuizList anchorKind={anchorKind} anchorId={anchorId} name={name} /> : null}
      </div>
    </div>
  );
}

function QuizList({
  anchorKind,
  anchorId,
  name,
}: {
  anchorKind: AnchorKind;
  anchorId: string;
  name: string;
}) {
  const t = useTranslations("quiz.student");
  const [page, setPage] = useState(1);
  const quizzes = useMyQuizzes(anchorKind, anchorId, page);

  if (quizzes.isError && !quizzes.data) {
    return (
      <LoadFailure
        headingLevel="h3"
        title={t("listErrorTitle")}
        error={quizzes.error}
        onRetry={() => void quizzes.refetch()}
      />
    );
  }
  if (!quizzes.data) return <LoadingSkeleton variant="list" label={t("loading")} />;
  if (quizzes.data.items.length === 0)
    return <p className="text-sm text-muted-foreground">{t("empty")}</p>;

  const anyLocked = quizzes.data.items.some((quiz) => quiz.access === "Locked");
  return (
    <div className="grid gap-2">
      <ul
        aria-label={t("listLabel", { name })}
        aria-busy={quizzes.isFetching}
        className="grid gap-2 border-s-2 ps-4"
      >
        {quizzes.data.items.map((quiz) => (
          <li key={quiz.id}>
            <QuizEntry quiz={quiz} />
          </li>
        ))}
      </ul>
      {anyLocked ? <p className="text-xs text-muted-foreground">{t("lockedNote")}</p> : null}
      <Paging
        page={quizzes.data.page}
        pages={quizzes.data.totalPages}
        total={quizzes.data.totalCount}
        onPage={setPage}
      />
    </div>
  );
}

function QuizEntry({ quiz }: { quiz: StudentQuiz }) {
  const t = useTranslations("quiz.student");
  const tApi = useTranslations("common.apiErrors");
  const tQuiz = useTranslations("quiz");
  const locale = useLocale() as Locale;
  const router = useRouter();
  const start = useStartAttempt();
  const [error, setError] = useState<string>();
  const title = <span lang={quiz.language}>{quiz.title}</span>;
  const locked = quiz.access === "Locked";

  return (
    <div className="grid gap-1 text-sm" data-testid="student-quiz" data-access={quiz.access}>
      <div className="flex flex-wrap items-center gap-2">
        {locked ? (
          <LockIcon aria-hidden="true" className="size-4 text-muted-foreground" />
        ) : (
          <ListChecksIcon aria-hidden="true" className="size-4 text-muted-foreground" />
        )}
        <span className={locked ? "text-muted-foreground" : "font-medium"}>{title}</span>
        <Badge variant={quiz.access === "Preview" ? "success" : "outline"}>
          {t(`access.${quiz.access}`)}
        </Badge>
        <span className="text-muted-foreground">
          {t("questionCount", { count: quiz.questionCount })}
        </span>
        <FallbackNote text={quiz} inline />
        <BookmarkToggle kind="Quiz" targetId={quiz.id} name={quiz.title} />
      </div>
      {quiz.description ? (
        <p lang={quiz.language} className="text-muted-foreground">
          {quiz.description}
        </p>
      ) : null}
      {quiz.lastResult ? (
        <p>
          <Link
            href={attemptHref(quiz.lastResult.attemptId)}
            className="underline underline-offset-2"
          >
            {t("lastResult", {
              correct: quiz.lastResult.correctCount,
              total: quiz.lastResult.questionCount,
              date: formatDate(quiz.lastResult.submittedAt, locale, "short"),
            })}
          </Link>
        </p>
      ) : null}
      {!locked ? (
        <div>
          <Button
            type="button"
            size="sm"
            variant={quiz.inProgressAttemptId ? "outline" : "default"}
            disabled={start.isPending}
            onClick={() => {
              setError(undefined);
              void start.mutateAsync(quiz.id).then(
                (attempt) => router.push(localizeHref(attemptHref(attempt.id), locale)),
                (failure: unknown) =>
                  setError(quizErrorMessage(failure, tQuiz, (key) => tApi(key))),
              );
            }}
          >
            {quiz.inProgressAttemptId ? t("resume") : t("start")}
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

// ---- One attempt -------------------------------------------------------------------------------------

export function QuizAttemptPage({ attemptId }: { attemptId: string }) {
  const t = useTranslations("quiz.student");
  const tStudent = useTranslations("studentAcademic");
  const attempt = useAttempt(attemptId);

  if (attempt.isError && !attempt.data) {
    if (isSubscriptionRequired(attempt.error)) {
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
      <LoadFailure headingLevel="h1" error={attempt.error} onRetry={() => void attempt.refetch()} />
    );
  }
  if (!attempt.data) return <LoadingSkeleton variant="page" label={t("loading")} />;

  return attempt.data.status === "Submitted" ? (
    <AttemptResult attempt={attempt.data} />
  ) : (
    // Keyed by attempt so a new attempt never inherits another's selections.
    <AttemptForm key={attempt.data.id} attempt={attempt.data} />
  );
}

function AttemptForm({ attempt }: { attempt: QuizAttempt }) {
  const tQuiz = useTranslations("quiz");
  const tApi = useTranslations("common.apiErrors");
  const submit = useSubmitAttempt();
  const [error, setError] = useState<string>();
  return (
    <AttemptAnswerForm
      title={attempt.quizTitle}
      questionCount={attempt.questionCount}
      questions={attempt.questions}
      pending={submit.isPending}
      error={error}
      onSubmit={(answers) => {
        setError(undefined);
        void submit
          .mutateAsync({ id: attempt.id, answers })
          .catch((failure: unknown) =>
            setError(quizErrorMessage(failure, tQuiz, (key) => tApi(key))),
          );
      }}
    />
  );
}

/** One answer of a submission: the chosen options of a question (none when it was left unanswered). */
export type AttemptAnswer = { position: number; optionIds: string[] };

/**
 * The answering form of an attempt in progress (a practice quiz or an L8a revision): every question with its options in
 * the order the API fixed, a confirmation when questions are left unanswered, and one submission of every answer.
 * Nothing here grades; the API does when it receives the answers.
 */
export function AttemptAnswerForm({
  title,
  questionCount,
  questions,
  pending,
  error,
  onSubmit,
}: {
  title: string;
  questionCount: number;
  questions: QuizAttemptQuestion[];
  pending: boolean;
  error: string | undefined;
  onSubmit: (answers: AttemptAnswer[]) => void;
}) {
  const t = useTranslations("quiz.student");
  const [selected, setSelected] = useState<Record<number, string[]>>({});
  const attempt = { questions, questionCount };
  const answered = attempt.questions.filter(
    (question) => (selected[question.position] ?? []).length > 0,
  ).length;

  const choose = (question: QuizAttemptQuestion, optionId: string, checked: boolean) =>
    setSelected((current) => {
      const now = current[question.position] ?? [];
      const next = question.selectMultiple
        ? checked
          ? [...now, optionId]
          : now.filter((id) => id !== optionId)
        : [optionId];
      return { ...current, [question.position]: next };
    });

  const send = () =>
    onSubmit(
      attempt.questions.map((question) => ({
        position: question.position,
        optionIds: selected[question.position] ?? [],
      })),
    );

  return (
    <div className="grid gap-6">
      <PageHeader
        title={title}
        description={t("attemptDescription", { count: attempt.questionCount })}
      />
      <form
        noValidate
        className="grid gap-4"
        onSubmit={(event) => {
          event.preventDefault();
          send();
        }}
      >
        <ol className="grid gap-4">
          {attempt.questions.map((question) => (
            <li key={question.position}>
              <fieldset
                className="grid gap-3 rounded-xl border bg-card p-4"
                data-testid="attempt-question"
              >
                <legend className="sr-only">
                  {t("questionNumber", { number: question.position })}
                </legend>
                <p className="text-xs text-muted-foreground">
                  {t("questionNumber", { number: question.position })}
                  {question.selectMultiple ? ` · ${t("selectMultiple")}` : ` · ${t("selectOne")}`}
                </p>
                <p lang={question.language} className="font-medium whitespace-pre-wrap">
                  {question.stem}
                </p>
                <FallbackNote text={question} inline />
                <div className="grid gap-2">
                  {question.options.map((option) => {
                    const checked = (selected[question.position] ?? []).includes(option.id);
                    return (
                      <label key={option.id} className="flex items-start gap-2 text-sm">
                        <input
                          type={question.selectMultiple ? "checkbox" : "radio"}
                          name={`question-${question.position}`}
                          className="mt-0.5 size-4"
                          checked={checked}
                          onChange={(event) => choose(question, option.id, event.target.checked)}
                        />
                        <span lang={question.language}>{option.text}</span>
                      </label>
                    );
                  })}
                </div>
              </fieldset>
            </li>
          ))}
        </ol>
        {error ? (
          <Alert variant="destructive" role="alert">
            <AlertDescription>{error}</AlertDescription>
          </Alert>
        ) : null}
        <p className="text-sm text-muted-foreground" aria-live="polite">
          {t("answered", { answered, total: attempt.questionCount })}
        </p>
        <div>
          {answered < attempt.questionCount ? (
            <ConfirmButton
              label={t("submit")}
              title={t("confirmUnansweredTitle")}
              description={t("confirmUnansweredDescription", {
                count: attempt.questionCount - answered,
              })}
              confirmLabel={t("submit")}
              disabled={pending}
              onConfirm={send}
            />
          ) : (
            <Button type="submit" disabled={pending}>
              {t("submit")}
            </Button>
          )}
        </div>
      </form>
    </div>
  );
}

function AttemptResult({ attempt }: { attempt: QuizAttempt }) {
  const tStudent = useTranslations("studentAcademic");
  return (
    <GradedAttempt
      title={attempt.quizTitle}
      submittedAt={attempt.submittedAt}
      correctCount={attempt.correctCount}
      questionCount={attempt.questionCount}
      questions={attempt.questions}
      actions={
        <Button asChild variant="outline">
          <Link href={myClassesHref}>{tStudent("states.backToClasses")}</Link>
        </Button>
      }
    />
  );
}

/**
 * The graded result of a submitted attempt (a practice quiz or an L8a revision): the score, and per question the API's
 * verdict, the key, the Student's own answer and the explanation, all as the API sent them.
 */
export function GradedAttempt({
  title,
  submittedAt,
  correctCount,
  questionCount,
  questions,
  actions,
}: {
  title: string;
  submittedAt: string | null | undefined;
  correctCount: number | null | undefined;
  questionCount: number;
  questions: QuizAttemptQuestion[];
  actions: ReactNode;
}) {
  const t = useTranslations("quiz.student");
  const locale = useLocale() as Locale;
  const attempt = { submittedAt, correctCount, questionCount, questions };
  return (
    <div className="grid gap-6">
      <PageHeader
        title={title}
        description={
          attempt.submittedAt
            ? t("submittedAt", { date: formatDate(attempt.submittedAt, locale, "long") })
            : undefined
        }
      />
      <p className="text-lg font-semibold" data-testid="attempt-score">
        {t("score", { correct: attempt.correctCount ?? 0, total: attempt.questionCount })}
      </p>
      <ol className="grid gap-4">
        {attempt.questions.map((question) => {
          const selected = new Set(question.selectedOptionIds ?? []);
          const correct = new Set(question.correctOptionIds ?? []);
          return (
            <li key={question.position}>
              <article
                className="grid gap-3 rounded-xl border bg-card p-4"
                data-testid="attempt-result-question"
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
      <div className="flex flex-wrap gap-2">{actions}</div>
    </div>
  );
}
