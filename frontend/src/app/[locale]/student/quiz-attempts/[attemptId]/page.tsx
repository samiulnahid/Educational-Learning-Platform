import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { assertGuid } from "@/features/academic/routes";
import { QuizAttemptPage } from "@/features/quiz/components/student-quizzes";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "quiz.student" });
  return { title: t("metaTitle") };
}

/**
 * Student › one quiz attempt (L5): answering an attempt in progress, or the graded result of a submitted one. The API
 * answers only the Student's own attempts; anything else is the not-available state. Ids are GUIDs; anything else is
 * the 404 page.
 */
export default async function StudentQuizAttemptPage({
  params,
}: {
  params: Promise<{ locale: string; attemptId: string }>;
}) {
  await enableStaticLocale(params);
  const { attemptId } = await params;
  return <QuizAttemptPage attemptId={assertGuid(attemptId)} />;
}
