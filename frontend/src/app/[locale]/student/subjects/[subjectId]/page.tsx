import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { assertGuid } from "@/features/academic/routes";
import { MySubjectPage } from "@/features/student-academic/components/student-academic-pages";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "studentAcademic.subject" });
  return { title: t("metaTitle") };
}

/**
 * Student › My classes › one subject (C.1c): its published chapters; each chapter opens its topics and
 * their subtopics in place (loaded per chapter). Ids are GUIDs; anything else is the 404 page.
 */
export default async function StudentSubjectPage({
  params,
}: {
  params: Promise<{ locale: string; subjectId: string }>;
}) {
  await enableStaticLocale(params);
  const { subjectId } = await params;
  return <MySubjectPage subjectId={assertGuid(subjectId)} />;
}
