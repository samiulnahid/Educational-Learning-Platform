import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { MyMistakesPage } from "@/features/student-mistakes/components/student-mistakes";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "studentMistakes.page" });
  return { title: t("metaTitle") };
}

/**
 * Student › My mistakes (L8a): the signed-in Student's own MCQ mistakes per approved class and revision practice of the
 * open ones. The student layout checks the session and the Student role on the server; the API decides every mistake,
 * every state and every revision on every request. The chosen class is read from the URL in the browser (`?class=`),
 * which Cache Components requires inside a Suspense boundary.
 */
export default async function StudentMistakesRoute({
  params,
}: {
  params: Promise<{ locale: string }>;
}) {
  await enableStaticLocale(params);
  return (
    <Suspense fallback={<LoadingSkeleton variant="page" />}>
      <MyMistakesPage />
    </Suspense>
  );
}
