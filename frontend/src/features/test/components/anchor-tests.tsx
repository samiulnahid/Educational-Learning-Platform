"use client";

import { useState } from "react";
import { ArrowDownIcon, ArrowUpIcon } from "lucide-react";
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
import type { AnchorKind } from "@/features/content/api";
import type { ContentAbilities } from "@/features/content/labels";
import { quizTitle } from "@/features/quiz/labels";
import type { TestInput } from "@/features/test/api";
import { GradingPanel } from "@/features/test/components/grading-panel";
import { LocalTime, TimeZoneNote } from "@/features/test/components/local-time";
import { isStalePin, testErrorMessage } from "@/features/test/labels";
import {
  useCreateTest,
  useSetReservation,
  useSetTestPreview,
  useTestAction,
  useTestCandidates,
  useTests,
  useUpdateTest,
} from "@/features/test/queries";
import {
  TEST_DESCRIPTION_MAX_LENGTH,
  TEST_MAX_QUESTIONS,
  TEST_TITLE_MAX_LENGTH,
  type Test,
  type TestCandidate,
} from "@/features/test/schemas";
import {
  emptyTestForm,
  moveQuestion,
  type TestFormErrors,
  type TestFormValues,
  testFormOf,
  toTestInput,
  validateTestForm,
} from "@/features/test/test-form";
import type { Locale } from "@/i18n/locales";
import { isApiError } from "@/lib/api/errors";
import { formatDate } from "@/lib/format";

type Message = { tone: "success" | "error"; text: string };

/**
 * Admin › the timed tests of one anchor (L6.1): each test's schedule (shown in the viewer's time zone, labelled), its
 * questions (with their reservation and, once published, the pinned version), its state and the actions the caller is
 * offered — `exam.manage` creates, edits its own Drafts, publishes other administrators' Drafts (reviewer ≠ author),
 * unpublishes a test nobody has attempted, archives, and reserves or releases questions; `content.preview` sets or
 * clears the free-preview designation of a Published test. The API decides every request (the publish checks, the
 * reservation rules and the class scope included) and explains every refusal.
 *
 * L6.3: a test may mix CQ questions with MCQs (CQs need no reservation: they are never in practice quizzes). A published
 * test with CQs has a grading panel (`exam.grade`; the queue also for `exam.manage`) and its results are released
 * explicitly (`exam.manage`) once its window has closed and every CQ answer is graded.
 */
export function AnchorTests({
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
  const t = useTranslations("test");
  const tApi = useTranslations("common.apiErrors");
  const [page, setPage] = useState(1);
  const [creating, setCreating] = useState(false);
  const [message, setMessage] = useState<Message>();
  const tests = useTests(anchorKind, anchorId, page);
  const create = useCreateTest();
  const ordered = [
    defaultLanguage,
    ...languages.filter((language) => language !== defaultLanguage),
  ];
  const fail = (error: unknown) =>
    setMessage({ tone: "error", text: testErrorMessage(error, t, (key) => tApi(key)) });

  return (
    <section aria-labelledby="tests-heading" className="grid gap-3" data-testid="anchor-tests">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 id="tests-heading" className="text-lg font-semibold">
          {t("admin.heading")}
        </h2>
        {abilities.canManageTests && !creating ? (
          <Button
            type="button"
            onClick={() => setCreating(true)}
            className="focus-visible:ring-ring"
          >
            {t("admin.newTest")}
          </Button>
        ) : null}
      </div>
      <p className="text-sm text-muted-foreground">{t("admin.description")}</p>
      <TimeZoneNote />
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
          <h3 className="font-semibold">{t("admin.newTestTitle")}</h3>
          <TestEditor
            idPrefix="new-test"
            anchorKind={anchorKind}
            anchorId={anchorId}
            abilities={abilities}
            languages={ordered}
            defaultLanguage={defaultLanguage}
            initial={emptyTestForm(ordered)}
            submitLabel={t("admin.createDraft")}
            busy={create.isPending}
            onCancel={() => setCreating(false)}
            onError={fail}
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
      {tests.isError && !tests.data ? (
        <ErrorState
          headingLevel="h3"
          title={t("admin.loadErrorTitle")}
          message={testErrorMessage(tests.error, t, (key) => tApi(key))}
          onRetry={
            isApiError(tests.error) && tests.error.status === 403
              ? undefined
              : () => void tests.refetch()
          }
        />
      ) : !tests.data ? (
        <LoadingSkeleton variant="list" label={t("admin.loading")} />
      ) : tests.data.items.length === 0 ? (
        <EmptyState
          title={t("admin.emptyTitle")}
          description={t("admin.emptyDescription")}
          headingLevel="h3"
        />
      ) : (
        <ul className="grid gap-3">
          {tests.data.items.map((test) => (
            <li key={test.id}>
              <TestCard
                test={test}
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
      {tests.data && tests.data.totalPages > 1 ? (
        <nav aria-label={t("admin.pagination")} className="flex items-center gap-2">
          <Button
            type="button"
            variant="outline"
            disabled={page <= 1 || tests.isFetching}
            onClick={() => setPage((value) => value - 1)}
          >
            {t("admin.previous")}
          </Button>
          <span className="text-sm">
            {t("admin.pageOf", { page, total: tests.data.totalPages })}
          </span>
          <Button
            type="button"
            variant="outline"
            disabled={page >= tests.data.totalPages || tests.isFetching}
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

function TestCard({
  test,
  abilities,
  languages,
  defaultLanguage,
  onDone,
  onError,
}: {
  test: Test;
  abilities: ContentAbilities;
  languages: readonly string[];
  defaultLanguage: string;
  onDone: (text: string) => void;
  onError: (error: unknown) => void;
}) {
  const t = useTranslations("test");
  const tContent = useTranslations("content");
  const locale = useLocale() as Locale;
  const [editing, setEditing] = useState<{ token: string; form: TestFormValues }>();
  const mine = test.createdBy === abilities.userId;
  const update = useUpdateTest();
  const action = useTestAction();
  const preview = useSetTestPreview();
  const busy = update.isPending || action.isPending || preview.isPending;
  const shown = quizTitle(test.translations, [locale, defaultLanguage]);
  const headingId = `test-${test.id}-heading`;
  const stale = test.status === "Published" && test.questions.some(isStalePin);
  const run = (name: "publish" | "unpublish" | "archive") =>
    void action
      .mutateAsync({ id: test.id, action: name, version: test.version })
      .then(() => onDone(t(`done.${name}`)), onError);

  return (
    <article
      aria-labelledby={headingId}
      className="grid gap-3 rounded-xl border bg-card p-4"
      data-testid="admin-test"
    >
      <header className="flex flex-wrap items-center gap-2">
        <h3 id={headingId} className="font-semibold">
          <span lang={shown?.language}>{shown?.title ?? t("admin.untitled")}</span>
        </h3>
        <Badge variant={STATUS_VARIANT[test.status]}>{t(`status.${test.status}`)}</Badge>
        {test.isPreview ? <Badge variant="outline">{t("status.Preview")}</Badge> : null}
      </header>
      <dl className="grid gap-1 text-sm sm:grid-cols-[auto_1fr] sm:gap-x-4">
        <dt className="text-muted-foreground">{t("admin.opens")}</dt>
        <dd>
          <LocalTime value={test.opensAt} />
        </dd>
        <dt className="text-muted-foreground">{t("admin.closes")}</dt>
        <dd>
          <LocalTime value={test.closesAt} />
        </dd>
        <dt className="text-muted-foreground">{t("admin.duration")}</dt>
        <dd>{t("minutes", { count: test.durationMinutes })}</dd>
        <dt className="text-muted-foreground">{t("admin.attemptsAllowed")}</dt>
        <dd>{test.maxAttempts}</dd>
        <dt className="text-muted-foreground">{t("admin.attemptCount")}</dt>
        <dd data-testid="attempt-count">{test.attemptCount}</dd>
      </dl>
      <p className="text-sm text-muted-foreground">
        {t("admin.summary", { count: test.questionCount })}
        {test.publishedAt
          ? ` · ${t("admin.publishedAt", { date: formatDate(test.publishedAt, locale, "short") })}`
          : null}
      </p>
      <ol className="grid gap-1 text-sm" aria-label={t("admin.questions")}>
        {[...test.questions]
          .sort((a, b) => a.position - b.position)
          .map((question) => (
            <li
              key={question.itemId}
              className="flex flex-wrap items-center gap-2"
              data-testid="admin-test-question"
            >
              <span className="text-muted-foreground">{question.position}.</span>
              <span>{question.title ?? t("admin.untitledQuestion")}</span>
              {question.difficulty ? (
                <span className="text-muted-foreground">
                  {tContent(`difficulties.${question.difficulty}`)}
                </span>
              ) : null}
              {question.contentType === "CqQuestion" ? (
                <Badge variant="outline">{t("admin.cq")}</Badge>
              ) : question.isReserved ? (
                <Badge variant="outline">{t("admin.reserved")}</Badge>
              ) : (
                <Badge variant="destructive">{t("admin.notReserved")}</Badge>
              )}
              {question.versionId ? (
                <span className="text-xs text-muted-foreground">{t("admin.pinned")}</span>
              ) : !question.publishedVersionId ? (
                <span className="text-xs text-destructive">{t("admin.notPublished")}</span>
              ) : null}
              {isStalePin(question) ? (
                <span className="text-xs text-destructive">{t("admin.newerVersion")}</span>
              ) : null}
            </li>
          ))}
      </ol>
      {stale ? (
        <Alert variant="destructive" role="note">
          <AlertDescription>{t("admin.staleWarning")}</AlertDescription>
        </Alert>
      ) : null}
      {test.hasCqQuestions &&
      test.status !== "Draft" &&
      (abilities.canGrade || abilities.canManageTests) ? (
        <GradingPanel test={test} abilities={abilities} onDone={onDone} onError={onError} />
      ) : null}

      {editing ? (
        <TestEditor
          idPrefix={`edit-${test.id}`}
          anchorKind={test.anchorKind}
          anchorId={test.anchorId}
          abilities={abilities}
          languages={languages}
          defaultLanguage={defaultLanguage}
          initial={editing.form}
          known={test.questions}
          submitLabel={t("admin.save")}
          busy={busy}
          onCancel={() => setEditing(undefined)}
          onError={onError}
          onSubmit={async (input) => {
            try {
              await update.mutateAsync({ id: test.id, version: editing.token, ...input });
              setEditing(undefined);
              onDone(t("done.updated"));
            } catch (error) {
              onError(error);
            }
          }}
        />
      ) : (
        <div className="flex flex-wrap gap-2" role="group" aria-label={t("admin.actions")}>
          {/* The API's rules (TestHandlers): only the author edits a Draft; only another administrator publishes it. */}
          {abilities.canManageTests && test.status === "Draft" && mine ? (
            <>
              <Button
                type="button"
                variant="outline"
                disabled={busy}
                onClick={() =>
                  setEditing({ token: test.version, form: testFormOf(test, languages) })
                }
              >
                {t("admin.edit")}
              </Button>
              <p className="basis-full text-sm text-muted-foreground">
                {t("admin.reviewRequired")}
              </p>
            </>
          ) : null}
          {abilities.canManageTests && test.status === "Draft" && !mine ? (
            <ConfirmButton
              label={t("admin.publish")}
              title={t("confirm.publishTitle")}
              description={t("confirm.publishDescription")}
              confirmLabel={t("admin.publish")}
              disabled={busy}
              onConfirm={() => run("publish")}
            />
          ) : null}
          {abilities.canManageTests && test.status === "Published" && test.attemptCount === 0 ? (
            <ConfirmButton
              label={t("admin.unpublish")}
              title={t("confirm.unpublishTitle")}
              description={t("confirm.unpublishDescription")}
              confirmLabel={t("admin.unpublish")}
              disabled={busy}
              onConfirm={() => run("unpublish")}
            />
          ) : null}
          {abilities.canManageTests && test.status === "Published" && test.attemptCount > 0 ? (
            <p className="basis-full text-sm text-muted-foreground">{t("admin.hasAttempts")}</p>
          ) : null}
          {abilities.canPreview && test.status === "Published" ? (
            <Button
              type="button"
              variant="outline"
              disabled={busy}
              onClick={() =>
                void preview
                  .mutateAsync({ id: test.id, preview: !test.isPreview, version: test.version })
                  .then(
                    () => onDone(t(test.isPreview ? "done.previewCleared" : "done.previewSet")),
                    onError,
                  )
              }
            >
              {test.isPreview ? t("admin.clearPreview") : t("admin.setPreview")}
            </Button>
          ) : null}
          {abilities.canManageTests && test.status !== "Archived" ? (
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

/** Titles, the schedule (entered in the viewer's time zone), the attempt rules and the questions in order. */
function TestEditor({
  idPrefix,
  anchorKind,
  anchorId,
  abilities,
  languages,
  defaultLanguage,
  initial,
  known = [],
  submitLabel,
  busy,
  onSubmit,
  onCancel,
  onError,
}: {
  idPrefix: string;
  anchorKind: AnchorKind;
  anchorId: string;
  abilities: ContentAbilities;
  languages: readonly string[];
  defaultLanguage: string;
  initial: TestFormValues;
  /** The test's saved questions (titles for items that are no longer candidates). */
  known?: Test["questions"];
  submitLabel: string;
  busy: boolean;
  onSubmit: (input: TestInput) => Promise<void>;
  onCancel: () => void;
  onError: (error: unknown) => void;
}) {
  const t = useTranslations("test");
  const tContent = useTranslations("content");
  const [values, setValues] = useState(initial);
  const [errors, setErrors] = useState<TestFormErrors>({});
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
  const set = (change: Partial<TestFormValues>) =>
    setValues((current) => ({ ...current, ...change }));

  return (
    <form
      noValidate
      className="grid gap-4"
      onSubmit={(event) => {
        event.preventDefault();
        const found = validateTestForm(values, languages, defaultLanguage);
        setErrors(found);
        if (Object.keys(found).length === 0) void onSubmit(toTestInput(values, languages));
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
                  maxLength={TEST_TITLE_MAX_LENGTH}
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
                  maxLength={TEST_DESCRIPTION_MAX_LENGTH}
                  value={entry.description}
                  onChange={(event) => setText(language, "description", event.target.value)}
                />
              )}
            </FormField>
          </fieldset>
        );
      })}

      <fieldset className="grid gap-3 rounded-lg border p-4">
        <legend className="px-1 text-sm font-medium">{t("form.schedule")}</legend>
        <TimeZoneNote />
        <div className="grid gap-3 sm:grid-cols-2">
          <FormField
            id={`${idPrefix}-opens`}
            label={t("form.opensAt")}
            required
            error={error("opensAt")}
          >
            {(control) => (
              <Input
                {...control}
                type="datetime-local"
                value={values.opensAt}
                onChange={(event) => set({ opensAt: event.target.value })}
              />
            )}
          </FormField>
          <FormField
            id={`${idPrefix}-closes`}
            label={t("form.closesAt")}
            required
            error={error("closesAt")}
          >
            {(control) => (
              <Input
                {...control}
                type="datetime-local"
                value={values.closesAt}
                onChange={(event) => set({ closesAt: event.target.value })}
              />
            )}
          </FormField>
          <FormField
            id={`${idPrefix}-duration`}
            label={t("form.duration")}
            required
            error={error("durationMinutes")}
          >
            {(control) => (
              <Input
                {...control}
                inputMode="numeric"
                autoComplete="off"
                value={values.durationMinutes}
                onChange={(event) => set({ durationMinutes: event.target.value })}
              />
            )}
          </FormField>
          <FormField
            id={`${idPrefix}-attempts`}
            label={t("form.maxAttempts")}
            required
            error={error("maxAttempts")}
          >
            {(control) => (
              <Input
                {...control}
                inputMode="numeric"
                autoComplete="off"
                value={values.maxAttempts}
                onChange={(event) => set({ maxAttempts: event.target.value })}
              />
            )}
          </FormField>
        </div>
        <p className="text-sm text-muted-foreground">{t("form.scheduleHelp")}</p>
      </fieldset>

      <QuestionPicker
        idPrefix={idPrefix}
        anchorKind={anchorKind}
        anchorId={anchorId}
        abilities={abilities}
        selected={values.questionItemIds}
        known={known}
        error={error("questions")}
        onChange={(questionItemIds) => set({ questionItemIds })}
        onError={onError}
      />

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

/**
 * The published MCQ and (L6.3) CQ questions of the anchor and below (the API's candidates, with the version a publication
 * would pin now): included in order, moved, removed; and MCQs reserved for tests or released (`exam.manage`). A test
 * publishes only with every MCQ reserved (CQs need no reservation), and the exact published version of each question is
 * pinned at that moment.
 */
function QuestionPicker({
  idPrefix,
  anchorKind,
  anchorId,
  abilities,
  selected,
  known,
  error,
  onChange,
  onError,
}: {
  idPrefix: string;
  anchorKind: AnchorKind;
  anchorId: string;
  abilities: ContentAbilities;
  selected: string[];
  known: Test["questions"];
  error?: string;
  onChange: (ids: string[]) => void;
  onError: (error: unknown) => void;
}) {
  const t = useTranslations("test");
  const tContent = useTranslations("content");
  const candidates = useTestCandidates(anchorKind, anchorId, true);
  const reservation = useSetReservation();
  const byId = new Map<string, TestCandidate>(
    (candidates.data ?? []).map((row) => [row.itemId, row]),
  );
  const titleOf = (itemId: string) =>
    byId.get(itemId)?.title ??
    known.find((question) => question.itemId === itemId)?.title ??
    t("admin.untitledQuestion");
  const toggle = (itemId: string, include: boolean) =>
    onChange(include ? [...selected, itemId] : selected.filter((id) => id !== itemId));

  return (
    <fieldset className="grid gap-3 rounded-lg border p-4" data-testid="question-picker">
      <legend className="px-1 text-sm font-medium">{t("form.questions")}</legend>
      <p className="text-sm text-muted-foreground">{t("form.questionsHelp")}</p>
      {error ? (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      ) : null}

      <h4 className="text-sm font-medium">
        {t("form.selected", { count: selected.length, max: TEST_MAX_QUESTIONS })}
      </h4>
      {selected.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t("form.noneSelected")}</p>
      ) : (
        <ol className="grid gap-1" aria-label={t("form.selectedLabel")}>
          {selected.map((itemId, index) => {
            const candidate = byId.get(itemId);
            return (
              <li
                key={itemId}
                className="flex flex-wrap items-center gap-2 text-sm"
                data-testid="selected-question"
              >
                <span className="text-muted-foreground">{index + 1}.</span>
                <span className="min-w-0 flex-1">{titleOf(itemId)}</span>
                {candidates.data && !candidate ? (
                  <span className="text-xs text-destructive">{t("form.unavailable")}</span>
                ) : candidate &&
                  candidate.contentType === "McqQuestion" &&
                  !candidate.isReserved ? (
                  <span className="text-xs text-destructive">{t("admin.notReserved")}</span>
                ) : null}
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  disabled={index === 0}
                  aria-label={t("form.moveUp", { number: index + 1 })}
                  onClick={() => onChange(moveQuestion(selected, index, -1))}
                >
                  <ArrowUpIcon aria-hidden="true" className="size-4" />
                </Button>
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  disabled={index === selected.length - 1}
                  aria-label={t("form.moveDown", { number: index + 1 })}
                  onClick={() => onChange(moveQuestion(selected, index, 1))}
                >
                  <ArrowDownIcon aria-hidden="true" className="size-4" />
                </Button>
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  onClick={() => toggle(itemId, false)}
                  aria-label={t("form.removeQuestion", { number: index + 1 })}
                >
                  {t("form.remove")}
                </Button>
              </li>
            );
          })}
        </ol>
      )}

      <h4 className="text-sm font-medium">{t("form.available")}</h4>
      {candidates.isError ? (
        <Alert variant="destructive" role="alert">
          <AlertDescription>{t("form.candidatesError")}</AlertDescription>
        </Alert>
      ) : !candidates.data ? (
        <LoadingSkeleton variant="list" label={t("form.loadingCandidates")} />
      ) : candidates.data.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t("form.noCandidates")}</p>
      ) : (
        <ul className="grid gap-2" aria-label={t("form.available")}>
          {candidates.data.map((candidate) => {
            const id = `${idPrefix}-candidate-${candidate.itemId}`;
            const included = selected.includes(candidate.itemId);
            return (
              <li
                key={candidate.itemId}
                className="flex flex-wrap items-center gap-2 text-sm"
                data-testid="candidate"
                data-reserved={candidate.isReserved ? "true" : "false"}
              >
                <input
                  id={id}
                  type="checkbox"
                  className="size-4"
                  checked={included}
                  disabled={!included && selected.length >= TEST_MAX_QUESTIONS}
                  onChange={(event) => toggle(candidate.itemId, event.target.checked)}
                />
                <label htmlFor={id} className="min-w-0 flex-1">
                  {candidate.title ?? t("admin.untitledQuestion")}
                </label>
                <span className="text-muted-foreground">
                  {tContent(`difficulties.${candidate.difficulty}`)}
                </span>
                {candidate.contentType === "CqQuestion" ? (
                  <Badge variant="outline">{t("admin.cq")}</Badge>
                ) : candidate.isReserved ? (
                  <Badge variant="outline">{t("admin.reserved")}</Badge>
                ) : (
                  <Badge variant="secondary">{t("admin.inPractice")}</Badge>
                )}
                {abilities.canManageTests && candidate.contentType === "McqQuestion" ? (
                  <Button
                    type="button"
                    variant="outline"
                    size="sm"
                    disabled={reservation.isPending}
                    aria-label={
                      candidate.isReserved
                        ? t("form.releaseFor", { title: candidate.title ?? "" })
                        : t("form.reserveFor", { title: candidate.title ?? "" })
                    }
                    onClick={() =>
                      void reservation
                        .mutateAsync({ itemId: candidate.itemId, reserved: !candidate.isReserved })
                        .catch(onError)
                    }
                  >
                    {candidate.isReserved ? t("form.release") : t("form.reserve")}
                  </Button>
                ) : null}
              </li>
            );
          })}
        </ul>
      )}
      <p className="text-xs text-muted-foreground">{t("form.reserveHelp")}</p>
    </fieldset>
  );
}
