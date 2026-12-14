import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { assertGuid } from "@/features/academic/routes";
import { MyContentItemPage } from "@/features/student-content/components/student-content";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "studentAcademic.content" });
  return { title: t("metaTitle") };
}

/**
 * Student › one lesson (C.2): the published text of a free preview (or, once subscriptions exist, of a subscribed
 * lesson). A locked lesson shows that it needs a subscription; anything not available is the not-available state.
 * Ids are GUIDs; anything else is the 404 page.
 */
export default async function StudentContentItemPage({
  params,
}: {
  params: Promise<{ locale: string; itemId: string }>;
}) {
  await enableStaticLocale(params);
  const { itemId } = await params;
  return <MyContentItemPage itemId={assertGuid(itemId)} />;
}
