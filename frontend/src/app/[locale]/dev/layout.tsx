import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { getTranslations } from "next-intl/server";

import { MAIN_CONTENT_ID, SkipLink } from "@/components/layouts/skip-link";
import { areDevPagesEnabled } from "@/config/env.server";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "dev" });
  return { title: t("metaTitle"), robots: { index: false, follow: false } };
}

/** Developer-only area. Returns 404 unless dev pages are enabled (see `areDevPagesEnabled`). */
export default async function DevLayout({
  children,
  params,
}: {
  children: React.ReactNode;
  params: Promise<{ locale: string }>;
}) {
  await enableStaticLocale(params);
  if (!areDevPagesEnabled()) {
    notFound();
  }

  return (
    <>
      <SkipLink />
      <main id={MAIN_CONTENT_ID} tabIndex={-1} className="page-container py-10 outline-none">
        {children}
      </main>
    </>
  );
}
