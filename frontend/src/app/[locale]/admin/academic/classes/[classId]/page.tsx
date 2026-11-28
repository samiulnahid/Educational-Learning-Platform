import type { Metadata } from "next";

import { ClassPage } from "@/features/academic/components/academic-pages";
import { academicMetadata, assertGuid } from "@/features/academic/routes";
import { enableStaticLocale } from "@/i18n/server";
import { hasAnyContentPermission, PERMISSIONS } from "@/lib/auth/permissions";
import { requirePermission } from "@/lib/auth/session.server";

export function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  return academicMetadata(params);
}

/** Admin › Academic structure › one class and its subjects (L1.3). Needs `academic.manage`. */
export default async function AdminAcademicClassPage({
  params,
}: {
  params: Promise<{ locale: string; classId: string }>;
}) {
  await enableStaticLocale(params);
  const user = await requirePermission("admin", PERMISSIONS.academicManage);
  const { classId } = await params;
  return <ClassPage classId={assertGuid(classId)} canSeeContent={hasAnyContentPermission(user)} />;
}
