"use client";

import { useEffect, useId, useMemo, useRef, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { useTranslations } from "next-intl";

import { Badge } from "@/components/ui/badge";
import { Textarea } from "@/components/ui/textarea";
import { FallbackNote } from "@/features/student-academic/components/student-academic-pages";
import { saveTestCqAnswer } from "@/features/test/api";
import { isAttemptFinished } from "@/features/test/labels";
import { testKeys } from "@/features/test/queries";
import {
  CQ_ANSWER_MAX_LENGTH,
  type TestAttemptCqPart,
  type TestAttemptQuestion,
} from "@/features/test/schemas";
import { createAutosaver, type SaveStatus } from "@/features/test/timing";
import { apiClient } from "@/lib/api/client";

/**
 * L6.3 CQ answering (L6-D12): a typed plain-text answer per sub-question, at most 5,000 characters, autosaved after a
 * short pause in typing (and when the field loses focus), one request at a time per part so an older text never
 * overwrites a newer one. The server stores what it receives before the deadline and nothing after; this code never
 * decides time, length or grades. Results (marks, the grader's comment, the model answer) come only once released.
 */

/** The pause in typing after which an answer is saved (ms). */
export const CQ_SAVE_DELAY_MS = 1200;

const partKey = (position: number, partId: string) => `${position}|${partId}`;

/** The saving side of a CQ answer form: debounced, ordered autosave per part, a flush before submitting. */
export function useCqAutosave(attemptId: string) {
  const queryClient = useQueryClient();
  const [status, setStatus] = useState<Record<string, SaveStatus>>({});
  const timers = useRef(new Map<string, { timer: number; text: string }>());

  const saver = useMemo(
    () =>
      createAutosaver<string, string>(
        async (key, text) => {
          const [position, partId] = key.split("|");
          await saveTestCqAnswer(apiClient, attemptId, Number(position), partId ?? "", text);
        },
        (key, next, failure) => {
          setStatus((current) => ({ ...current, [key]: next }));
          // The deadline passed or the attempt was finished elsewhere: the server's state is shown.
          if (next === "failed" && isAttemptFinished(failure))
            void queryClient.invalidateQueries({ queryKey: testKeys.attempt(attemptId) });
        },
      ),
    [attemptId, queryClient],
  );
  useEffect(() => {
    const pending = timers.current;
    saver.resume();
    return () => {
      for (const entry of pending.values()) window.clearTimeout(entry.timer);
      pending.clear();
      saver.stop();
    };
  }, [saver]);

  const send = (key: string) => {
    const entry = timers.current.get(key);
    if (!entry) return;
    window.clearTimeout(entry.timer);
    timers.current.delete(key);
    saver.change(key, entry.text);
  };

  return {
    status,
    failed: Object.values(status).some((value) => value === "failed"),
    busy: () => timers.current.size > 0 || saver.busy(),
    /** A change of one part: saved after a pause in typing. */
    change(position: number, partId: string, text: string) {
      const key = partKey(position, partId);
      const previous = timers.current.get(key);
      if (previous) window.clearTimeout(previous.timer);
      setStatus((current) => ({ ...current, [key]: "saving" }));
      timers.current.set(key, {
        text,
        timer: window.setTimeout(() => send(key), CQ_SAVE_DELAY_MS),
      });
    },
    /** Saves a part now (the field lost focus). */
    flush(position: number, partId: string) {
      send(partKey(position, partId));
    },
    /** Saves every waiting part now and resolves once nothing is in flight (before submitting). */
    async settle() {
      for (const key of [...timers.current.keys()]) send(key);
      for (let waited = 0; saver.busy() && waited < 15000; waited += 100)
        await new Promise((resolve) => window.setTimeout(resolve, 100));
    },
  };
}

export type CqAutosave = ReturnType<typeof useCqAutosave>;

/** Whether a CQ question has an answer in any part (for the answered count). */
export function isCqAnswered(
  texts: Record<string, string>,
  question: TestAttemptQuestion,
): boolean {
  return (question.cqParts ?? []).some(
    (part) => (texts[partKey(question.position, part.partId)] ?? "").trim().length > 0,
  );
}

/** The initial texts of an attempt's CQ parts, keyed by question position and part. */
export function initialCqTexts(questions: readonly TestAttemptQuestion[]): Record<string, string> {
  return Object.fromEntries(
    questions.flatMap((question) =>
      (question.cqParts ?? []).map((part) => [
        partKey(question.position, part.partId),
        part.answer ?? "",
      ]),
    ),
  );
}

/** One CQ question while answering: the stem, then a text field per sub-question with its marks and a counter. */
export function CqQuestionFields({
  question,
  texts,
  autosave,
  onText,
}: {
  question: TestAttemptQuestion;
  texts: Record<string, string>;
  autosave: CqAutosave;
  onText: (key: string, text: string) => void;
}) {
  const t = useTranslations("test.student");
  return (
    <fieldset className="grid gap-3 rounded-xl border bg-card p-4" data-testid="test-cq-question">
      <legend className="sr-only">{t("questionNumber", { number: question.position })}</legend>
      <p className="text-xs text-muted-foreground">
        {t("questionNumber", { number: question.position })} · {t("cqWritten")}
      </p>
      <p lang={question.language} className="font-medium whitespace-pre-wrap">
        {question.stem}
      </p>
      <FallbackNote text={question} inline />
      <ol className="grid gap-4">
        {(question.cqParts ?? []).map((part) => {
          const key = partKey(question.position, part.partId);
          return (
            <li key={part.partId}>
              <CqPartField
                part={part}
                text={texts[key] ?? ""}
                state={autosave.status[key]}
                onChange={(text) => {
                  onText(key, text);
                  autosave.change(question.position, part.partId, text);
                }}
                onBlur={() => autosave.flush(question.position, part.partId)}
              />
            </li>
          );
        })}
      </ol>
    </fieldset>
  );
}

function CqPartField({
  part,
  text,
  state,
  onChange,
  onBlur,
}: {
  part: TestAttemptCqPart;
  text: string;
  state?: SaveStatus;
  onChange: (text: string) => void;
  onBlur: () => void;
}) {
  const t = useTranslations("test.student");
  const id = useId();
  const counterId = `${id}-counter`;
  return (
    <div className="grid gap-2" data-testid="test-cq-part" data-save={state ?? "idle"}>
      <div className="flex flex-wrap items-center gap-2">
        <label htmlFor={id} className="text-sm font-medium">
          <span>{t("partLabel", { number: part.position })}</span>{" "}
          <span lang={part.language} className="font-normal whitespace-pre-wrap">
            {part.prompt}
          </span>
        </label>
        <Badge variant="outline">{t("partMarks", { count: part.maxMarks })}</Badge>
        <span
          className="ms-auto text-xs text-muted-foreground"
          aria-live="polite"
          data-testid="save-status"
        >
          {state === "saving"
            ? t("saving")
            : state === "saved"
              ? t("saved")
              : state === "failed"
                ? t("saveFailed")
                : null}
        </span>
      </div>
      <Textarea
        id={id}
        rows={5}
        maxLength={CQ_ANSWER_MAX_LENGTH}
        aria-describedby={counterId}
        value={text}
        onChange={(event) => onChange(event.target.value)}
        onBlur={onBlur}
      />
      <p id={counterId} className="text-end text-xs text-muted-foreground tabular-nums">
        {t("characters", { count: text.length, max: CQ_ANSWER_MAX_LENGTH })}
      </p>
    </div>
  );
}

/** One CQ question in released results: per part, the Student's answer, the marks, the comment and the model answer. */
export function CqQuestionResult({ question }: { question: TestAttemptQuestion }) {
  const t = useTranslations("test.student");
  const parts = question.cqParts ?? [];
  const marks = parts.reduce((sum, part) => sum + (part.marks ?? 0), 0);
  const max = parts.reduce((sum, part) => sum + part.maxMarks, 0);
  return (
    <article className="grid gap-3 rounded-xl border bg-card p-4" data-testid="test-result-cq">
      <div className="flex flex-wrap items-center gap-2">
        <span className="text-xs text-muted-foreground">
          {t("questionNumber", { number: question.position })} · {t("cqWritten")}
        </span>
        <Badge variant="outline">{t("marksOf", { marks, max })}</Badge>
      </div>
      <p lang={question.language} className="font-medium whitespace-pre-wrap">
        {question.stem}
      </p>
      <ol className="grid gap-3">
        {parts.map((part) => (
          <li key={part.partId} className="grid gap-1 border-s-2 ps-3 text-sm">
            <p className="font-medium">
              {t("partLabel", { number: part.position })}{" "}
              <span lang={part.language} className="font-normal whitespace-pre-wrap">
                {part.prompt}
              </span>
            </p>
            <p data-testid="cq-part-marks">
              {t("marksOf", { marks: part.marks ?? 0, max: part.maxMarks })}
            </p>
            <div>
              <span className="text-muted-foreground">{t("cqYourAnswer")}: </span>
              {part.answer ? (
                <span className="whitespace-pre-wrap">{part.answer}</span>
              ) : (
                <span className="text-muted-foreground">{t("unanswered")}</span>
              )}
            </div>
            {part.comment ? (
              <div>
                <span className="text-muted-foreground">{t("graderComment")}: </span>
                <span className="whitespace-pre-wrap">{part.comment}</span>
              </div>
            ) : null}
            {part.modelAnswer ? (
              <div data-testid="cq-model-answer">
                <span className="text-muted-foreground">{t("modelAnswer")}: </span>
                <span lang={part.language} className="whitespace-pre-wrap">
                  {part.modelAnswer}
                </span>
              </div>
            ) : null}
          </li>
        ))}
      </ol>
    </article>
  );
}
