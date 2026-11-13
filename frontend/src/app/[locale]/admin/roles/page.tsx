import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { RolesPermissionsPage } from "@/features/roles/components/roles-permissions-page";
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
  await requirePermission("admin", PERMISSIONS.rolesManage);
  const t = await getTranslations({ locale, namespace: "roles.page" });
  return { title: t("metaTitle") };
}

/**
 * Admin › Roles & Permissions (S2.2b, SZ-03). The layout checked the session and panel; this page
 * also needs `roles.manage` (decision D3): without it (AcademicAdmin) the normal localized 404 page
 * is rendered and nothing of this page is rendered or fetched. Deduplicated per request: the same
 * `GET /me` as the layout. The API authorizes every request the page makes.
 */
export default async function AdminRolesPage({ params }: { params: Promise<{ locale: string }> }) {
  await enableStaticLocale(params);
  await requirePermission("admin", PERMISSIONS.rolesManage);
  return <RolesPermissionsPage />;
}
