import type { Metadata } from "next";

import { AcademicOverviewPage } from "@/features/academic/components/academic-pages";
import { academicMetadata } from "@/features/academic/routes";
import { enableStaticLocale } from "@/i18n/server";
import { PERMISSIONS } from "@/lib/auth/permissions";
import { requirePermission } from "@/lib/auth/session.server";

export function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  return academicMetadata(params);
}

/**
 * Admin › Academic structure (L1.3, LZ-01): the edition and Classes 5–12. Needs `academic.manage`
 * (checked here on the server; without it the localized 404 page). The API authorizes every request.
 */
export default async function AdminAcademicPage({
  params,
}: {
  params: Promise<{ locale: string }>;
}) {
  await enableStaticLocale(params);
  await requirePermission("admin", PERMISSIONS.academicManage);
  return <AcademicOverviewPage />;
}
