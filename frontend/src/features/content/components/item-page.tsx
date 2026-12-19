"use client";

import { useState } from "react";
import { useLocale, useTranslations } from "next-intl";

import { ErrorState } from "@/components/shared/error-state";
import { FormField } from "@/components/shared/form-field";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { PageHeader } from "@/components/shared/page-header";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { Textarea } from "@/components/ui/textarea";
import { ConfirmButton } from "@/features/academic/components/confirm-button";
import {
  type VersionOperation,
  WITHDRAWAL_CATEGORIES,
  type WithdrawalCategory,
} from "@/features/content/api";
import {
  ItemStatusBadge,
  LessonKindBadge,
  PreviewBadge,
  VersionStateBadge,
} from "@/features/content/components/badges";
import { CqQuestionEditor, CqQuestionView } from "@/features/content/components/cq-question-editor";
import { MarkdownPreview } from "@/features/content/components/markdown-preview";
import {
  DuplicateWarning,
  QuestionEditor,
  QuestionView,
} from "@/features/content/components/question-editor";
import { type ActionMessage, TextNoteEditor } from "@/features/content/components/text-note-editor";
import { VersionFiles } from "@/features/content/components/version-files";
import { VideoPanel } from "@/features/content/components/video-panel";
import { type ContentAbilities, contentErrorMessage } from "@/features/content/labels";
import {
  useArchiveItem,
  useContentItem,
  useContentVersion,
  useCreateVersion,
  useQuestionDuplicates,
  useRequestRevision,
  useRestore,
  useSaveCqQuestionDraft,
  useSaveDraft,
  useSaveQuestionDraft,
  useSaveVideoDraft,
  useSetPreview,
  useVersionOperation,
  useWithdraw,
} from "@/features/content/queries";
import {
  type ContentItemDetail,
  type ContentVersion,
  createDecisionTextSchema,
  DECISION_TEXT_MAX_LENGTH,
} from "@/features/content/schemas";
import { questionFormOf, type QuestionFormValues } from "@/features/content/question-form";
import { cqFormOf, type CqFormValues } from "@/features/content/cq-question-form";
import type { Locale } from "@/i18n/locales";
import { formatDate } from "@/lib/format";
import { isApiError } from "@/lib/api/errors";

/**
 * Admin › Learning content › one TextNote (C0): its versions (newest first, only those the caller may
 * see), their texts rendered by the safe Markdown renderer (the open and the Published version at once, any
 * other version's text on demand), their review decisions, and the actions the
 * caller is offered. The offers follow the API's rules (author-only actions for the author; reviewing,
 * approving and restoring only for someone who is not the author — SuperAdmin included), but the API
 * decides every request and explains every refusal.
 */
export function ContentItemPage({
  itemId,
  abilities,
  languages,
  defaultLanguage,
}: {
  itemId: string;
  abilities: ContentAbilities;
  languages: readonly string[];
  defaultLanguage: string;
}) {
  const t = useTranslations("content");
  const tApi = useTranslations("common.apiErrors");
  const item = useContentItem(itemId);
  const archive = useArchiveItem();
  const preview = useSetPreview();
  const [message, setMessage] = useState<ActionMessage>();
  // OB-41 duplicate warnings are MCQ-only (L6-D11); CQs, like MCQs, are never free previews.
  const isQuestion = item.data?.item.contentType === "McqQuestion";
  const isCq = item.data?.item.contentType === "CqQuestion";
  // L3.1: a video lesson is never a free preview (no Student playback yet) and has no Student view.
  const isVideo = item.data?.item.contentType === "Video";
  const duplicates = useQuestionDuplicates(itemId, isQuestion);

  if (item.isError && !item.data) {
    const notFound = isApiError(item.error) && item.error.status === 404;
    return (
      <ErrorState
        headingLevel="h1"
        title={notFound ? t("view.notFoundTitle") : t("view.loadErrorTitle")}
        message={contentErrorMessage(item.error, t, (key) => tApi(key))}
        onRetry={notFound ? undefined : () => void item.refetch()}
      />
    );
  }
  if (!item.data) return <LoadingSkeleton variant="page" label={t("view.loading")} />;

  const detail = item.data;
  const summary = detail.item;
  const archived = summary.status === "Archived";
  const hasOpen = detail.versions.some(
    (version) => version.state === "Draft" || version.state === "Submitted",
  );
  const report = (next: ActionMessage) => setMessage(next);
  const fail = (error: unknown) =>
    setMessage({ tone: "error", text: contentErrorMessage(error, t, (key) => tApi(key)) });

  return (
    <div className="grid gap-6">
      <PageHeader
        title={
          <span lang={summary.titleLanguage ?? undefined}>
            {summary.title ?? t("list.untitled")}
          </span>
        }
        description={t(
          isQuestion
            ? "item.questionDescription"
            : isCq
              ? "item.cqDescription"
              : isVideo
                ? "item.videoDescription"
                : "item.description",
          {
            kind: t(`anchorKinds.${summary.anchorKind}`),
          },
        )}
      />
      {isQuestion && duplicates.data ? <DuplicateWarning duplicates={duplicates.data} /> : null}
      <div
        className="flex flex-wrap items-center gap-2"
        role="group"
        aria-label={t("item.stateLabel")}
      >
        {summary.kind ? <LessonKindBadge kind={summary.kind} /> : null}
        <ItemStatusBadge status={summary.status} published={Boolean(summary.publishedVersionId)} />
        {summary.isPreview ? <PreviewBadge /> : null}
      </div>
      {message ? (
        <Alert
          variant={message.tone === "success" ? "success" : "destructive"}
          role={message.tone === "success" ? "status" : "alert"}
        >
          <AlertDescription>{message.text}</AlertDescription>
        </Alert>
      ) : null}
      {abilities.canWithdraw && !archived ? (
        <section
          aria-labelledby="item-actions-heading"
          className="grid gap-2 rounded-xl border bg-card p-4"
        >
          <h2 id="item-actions-heading" className="text-lg font-semibold">
            {t("item.actionsTitle")}
          </h2>
          <p className="text-sm text-muted-foreground">{t("item.archiveHelp")}</p>
          <div>
            <ConfirmButton
              label={t("actions.archiveItem")}
              title={t("confirm.archiveItemTitle")}
              description={t("confirm.archiveItemDescription")}
              confirmLabel={t("actions.archiveItem")}
              destructive
              disabled={archive.isPending}
              onConfirm={() =>
                void archive
                  .mutateAsync({ itemId, version: summary.version })
                  .then(() => report({ tone: "success", text: t("done.archiveItem") }), fail)
              }
            />
          </div>
        </section>
      ) : null}
      {abilities.canPreview && !archived && !isQuestion && !isCq && !isVideo ? (
        <section
          aria-labelledby="item-preview-heading"
          className="grid gap-2 rounded-xl border bg-card p-4"
        >
          <h2 id="item-preview-heading" className="text-lg font-semibold">
            {t("preview.title")}
          </h2>
          <p className="text-sm text-muted-foreground">
            {summary.isPreview
              ? t("preview.isPreview")
              : summary.publishedVersionId
                ? t("preview.help")
                : t("preview.needsPublished")}
          </p>
          <div>
            <Button
              type="button"
              variant="outline"
              disabled={preview.isPending || (!summary.isPreview && !summary.publishedVersionId)}
              onClick={() =>
                void preview
                  .mutateAsync({
                    itemId,
                    preview: !summary.isPreview,
                    version: summary.version,
                  })
                  .then(
                    () =>
                      report({
                        tone: "success",
                        text: t(summary.isPreview ? "done.previewCleared" : "done.previewSet"),
                      }),
                    fail,
                  )
              }
            >
              {summary.isPreview ? t("actions.clearPreview") : t("actions.setPreview")}
            </Button>
          </div>
        </section>
      ) : null}
      {!isQuestion && !isCq && !isVideo ? (
        <StudentView detail={detail} defaultLanguage={defaultLanguage} />
      ) : null}
      <section aria-labelledby="versions-heading" className="grid gap-4">
        <h2 id="versions-heading" className="text-lg font-semibold">
          {t("item.versionsHeading")}
        </h2>
        <ol className="grid gap-4">
          {detail.versions.map((version) => (
            <li key={version.id}>
              <VersionCard
                detail={detail}
                version={version}
                abilities={abilities}
                languages={languages}
                defaultLanguage={defaultLanguage}
                canStartVersion={abilities.canAuthor && !archived && !hasOpen}
                onDone={report}
                onError={fail}
              />
            </li>
          ))}
        </ol>
      </section>
    </div>
  );
}

function VersionCard({
  detail,
  version,
  abilities,
  languages,
  defaultLanguage,
  canStartVersion,
  onDone,
  onError,
}: {
  detail: ContentItemDetail;
  version: ContentVersion;
  abilities: ContentAbilities;
  languages: readonly string[];
  defaultLanguage: string;
  canStartVersion: boolean;
  onDone: (message: ActionMessage) => void;
  onError: (error: unknown) => void;
}) {
  const t = useTranslations("content");
  const locale = useLocale() as Locale;
  // The editing session (C0 Defect A): the token and the text as they were when Edit was clicked. Saves always send
  // this token, so a background refetch that brings a newer token can never turn an edit of older text into an
  // accepted save; after a 409 the session stays as it was (every retry is refused too) until the user cancels and
  // reopens the editor on the latest data. Only a Draft can have an editor; a version that left Draft has none.
  const [session, setSession] = useState<EditingSession>();
  const contentType = detail.item.contentType;
  const isQuestion = contentType === "McqQuestion";
  const isCq = contentType === "CqQuestion";
  const isVideo = contentType === "Video";
  const ordered = [
    defaultLanguage,
    ...languages.filter((language) => language !== defaultLanguage),
  ];
  const editing = version.state === "Draft" ? session : undefined;
  // An editor was open, but the version left Draft elsewhere (submitted or archived in another tab or by a refetch):
  // the editor is closed and its unsaved text is gone, so say so instead of closing it silently (C0 Defect A, L3).
  // Saving would have been refused anyway (`not_editable`); nothing was lost on the server.
  const leftDraft = session !== undefined && version.state !== "Draft";
  const [form, setForm] = useState<"revision" | "withdraw" | "restore">();
  const operation = useVersionOperation();
  const save = useSaveDraft();
  const saveQuestion = useSaveQuestionDraft();
  const saveCq = useSaveCqQuestionDraft();
  const saveVideo = useSaveVideoDraft();
  const createVersion = useCreateVersion();
  const revision = useRequestRevision();
  const withdraw = useWithdraw();
  const restore = useRestore();
  const itemId = detail.item.id;
  const mine = version.authorId === abilities.userId;
  const state = version.state;
  const busy =
    operation.isPending ||
    save.isPending ||
    saveQuestion.isPending ||
    saveCq.isPending ||
    saveVideo.isPending ||
    createVersion.isPending ||
    revision.isPending ||
    withdraw.isPending ||
    restore.isPending;
  const nothingPublished = !detail.item.publishedVersionId;
  // The API's restore rule (RestoreAsync): the item is not archived, nothing is published, the version is Superseded,
  // and the reviewer is not its author. Offered only when all hold; the API still decides every request.
  const canRestore =
    state === "Superseded" &&
    !mine &&
    abilities.canReview &&
    nothingPublished &&
    detail.item.status !== "Archived";

  const run = (name: VersionOperation, done: string) =>
    void operation
      .mutateAsync({ itemId, versionId: version.id, operation: name, version: version.version })
      .then(() => onDone({ tone: "success", text: t(`done.${done}`) }), onError);

  const headingId = `version-${version.id}-heading`;
  return (
    <article
      aria-labelledby={headingId}
      className="grid gap-4 rounded-xl border bg-card p-4 sm:p-6"
    >
      <header className="flex flex-wrap items-center gap-2">
        <h3 id={headingId} className="font-semibold">
          {t("version.title", { number: version.number })}
        </h3>
        <VersionStateBadge state={state} />
        {mine ? <span className="text-xs text-muted-foreground">{t("version.yours")}</span> : null}
      </header>
      <dl className="grid gap-1 text-sm sm:grid-cols-2">
        <Meta
          label={t("version.createdAt")}
          value={formatDate(version.createdAt, locale, "long")}
        />
        {version.submittedAt ? (
          <Meta
            label={t("version.submittedAt")}
            value={formatDate(version.submittedAt, locale, "long")}
          />
        ) : null}
        {version.publishedAt ? (
          <Meta
            label={t("version.publishedAt")}
            value={formatDate(version.publishedAt, locale, "long")}
          />
        ) : null}
        {version.withdrawnAt ? (
          <Meta
            label={t("version.withdrawnAt")}
            value={formatDate(version.withdrawnAt, locale, "long")}
          />
        ) : null}
        {version.withdrawalCategory ? (
          <Meta
            label={t("version.withdrawalCategory")}
            value={t(`categories.${version.withdrawalCategory}`)}
          />
        ) : null}
        {version.kind ? (
          <Meta label={t("version.kind")} value={t(`kinds.${version.kind}`)} />
        ) : null}
        {version.requiredLanguageCode ? (
          <Meta
            label={t("version.requiredLanguage")}
            value={t(`languages.${version.requiredLanguageCode}`)}
          />
        ) : null}
      </dl>
      {version.withdrawalReason ? (
        <p className="text-sm">
          <span className="font-medium">{t("version.withdrawalReason")}: </span>
          <span>{version.withdrawalReason}</span>
        </p>
      ) : null}

      {leftDraft ? (
        <Alert variant="warning" role="status">
          <AlertDescription className="grid gap-2">
            <span>{t("editor.leftDraft")}</span>
            <span>
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => setSession(undefined)}
                className="focus-visible:ring-ring"
              >
                {t("actions.dismiss")}
              </Button>
            </span>
          </AlertDescription>
        </Alert>
      ) : null}

      {editing && isQuestion ? (
        <QuestionEditor
          idPrefix={`edit-${version.id}`}
          languages={languages}
          defaultLanguage={defaultLanguage}
          initial={editing.question ?? questionFormOf(version, ordered)}
          submitLabel={t("actions.saveDraft")}
          busy={busy}
          onCancel={() => setSession(undefined)}
          onSubmit={async (input) => {
            try {
              await saveQuestion.mutateAsync({
                ...input,
                itemId,
                versionId: version.id,
                version: editing.token,
              });
              setSession(undefined);
              onDone({ tone: "success", text: t("done.saveDraft") });
            } catch (error) {
              if (isApiError(error) && error.code === VERSION_CONFLICT) {
                onDone({ tone: "error", text: t("editor.conflict") });
              } else {
                onError(error);
              }
            }
          }}
        />
      ) : editing && isCq ? (
        <CqQuestionEditor
          idPrefix={`edit-${version.id}`}
          languages={languages}
          defaultLanguage={defaultLanguage}
          initial={editing.cq ?? cqFormOf(version, ordered)}
          submitLabel={t("actions.saveDraft")}
          busy={busy}
          onCancel={() => setSession(undefined)}
          onSubmit={async (input) => {
            try {
              await saveCq.mutateAsync({
                ...input,
                itemId,
                versionId: version.id,
                version: editing.token,
              });
              setSession(undefined);
              onDone({ tone: "success", text: t("done.saveDraft") });
            } catch (error) {
              if (isApiError(error) && error.code === VERSION_CONFLICT) {
                onDone({ tone: "error", text: t("editor.conflict") });
              } else {
                onError(error);
              }
            }
          }}
        />
      ) : editing && isVideo ? (
        <TextNoteEditor
          idPrefix={`edit-${version.id}`}
          variant="video"
          languages={languages}
          defaultLanguage={defaultLanguage}
          initial={editing.translations}
          submitLabel={t("actions.saveDraft")}
          busy={busy}
          onCancel={() => setSession(undefined)}
          onSubmit={async (translations) => {
            try {
              await saveVideo.mutateAsync({
                itemId,
                versionId: version.id,
                version: editing.token,
                translations,
              });
              setSession(undefined);
              onDone({ tone: "success", text: t("done.saveDraft") });
            } catch (error) {
              if (isApiError(error) && error.code === VERSION_CONFLICT) {
                onDone({ tone: "error", text: t("editor.conflict") });
              } else {
                onError(error);
              }
            }
          }}
        />
      ) : editing ? (
        <TextNoteEditor
          idPrefix={`edit-${version.id}`}
          languages={languages}
          defaultLanguage={defaultLanguage}
          initial={editing.translations}
          initialKind={editing.kind ?? undefined}
          submitLabel={t("actions.saveDraft")}
          busy={busy}
          onCancel={() => setSession(undefined)}
          onSubmit={async (translations, kind) => {
            try {
              await save.mutateAsync({
                itemId,
                versionId: version.id,
                version: editing.token,
                translations,
                // Only a change of kind is sent; an unchanged kind keeps the body as it was before L2.1.
                kind: kind !== editing.kind ? kind : undefined,
              });
              setSession(undefined);
              onDone({ tone: "success", text: t("done.saveDraft") });
            } catch (error) {
              if (isApiError(error) && error.code === VERSION_CONFLICT) {
                onDone({ tone: "error", text: t("editor.conflict") });
              } else {
                onError(error);
              }
            }
          }}
        />
      ) : (
        <VersionText
          itemId={itemId}
          version={version}
          contentType={contentType}
          defaultLanguage={defaultLanguage}
        />
      )}

      {version.decisions.length > 0 ? (
        <section aria-label={t("version.decisions")} className="grid gap-2">
          <p className="text-sm font-medium">{t("version.decisions")}</p>
          <ul className="grid gap-1 text-sm">
            {version.decisions.map((decision) => (
              <li key={decision.id}>
                <span className="font-medium">{t(`decisions.${decision.kind}`)}</span>
                {" · "}
                <span className="text-muted-foreground">
                  {formatDate(decision.createdAt, locale, "long")}
                </span>
                {decision.text ? <p className="whitespace-pre-wrap">{decision.text}</p> : null}
              </li>
            ))}
          </ul>
        </section>
      ) : null}

      {isVideo ? (
        <VideoPanel
          itemId={itemId}
          version={version}
          canManage={state === "Draft" && mine && abilities.canAuthor}
          onDone={onDone}
          onError={onError}
        />
      ) : null}

      {contentType !== "TextNote" ? null : (
        <VersionFiles
          itemId={itemId}
          version={version}
          canManage={state === "Draft" && mine && abilities.canAuthor}
          onDone={onDone}
          onError={onError}
        />
      )}

      {!editing ? (
        <div className="flex flex-wrap gap-2" role="group" aria-label={t("version.actions")}>
          {state === "Draft" && mine && abilities.canAuthor ? (
            <>
              <Button
                type="button"
                variant="outline"
                disabled={busy}
                onClick={() =>
                  // A Draft always carries its text (the item response includes the open version's text).
                  setSession({
                    token: version.version,
                    translations: version.translations ?? [],
                    kind: version.kind,
                    question: isQuestion ? questionFormOf(version, ordered) : undefined,
                    cq: isCq ? cqFormOf(version, ordered) : undefined,
                  })
                }
                className="focus-visible:ring-ring"
              >
                {t("actions.edit")}
              </Button>
              <Button
                type="button"
                disabled={busy}
                onClick={() => run("submit", "submit")}
                className="focus-visible:ring-ring"
              >
                {t("actions.submit")}
              </Button>
            </>
          ) : null}
          {state === "Submitted" && mine && abilities.canAuthor ? (
            <ConfirmButton
              label={t("actions.retract")}
              title={t("confirm.retractTitle")}
              description={t("confirm.retractDescription")}
              confirmLabel={t("actions.retract")}
              disabled={busy}
              onConfirm={() => run("retract", "retract")}
            />
          ) : null}
          {state === "Submitted" && !mine && abilities.canReview ? (
            <>
              <ConfirmButton
                label={t("actions.approveAndPublish")}
                title={t("confirm.publishTitle")}
                description={t("confirm.publishDescription")}
                confirmLabel={t("actions.approveAndPublish")}
                disabled={busy}
                onConfirm={() => run("approve-and-publish", "publish")}
              />
              <Button
                type="button"
                variant="outline"
                disabled={busy}
                onClick={() => setForm("revision")}
                className="focus-visible:ring-ring"
              >
                {t("actions.requestRevision")}
              </Button>
            </>
          ) : null}
          {state === "Submitted" && mine && abilities.canReview ? (
            <p className="text-sm text-muted-foreground">{t("version.ownSubmission")}</p>
          ) : null}
          {state === "Published" && abilities.canWithdraw ? (
            <Button
              type="button"
              variant="destructive"
              disabled={busy}
              onClick={() => setForm("withdraw")}
              className="focus-visible:ring-ring"
            >
              {t("actions.withdraw")}
            </Button>
          ) : null}
          {canRestore ? (
            <Button
              type="button"
              variant="outline"
              disabled={busy}
              onClick={() => setForm("restore")}
              className="focus-visible:ring-ring"
            >
              {t("actions.restore")}
            </Button>
          ) : null}
          {(state === "Draft" || state === "Retracted") && mine && abilities.canAuthor ? (
            <ConfirmButton
              label={t("actions.archiveVersion")}
              title={t("confirm.archiveVersionTitle")}
              description={t("confirm.archiveVersionDescription")}
              confirmLabel={t("actions.archiveVersion")}
              disabled={busy}
              onConfirm={() => run("archive", "archiveVersion")}
            />
          ) : null}
          {canStartVersion ? (
            <Button
              type="button"
              variant="outline"
              disabled={busy}
              className="focus-visible:ring-ring"
              onClick={() =>
                void createVersion
                  .mutateAsync({
                    itemId,
                    sourceVersionId: version.id,
                    version: detail.item.version,
                  })
                  .then(() => onDone({ tone: "success", text: t("done.newVersion") }), onError)
              }
            >
              {t("actions.newVersionFrom", { number: version.number })}
            </Button>
          ) : null}
        </div>
      ) : null}

      {form === "revision" ? (
        <DecisionForm
          id={`revision-${version.id}`}
          label={t("forms.revisionComment")}
          submitLabel={t("actions.requestRevision")}
          busy={busy}
          onCancel={() => setForm(undefined)}
          onSubmit={(comment) =>
            revision
              .mutateAsync({ itemId, versionId: version.id, version: version.version, comment })
              .then(() => {
                setForm(undefined);
                onDone({ tone: "success", text: t("done.requestRevision") });
              }, onError)
          }
        />
      ) : null}
      {form === "restore" && canRestore ? (
        <DecisionForm
          id={`restore-${version.id}`}
          label={t("forms.restoreReason")}
          submitLabel={t("actions.restore")}
          busy={busy}
          onCancel={() => setForm(undefined)}
          onSubmit={(reason) =>
            restore
              .mutateAsync({ itemId, versionId: version.id, version: version.version, reason })
              .then(() => {
                setForm(undefined);
                onDone({ tone: "success", text: t("done.restore") });
              }, onError)
          }
        />
      ) : null}
      {form === "withdraw" ? (
        <WithdrawForm
          id={`withdraw-${version.id}`}
          busy={busy}
          onCancel={() => setForm(undefined)}
          onSubmit={(category, reason) =>
            withdraw
              .mutateAsync({
                itemId,
                versionId: version.id,
                version: version.version,
                category,
                reason,
              })
              .then(() => {
                setForm(undefined);
                onDone({ tone: "success", text: t("done.withdraw") });
              }, onError)
          }
        />
      ) : null}
    </article>
  );
}

/** What an open editor works on: the version token and the text as they were when editing began. */
type EditingSession = {
  token: string;
  translations: Translations;
  kind?: ContentVersion["kind"];
  question?: QuestionFormValues;
  cq?: CqFormValues;
};

type Translations = NonNullable<ContentVersion["translations"]>;

/**
 * A version's text. The item response carries the text of the open (Draft, Submitted) and the Published version, so
 * those show at once; any other version's text is read on demand (C0 read path), with its own loading, error and
 * empty states. Its key sits under the item's, so the reload after every write refreshes it too.
 */
function VersionText({
  itemId,
  version,
  contentType,
  defaultLanguage,
}: {
  itemId: string;
  version: ContentVersion;
  contentType: ContentItemDetail["item"]["contentType"];
  defaultLanguage: string;
}) {
  const t = useTranslations("content");
  const [open, setOpen] = useState(false);
  const loaded = useContentVersion(itemId, version.id, open && version.translations === null);
  if (version.translations)
    return contentType === "McqQuestion" ? (
      <QuestionView version={version} />
    ) : contentType === "CqQuestion" ? (
      <CqQuestionView version={version} defaultLanguage={defaultLanguage} />
    ) : (
      <TranslationList translations={version.translations} />
    );

  return (
    <div className="grid gap-2">
      <div>
        <Button
          type="button"
          variant="outline"
          size="sm"
          aria-expanded={open}
          onClick={() => setOpen((value) => !value)}
          className="focus-visible:ring-ring"
        >
          {open ? t("version.hideText") : t("version.showText")}
        </Button>
      </div>
      {!open ? null : loaded.isError && !loaded.data ? (
        <Alert variant="destructive" role="alert">
          <AlertDescription className="grid gap-2">
            <span>{t("version.textError")}</span>
            <span>
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => void loaded.refetch()}
                className="focus-visible:ring-ring"
              >
                {t("version.textRetry")}
              </Button>
            </span>
          </AlertDescription>
        </Alert>
      ) : !loaded.data ? (
        <p aria-live="polite" className="text-sm text-muted-foreground">
          {t("version.textLoading")}
        </p>
      ) : contentType === "McqQuestion" ? (
        <QuestionView version={loaded.data} />
      ) : contentType === "CqQuestion" ? (
        <CqQuestionView version={loaded.data} />
      ) : (
        <TranslationList translations={loaded.data.translations ?? []} />
      )}
    </div>
  );
}

/**
 * L2.1: the published lesson as a Student with approved class access reads it: its kind, its text in the platform
 * default language (or the first language it has), and the names of its files, which only subscribers can open (a free
 * preview never opens files, OB-7). Shown on demand; nothing here is sent anywhere.
 */
function StudentView({
  detail,
  defaultLanguage,
}: {
  detail: ContentItemDetail;
  defaultLanguage: string;
}) {
  const t = useTranslations("content");
  const [open, setOpen] = useState(false);
  const published = detail.versions.find(
    (version) => version.id === detail.item.publishedVersionId,
  );
  const translations = published?.translations ?? [];
  const translation =
    translations.find((entry) => entry.languageCode === defaultLanguage) ?? translations[0];

  return (
    <section
      aria-labelledby="student-view-heading"
      className="grid gap-3 rounded-xl border bg-card p-4"
    >
      <h2 id="student-view-heading" className="text-lg font-semibold">
        {t("studentView.title")}
      </h2>
      <p className="text-sm text-muted-foreground">{t("studentView.help")}</p>
      <div>
        <Button
          type="button"
          variant="outline"
          size="sm"
          aria-expanded={open}
          aria-controls="student-view-body"
          onClick={() => setOpen((value) => !value)}
          className="focus-visible:ring-ring"
        >
          {open ? t("studentView.hide") : t("studentView.show")}
        </Button>
      </div>
      {!open ? null : (
        <div id="student-view-body" className="grid gap-3 rounded-lg border bg-background p-4">
          {!published || !translation ? (
            <p className="text-sm text-muted-foreground">{t("studentView.nothing")}</p>
          ) : (
            <>
              {published.kind ? (
                <div>
                  <LessonKindBadge kind={published.kind} />
                </div>
              ) : null}
              <h3 lang={translation.languageCode} className="text-xl font-semibold">
                {translation.title}
              </h3>
              <MarkdownPreview markdown={translation.body} lang={translation.languageCode} />
              {published.assets.length > 0 ? (
                <div className="grid gap-1">
                  <p className="text-sm font-medium">{t("studentView.files")}</p>
                  <ul className="list-disc ps-5 text-sm">
                    {published.assets.map((asset) => (
                      <li key={asset.id}>{asset.fileName}</li>
                    ))}
                  </ul>
                </div>
              ) : null}
            </>
          )}
        </div>
      )}
    </section>
  );
}

function TranslationList({ translations }: { translations: Translations }) {
  const t = useTranslations("content");
  if (translations.length === 0) {
    return <p className="text-sm text-muted-foreground">{t("version.noText")}</p>;
  }

  return (
    <div className="grid gap-4">
      {translations.map((translation) => (
        <section
          key={translation.languageCode}
          aria-label={t(`languages.${translation.languageCode}`)}
          className="grid gap-2 rounded-lg border p-3"
        >
          <p className="text-xs text-muted-foreground">
            {t(`languages.${translation.languageCode}`)}
          </p>
          <h4 lang={translation.languageCode} className="font-semibold">
            {translation.title}
          </h4>
          <MarkdownPreview markdown={translation.body} lang={translation.languageCode} />
        </section>
      ))}
    </div>
  );
}

const VERSION_CONFLICT = "content.version.version_conflict";

function Meta({ label, value }: { label: string; value: string }) {
  return (
    <div className="flex gap-1">
      <dt className="text-muted-foreground">{label}:</dt>
      <dd>{value}</dd>
    </div>
  );
}

/** A required text (revision comment, restore reason), validated like the API (1–2,000 characters). */
function DecisionForm({
  id,
  label,
  submitLabel,
  busy,
  onSubmit,
  onCancel,
}: {
  id: string;
  label: string;
  submitLabel: string;
  busy: boolean;
  onSubmit: (text: string) => Promise<void>;
  onCancel: () => void;
}) {
  const t = useTranslations("content");
  const tValidation = useTranslations("content.validation");
  const [text, setText] = useState("");
  const [error, setError] = useState<string>();
  return (
    <form
      noValidate
      className="grid gap-3 rounded-lg border p-4"
      onSubmit={(event) => {
        event.preventDefault();
        const parsed = createDecisionTextSchema((key) => tValidation(key)).safeParse(text);
        if (!parsed.success) {
          setError(parsed.error.issues[0]?.message);
          return;
        }
        setError(undefined);
        void onSubmit(parsed.data);
      }}
    >
      <FormField id={id} label={label} required error={error}>
        {(control) => (
          <Textarea
            {...control}
            rows={4}
            maxLength={DECISION_TEXT_MAX_LENGTH}
            value={text}
            onChange={(event) => setText(event.target.value)}
          />
        )}
      </FormField>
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
          {t("actions.cancel")}
        </Button>
      </div>
    </form>
  );
}

/** Emergency withdrawal: a category and a reason are both required (OB-40). */
function WithdrawForm({
  id,
  busy,
  onSubmit,
  onCancel,
}: {
  id: string;
  busy: boolean;
  onSubmit: (category: WithdrawalCategory, reason: string) => Promise<void>;
  onCancel: () => void;
}) {
  const t = useTranslations("content");
  const tValidation = useTranslations("content.validation");
  const [category, setCategory] = useState<WithdrawalCategory | "">("");
  const [reason, setReason] = useState("");
  const [errors, setErrors] = useState<{ category?: string; reason?: string }>({});
  return (
    <form
      noValidate
      className="grid gap-3 rounded-lg border border-destructive/40 p-4"
      onSubmit={(event) => {
        event.preventDefault();
        const parsed = createDecisionTextSchema((key) => tValidation(key)).safeParse(reason);
        const next = {
          category: category ? undefined : tValidation("categoryRequired"),
          reason: parsed.success ? undefined : parsed.error.issues[0]?.message,
        };
        setErrors(next);
        if (!category || !parsed.success) return;
        void onSubmit(category, parsed.data);
      }}
    >
      <p className="text-sm text-muted-foreground">{t("forms.withdrawHelp")}</p>
      <FormField
        id={`${id}-category`}
        label={t("forms.withdrawCategory")}
        required
        error={errors.category}
      >
        {(control) => (
          <select
            {...control}
            value={category}
            onChange={(event) => setCategory(event.target.value as WithdrawalCategory | "")}
            className="h-9 rounded-md border bg-background px-3 text-sm focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
          >
            <option value="">{t("forms.chooseCategory")}</option>
            {WITHDRAWAL_CATEGORIES.map((value) => (
              <option key={value} value={value}>
                {t(`categories.${value}`)}
              </option>
            ))}
          </select>
        )}
      </FormField>
      <FormField
        id={`${id}-reason`}
        label={t("forms.withdrawReason")}
        required
        error={errors.reason}
      >
        {(control) => (
          <Textarea
            {...control}
            rows={4}
            maxLength={DECISION_TEXT_MAX_LENGTH}
            value={reason}
            onChange={(event) => setReason(event.target.value)}
          />
        )}
      </FormField>
      <div className="flex flex-wrap gap-2">
        <Button
          type="submit"
          variant="destructive"
          disabled={busy}
          className="focus-visible:ring-ring"
        >
          {t("actions.withdraw")}
        </Button>
        <Button
          type="button"
          variant="outline"
          disabled={busy}
          onClick={onCancel}
          className="focus-visible:ring-ring"
        >
          {t("actions.cancel")}
        </Button>
      </div>
    </form>
  );
}
