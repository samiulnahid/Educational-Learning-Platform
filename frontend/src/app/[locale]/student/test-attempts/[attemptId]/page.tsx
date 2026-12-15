import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { assertGuid } from "@/features/academic/routes";
import { TestAttemptPage } from "@/features/test/components/student-tests";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "test.student" });
  return { title: t("metaTitle") };
}

/**
 * Student › one test attempt (L6.1): answering an attempt in progress against the server's deadline, the finished
 * state before the window closes (no score), or the released result. The API answers only the Student's own attempts;
 * anything else is the not-available state. Ids are GUIDs; anything else is the 404 page.
 */
export default async function StudentTestAttemptPage({
  params,
}: {
  params: Promise<{ locale: string; attemptId: string }>;
}) {
  await enableStaticLocale(params);
  const { attemptId } = await params;
  return <TestAttemptPage attemptId={assertGuid(attemptId)} />;
}
