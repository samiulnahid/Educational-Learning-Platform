"use client";

import { useState } from "react";
import { CheckIcon } from "lucide-react";
import Link from "next/link";
import { useLocale, useTranslations } from "next-intl";

import { FormField } from "@/components/shared/form-field";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import {
  QUESTION_DIFFICULTIES,
  type QuestionDifficulty,
  type QuestionInput,
} from "@/features/content/api";
import {
  EXPLANATION_MAX_LENGTH,
  MAX_OPTIONS,
  MIN_OPTIONS,
  OPTION_TEXT_MAX_LENGTH,
  type QuestionFormErrors,
  type QuestionFormValues,
  toQuestionInput,
  validateQuestionForm,
} from "@/features/content/question-form";
import { itemHref } from "@/features/content/labels";
import type { Locale } from "@/i18n/locales";
import { localizeHref } from "@/i18n/paths";
import {
  BODY_MAX_LENGTH,
  type ContentVersion,
  type McqQuestion,
  TITLE_MAX_LENGTH,
} from "@/features/content/schemas";

/**
 * The MCQ question editor (L4): per content language a label (the list title), the question text and an optional
 * explanation; the difficulty and tags; 2–8 options, each with its texts and whether it is correct (one or several).
 * The platform default language is required in every text, which submitting needs. Question text is content, not
 * interface text: every field carries its own `lang`. The API checks everything again.
 */
export function QuestionEditor({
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
  initial: QuestionFormValues;
  submitLabel: string;
  busy: boolean;
  onSubmit: (input: QuestionInput) => Promise<void> | void;
  onCancel?: () => void;
}) {
  const t = useTranslations("content");
  const tValidation = useTranslations("content.questionValidation");
  const ordered = [
    defaultLanguage,
    ...languages.filter((language) => language !== defaultLanguage),
  ];
  const [values, setValues] = useState<QuestionFormValues>(initial);
  const [errors, setErrors] = useState<QuestionFormErrors>({});
  const error = (path: string) => (errors[path] ? tValidation(errors[path]) : undefined);

  const setLanguage = (language: string, field: "label" | "stem" | "explanation", text: string) =>
    setValues((current) => ({
      ...current,
      languages: {
        ...current.languages,
        [language]: {
          ...(current.languages[language] ?? { label: "", stem: "", explanation: "" }),
          [field]: text,
        },
      },
    }));
  const setOption = (
    index: number,
    change: (
      option: QuestionFormValues["options"][number],
    ) => QuestionFormValues["options"][number],
  ) =>
    setValues((current) => ({
      ...current,
      options: current.options.map((option, position) =>
        position === index ? change(option) : option,
      ),
    }));

  return (
    <form
      noValidate
      className="grid gap-6"
      onSubmit={(event) => {
        event.preventDefault();
        const found = validateQuestionForm(values, ordered, defaultLanguage);
        setErrors(found);
        if (Object.keys(found).length > 0) return;
        void onSubmit(toQuestionInput(values, ordered));
      }}
    >
      {ordered.map((language) => {
        const languageName = t(`languages.${language}`);
        const required = language === defaultLanguage;
        const entry = values.languages[language] ?? { label: "", stem: "", explanation: "" };
        return (
          <fieldset key={language} className="grid gap-3 rounded-lg border p-4">
            <legend className="px-1 text-sm font-medium">
              {required
                ? t("editor.requiredLanguage", { language: languageName })
                : t("editor.optionalLanguage", { language: languageName })}
            </legend>
            <FormField
              id={`${idPrefix}-${language}-label`}
              label={t("question.label")}
              description={t("question.labelHelp")}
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
              label={t("question.stem")}
              required={required}
              error={error(`languages.${language}.stem`)}
            >
              {(control) => (
                <Textarea
                  {...control}
                  lang={language}
                  rows={4}
                  maxLength={BODY_MAX_LENGTH}
                  value={entry.stem}
                  onChange={(event) => setLanguage(language, "stem", event.target.value)}
                />
              )}
            </FormField>
            <FormField
              id={`${idPrefix}-${language}-explanation`}
              label={t("question.explanation")}
              description={t("question.explanationHelp")}
              error={error(`languages.${language}.explanation`)}
            >
              {(control) => (
                <Textarea
                  {...control}
                  lang={language}
                  rows={3}
                  maxLength={EXPLANATION_MAX_LENGTH}
                  value={entry.explanation}
                  onChange={(event) => setLanguage(language, "explanation", event.target.value)}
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
        aria-describedby={`${idPrefix}-options-help`}
      >
        <legend className="px-1 text-sm font-medium">{t("question.options")}</legend>
        <p id={`${idPrefix}-options-help`} className="text-sm text-muted-foreground">
          {t("question.optionsHelp", { min: MIN_OPTIONS, max: MAX_OPTIONS })}
        </p>
        {errors.options ? (
          <p role="alert" className="text-sm text-destructive">
            {tValidation(errors.options)}
          </p>
        ) : null}
        <ol className="grid gap-3">
          {values.options.map((option, index) => (
            <li key={index} className="grid gap-2 rounded-md border p-3">
              <div className="flex flex-wrap items-center justify-between gap-2">
                <label className="flex items-center gap-2 text-sm font-medium">
                  <input
                    type="checkbox"
                    className="size-4"
                    checked={option.isCorrect}
                    onChange={(event) =>
                      setOption(index, (current) => ({
                        ...current,
                        isCorrect: event.target.checked,
                      }))
                    }
                  />
                  {t("question.optionCorrect", { number: index + 1 })}
                </label>
                <Button
                  type="button"
                  variant="ghost"
                  size="sm"
                  disabled={values.options.length <= MIN_OPTIONS}
                  onClick={() =>
                    setValues((current) => ({
                      ...current,
                      options: current.options.filter((_, position) => position !== index),
                    }))
                  }
                >
                  {t("question.removeOption", { number: index + 1 })}
                </Button>
              </div>
              {ordered.map((language) => (
                <FormField
                  key={language}
                  id={`${idPrefix}-option-${index}-${language}`}
                  label={t("question.optionText", {
                    number: index + 1,
                    language: t(`languages.${language}`),
                  })}
                  required={language === defaultLanguage}
                  error={error(`options.${index}.${language}`)}
                >
                  {(control) => (
                    <Input
                      {...control}
                      lang={language}
                      maxLength={OPTION_TEXT_MAX_LENGTH}
                      autoComplete="off"
                      value={option.texts[language] ?? ""}
                      onChange={(event) =>
                        setOption(index, (current) => ({
                          ...current,
                          texts: { ...current.texts, [language]: event.target.value },
                        }))
                      }
                    />
                  )}
                </FormField>
              ))}
            </li>
          ))}
        </ol>
        <div>
          <Button
            type="button"
            variant="outline"
            size="sm"
            disabled={values.options.length >= MAX_OPTIONS}
            onClick={() =>
              setValues((current) => ({
                ...current,
                options: [
                  ...current.options,
                  {
                    isCorrect: false,
                    texts: Object.fromEntries(ordered.map((language) => [language, ""])),
                  },
                ],
              }))
            }
          >
            {t("question.addOption")}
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
 * A question version as administrators read it (L4): per language the label, the question and its explanation; the
 * options in order with the correct ones marked; the difficulty and tags. Only admin views receive the key.
 */
export function QuestionView({
  version,
}: {
  version: Pick<ContentVersion, "translations"> & { question?: McqQuestion | null };
}) {
  const t = useTranslations("content");
  const question = version.question;
  if (!question) return <p className="text-sm text-muted-foreground">{t("version.noText")}</p>;
  const options = [...question.options].sort((a, b) => a.position - b.position);
  const languages = [
    ...new Set([
      ...(version.translations ?? []).map((translation) => translation.languageCode),
      ...options.flatMap((option) => option.texts.map((text) => text.languageCode)),
    ]),
  ];
  return (
    <div className="grid gap-4" data-testid="question-view">
      <div className="flex flex-wrap items-center gap-2">
        <Badge variant="secondary">{t(`difficulties.${question.difficulty}`)}</Badge>
        {question.tags.map((tag) => (
          <Badge key={tag} variant="outline">
            {tag}
          </Badge>
        ))}
      </div>
      {languages.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t("version.noText")}</p>
      ) : null}
      {languages.map((language) => {
        const translation = version.translations?.find((item) => item.languageCode === language);
        const explanation = question.explanations.find((item) => item.languageCode === language);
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
            <ol className="grid gap-1" aria-label={t("question.options")}>
              {options.map((option) => {
                const text = option.texts.find((item) => item.languageCode === language)?.text;
                return (
                  <li key={option.id} className="flex items-start gap-2 text-sm">
                    <span className="w-5 shrink-0 text-muted-foreground">{option.position}.</span>
                    <span lang={language} className={option.isCorrect ? "font-medium" : undefined}>
                      {text ?? t("question.optionMissing")}
                    </span>
                    {option.isCorrect ? (
                      <span className="inline-flex items-center gap-1 text-xs text-success">
                        <CheckIcon aria-hidden="true" className="size-3" />
                        {t("question.correct")}
                      </span>
                    ) : null}
                  </li>
                );
              })}
            </ol>
            {explanation ? (
              <p lang={language} className="text-sm">
                <span className="font-medium">{t("question.explanation")}: </span>
                <span className="whitespace-pre-wrap">{explanation.text}</span>
              </p>
            ) : null}
          </section>
        );
      })}
    </div>
  );
}

/** OB-41: the exact-duplicate warning of a question (other questions of the class with the same text). */
export function DuplicateWarning({
  duplicates,
}: {
  duplicates: readonly { itemId: string; title?: string | null; languageCode: string }[];
}) {
  const t = useTranslations("content");
  const locale = useLocale() as Locale;
  if (duplicates.length === 0) return null;
  return (
    <Alert variant="warning" role="status" data-testid="duplicate-warning">
      <AlertDescription className="grid gap-2">
        <span>{t("question.duplicates", { count: duplicates.length })}</span>
        <ul className="grid gap-1">
          {duplicates.map((duplicate) => (
            <li key={`${duplicate.itemId}-${duplicate.languageCode}`}>
              <Link
                href={localizeHref(itemHref(duplicate.itemId), locale)}
                className="font-medium underline underline-offset-2 focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
              >
                {duplicate.title ?? t("list.untitled")}
              </Link>
              <span className="text-muted-foreground">
                {" "}
                · {t(`languages.${duplicate.languageCode}`)}
              </span>
            </li>
          ))}
        </ul>
      </AlertDescription>
    </Alert>
  );
}
