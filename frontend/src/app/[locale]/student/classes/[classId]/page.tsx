import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { assertGuid } from "@/features/academic/routes";
import { MyClassPage } from "@/features/student-academic/components/student-academic-pages";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "studentAcademic.class" });
  return { title: t("metaTitle") };
}

/**
 * Student › My classes › one class (C.1c): its published subjects. Ids are GUIDs; anything else is the
 * 404 page. A class outside the Student's approved classes is answered by the API as not found.
 */
export default async function StudentClassPage({
  params,
}: {
  params: Promise<{ locale: string; classId: string }>;
}) {
  await enableStaticLocale(params);
  const { classId } = await params;
  return <MyClassPage classId={assertGuid(classId)} />;
}
