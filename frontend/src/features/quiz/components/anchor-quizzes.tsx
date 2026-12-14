"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";

import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FormField } from "@/components/shared/form-field";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { ConfirmButton } from "@/features/academic/components/confirm-button";
import {
  type AnchorKind,
  QUESTION_DIFFICULTIES,
  type QuestionDifficulty,
} from "@/features/content/api";
import type { ContentAbilities } from "@/features/content/labels";
import type { QuizRuleInput, QuizTextInput } from "@/features/quiz/api";
import {
  emptyQuizForm,
  type QuizFormErrors,
  type QuizFormValues,
  quizFormOf,
  toQuizInput,
  validateQuizForm,
} from "@/features/quiz/quiz-form";
import { quizErrorMessage, quizTitle } from "@/features/quiz/labels";
import {
  useCreateQuiz,
  useQuizAction,
  useQuizzes,
  useSetQuizPreview,
  useUpdateQuiz,
} from "@/features/quiz/queries";
import {
  QUIZ_DESCRIPTION_MAX_LENGTH,
  QUIZ_MAX_RULES,
  QUIZ_TITLE_MAX_LENGTH,
  type Quiz,
} from "@/features/quiz/schemas";
import type { Locale } from "@/i18n/locales";
import { formatDate } from "@/lib/format";
import { isApiError } from "@/lib/api/errors";

type Message = { tone: "success" | "error"; text: string };

/**
 * Admin › the practice quizzes of one anchor (L5): each quiz's rules (questions per difficulty, with how many published
 * questions match now), its state and the actions the caller is offered — `quiz.manage` creates, edits its own Drafts,
 * publishes other administrators' Drafts (reviewer ≠ author), unpublishes and archives; `content.preview` sets or clears
 * the free-preview designation of a Published quiz. The API decides every request (the publish check included) and
 * explains every refusal.
 */
export function AnchorQuizzes({
  anchorKind,
  anchorId,
  abilities,
  languages,
  defaultLanguage,
}: {
  anchorKind: AnchorKind;
  anchorId: string;
  abilities: ContentAbilities;
  languages: readonly string[];
  defaultLanguage: string;
}) {
  const t = useTranslations("quiz");
  const tApi = useTranslations("common.apiErrors");
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const [message, setMessage] = useState<Message>();
  const quizzes = useQuizzes(anchorKind, anchorId, page);
  const create = useCreateQuiz();
  const ordered = [
    defaultLanguage,
    ...languages.filter((language) => language !== defaultLanguage),
  ];
  const fail = (error: unknown) =>
    setMessage({ tone: "error", text: quizErrorMessage(error, t, (key) => tApi(key)) });

  return (
    <section aria-labelledby="quizzes-heading" className="grid gap-3" data-testid="anchor-quizzes">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 id="quizzes-heading" className="text-lg font-semibold">
          {t("admin.heading")}
        </h2>
        {abilities.canManageQuizzes && !creating ? (
          <Button
            type="button"
            onClick={() => setCreating(true)}
            className="focus-visible:ring-ring"
          >
            {t("admin.newQuiz")}
          </Button>
        ) : null}
      </div>
      <p className="text-sm text-muted-foreground">{t("admin.description")}</p>
      {message ? (
        <Alert
          variant={message.tone === "success" ? "success" : "destructive"}
          role={message.tone === "success" ? "status" : "alert"}
        >
          <AlertDescription>{message.text}</AlertDescription>
        </Alert>
      ) : null}
      {creating ? (
        <div className="grid gap-3 rounded-xl border bg-card p-4 sm:p-6">
          <h3 className="font-semibold">{t("admin.newQuizTitle")}</h3>
          <QuizEditor
            idPrefix="new-quiz"
            languages={ordered}
            defaultLanguage={defaultLanguage}
            initial={emptyQuizForm(ordered)}
            submitLabel={t("admin.createDraft")}
            busy={create.isPending}
            onCancel={() => setCreating(false)}
            onSubmit={async (input) => {
              try {
                await create.mutateAsync({ anchorKind, anchorId, ...input });
                setCreating(false);
                setMessage({ tone: "success", text: t("done.created") });
              } catch (error) {
                fail(error);
              }
            }}
          />
        </div>
      ) : null}
      {quizzes.isError && !quizzes.data ? (
        <ErrorState
          headingLevel="h3"
          title={t("admin.loadErrorTitle")}
          message={quizErrorMessage(quizzes.error, t, (key) => tApi(key))}
          onRetry={
            isApiError(quizzes.error) && quizzes.error.status === 403
              ? undefined
              : () => void quizzes.refetch()
          }
        />
      ) : !quizzes.data ? (
        <LoadingSkeleton variant="list" label={t("admin.loading")} />
      ) : quizzes.data.items.length === 0 ? (
        <EmptyState
          title={t("admin.emptyTitle")}
          description={t("admin.emptyDescription")}
          headingLevel="h3"
        />
      ) : (
        <ul className="grid gap-3">
          {quizzes.data.items.map((quiz) => (
            <li key={quiz.id}>
              <QuizCard
                quiz={quiz}
                abilities={abilities}
                languages={ordered}
                defaultLanguage={defaultLanguage}
                onDone={(text) => setMessage({ tone: "success", text })}
                onError={fail}
              />
            </li>
          ))}
        </ul>
      )}
      {quizzes.data && quizzes.data.totalPages > 1 ? (
        <nav aria-label={t("admin.pagination")} className="flex items-center gap-2">
          <Button
            type="button"
            variant="outline"
            disabled={page <= 1 || quizzes.isFetching}
            onClick={() => setPage((value) => value - 1)}
          >
            {t("admin.previous")}
          </Button>
          <span className="text-sm">
            {t("admin.pageOf", { page, total: quizzes.data.totalPages })}
          </span>
          <Button
            type="button"
            variant="outline"
            disabled={page >= quizzes.data.totalPages || quizzes.isFetching}
            onClick={() => setPage((value) => value + 1)}
          >
            {t("admin.next")}
          </Button>
        </nav>
      ) : null}
    </section>
  );
}

const STATUS_VARIANT = { Draft: "secondary", Published: "success", Archived: "outline" } as const;

function QuizCard({
  quiz,
  abilities,
  languages,
  defaultLanguage,
  onDone,
  onError,
}: {
  quiz: Quiz;
  abilities: ContentAbilities;
  languages: readonly string[];
  defaultLanguage: string;
  onDone: (text: string) => void;
  onError: (error: unknown) => void;
}) {
  const t = useTranslations("quiz");
  const tContent = useTranslations("content");
  const locale = useLocale() as Locale;
  const [editing, setEditing] = useState<{ token: string; form: QuizFormValues }>();
  const mine = quiz.createdBy === abilities.userId;
  const update = useUpdateQuiz();
  const action = useQuizAction();
  const preview = useSetQuizPreview();
  const busy = update.isPending || action.isPending || preview.isPending;
  const shown = quizTitle(quiz.translations, [locale, defaultLanguage]);
  const headingId = `quiz-${quiz.id}-heading`;
  const run = (name: "publish" | "unpublish" | "archive") =>
    void action
      .mutateAsync({ id: quiz.id, action: name, version: quiz.version })
      .then(() => onDone(t(`done.${name}`)), onError);

  return (
    <article aria-labelledby={headingId} className="grid gap-3 rounded-xl border bg-card p-4">
      <header className="flex flex-wrap items-center gap-2">
        <h3 id={headingId} className="font-semibold">
          <span lang={shown?.language}>{shown?.title ?? t("admin.untitled")}</span>
        </h3>
        <Badge variant={STATUS_VARIANT[quiz.status]}>{t(`status.${quiz.status}`)}</Badge>
        {quiz.isPreview ? <Badge variant="outline">{t("status.Preview")}</Badge> : null}
      </header>
      <p className="text-sm text-muted-foreground">
        {t("admin.summary", { count: quiz.questionCount })}
        {quiz.publishedAt
          ? ` · ${t("admin.publishedAt", { date: formatDate(quiz.publishedAt, locale, "short") })}`
          : null}
      </p>
      <ul className="grid gap-1 text-sm" aria-label={t("admin.rules")}>
        {quiz.rules.map((rule) => (
          <li key={rule.position} className="flex flex-wrap gap-2">
            <span>
              {t("admin.rule", {
                count: rule.questionCount,
                difficulty: rule.difficulty
                  ? tContent(`difficulties.${rule.difficulty}`)
                  : t("admin.anyDifficulty"),
              })}
            </span>
            <span
              className={
                rule.available < rule.questionCount ? "text-destructive" : "text-muted-foreground"
              }
            >
              {t("admin.available", { count: rule.available })}
            </span>
          </li>
        ))}
      </ul>

      {editing ? (
        <QuizEditor
          idPrefix={`edit-${quiz.id}`}
          languages={languages}
          defaultLanguage={defaultLanguage}
          initial={editing.form}
          submitLabel={t("admin.save")}
          busy={busy}
          onCancel={() => setEditing(undefined)}
          onSubmit={async (input) => {
            try {
              await update.mutateAsync({ id: quiz.id, version: editing.token, ...input });
              setEditing(undefined);
              onDone(t("done.updated"));
            } catch (error) {
              onError(error);
            }
          }}
        />
      ) : (
        <div className="flex flex-wrap gap-2" role="group" aria-label={t("admin.actions")}>
          {/* The API's rules (QuizHandlers): only the author edits a Draft; only another administrator publishes it. */}
          {abilities.canManageQuizzes && quiz.status === "Draft" && mine ? (
            <>
              <Button
                type="button"
                variant="outline"
                disabled={busy}
                onClick={() =>
                  setEditing({ token: quiz.version, form: quizFormOf(quiz, languages) })
                }
              >
                {t("admin.edit")}
              </Button>
              <p className="basis-full text-sm text-muted-foreground">
                {t("admin.reviewRequired")}
              </p>
            </>
          ) : null}
          {abilities.canManageQuizzes && quiz.status === "Draft" && !mine ? (
            <ConfirmButton
              label={t("admin.publish")}
              title={t("confirm.publishTitle")}
              description={t("confirm.publishDescription")}
              confirmLabel={t("admin.publish")}
              disabled={busy}
              onConfirm={() => run("publish")}
            />
          ) : null}
          {abilities.canManageQuizzes && quiz.status === "Published" ? (
            <ConfirmButton
              label={t("admin.unpublish")}
              title={t("confirm.unpublishTitle")}
              description={t("confirm.unpublishDescription")}
              confirmLabel={t("admin.unpublish")}
              disabled={busy}
              onConfirm={() => run("unpublish")}
            />
          ) : null}
          {abilities.canPreview && quiz.status === "Published" ? (
            <Button
              type="button"
              variant="outline"
              disabled={busy}
              onClick={() =>
                void preview
                  .mutateAsync({ id: quiz.id, preview: !quiz.isPreview, version: quiz.version })
                  .then(
                    () => onDone(t(quiz.isPreview ? "done.previewCleared" : "done.previewSet")),
                    onError,
                  )
              }
            >
              {quiz.isPreview ? t("admin.clearPreview") : t("admin.setPreview")}
            </Button>
          ) : null}
          {abilities.canManageQuizzes && quiz.status !== "Archived" ? (
            <ConfirmButton
              label={t("admin.archive")}
              title={t("confirm.archiveTitle")}
              description={t("confirm.archiveDescription")}
              confirmLabel={t("admin.archive")}
              destructive
              disabled={busy}
              onConfirm={() => run("archive")}
            />
          ) : null}
        </div>
      )}
    </article>
  );
}

/** Titles and descriptions per language, and the selection rules (difficulty or any, and a number of questions). */
function QuizEditor({
  idPrefix,
  languages,
  defaultLanguage,
  initial,
  submitLabel,
  busy,
  onSubmit,
  onCancel,
}: {
  idPrefix: string;
  languages: readonly string[];
  defaultLanguage: string;
  initial: QuizFormValues;
  submitLabel: string;
  busy: boolean;
  onSubmit: (input: { translations: QuizTextInput[]; rules: QuizRuleInput[] }) => Promise<void>;
  onCancel: () => void;
}) {
  const t = useTranslations("quiz");
  const tContent = useTranslations("content");
  const [values, setValues] = useState(initial);
  const [errors, setErrors] = useState<QuizFormErrors>({});
  const error = (path: string) => (errors[path] ? t(`validation.${errors[path]}`) : undefined);
  const setText = (language: string, field: "title" | "description", text: string) =>
    setValues((current) => ({
      ...current,
      texts: {
        ...current.texts,
        [language]: {
          ...(current.texts[language] ?? { title: "", description: "" }),
          [field]: text,
        },
      },
    }));
  const setRule = (index: number, change: Partial<QuizFormValues["rules"][number]>) =>
    setValues((current) => ({
      ...current,
      rules: current.rules.map((rule, position) =>
        position === index ? { ...rule, ...change } : rule,
      ),
    }));

  return (
    <form
      noValidate
      className="grid gap-4"
      onSubmit={(event) => {
        event.preventDefault();
        const found = validateQuizForm(values, languages, defaultLanguage);
        setErrors(found);
        if (Object.keys(found).length === 0) void onSubmit(toQuizInput(values, languages));
      }}
    >
      {languages.map((language) => {
        const languageName = tContent(`languages.${language}`);
        const required = language === defaultLanguage;
        const entry = values.texts[language] ?? { title: "", description: "" };
        return (
          <fieldset key={language} className="grid gap-3 rounded-lg border p-4">
            <legend className="px-1 text-sm font-medium">
              {required
                ? tContent("editor.requiredLanguage", { language: languageName })
                : tContent("editor.optionalLanguage", { language: languageName })}
            </legend>
            <FormField
              id={`${idPrefix}-${language}-title`}
              label={t("form.title")}
              required={required}
              error={error(`texts.${language}.title`)}
            >
              {(control) => (
                <Input
                  {...control}
                  lang={language}
                  maxLength={QUIZ_TITLE_MAX_LENGTH}
                  autoComplete="off"
                  value={entry.title}
                  onChange={(event) => setText(language, "title", event.target.value)}
                />
              )}
            </FormField>
            <FormField
              id={`${idPrefix}-${language}-description`}
              label={t("form.description")}
              error={error(`texts.${language}.description`)}
            >
              {(control) => (
                <Textarea
                  {...control}
                  lang={language}
                  rows={2}
                  maxLength={QUIZ_DESCRIPTION_MAX_LENGTH}
                  value={entry.description}
                  onChange={(event) => setText(language, "description", event.target.value)}
                />
              )}
            </FormField>
          </fieldset>
        );
      })}
      <fieldset className="grid gap-3 rounded-lg border p-4">
        <legend className="px-1 text-sm font-medium">{t("form.rules")}</legend>
        <p className="text-sm text-muted-foreground">{t("form.rulesHelp")}</p>
        {errors.rules ? (
          <p role="alert" className="text-sm text-destructive">
            {t(`validation.${errors.rules}`)}
          </p>
        ) : null}
        <ol className="grid gap-3">
          {values.rules.map((rule, index) => (
            <li key={index} className="grid gap-2 sm:grid-cols-[1fr_8rem_auto] sm:items-end">
              <FormField
                id={`${idPrefix}-rule-${index}-difficulty`}
                label={t("form.ruleDifficulty", { number: index + 1 })}
              >
                {(control) => (
                  <select
                    {...control}
                    value={rule.difficulty}
                    onChange={(event) =>
                      setRule(index, { difficulty: event.target.value as QuestionDifficulty | "" })
                    }
                    className="h-9 rounded-md border bg-background px-3 text-sm focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
                  >
                    <option value="">{t("admin.anyDifficulty")}</option>
                    {QUESTION_DIFFICULTIES.map((value) => (
                      <option key={value} value={value}>
                        {tContent(`difficulties.${value}`)}
                      </option>
                    ))}
                  </select>
                )}
              </FormField>
              <FormField
                id={`${idPrefix}-rule-${index}-count`}
                label={t("form.ruleCount", { number: index + 1 })}
                required
                error={error(`rules.${index}`)}
              >
                {(control) => (
                  <Input
                    {...control}
                    inputMode="numeric"
                    autoComplete="off"
                    value={rule.questionCount}
                    onChange={(event) => setRule(index, { questionCount: event.target.value })}
                  />
                )}
              </FormField>
              <Button
                type="button"
                variant="ghost"
                size="sm"
                disabled={values.rules.length <= 1}
                onClick={() =>
                  setValues((current) => ({
                    ...current,
                    rules: current.rules.filter((_, position) => position !== index),
                  }))
                }
              >
                {t("form.removeRule", { number: index + 1 })}
              </Button>
            </li>
          ))}
        </ol>
        <div>
          <Button
            type="button"
            variant="outline"
            size="sm"
            disabled={values.rules.length >= QUIZ_MAX_RULES}
            onClick={() =>
              setValues((current) => ({
                ...current,
                rules: [...current.rules, { difficulty: "", questionCount: "5" }],
              }))
            }
          >
            {t("form.addRule")}
          </Button>
        </div>
      </fieldset>
      <div className="flex flex-wrap gap-2">
        <Button type="submit" disabled={busy} className="focus-visible:ring-ring">
          {submitLabel}
        </Button>
        <Button
          type="button"
          variant="outline"
          disabled={busy}
          onClick={onCancel}
          className="focus-visible:ring-ring"
        >
          {tContent("actions.cancel")}
        </Button>
      </div>
    </form>
  );
}
