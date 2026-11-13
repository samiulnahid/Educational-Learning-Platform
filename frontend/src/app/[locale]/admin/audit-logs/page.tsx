import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { AuditLogPage } from "@/features/audit/components/audit-log-page";
import { enableStaticLocale } from "@/i18n/server";
import { PERMISSIONS } from "@/lib/auth/permissions";
import { requirePermission } from "@/lib/auth/session.server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  // Checked here too, so a denied user's 404 page never carries this page's title.
  await requirePermission("admin", PERMISSIONS.auditRead);
  const t = await getTranslations({ locale, namespace: "audit.page" });
  return { title: t("metaTitle") };
}

/**
 * Admin › Audit log (S2.4, SZ-07). The layout checked the session and panel; this page also needs
 * `audit.read`, which only SuperAdmin holds (decision D1): without it (AcademicAdmin) the normal
 * localized 404 page is rendered and nothing of this page is rendered or fetched (as S2.2, D3).
 * Read-only. The API authorizes every request the page makes.
 */
export default async function AdminAuditLogsPage({
  params,
}: {
  params: Promise<{ locale: string }>;
}) {
  await enableStaticLocale(params);
  await requirePermission("admin", PERMISSIONS.auditRead);
  return <AuditLogPage />;
}
