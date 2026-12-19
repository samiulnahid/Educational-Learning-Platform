"use client";

import { useTranslations } from "next-intl";
import { useState } from "react";
import { useForm, useWatch } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";

import { FormField } from "@/components/shared/form-field";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { type LessonKind, LESSON_KINDS, type TranslationInput } from "@/features/content/api";
import { MarkdownPreview } from "@/features/content/components/markdown-preview";
import {
  BODY_MAX_LENGTH,
  createTextNoteSchema,
  type TextNoteFormValues,
  TITLE_MAX_LENGTH,
  toTranslationInputs,
} from "@/features/content/schemas";

/**
 * The TextNote editor (C0): a title and a Markdown body per content language, each with a live preview
 * rendered by the only, safe renderer. The platform default language is required (it is needed to
 * submit); other languages are optional and left out when empty. Content text is not interface text:
 * it carries its own `lang`. L2.1: and the kind of the lesson (a new item is a Note unless chosen otherwise).
 * L3.1: the `video` variant edits a video lesson's title and description (no lesson kind).
 */
export function TextNoteEditor({
  idPrefix,
  languages,
  defaultLanguage,
  initial,
  initialKind,
  variant = "lesson",
  submitLabel,
  busy,
  onSubmit,
  onCancel,
}: {
  idPrefix: string;
  languages: readonly string[];
  defaultLanguage: string;
  initial?: readonly TranslationInput[];
  initialKind?: LessonKind;
  variant?: "lesson" | "video";
  submitLabel: string;
  busy: boolean;
  onSubmit: (translations: TranslationInput[], kind: LessonKind) => Promise<void> | void;
  onCancel?: () => void;
}) {
  const t = useTranslations("content");
  const tValidation = useTranslations("content.validation");
  const ordered = [
    defaultLanguage,
    ...languages.filter((language) => language !== defaultLanguage),
  ];
  const form = useForm<TextNoteFormValues>({
    resolver: zodResolver(
      createTextNoteSchema((key) => tValidation(key), ordered, defaultLanguage),
    ),
    defaultValues: {
      translations: Object.fromEntries(
        ordered.map((language) => {
          const existing = initial?.find((translation) => translation.languageCode === language);
          return [language, { title: existing?.title ?? "", body: existing?.body ?? "" }];
        }),
      ),
    },
  });
  const values = useWatch({ control: form.control, name: "translations" });
  const [kind, setKind] = useState<LessonKind>(initialKind ?? "Note");

  const submit = form.handleSubmit(async (formValues) => {
    await onSubmit(toTranslationInputs(formValues, ordered), kind);
  });

  return (
    <form onSubmit={(event) => void submit(event)} noValidate className="grid gap-6">
      {variant === "video" ? null : (
        <FormField
          id={`${idPrefix}-kind`}
          label={t("editor.kind")}
          description={t("editor.kindHelp")}
          required
        >
          {(control) => (
            <select
              {...control}
              value={kind}
              onChange={(event) => setKind(event.target.value as LessonKind)}
              className="h-9 max-w-xs rounded-md border bg-background px-3 text-sm focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
            >
              {LESSON_KINDS.map((value) => (
                <option key={value} value={value}>
                  {t(`kinds.${value}`)}
                </option>
              ))}
            </select>
          )}
        </FormField>
      )}
      {ordered.map((language) => {
        const errors = form.formState.errors.translations?.[language];
        const languageName = t(`languages.${language}`);
        const required = language === defaultLanguage;
        return (
          <fieldset key={language} className="grid gap-3 rounded-lg border p-4">
            <legend className="px-1 text-sm font-medium">
              {required
                ? t("editor.requiredLanguage", { language: languageName })
                : t("editor.optionalLanguage", { language: languageName })}
            </legend>
            <FormField
              id={`${idPrefix}-${language}-title`}
              label={t("editor.title")}
              required={required}
              error={errors?.title?.message}
            >
              {(control) => (
                <Input
                  {...control}
                  lang={language}
                  maxLength={TITLE_MAX_LENGTH}
                  autoComplete="off"
                  {...form.register(`translations.${language}.title`)}
                />
              )}
            </FormField>
            <div className="grid gap-3 lg:grid-cols-2">
              <FormField
                id={`${idPrefix}-${language}-body`}
                label={t(variant === "video" ? "editor.description" : "editor.body")}
                description={t(variant === "video" ? "editor.descriptionHelp" : "editor.bodyHelp")}
                required={required}
                error={errors?.body?.message}
              >
                {(control) => (
                  <Textarea
                    {...control}
                    lang={language}
                    rows={12}
                    maxLength={BODY_MAX_LENGTH}
                    className="font-mono"
                    {...form.register(`translations.${language}.body`)}
                  />
                )}
              </FormField>
              <section
                aria-label={t("editor.previewLabel", { language: languageName })}
                className="grid content-start gap-2"
              >
                <p className="text-sm font-medium">{t("editor.preview")}</p>
                <div className="min-h-24 rounded-md border bg-background p-3">
                  {values?.[language]?.body?.trim() ? (
                    <MarkdownPreview markdown={values[language].body} lang={language} />
                  ) : (
                    <p className="text-sm text-muted-foreground">{t("editor.previewEmpty")}</p>
                  )}
                </div>
              </section>
            </div>
          </fieldset>
        );
      })}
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

/** A message shown after an action (success as status, failure as alert). */
export type ActionMessage = { tone: "success" | "error"; text: string };
