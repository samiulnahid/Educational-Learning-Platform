import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { MyNotesPage } from "@/features/student-tools/components/student-tools";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "studentTools.notes" });
  return { title: t("metaTitle") };
}

/**
 * Student › My notes (L9a): the signed-in Student's own plain-text notes on lessons in the classes the API currently
 * approves, last changed first. The student layout checks the session and the Student role on the server; the API
 * decides every note and lesson state on every request.
 */
export default async function StudentNotesRoute({
  params,
}: {
  params: Promise<{ locale: string }>;
}) {
  await enableStaticLocale(params);
  return <MyNotesPage />;
}
