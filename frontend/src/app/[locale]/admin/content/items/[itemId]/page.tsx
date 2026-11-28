import type { Metadata } from "next";

import { contentMetadata, renderItemRoute } from "@/features/content/routes";

export function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  return contentMetadata(params);
}

/** Admin › Learning content › one TextNote with its versions and review workflow (C0). Needs a content permission. */
export default function AdminContentItemPage({
  params,
}: {
  params: Promise<{ locale: string; itemId: string }>;
}) {
  return renderItemRoute(params);
}
