"use client";

import { useState } from "react";
import { useForm, useWatch } from "react-hook-form";
import { zodResolver } from "@hookform/resolvers/zod";
import { NotebookTextIcon, Trash2Icon } from "lucide-react";
import { useLocale, useTranslations } from "next-intl";

import { FormField } from "@/components/shared/form-field";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";
import { ConfirmButton } from "@/features/academic/components/confirm-button";
import { LoadFailure } from "@/features/student-academic/components/student-academic-pages";
import {
  isNoteNotFound,
  isVersionConflict,
  studentToolErrorMessage,
} from "@/features/student-tools/labels";
import { useDeleteNote, useMyNote, useSaveNote } from "@/features/student-tools/queries";
import {
  createNoteSchema,
  NOTE_MAX_LENGTH,
  normalizeNote,
  type NoteForm,
  type StudentNote,
} from "@/features/student-tools/schemas";
import type { Locale } from "@/i18n/locales";
import { formatDate, formatNumber } from "@/lib/format";

/**
 * L9a: the signed-in Student's private note on a lesson: plain text (never rendered as Markdown or HTML), up to 5,000
 * characters, one per lesson. Saving sends the version last read; a change made meanwhile in another window is a
 * conflict, and a note deleted there is not found. Either way the Student loads the latest state WITHOUT losing their
 * unsaved text: it stays in the editor, with the latest saved text beside it, until they save it (replacing that
 * version, or creating the note again) or discard it. Nothing is overwritten or dropped silently. The API decides
 * everything; this panel validates like it (Zod mirrors the API's rules) only to answer sooner.
 */
export function LessonNotePanel({ itemId }: { itemId: string }) {
  const t = useTranslations("studentTools.notePanel");
  const note = useMyNote(itemId);
  // Kept here: a save changes the version, which starts the editor again (its key).
  const [saved, setSaved] = useState(false);
  // The Student's unsaved text, kept across a reload after a conflict or a deletion elsewhere.
  const [kept, setKept] = useState<string | null>(null);
  const [reloads, setReloads] = useState(0);

  return (
    <section
      aria-labelledby="lesson-note-heading"
      className="grid gap-3 rounded-xl border bg-card p-4"
      data-testid="lesson-note-panel"
    >
      <h2 id="lesson-note-heading" className="flex items-center gap-2 text-base font-semibold">
        <NotebookTextIcon aria-hidden="true" className="size-4" />
        {t("title")}
      </h2>
      <p className="text-xs text-muted-foreground">{t("privacy")}</p>
      {note.isError && note.data === undefined ? (
        <LoadFailure headingLevel="h3" error={note.error} onRetry={() => void note.refetch()} />
      ) : note.data === undefined ? (
        <LoadingSkeleton variant="list" count={1} label={t("loading")} />
      ) : (
        // Keyed by version and reload, so the form starts again from the saved text, or from the kept one.
        <NoteEditor
          key={`${note.data ? `v${note.data.version}` : "new"}-${reloads}`}
          itemId={itemId}
          note={note.data}
          kept={kept}
          saved={saved}
          onSaved={(value) => {
            setSaved(value);
            if (value) setKept(null);
          }}
          onReload={(draft) => {
            setKept(draft);
            setSaved(false);
            void note.refetch().then(() => setReloads((count) => count + 1));
          }}
          onDiscardKept={() => setKept(null)}
        />
      )}
    </section>
  );
}

function NoteEditor({
  itemId,
  note,
  kept,
  saved,
  onSaved,
  onReload,
  onDiscardKept,
}: {
  itemId: string;
  note: StudentNote | null;
  kept: string | null;
  saved: boolean;
  onSaved: (saved: boolean) => void;
  onReload: (draft: string) => void;
  onDiscardKept: () => void;
}) {
  const t = useTranslations("studentTools.notePanel");
  const tTools = useTranslations("studentTools");
  const tValidation = useTranslations("studentTools.validation");
  const tApi = useTranslations("common.apiErrors");
  const locale = useLocale() as Locale;
  const save = useSaveNote(itemId);
  const remove = useDeleteNote();
  const [error, setError] = useState<string>();
  // What the stale state offers: reload the newer version, or (deleted elsewhere) keep the text as a new note.
  const [stale, setStale] = useState<"conflict" | "deleted" | null>(null);
  const max = formatNumber(NOTE_MAX_LENGTH, locale);
  const form = useForm<NoteForm>({
    resolver: zodResolver(createNoteSchema((key, values) => tValidation(key, values), max)),
    defaultValues: { body: kept ?? note?.body ?? "" },
  });
  const body = useWatch({ control: form.control, name: "body" });
  const length = normalizeNote(body).length;
  const keptDiffers = kept !== null && kept !== (note?.body ?? "");

  const fail = (failure: unknown) => {
    setStale(isVersionConflict(failure) ? "conflict" : isNoteNotFound(failure) ? "deleted" : null);
    setError(studentToolErrorMessage(failure, tTools, (key) => tApi(key)));
  };

  const onSubmit = form.handleSubmit((values) => {
    setError(undefined);
    setStale(null);
    onSaved(false);
    void save
      .mutateAsync({ body: values.body, version: note?.version ?? null })
      .then(() => onSaved(true), fail);
  });

  return (
    <form noValidate className="grid gap-3" onSubmit={onSubmit} data-testid="note-editor">
      <FormField
        id={`note-${itemId}`}
        label={t("label")}
        description={t("counter", { used: formatNumber(length, locale), max })}
        error={form.formState.errors.body?.message}
      >
        {(control) => (
          <Textarea
            {...control}
            {...form.register("body", { onChange: () => onSaved(false) })}
            rows={5}
            dir="auto"
            placeholder={t("placeholder")}
          />
        )}
      </FormField>
      {note ? (
        <p className="text-xs text-muted-foreground" data-testid="note-updated">
          {t("updatedAt", { date: formatDate(note.updatedAt, locale, "short") })}
        </p>
      ) : null}
      {keptDiffers ? (
        <div
          role="status"
          className="grid gap-2 rounded-lg border border-dashed p-3 text-sm"
          data-testid="note-kept"
        >
          <p>{note ? t("keptConflict") : t("keptDeleted")}</p>
          {note ? (
            <div className="grid gap-1">
              <p className="text-xs font-medium text-muted-foreground">{t("latestLabel")}</p>
              <p
                className="rounded-md bg-muted p-2 break-words whitespace-pre-wrap"
                dir="auto"
                data-testid="note-latest"
              >
                {note.body}
              </p>
            </div>
          ) : null}
          <span>
            <Button
              type="button"
              size="sm"
              variant="outline"
              onClick={() => {
                form.reset({ body: note?.body ?? "" });
                onDiscardKept();
              }}
            >
              {t("discardKept")}
            </Button>
          </span>
        </div>
      ) : null}
      {error ? (
        <Alert variant="destructive" role="alert">
          <AlertDescription className="grid gap-2">
            <span>{error}</span>
            {stale ? (
              <span>
                <Button
                  type="button"
                  size="sm"
                  variant="outline"
                  onClick={() => onReload(form.getValues("body"))}
                >
                  {stale === "conflict" ? t("reload") : t("keepAsNew")}
                </Button>
              </span>
            ) : null}
          </AlertDescription>
        </Alert>
      ) : null}
      {saved ? (
        <p role="status" className="text-sm text-success" data-testid="note-saved">
          {t("saved")}
        </p>
      ) : null}
      <div className="flex flex-wrap gap-2">
        <Button type="submit" disabled={save.isPending}>
          {note ? t("save") : t("create")}
        </Button>
        {note ? (
          <ConfirmButton
            destructive
            icon={<Trash2Icon aria-hidden="true" className="size-4" />}
            label={t("delete")}
            title={t("deleteTitle")}
            description={t("deleteDescription")}
            confirmLabel={t("deleteConfirm")}
            disabled={remove.isPending}
            onConfirm={() => {
              setError(undefined);
              void remove.mutateAsync(itemId).catch(fail);
            }}
          />
        ) : null}
      </div>
    </form>
  );
}
