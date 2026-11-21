import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { ClassAccessPage } from "@/features/class-access/components/class-access-page";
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
  await requirePermission("admin", PERMISSIONS.usersManageClassAccess);
  const t = await getTranslations({ locale, namespace: "classAccess.page" });
  return { title: t("metaTitle") };
}

/**
 * Admin › Class access (S4.4, SZ-04). The layout checked the session and panel; this page also needs
 * `users.manage-class-access` (SuperAdmin only, never delegable): without it (AcademicAdmin) the
 * normal localized 404 page is rendered and nothing of this page is rendered or fetched. The API
 * authorizes every request the page makes.
 */
export default async function AdminClassAccessPage({
  params,
}: {
  params: Promise<{ locale: string }>;
}) {
  await enableStaticLocale(params);
  await requirePermission("admin", PERMISSIONS.usersManageClassAccess);
  return <ClassAccessPage />;
}
