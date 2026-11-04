import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { PanelShell } from "@/components/layouts/panel-shell";
import { siteConfig } from "@/config/site";
import { enableStaticLocale } from "@/i18n/server";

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
  return <PanelShell area="marketing">{children}</PanelShell>;
}
