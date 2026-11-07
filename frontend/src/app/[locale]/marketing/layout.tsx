import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { PanelShell } from "@/components/layouts/panel-shell";
import { siteConfig } from "@/config/site";
import { enableStaticLocale } from "@/i18n/server";
import { requirePanel } from "@/lib/auth/session.server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "navigation.panels" });
  const panel = t("marketing");
  return {
    title: { default: panel, template: `%s · ${panel} | ${siteConfig.name}` },
    robots: { index: false, follow: false },
  };
}

export default async function MarketingLayout({
  children,
  params,
}: {
  children: React.ReactNode;
  params: Promise<{ locale: string }>;
}) {
  await enableStaticLocale(params);
  // Server-side session and role check (GET /api/v1/me, no-store); redirects when it fails. It reads
  // cookies, so this layout renders per request inside the [locale]/loading.tsx Suspense boundary.
  const user = await requirePanel("marketing");
  return (
    <PanelShell area="marketing" user={user}>
      {children}
    </PanelShell>
  );
}
