import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { BookOpenIcon } from "lucide-react";

import { EmptyState } from "@/components/shared/empty-state";
import { PageHeader } from "@/components/shared/page-header";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "navigation.panels" });
  return { title: t("dashboard") };
}

export default async function StudentDashboardPage({
  params,
}: {
  params: Promise<{ locale: string }>;
}) {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "panels.student" });
  const tNav = await getTranslations({ locale, namespace: "navigation.panels" });
  return (
    <div className="grid gap-8">
      <PageHeader title={tNav("dashboard")} description={t("description")} />
      <EmptyState icon={BookOpenIcon} title={t("emptyTitle")} description={t("emptyDescription")} />
    </div>
  );
}
