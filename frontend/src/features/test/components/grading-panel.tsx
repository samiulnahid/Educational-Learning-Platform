"use client";

import { useId, useState } from "react";
import { ChevronDownIcon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";

import { FormField } from "@/components/shared/form-field";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { ConfirmButton } from "@/features/academic/components/confirm-button";
import type { ContentAbilities } from "@/features/content/labels";
import { LocalTime } from "@/features/test/components/local-time";
import { testErrorMessage } from "@/features/test/labels";
import {
  useClaimGradingAttempt,
  useGradeCqPart,
  useGradingAttempt,
  useReleaseTestResults,
  useTestGrading,
  useUnassignGradingAttempt,
} from "@/features/test/queries";
import {
  CQ_COMMENT_MAX_LENGTH,
  type GradingPart,
  type GradingText,
  type Test,
} from "@/features/test/schemas";
import type { Locale } from "@/i18n/locales";

/**
 * Admin › the grading of one test with CQs (L6.3, L6-D13, L6-D17): the blind queue of finished attempts (numbered here,
 * never named — the API never sends a Student's identity), claiming an attempt (one grader at a time; never the author of
 * one of its CQs), grading each sub-question with whole marks and an optional comment, giving an attempt back, and the
 * explicit release of the results (`exam.manage`) once the window has closed and every answer is graded. Grades are final
 * after the release. The API decides every request and explains every refusal.
 */
export function GradingPanel({
  test,
  abilities,
  onDone,
  onError,
}: {
  test: Test;
  abilities: ContentAbilities;
  onDone: (text: string) => void;
  onError: (error: unknown) => void;
}) {
  const t = useTranslations("test.grading");
  const [open, setOpen] = useState(false);
  const regionId = useId();
  return (
    <section className="grid gap-2 rounded-lg border p-3" data-testid="grading-panel">
      <div className="flex flex-wrap items-center gap-2">
        <Button
          type="button"
          variant="ghost"
          size="sm"
          aria-expanded={open}
          aria-controls={regionId}
          onClick={() => setOpen((value) => !value)}
        >
          {open ? t("hide") : t("show")}
          <ChevronDownIcon
            aria-hidden="true"
            className={
              open ? "size-4 rotate-180 transition-transform" : "size-4 transition-transform"
            }
          />
        </Button>
        {test.resultsReleasedAt ? (
          <Badge variant="success" data-testid="results-released">
            {t("released")}
          </Badge>
        ) : (
          <Badge variant="outline">{t("notReleased")}</Badge>
        )}
      </div>
      <div id={regionId} hidden={!open}>
        {open ? (
          <GradingQueue test={test} abilities={abilities} onDone={onDone} onError={onError} />
        ) : null}
      </div>
    </section>
  );
}

function GradingQueue({
  test,
  abilities,
  onDone,
  onError,
}: {
  test: Test;
  abilities: ContentAbilities;
  onDone: (text: string) => void;
  onError: (error: unknown) => void;
}) {
  const t = useTranslations("test.grading");
  const tTest = useTranslations("test");
  const tApi = useTranslations("common.apiErrors");
  const queue = useTestGrading(test.id, true);
  const claim = useClaimGradingAttempt();
  const unassign = useUnassignGradingAttempt();
  const release = useReleaseTestResults();
  const [openAttempt, setOpenAttempt] = useState<string>();
  const busy = claim.isPending || unassign.isPending || release.isPending;

  if (queue.isError && !queue.data)
    return (
      <Alert variant="destructive" role="alert">
        <AlertDescription>
          {testErrorMessage(queue.error, tTest, (key) => tApi(key))}
        </AlertDescription>
      </Alert>
    );
  if (!queue.data) return <LoadingSkeleton variant="list" label={t("loading")} />;
  const data = queue.data;

  return (
    <div className="grid gap-3 pt-2">
      <p className="text-sm text-muted-foreground">{t("blindNote")}</p>
      <p className="text-sm" data-testid="grading-progress">
        {t("progress", { attempts: data.attemptCount, ungraded: data.ungradedPartCount })}
      </p>
      {data.resultsReleasedAt ? (
        <p className="text-sm" data-testid="grading-released-at">
          {t("releasedAt")} <LocalTime value={data.resultsReleasedAt} />
        </p>
      ) : abilities.canManageTests ? (
        <div className="grid gap-1">
          <div>
            <ConfirmButton
              label={t("release")}
              title={t("releaseTitle")}
              description={t("releaseDescription")}
              confirmLabel={t("release")}
              disabled={busy || !data.canRelease}
              onConfirm={() =>
                void release
                  .mutateAsync({ id: test.id, version: test.version })
                  .then(() => onDone(t("done.released")), onError)
              }
            />
          </div>
          {!data.canRelease ? (
            <p className="text-xs text-muted-foreground">
              {t("releaseWhen")} <LocalTime value={data.closesAt} />
            </p>
          ) : null}
        </div>
      ) : null}
      {data.attempts.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t("empty")}</p>
      ) : (
        <ol className="grid gap-2" aria-label={t("queueLabel")}>
          {data.attempts.map((attempt, index) => (
            <li
              key={attempt.attemptId}
              className="grid gap-2 rounded-lg border p-3 text-sm"
              data-testid="grading-attempt"
              data-assigned={attempt.isAssigned ? "true" : "false"}
            >
              <div className="flex flex-wrap items-center gap-2">
                <span className="font-medium">{t("attemptLabel", { number: index + 1 })}</span>
                <Badge variant="outline">{tTest(`grading.status.${attempt.status}`)}</Badge>
                <span className="text-muted-foreground">
                  {t("graded", { graded: attempt.gradedCount, total: attempt.partCount })}
                </span>
                <span className="text-muted-foreground">
                  {t("marks", { marks: attempt.marks, max: attempt.maxMarks })}
                </span>
                {attempt.isAssignedToMe ? (
                  <Badge variant="success">{t("assignedToMe")}</Badge>
                ) : attempt.isAssigned ? (
                  <Badge variant="secondary">{t("assignedToOther")}</Badge>
                ) : null}
              </div>
              {!data.resultsReleasedAt ? (
                <div className="flex flex-wrap gap-2">
                  {abilities.canGrade && !attempt.isAssigned ? (
                    <Button
                      type="button"
                      size="sm"
                      disabled={busy}
                      onClick={() =>
                        void claim.mutateAsync(attempt.attemptId).then(() => {
                          setOpenAttempt(attempt.attemptId);
                          onDone(t("done.claimed"));
                        }, onError)
                      }
                    >
                      {t("claim")}
                    </Button>
                  ) : null}
                  {attempt.isAssignedToMe ? (
                    <Button
                      type="button"
                      size="sm"
                      variant="outline"
                      aria-expanded={openAttempt === attempt.attemptId}
                      onClick={() =>
                        setOpenAttempt((current) =>
                          current === attempt.attemptId ? undefined : attempt.attemptId,
                        )
                      }
                    >
                      {openAttempt === attempt.attemptId ? t("close") : t("open")}
                    </Button>
                  ) : null}
                  {attempt.isAssignedToMe || (attempt.isAssigned && abilities.canManageTests) ? (
                    <ConfirmButton
                      label={t("unassign")}
                      title={t("unassignTitle")}
                      description={t("unassignDescription")}
                      confirmLabel={t("unassign")}
                      disabled={busy}
                      onConfirm={() =>
                        void unassign.mutateAsync(attempt.attemptId).then(() => {
                          setOpenAttempt(undefined);
                          onDone(t("done.unassigned"));
                        }, onError)
                      }
                    />
                  ) : null}
                </div>
              ) : null}
              {openAttempt === attempt.attemptId && attempt.isAssignedToMe ? (
                <GradingAttemptView
                  attemptId={attempt.attemptId}
                  onDone={onDone}
                  onError={onError}
                />
              ) : null}
            </li>
          ))}
        </ol>
      )}
    </div>
  );
}

/** The text in the viewer's language, else the first one (CQ texts have the platform default language). */
function pick(texts: readonly GradingText[], locale: string): GradingText | undefined {
  return texts.find((text) => text.languageCode === locale) ?? texts[0];
}

function GradingAttemptView({
  attemptId,
  onDone,
  onError,
}: {
  attemptId: string;
  onDone: (text: string) => void;
  onError: (error: unknown) => void;
}) {
  const t = useTranslations("test.grading");
  const tTest = useTranslations("test");
  const tApi = useTranslations("common.apiErrors");
  const locale = useLocale() as Locale;
  const attempt = useGradingAttempt(attemptId);

  if (attempt.isError && !attempt.data)
    return (
      <Alert variant="destructive" role="alert">
        <AlertDescription>
          {testErrorMessage(attempt.error, tTest, (key) => tApi(key))}
        </AlertDescription>
      </Alert>
    );
  if (!attempt.data) return <LoadingSkeleton variant="list" label={t("loadingAttempt")} />;

  return (
    <div className="grid gap-4" data-testid="grading-attempt-view">
      <p className="font-medium" data-testid="grading-attempt-marks">
        {t("marks", { marks: attempt.data.marks, max: attempt.data.maxMarks })}
      </p>
      {attempt.data.questions.map((question) => {
        const stimulus =
          question.stimuli.find((entry) => entry.languageCode === locale) ?? question.stimuli[0];
        return (
          <article key={question.position} className="grid gap-3 rounded-lg border bg-card p-3">
            <p className="text-xs text-muted-foreground">
              {tTest("student.questionNumber", { number: question.position })}
            </p>
            {stimulus ? (
              <div className="grid gap-1">
                {stimulus.label ? <p className="font-medium">{stimulus.label}</p> : null}
                <p lang={stimulus.languageCode} className="whitespace-pre-wrap">
                  {stimulus.stimulus}
                </p>
              </div>
            ) : null}
            <ol className="grid gap-4">
              {question.parts.map((part) => (
                <li key={part.partId}>
                  <PartGrader
                    attemptId={attemptId}
                    part={part}
                    locale={locale}
                    onDone={onDone}
                    onError={onError}
                  />
                </li>
              ))}
            </ol>
          </article>
        );
      })}
    </div>
  );
}

function PartGrader({
  attemptId,
  part,
  locale,
  onDone,
  onError,
}: {
  attemptId: string;
  part: GradingPart;
  locale: string;
  onDone: (text: string) => void;
  onError: (error: unknown) => void;
}) {
  const t = useTranslations("test.grading");
  const tStudent = useTranslations("test.student");
  const grade = useGradeCqPart();
  const id = useId();
  const [marks, setMarks] = useState(
    part.marks === null || part.marks === undefined ? "" : String(part.marks),
  );
  const [comment, setComment] = useState(part.comment ?? "");
  const [invalid, setInvalid] = useState(false);
  const prompt = pick(part.prompts, locale);
  const model = pick(part.modelAnswers, locale);
  const guide = pick(part.markingGuides, locale);

  const save = () => {
    const value = Number(marks);
    // A hint only: the API checks the range and the comment itself.
    if (!/^\d+$/.test(marks.trim()) || value > part.maxMarks) {
      setInvalid(true);
      return;
    }
    setInvalid(false);
    void grade
      .mutateAsync({
        attemptId,
        partId: part.partId,
        marks: value,
        comment: comment.trim() || null,
      })
      .then(() => onDone(t("done.graded")), onError);
  };

  return (
    <div className="grid gap-2 border-s-2 ps-3 text-sm" data-testid="grading-part">
      <p className="font-medium">
        {tStudent("partLabel", { number: part.position })}{" "}
        {prompt ? (
          <span lang={prompt.languageCode} className="font-normal whitespace-pre-wrap">
            {prompt.text}
          </span>
        ) : null}{" "}
        <Badge variant="outline">{tStudent("partMarks", { count: part.maxMarks })}</Badge>
      </p>
      <div className="rounded-md bg-muted p-2">
        <p className="text-xs text-muted-foreground">{t("studentAnswer")}</p>
        {part.answer ? (
          <p className="whitespace-pre-wrap" data-testid="grading-answer">
            {part.answer}
          </p>
        ) : (
          <p className="text-muted-foreground">{t("noAnswer")}</p>
        )}
      </div>
      {model ? (
        <p>
          <span className="text-muted-foreground">{tStudent("modelAnswer")}: </span>
          <span lang={model.languageCode} className="whitespace-pre-wrap">
            {model.text}
          </span>
        </p>
      ) : null}
      {guide ? (
        <p>
          <span className="text-muted-foreground">{t("markingGuide")}: </span>
          <span lang={guide.languageCode} className="whitespace-pre-wrap">
            {guide.text}
          </span>
        </p>
      ) : null}
      <div className="grid gap-2 sm:grid-cols-[8rem_1fr]">
        <FormField
          id={`${id}-marks`}
          label={t("marksLabel", { max: part.maxMarks })}
          required
          error={invalid ? t("marksInvalid", { max: part.maxMarks }) : undefined}
        >
          {(control) => (
            <Input
              {...control}
              inputMode="numeric"
              autoComplete="off"
              value={marks}
              onChange={(event) => setMarks(event.target.value)}
            />
          )}
        </FormField>
        <FormField id={`${id}-comment`} label={t("commentLabel")}>
          {(control) => (
            <Textarea
              {...control}
              rows={2}
              maxLength={CQ_COMMENT_MAX_LENGTH}
              value={comment}
              onChange={(event) => setComment(event.target.value)}
            />
          )}
        </FormField>
      </div>
      <div className="flex flex-wrap items-center gap-2">
        <Button type="button" size="sm" disabled={grade.isPending} onClick={save}>
          {part.marks === null || part.marks === undefined ? t("saveGrade") : t("updateGrade")}
        </Button>
        {part.gradedAt ? (
          <span className="text-xs text-muted-foreground">
            {t("gradedAt")} <LocalTime value={part.gradedAt} />
          </span>
        ) : null}
      </div>
    </div>
  );
}
