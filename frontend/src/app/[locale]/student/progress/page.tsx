import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { MyProgressPage } from "@/features/student-progress/components/student-progress";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "studentProgress.page" });
  return { title: t("metaTitle") };
}

/**
 * Student › My progress (L7a): the signed-in Student's results and coverage per approved class, by subject, chapter and
 * topic, and the attempt history. The student layout checks the session and the Student role on the server; the API
 * decides every number on every request. The chosen class is read from the URL in the browser (`?class=`), which
 * Cache Components requires inside a Suspense boundary.
 */
export default async function StudentProgressRoute({
  params,
}: {
  params: Promise<{ locale: string }>;
}) {
  await enableStaticLocale(params);
  return (
    <Suspense fallback={<LoadingSkeleton variant="page" />}>
      <MyProgressPage />
    </Suspense>
  );
}
