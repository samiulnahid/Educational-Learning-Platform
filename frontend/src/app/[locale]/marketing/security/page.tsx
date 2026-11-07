import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { SecurityPage } from "@/features/account/components/security-page";
import { enableStaticLocale } from "@/i18n/server";
import { requirePanel } from "@/lib/auth/session.server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "account.security" });
  return { title: t("metaTitle") };
}

/** Profile › Security of the Marketing panel (S1.7d). The layout already checked the session and role. */
export default async function MarketingSecurityPage({
  params,
}: {
  params: Promise<{ locale: string }>;
}) {
  await enableStaticLocale(params);
  // The same per-request GET /me as the layout (React cache: no second request).
  const user = await requirePanel("marketing");
  return <SecurityPage user={user} />;
}
