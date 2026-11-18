"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";
import { useForm } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";

import { FormField } from "@/components/shared/form-field";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import {
  CONTENT_LANGUAGES,
  type ContentLanguage,
  type NodeDetail,
  type NodeKind,
} from "@/features/academic/api";
import { ConfirmButton } from "@/features/academic/components/confirm-button";
import { academicErrorMessage } from "@/features/academic/labels";
import { useRemoveTranslation, useSaveTranslation } from "@/features/academic/queries";
import { createTranslationSchema, type TranslationValues } from "@/features/academic/schemas";

/**
 * The item's content translations, one form per content language (bn, en). Content translation is
 * not interface localization: these texts are the item's names. A save sends the translation's own
 * version (none for a new one); a stale version is refused by the API (409, "changed elsewhere").
 * Archived items are read-only. A required translation of a Published item cannot be removed (the API
 * refuses it with an explanation).
 */
export function TranslationEditor({ detail }: { detail: NodeDetail }) {
  const t = useTranslations("academic");
  return (
    <section
      aria-labelledby="translations-heading"
      className="grid gap-4 rounded-xl border bg-card p-4 sm:p-6"
    >
      <div className="grid gap-1">
        <h2 id="translations-heading" className="text-lg font-semibold">
          {t("translations.title")}
        </h2>
        <p className="text-sm text-muted-foreground">{t("translations.description")}</p>
      </div>
      <div className="grid gap-4 lg:grid-cols-2">
        {CONTENT_LANGUAGES.map((language) => (
          <TranslationForm key={language} detail={detail} language={language} />
        ))}
      </div>
    </section>
  );
}

function TranslationForm({ detail, language }: { detail: NodeDetail; language: ContentLanguage }) {
  const t = useTranslations("academic");
  const tValidation = useTranslations("academic.validation");
  const tApi = useTranslations("common.apiErrors");
  const node = detail.node;
  const kind = node.kind as NodeKind;
  const existing = detail.translations.find((translation) => translation.languageCode === language);
  const readOnly = node.status === "Archived";
  const required = node.requiredMissing.includes(language);
  const languageName = t(`languages.${language}`);
  const save = useSaveTranslation();
  const remove = useRemoveTranslation();
  const [message, setMessage] = useState<{ tone: "success" | "error"; text: string }>();
  const form = useForm<TranslationValues>({
    resolver: zodResolver(createTranslationSchema((key) => tValidation(key))),
    defaultValues: { name: existing?.name ?? "", description: existing?.description ?? "" },
    // Follows the server after every reload (a save, a removal, a change elsewhere) without
    // discarding what the user is typing.
    values: { name: existing?.name ?? "", description: existing?.description ?? "" },
    resetOptions: { keepDirtyValues: true },
  });
  const nameId = `translation-${language}-name`;

  const submit = form.handleSubmit(async (values) => {
    setMessage(undefined);
    try {
      await save.mutateAsync({
        kind,
        id: node.id,
        language,
        name: values.name.trim().normalize("NFC"),
        description: values.description.trim() ? values.description.trim().normalize("NFC") : null,
        version: existing?.version ?? null,
      });
      setMessage({ tone: "success", text: t("translations.saved", { language: languageName }) });
    } catch (error) {
      setMessage({ tone: "error", text: academicErrorMessage(error, t, (key) => tApi(key)) });
    }
  });

  return (
    <form
      noValidate
      onSubmit={submit}
      aria-label={t("translations.formLabel", { language: languageName })}
      className="grid content-start gap-3 rounded-lg border p-4"
    >
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="text-base font-semibold">{languageName}</h3>
        {required ? <Badge variant="destructive">{t("translations.required")}</Badge> : null}
        {!existing ? <Badge variant="outline">{t("translations.notAdded")}</Badge> : null}
      </div>
      <FormField
        id={nameId}
        label={t("translations.name")}
        error={form.formState.errors.name?.message}
        required
      >
        {(control) => (
          <Input {...control} {...form.register("name")} lang={language} disabled={readOnly} />
        )}
      </FormField>
      <FormField
        id={`translation-${language}-description`}
        label={t("translations.descriptionLabel")}
        error={form.formState.errors.description?.message}
      >
        {(control) => (
          <Textarea
            {...control}
            {...form.register("description")}
            lang={language}
            rows={3}
            disabled={readOnly}
          />
        )}
      </FormField>
      {message ? (
        <Alert
          variant={message.tone === "success" ? "success" : "destructive"}
          role={message.tone === "success" ? "status" : "alert"}
        >
          <AlertDescription>{message.text}</AlertDescription>
        </Alert>
      ) : null}
      {readOnly ? (
        <p className="text-sm text-muted-foreground">{t("translations.archivedReadOnly")}</p>
      ) : (
        <div className="flex flex-wrap gap-2">
          <Button type="submit" disabled={save.isPending} className="focus-visible:ring-ring">
            {existing
              ? t("translations.save", { language: languageName })
              : t("translations.add", { language: languageName })}
          </Button>
          {existing ? (
            <ConfirmButton
              label={t("translations.remove", { language: languageName })}
              title={t("translations.removeTitle", { language: languageName })}
              description={t("translations.removeDescription")}
              confirmLabel={t("translations.removeConfirm")}
              destructive
              disabled={remove.isPending}
              onConfirm={async () => {
                setMessage(undefined);
                try {
                  await remove.mutateAsync({
                    kind,
                    id: node.id,
                    language,
                    version: existing.version,
                  });
                } catch (error) {
                  setMessage({
                    tone: "error",
                    text: academicErrorMessage(error, t, (key) => tApi(key)),
                  });
                }
              }}
            />
          ) : null}
        </div>
      )}
    </form>
  );
}
