"use client";

import { useRouter } from "next/navigation";
import { useLocale, useTranslations } from "next-intl";

import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { PageHeader } from "@/components/shared/page-header";
import { CHILD_KIND, type NodeKind } from "@/features/academic/api";
import {
  CompletenessBadges,
  StatusBadge,
  VisibilityBadge,
} from "@/features/academic/components/badges";
import { LifecycleActions } from "@/features/academic/components/lifecycle-actions";
import { NodeList } from "@/features/academic/components/node-list";
import { SubjectSettingsForm } from "@/features/academic/components/subject-settings-form";
import { TranslationEditor } from "@/features/academic/components/translation-editor";
import { AcademicTrail } from "@/features/academic/components/trail";
import { academicErrorMessage, classHref, nodeHref } from "@/features/academic/labels";
import { useClasses, useNode } from "@/features/academic/queries";
import type { Locale } from "@/i18n/locales";
import { localizeHref } from "@/i18n/paths";
import { formatDate } from "@/lib/format";
import { isApiError } from "@/lib/api/errors";
import { ContentEntry } from "@/features/content/components/content-entry";

/**
 * Admin › Academic structure › one subject, chapter, topic or subtopic (L1.3). The route has already
 * checked `academic.manage` on the server; the API checks every request (and the class scope: an item
 * outside it is answered like a missing one). Shows the item's location (`ancestors`), status,
 * visibility and translation completeness, its lifecycle actions, its translations, a subject's code
 * and groups, and its children.
 */
export function NodePage({
  kind,
  id,
  canPublish,
  canSeeContent = false,
}: {
  kind: NodeKind;
  id: string;
  canPublish: boolean;
  /** Any content permission (C0): shows the way to this item's learning content. */
  canSeeContent?: boolean;
}) {
  const t = useTranslations("academic");
  const tKinds = useTranslations("academic.kinds");
  const tApi = useTranslations("common.apiErrors");
  const locale = useLocale() as Locale;
  const router = useRouter();
  const node = useNode(kind, id);
  const classes = useClasses();

  if (node.isError && !node.data) {
    const notFound = isApiError(node.error) && node.error.status === 404;
    return (
      <ErrorState
        headingLevel="h1"
        title={
          notFound ? t("states.notFoundTitle", { kind: tKinds(kind) }) : t("states.loadErrorTitle")
        }
        message={academicErrorMessage(node.error, t, (key) => tApi(key))}
        onRetry={notFound ? undefined : () => void node.refetch()}
      />
    );
  }
  if (!node.data) return <LoadingSkeleton variant="page" label={t("states.loading")} />;

  const detail = node.data;
  const item = detail.node;
  const schoolClass = classes.data?.items.find((candidate) => candidate.id === item.classId);
  const child = CHILD_KIND[kind];
  const parent = detail.ancestors.at(-1);
  const title = item.name ?? t("list.untitled");

  return (
    <div className="grid gap-6">
      <AcademicTrail
        schoolClass={schoolClass}
        ancestors={detail.ancestors}
        current={{ label: title, kind: tKinds(kind) }}
      />
      <PageHeader
        title={title}
        description={
          <span className="grid gap-1">
            <span>
              {tKinds(kind)}
              {item.code ? (
                <>
                  {" "}
                  ·{" "}
                  <code translate="no" lang="en" className="font-mono">
                    {item.code}
                  </code>
                </>
              ) : null}
            </span>
            {item.isNameFallback && item.nameLanguage ? (
              <span>{t("list.shownIn", { language: t(`languages.${item.nameLanguage}`) })}</span>
            ) : null}
          </span>
        }
      />
      <div className="flex flex-wrap gap-2" aria-label={t("node.stateLabel")} role="group">
        <StatusBadge status={item.status} />
        <VisibilityBadge visibility={item.visibility} />
        <CompletenessBadges node={item} />
      </div>
      <dl className="grid gap-2 text-sm sm:grid-cols-2">
        <div>
          <dt className="text-muted-foreground">{t("node.visibilityHelpTitle")}</dt>
          <dd>{t(`visibility.${item.visibility}Help`)}</dd>
        </div>
        <div>
          <dt className="text-muted-foreground">{t("node.firstPublishedAt")}</dt>
          <dd>
            {detail.firstPublishedAt
              ? formatDate(detail.firstPublishedAt, locale, "long")
              : t("node.never")}
          </dd>
        </div>
      </dl>
      <LifecycleActions
        detail={detail}
        canPublish={canPublish}
        onDeleted={() =>
          router.push(
            localizeHref(
              parent ? nodeHref(parent.kind as NodeKind, parent.id) : classHref(item.classId),
              locale,
            ),
          )
        }
      />
      {kind === "Subject" ? (
        <SubjectSettingsForm
          detail={detail}
          groupSupport={
            // Unknown until the subject's class has loaded (review M1): never "no groups" by default.
            schoolClass
              ? schoolClass.supportsGroups
              : classes.isError || classes.data
                ? "error"
                : "loading"
          }
          onRetryClass={() => void classes.refetch()}
        />
      ) : null}
      <TranslationEditor detail={detail} />
      {canSeeContent && item.status !== "Archived" ? (
        <ContentEntry anchorKind={kind} anchorId={item.id} />
      ) : null}
      {child ? (
        <NodeList
          parent={{
            type: "node",
            kind,
            id: item.id,
            status: item.status as "Draft" | "Published" | "Archived",
          }}
          heading={t(`kindsPlural.${child}`)}
        />
      ) : null}
    </div>
  );
}
