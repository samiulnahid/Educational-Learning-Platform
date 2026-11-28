import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { getTranslations } from "next-intl/server";

import type { NodeKind } from "@/features/academic/api";
import { NodePage } from "@/features/academic/components/node-page";
import { enableStaticLocale } from "@/i18n/server";
import { hasAnyContentPermission, hasPermission, PERMISSIONS } from "@/lib/auth/permissions";
import { requirePermission } from "@/lib/auth/session.server";

/**
 * Shared server parts of the academic admin routes (L1.3). Every route checks `academic.manage` on
 * the server first (without it: the localized 404 page, nothing fetched, as Roles & Permissions);
 * `academic.publish` only decides whether publish actions are shown — the API authorizes every
 * request. Ids are GUIDs; anything else is the 404 page.
 */
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

export function assertGuid(value: string): string {
  if (!GUID.test(value)) notFound();
  return value;
}

export async function academicMetadata(params: Promise<{ locale: string }>): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  await requirePermission("admin", PERMISSIONS.academicManage);
  const t = await getTranslations({ locale, namespace: "academic.page" });
  return { title: t("metaTitle") };
}

export async function renderNodeRoute(
  kind: NodeKind,
  params: Promise<{ locale: string; id: string }>,
) {
  await enableStaticLocale(params);
  const user = await requirePermission("admin", PERMISSIONS.academicManage);
  const { id } = await params;
  return (
    <NodePage
      kind={kind}
      id={assertGuid(id)}
      canPublish={hasPermission(user, PERMISSIONS.academicPublish)}
      canSeeContent={hasAnyContentPermission(user)}
    />
  );
}
