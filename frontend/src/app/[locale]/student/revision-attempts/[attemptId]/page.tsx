import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { assertGuid } from "@/features/academic/routes";
import { RevisionAttemptPage } from "@/features/student-mistakes/components/student-mistakes";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "studentMistakes.attempt" });
  return { title: t("metaTitle") };
}

/**
 * Student › one revision attempt (L8a): answering a revision in progress, or the graded result of a submitted one. The
 * API answers only the Student's own attempts in a currently approved class; anything else is the not-available state.
 * Ids are GUIDs; anything else is the 404 page.
 */
export default async function StudentRevisionAttemptPage({
  params,
}: {
  params: Promise<{ locale: string; attemptId: string }>;
}) {
  await enableStaticLocale(params);
  const { attemptId } = await params;
  return <RevisionAttemptPage attemptId={assertGuid(attemptId)} />;
}
