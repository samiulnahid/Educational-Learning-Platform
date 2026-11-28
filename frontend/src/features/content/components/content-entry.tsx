"use client";

import Link from "next/link";
import { useLocale, useTranslations } from "next-intl";

import type { AnchorKind } from "@/features/content/api";
import { anchorContentHref } from "@/features/content/labels";
import type { Locale } from "@/i18n/locales";
import { localizeHref } from "@/i18n/paths";

/**
 * The way from an academic page (a class, subject, chapter, topic or subtopic) to its learning content
 * (C0). Shown only to holders of a content permission; the API decides every request.
 */
export function ContentEntry({
  anchorKind,
  anchorId,
}: {
  anchorKind: AnchorKind;
  anchorId: string;
}) {
  const t = useTranslations("content.entry");
  const locale = useLocale() as Locale;
  return (
    <section
      aria-labelledby={`content-entry-${anchorId}`}
      className="grid gap-2 rounded-xl border bg-card p-4"
    >
      <h2 id={`content-entry-${anchorId}`} className="text-lg font-semibold">
        {t("title")}
      </h2>
      <p className="text-sm text-muted-foreground">{t("description")}</p>
      <div>
        <Link
          href={localizeHref(anchorContentHref(anchorKind, anchorId), locale)}
          className="text-sm font-medium text-primary underline underline-offset-2 focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
        >
          {t("link")}
        </Link>
      </div>
    </section>
  );
}
