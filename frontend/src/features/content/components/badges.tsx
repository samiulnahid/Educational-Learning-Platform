"use client";

import { useTranslations } from "next-intl";

import { Badge } from "@/components/ui/badge";
import type { LessonKind, VersionState } from "@/features/content/api";

const STATE_VARIANT: Record<
  VersionState,
  "secondary" | "success" | "outline" | "warning" | "destructive"
> = {
  Draft: "secondary",
  Submitted: "warning",
  Retracted: "outline",
  RevisionRequested: "warning",
  Published: "success",
  Superseded: "outline",
  Withdrawn: "destructive",
  Archived: "outline",
};

/** The state of one version. */
export function VersionStateBadge({ state }: { state: VersionState }) {
  const t = useTranslations("content.states");
  return <Badge variant={STATE_VARIANT[state]}>{t(state)}</Badge>;
}

/** An item: Archived, or Active with or without a published version. */
export function ItemStatusBadge({
  status,
  published,
}: {
  status: "Active" | "Archived";
  published: boolean;
}) {
  const t = useTranslations("content.itemStatus");
  if (status === "Archived") return <Badge variant="outline">{t("Archived")}</Badge>;
  return published ? (
    <Badge variant="success">{t("Published")}</Badge>
  ) : (
    <Badge variant="secondary">{t("NotPublished")}</Badge>
  );
}

/** L2.1: the kind of a lesson. */
export function LessonKindBadge({ kind }: { kind: LessonKind }) {
  const t = useTranslations("content.kinds");
  return <Badge variant="outline">{t(kind)}</Badge>;
}

/** C.2: the item is a free preview — Students with approved class access may read its published text. */
export function PreviewBadge() {
  const t = useTranslations("content.itemStatus");
  return <Badge variant="outline">{t("Preview")}</Badge>;
}
