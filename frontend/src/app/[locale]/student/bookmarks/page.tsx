import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { MyBookmarksPage } from "@/features/student-tools/components/student-tools";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "studentTools.bookmarks" });
  return { title: t("metaTitle") };
}

/**
 * Student › My bookmarks (L9a): the signed-in Student's own bookmarks of lessons, practice quizzes and tests in the
 * classes the API currently approves, each with its target's state now. The student layout checks the session and the
 * Student role on the server; the API decides every bookmark and state on every request.
 */
export default async function StudentBookmarksRoute({
  params,
}: {
  params: Promise<{ locale: string }>;
}) {
  await enableStaticLocale(params);
  return <MyBookmarksPage />;
}
