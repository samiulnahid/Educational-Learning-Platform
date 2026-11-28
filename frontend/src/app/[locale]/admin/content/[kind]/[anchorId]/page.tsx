import type { Metadata } from "next";

import { contentMetadata, renderAnchorContentRoute } from "@/features/content/routes";

export function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  return contentMetadata(params);
}

/** Admin › Learning content of one class, subject, chapter, topic or subtopic (C0). Needs a content permission. */
export default function AdminAnchorContentPage({
  params,
}: {
  params: Promise<{ locale: string; kind: string; anchorId: string }>;
}) {
  return renderAnchorContentRoute(params);
}
