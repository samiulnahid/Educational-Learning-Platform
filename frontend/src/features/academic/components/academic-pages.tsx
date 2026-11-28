"use client";

import { GraduationCapIcon } from "lucide-react";
import { useTranslations } from "next-intl";

import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { PageHeader } from "@/components/shared/page-header";
import { Badge } from "@/components/ui/badge";
import type { ClassSummary, EditionResponse } from "@/features/academic/api";
import { NodeList } from "@/features/academic/components/node-list";
import { AcademicTrail } from "@/features/academic/components/trail";
import { academicErrorMessage, classHref, classLabelKey } from "@/features/academic/labels";
import { useClasses, useEditions } from "@/features/academic/queries";
import { Link } from "@/i18n/link";
import { ContentEntry } from "@/features/content/components/content-entry";

/**
 * Admin › Academic structure (L1.3): the curriculum edition (NCTB Bangla Version only; the initial
 * edition is provisional, decision B1) and the fixed Classes 5–12 with their subjects by status. The
 * route has already checked `academic.manage`; the API checks every request and limits the classes
 * to the caller's class scope.
 */
export function AcademicOverviewPage() {
  const t = useTranslations("academic");
  const tApi = useTranslations("common.apiErrors");
  const editions = useEditions();
  const classes = useClasses();

  const failed = editions.isError || classes.isError;
  return (
    <div className="grid gap-8">
      <PageHeader title={t("page.title")} description={t("page.description")} />
      {failed && (!editions.data || !classes.data) ? (
        <ErrorState
          title={t("states.loadErrorTitle")}
          message={academicErrorMessage(editions.error ?? classes.error, t, (key) => tApi(key))}
          onRetry={() => {
            void editions.refetch();
            void classes.refetch();
          }}
        />
      ) : !editions.data || !classes.data ? (
        <LoadingSkeleton variant="cards" label={t("states.loading")} />
      ) : (
        <>
          <section aria-labelledby="edition-heading" className="grid gap-3">
            <h2 id="edition-heading" className="text-lg font-semibold">
              {t("overview.editionTitle")}
            </h2>
            {editions.data.items.map((edition) => (
              <EditionCard key={edition.id} edition={edition} />
            ))}
          </section>
          <section aria-labelledby="classes-heading" className="grid gap-3">
            <h2 id="classes-heading" className="text-lg font-semibold">
              {t("overview.classesTitle")}
            </h2>
            {classes.data.items.length === 0 ? (
              <EmptyState
                icon={GraduationCapIcon}
                title={t("overview.noClasses")}
                headingLevel="h3"
              />
            ) : (
              <ul className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">
                {classes.data.items.map((schoolClass) => (
                  <li key={schoolClass.id}>
                    <ClassCard schoolClass={schoolClass} />
                  </li>
                ))}
              </ul>
            )}
          </section>
        </>
      )}
    </div>
  );
}

function EditionCard({ edition }: { edition: EditionResponse }) {
  const t = useTranslations("academic");
  const known = t.has(`editions.${edition.code}`);
  return (
    <article className="grid gap-2 rounded-xl border bg-card p-4" data-testid="academic-edition">
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="text-base font-semibold" lang={known ? undefined : "en"}>
          {known ? t(`editions.${edition.code}`) : edition.label}
        </h3>
        {edition.isProvisional ? (
          <Badge variant="warning">{t("overview.provisional")}</Badge>
        ) : null}
      </div>
      <p className="text-sm text-muted-foreground">
        <code translate="no" lang="en" className="font-mono">
          {edition.code}
        </code>{" "}
        ·{" "}
        {t("overview.primaryLanguage", { language: t(`languages.${edition.primaryLanguageCode}`) })}
      </p>
      {edition.isProvisional ? (
        <p className="text-sm text-muted-foreground">{t("overview.provisionalDescription")}</p>
      ) : null}
      <p className="text-sm text-muted-foreground">{t("overview.scopeNote")}</p>
    </article>
  );
}

function ClassCard({ schoolClass }: { schoolClass: ClassSummary }) {
  const t = useTranslations("academic");
  const counts = schoolClass.subjectCounts;
  return (
    <article className="grid gap-2 rounded-xl border bg-card p-4" data-testid="academic-class">
      <h3 className="text-base font-semibold">
        <Link
          href={classHref(schoolClass.id)}
          className="underline-offset-4 hover:underline focus-visible:rounded-sm focus-visible:ring-3 focus-visible:ring-ring focus-visible:outline-none"
        >
          {t(classLabelKey(schoolClass.grade))}
        </Link>
      </h3>
      <p className="text-sm text-muted-foreground">
        {t("overview.counts", {
          draft: counts.draft,
          published: counts.published,
          archived: counts.archived,
        })}
      </p>
      {schoolClass.supportsGroups ? (
        <p className="text-sm text-muted-foreground">{t("overview.groupsAvailable")}</p>
      ) : null}
    </article>
  );
}

/**
 * Admin › Academic structure › one class: its subjects of the (single) active edition, with filters,
 * creation and reordering. An unknown class or one outside the caller's class scope is not found.
 */
export function ClassPage({
  classId,
  canSeeContent = false,
}: {
  classId: string;
  canSeeContent?: boolean;
}) {
  const t = useTranslations("academic");
  const tApi = useTranslations("common.apiErrors");
  const classes = useClasses();
  const editions = useEditions();

  if ((classes.isError && !classes.data) || (editions.isError && !editions.data)) {
    return (
      <ErrorState
        headingLevel="h1"
        title={t("states.loadErrorTitle")}
        message={academicErrorMessage(classes.error ?? editions.error, t, (key) => tApi(key))}
        onRetry={() => {
          void classes.refetch();
          void editions.refetch();
        }}
      />
    );
  }
  if (!classes.data || !editions.data)
    return <LoadingSkeleton variant="page" label={t("states.loading")} />;

  const schoolClass = classes.data.items.find((candidate) => candidate.id === classId);
  const edition =
    editions.data.items.find((candidate) => candidate.status === "Active") ??
    editions.data.items[0];
  if (!schoolClass || !edition) {
    return (
      <ErrorState
        headingLevel="h1"
        title={t("states.classNotFoundTitle")}
        message={t("errors.academic_class_not_found")}
      />
    );
  }

  return (
    <div className="grid gap-6">
      <AcademicTrail schoolClass={schoolClass} />
      <PageHeader
        title={t(classLabelKey(schoolClass.grade))}
        description={
          schoolClass.supportsGroups ? t("overview.groupsAvailable") : t("class.description")
        }
      />
      <NodeList
        parent={{
          type: "class",
          classId: schoolClass.id,
          editionId: edition.id,
          supportsGroups: schoolClass.supportsGroups,
        }}
        heading={t("kindsPlural.Subject")}
      />
      {canSeeContent ? <ContentEntry anchorKind="Class" anchorId={schoolClass.id} /> : null}
    </div>
  );
}
