"use client";

import { useState } from "react";
import { ArrowDownIcon, ArrowUpIcon, LockIcon } from "lucide-react";
import { useTranslations } from "next-intl";

import { FormField } from "@/components/shared/form-field";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import {
  type CqQuestionInput,
  QUESTION_DIFFICULTIES,
  type QuestionDifficulty,
} from "@/features/content/api";
import {
  type CqFormErrors,
  type CqFormValues,
  type CqPartTextField,
  type CqPartValues,
  cqMissingModelAnswers,
  emptyCqPart,
  MARKING_GUIDE_MAX_LENGTH,
  MAX_MARKS,
  MAX_PARTS,
  MIN_MARKS,
  MIN_PARTS,
  MODEL_ANSWER_MAX_LENGTH,
  PROMPT_MAX_LENGTH,
  toCqInput,
  totalMarksOf,
  validateCqForm,
} from "@/features/content/cq-question-form";
import {
  BODY_MAX_LENGTH,
  type ContentVersion,
  type CqQuestion,
  TITLE_MAX_LENGTH,
} from "@/features/content/schemas";

const TEXT_FIELDS: readonly {
  field: CqPartTextField;
  label: "prompt" | "modelAnswer" | "markingGuide";
  max: number;
  rows: number;
}[] = [
  { field: "prompts", label: "prompt", max: PROMPT_MAX_LENGTH, rows: 2 },
  { field: "modelAnswers", label: "modelAnswer", max: MODEL_ANSWER_MAX_LENGTH, rows: 4 },
  { field: "markingGuides", label: "markingGuide", max: MARKING_GUIDE_MAX_LENGTH, rows: 3 },
];

/**
 * The CQ editor (L6.2): per content language a label (the list title) and the stimulus; the difficulty and tags; 1–10
 * sub-questions in order, each with whole marks (1–20) and per language a prompt, a model answer and an optional marking
 * guide. The platform default language is required in the label, stimulus and every prompt; submitting also needs a
 * model answer there. CQ text is content, not interface text: every field carries its own `lang`. The API checks
 * everything again.
 */
export function CqQuestionEditor({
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
  initial: CqFormValues;
  submitLabel: string;
  busy: boolean;
  onSubmit: (input: CqQuestionInput) => Promise<void> | void;
  onCancel?: () => void;
}) {
  const t = useTranslations("content");
  const tValidation = useTranslations("content.cqValidation");
  const ordered = [
    defaultLanguage,
    ...languages.filter((language) => language !== defaultLanguage),
  ];
  const [values, setValues] = useState<CqFormValues>(initial);
  const [errors, setErrors] = useState<CqFormErrors>({});
  const error = (path: string) => (errors[path] ? tValidation(errors[path]) : undefined);

  const setLanguage = (language: string, field: "label" | "stem", text: string) =>
    setValues((current) => ({
      ...current,
      languages: {
        ...current.languages,
        [language]: { ...(current.languages[language] ?? { label: "", stem: "" }), [field]: text },
      },
    }));
  const setPart = (index: number, change: (part: CqPartValues) => CqPartValues) =>
    setValues((current) => ({
      ...current,
      parts: current.parts.map((part, position) => (position === index ? change(part) : part)),
    }));
  const movePart = (index: number, offset: -1 | 1) =>
    setValues((current) => {
      const parts = [...current.parts];
      const target = index + offset;
      if (target < 0 || target >= parts.length) return current;
      [parts[index], parts[target]] = [parts[target]!, parts[index]!];
      return { ...current, parts };
    });

  return (
    <form
      noValidate
      className="grid gap-6"
      onSubmit={(event) => {
        event.preventDefault();
        const found = validateCqForm(values, ordered, defaultLanguage);
        setErrors(found);
        if (Object.keys(found).length > 0) return;
        void onSubmit(toCqInput(values, ordered));
      }}
    >
      {ordered.map((language) => {
        const languageName = t(`languages.${language}`);
        const required = language === defaultLanguage;
        const entry = values.languages[language] ?? { label: "", stem: "" };
        return (
          <fieldset key={language} className="grid gap-3 rounded-lg border p-4">
            <legend className="px-1 text-sm font-medium">
              {required
                ? t("editor.requiredLanguage", { language: languageName })
                : t("editor.optionalLanguage", { language: languageName })}
            </legend>
            <FormField
              id={`${idPrefix}-${language}-label`}
              label={t("cq.label")}
              description={t("cq.labelHelp")}
              required={required}
              error={error(`languages.${language}.label`)}
            >
              {(control) => (
                <Input
                  {...control}
                  lang={language}
                  maxLength={TITLE_MAX_LENGTH}
                  autoComplete="off"
                  value={entry.label}
                  onChange={(event) => setLanguage(language, "label", event.target.value)}
                />
              )}
            </FormField>
            <FormField
              id={`${idPrefix}-${language}-stem`}
              label={t("cq.stem")}
              description={t("cq.stemHelp")}
              required={required}
              error={error(`languages.${language}.stem`)}
            >
              {(control) => (
                <Textarea
                  {...control}
                  lang={language}
                  rows={5}
                  maxLength={BODY_MAX_LENGTH}
                  value={entry.stem}
                  onChange={(event) => setLanguage(language, "stem", event.target.value)}
                />
              )}
            </FormField>
          </fieldset>
        );
      })}

      <div className="grid gap-3 sm:grid-cols-2">
        <FormField id={`${idPrefix}-difficulty`} label={t("question.difficulty")} required>
          {(control) => (
            <select
              {...control}
              value={values.difficulty}
              onChange={(event) =>
                setValues((current) => ({
                  ...current,
                  difficulty: event.target.value as QuestionDifficulty,
                }))
              }
              className="h-9 rounded-md border bg-background px-3 text-sm focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
            >
              {QUESTION_DIFFICULTIES.map((value) => (
                <option key={value} value={value}>
                  {t(`difficulties.${value}`)}
                </option>
              ))}
            </select>
          )}
        </FormField>
        <FormField
          id={`${idPrefix}-tags`}
          label={t("question.tags")}
          description={t("question.tagsHelp")}
          error={error("tags")}
        >
          {(control) => (
            <Input
              {...control}
              autoComplete="off"
              value={values.tags}
              onChange={(event) =>
                setValues((current) => ({ ...current, tags: event.target.value }))
              }
            />
          )}
        </FormField>
      </div>

      <fieldset
        className="grid gap-3 rounded-lg border p-4"
        aria-describedby={`${idPrefix}-parts-help`}
      >
        <legend className="px-1 text-sm font-medium">{t("cq.parts")}</legend>
        <p id={`${idPrefix}-parts-help`} className="text-sm text-muted-foreground">
          {t("cq.partsHelp", {
            min: MIN_PARTS,
            max: MAX_PARTS,
            minMarks: MIN_MARKS,
            maxMarks: MAX_MARKS,
          })}
        </p>
        <p className="text-sm font-medium" aria-live="polite" data-testid="cq-total-marks">
          {t("cq.totalMarks", { total: totalMarksOf(values) })}
        </p>
        {errors.parts ? (
          <p role="alert" className="text-sm text-destructive">
            {tValidation(errors.parts)}
          </p>
        ) : null}
        <ol className="grid gap-3">
          {values.parts.map((part, index) => (
            <li
              key={index}
              className="grid gap-2 rounded-md border p-3"
              aria-label={t("cq.part", { number: index + 1 })}
            >
              <div className="flex flex-wrap items-end justify-between gap-2">
                <FormField
                  id={`${idPrefix}-part-${index}-marks`}
                  label={`${t("cq.part", { number: index + 1 })} · ${t("cq.marks")}`}
                  required
                  error={error(`parts.${index}.marks`)}
                >
                  {(control) => (
                    <Input
                      {...control}
                      type="number"
                      inputMode="numeric"
                      min={MIN_MARKS}
                      max={MAX_MARKS}
                      step={1}
                      className="w-28"
                      value={part.marks}
                      onChange={(event) =>
                        setPart(index, (current) => ({ ...current, marks: event.target.value }))
                      }
                    />
                  )}
                </FormField>
                <div className="flex flex-wrap gap-1">
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    disabled={index === 0}
                    aria-label={t("cq.moveUp", { number: index + 1 })}
                    onClick={() => movePart(index, -1)}
                  >
                    <ArrowUpIcon aria-hidden="true" className="size-4" />
                  </Button>
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    disabled={index === values.parts.length - 1}
                    aria-label={t("cq.moveDown", { number: index + 1 })}
                    onClick={() => movePart(index, 1)}
                  >
                    <ArrowDownIcon aria-hidden="true" className="size-4" />
                  </Button>
                  <Button
                    type="button"
                    variant="ghost"
                    size="sm"
                    disabled={values.parts.length <= MIN_PARTS}
                    onClick={() =>
                      setValues((current) => ({
                        ...current,
                        parts: current.parts.filter((_, position) => position !== index),
                      }))
                    }
                  >
                    {t("cq.removePart", { number: index + 1 })}
                  </Button>
                </div>
              </div>
              {TEXT_FIELDS.map(({ field, label, max, rows }) =>
                ordered.map((language) => (
                  <FormField
                    key={`${field}-${language}`}
                    id={`${idPrefix}-part-${index}-${field}-${language}`}
                    label={t(`cq.${label}`, { language: t(`languages.${language}`) })}
                    required={field === "prompts" && language === defaultLanguage}
                    error={error(`parts.${index}.${field}.${language}`)}
                  >
                    {(control) => (
                      <Textarea
                        {...control}
                        lang={language}
                        rows={rows}
                        maxLength={max}
                        value={part[field][language] ?? ""}
                        onChange={(event) =>
                          setPart(index, (current) => ({
                            ...current,
                            [field]: { ...current[field], [language]: event.target.value },
                          }))
                        }
                      />
                    )}
                  </FormField>
                )),
              )}
            </li>
          ))}
        </ol>
        <div>
          <Button
            type="button"
            variant="outline"
            size="sm"
            disabled={values.parts.length >= MAX_PARTS}
            onClick={() =>
              setValues((current) => ({
                ...current,
                parts: [...current.parts, emptyCqPart(ordered)],
              }))
            }
          >
            {t("cq.addPart")}
          </Button>
        </div>
      </fieldset>

      <div className="flex flex-wrap gap-2">
        <Button type="submit" disabled={busy} className="focus-visible:ring-ring">
          {submitLabel}
        </Button>
        {onCancel ? (
          <Button
            type="button"
            variant="outline"
            disabled={busy}
            onClick={onCancel}
            className="focus-visible:ring-ring"
          >
            {t("actions.cancel")}
          </Button>
        ) : null}
      </div>
    </form>
  );
}

/**
 * A CQ version as administrators read it (L6.2): per language the label and stimulus; the sub-questions in order with
 * their marks, prompts, model answers and marking guides; the difficulty, tags and total marks. Only admin views receive
 * model answers and marking guides; no Student response carries them.
 */
export function CqQuestionView({
  version,
  defaultLanguage,
}: {
  version: Pick<ContentVersion, "translations" | "state"> & { cqQuestion?: CqQuestion | null };
  /** When given, a Draft says how many sub-questions still lack a model answer in this language. */
  defaultLanguage?: string;
}) {
  const t = useTranslations("content");
  const cq = version.cqQuestion;
  if (!cq) return <p className="text-sm text-muted-foreground">{t("version.noText")}</p>;
  const parts = [...cq.parts].sort((a, b) => a.position - b.position);
  const languages = [
    ...new Set([
      ...(version.translations ?? []).map((translation) => translation.languageCode),
      ...parts.flatMap((part) => part.prompts.map((prompt) => prompt.languageCode)),
    ]),
  ];
  const missing =
    version.state === "Draft" && defaultLanguage ? cqMissingModelAnswers(cq, defaultLanguage) : 0;
  return (
    <div className="grid gap-4" data-testid="cq-view">
      <div className="flex flex-wrap items-center gap-2">
        <Badge variant="secondary">{t(`difficulties.${cq.difficulty}`)}</Badge>
        <Badge variant="outline">{t("cq.totalMarks", { total: cq.totalMarks })}</Badge>
        {cq.tags.map((tag) => (
          <Badge key={tag} variant="outline">
            {tag}
          </Badge>
        ))}
      </div>
      <p className="inline-flex items-center gap-1 text-xs text-muted-foreground">
        <LockIcon aria-hidden="true" className="size-3" />
        {t("cq.confidential")}
      </p>
      {missing > 0 ? (
        <Alert variant="warning" role="status">
          <AlertDescription>{t("cq.missingModelAnswers", { count: missing })}</AlertDescription>
        </Alert>
      ) : null}
      {languages.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t("version.noText")}</p>
      ) : null}
      {languages.map((language) => {
        const translation = version.translations?.find((item) => item.languageCode === language);
        const textOf = (texts: readonly { languageCode: string; text: string }[]) =>
          texts.find((item) => item.languageCode === language)?.text;
        return (
          <section
            key={language}
            aria-label={t(`languages.${language}`)}
            className="grid gap-2 rounded-lg border p-3"
          >
            <p className="text-xs text-muted-foreground">{t(`languages.${language}`)}</p>
            {translation ? (
              <>
                <h4 lang={language} className="font-semibold">
                  {translation.title}
                </h4>
                <p lang={language} className="whitespace-pre-wrap">
                  {translation.body}
                </p>
              </>
            ) : null}
            <ol className="grid gap-3" aria-label={t("cq.parts")}>
              {parts.map((part) => {
                const modelAnswer = textOf(part.modelAnswers);
                const markingGuide = textOf(part.markingGuides);
                return (
                  <li key={part.id} className="grid gap-1 text-sm">
                    <div className="flex items-start gap-2">
                      <span className="w-5 shrink-0 text-muted-foreground">{part.position}.</span>
                      <span lang={language} className="font-medium whitespace-pre-wrap">
                        {textOf(part.prompts) ?? t("cq.promptMissing")}
                      </span>
                      <span className="ml-auto shrink-0 text-xs text-muted-foreground">
                        {t("cq.marksOf", { marks: part.marks })}
                      </span>
                    </div>
                    <p className="pl-7">
                      <span className="font-medium">
                        {t("cq.modelAnswer", { language: t(`languages.${language}`) })}:{" "}
                      </span>
                      <span lang={language} className="whitespace-pre-wrap">
                        {modelAnswer ?? t("cq.modelAnswerMissing")}
                      </span>
                    </p>
                    {markingGuide ? (
                      <p className="pl-7">
                        <span className="font-medium">
                          {t("cq.markingGuide", { language: t(`languages.${language}`) })}:{" "}
                        </span>
                        <span lang={language} className="whitespace-pre-wrap">
                          {markingGuide}
                        </span>
                      </p>
                    ) : null}
                  </li>
                );
              })}
            </ol>
          </section>
        );
      })}
    </div>
  );
}
