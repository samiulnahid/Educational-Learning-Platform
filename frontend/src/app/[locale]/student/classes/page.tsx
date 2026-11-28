import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { MyClassesPage } from "@/features/student-academic/components/student-academic-pages";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "studentAcademic.classes" });
  return { title: t("metaTitle") };
}

/**
 * Student › My classes (C.1c): the signed-in Student's approved classes. The student layout checks the
 * session and the Student role on the server; the API decides the classes on every request.
 */
export default async function StudentClassesPage({
  params,
}: {
  params: Promise<{ locale: string }>;
}) {
  await enableStaticLocale(params);
  return <MyClassesPage />;
}
