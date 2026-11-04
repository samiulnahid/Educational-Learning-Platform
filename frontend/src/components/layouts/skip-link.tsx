import { useTranslations } from "next-intl";

export const MAIN_CONTENT_ID = "main-content";

/** First focusable element on every page: lets keyboard users jump past the navigation. */
export function SkipLink() {
  const t = useTranslations("common.a11y");
  return (
    <a
      href={`#${MAIN_CONTENT_ID}`}
      className="sr-only z-100 rounded-md bg-primary px-4 py-2 text-sm font-medium text-primary-foreground focus:not-sr-only focus:fixed focus:top-3 focus:left-3"
    >
      {t("skipToContent")}
    </a>
  );
}
