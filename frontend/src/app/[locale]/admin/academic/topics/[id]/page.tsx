import type { Metadata } from "next";

import { academicMetadata, renderNodeRoute } from "@/features/academic/routes";

export function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  return academicMetadata(params);
}

/** Admin › Academic structure › one topic (L1.3). Needs `academic.manage`. */
export default function AdminAcademicTopicPage({
  params,
}: {
  params: Promise<{ locale: string; id: string }>;
}) {
  return renderNodeRoute("Topic", params);
}
