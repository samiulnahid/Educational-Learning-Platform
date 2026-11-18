import type { Metadata } from "next";

import { academicMetadata, renderNodeRoute } from "@/features/academic/routes";

export function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  return academicMetadata(params);
}

/** Admin › Academic structure › one subject (L1.3). Needs `academic.manage`. */
export default function AdminAcademicSubjectPage({
  params,
}: {
  params: Promise<{ locale: string; id: string }>;
}) {
  return renderNodeRoute("Subject", params);
}
