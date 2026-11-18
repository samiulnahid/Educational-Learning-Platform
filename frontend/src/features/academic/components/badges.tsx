"use client";

import { useTranslations } from "next-intl";

import { Badge } from "@/components/ui/badge";
import type { NodeSummary } from "@/features/academic/api";

const STATUS_VARIANT = { Draft: "secondary", Published: "success", Archived: "outline" } as const;
const VISIBILITY_VARIANT = {
  Visible: "success",
  HiddenByAncestor: "warning",
  NotPublished: "outline",
} as const;

/** Draft, Published or Archived. */
export function StatusBadge({ status }: { status: NodeSummary["status"] }) {
  const t = useTranslations("academic.status");
  const variant = STATUS_VARIANT[status as keyof typeof STATUS_VARIANT] ?? "outline";
  return <Badge variant={variant}>{t(status)}</Badge>;
}

/**
 * Whether students would see the item once student browsing exists (after S4): only when it and
 * every ancestor are Published. `HiddenByAncestor`: Published, but an ancestor is not.
 */
export function VisibilityBadge({ visibility }: { visibility: NodeSummary["visibility"] }) {
  const t = useTranslations("academic.visibility");
  const variant = VISIBILITY_VARIANT[visibility as keyof typeof VISIBILITY_VARIANT] ?? "outline";
  return (
    <Badge variant={variant} title={t(`${visibility}Help`)}>
      {t(visibility)}
    </Badge>
  );
}

/** Translation completeness: the required languages that are missing, else the optional ones. */
export function CompletenessBadges({
  node,
}: {
  node: Pick<NodeSummary, "missingLanguages" | "requiredMissing">;
}) {
  const t = useTranslations("academic");
  if (node.requiredMissing.length > 0) {
    return (
      <Badge variant="destructive">
        {t("node.requiredMissing", {
          languages: node.requiredMissing.map((code) => t(`languages.${code}`)).join(", "),
        })}
      </Badge>
    );
  }
  if (node.missingLanguages.length > 0) {
    return (
      <Badge variant="info">
        {t("node.missing", {
          languages: node.missingLanguages.map((code) => t(`languages.${code}`)).join(", "),
        })}
      </Badge>
    );
  }
  return <Badge variant="secondary">{t("node.complete")}</Badge>;
}
