import { notFound } from "next/navigation";
import { getRequestConfig } from "next-intl/server";

import { formats } from "@/i18n/formats";
import { isLocale } from "@/i18n/locales";

/**
 * next-intl request configuration. Every page lives under app/[locale]; the proxy guarantees a
 * valid segment (URL prefix for public/auth pages, internal rewrite for panels), and layouts call
 * `setRequestLocale` so pages stay statically rendered.
 */
export default getRequestConfig(async ({ locale: explicitLocale, requestLocale }) => {
  // An explicit locale (getTranslations({ locale }) in generateMetadata) avoids reading the request.
  const locale = explicitLocale ?? (await requestLocale);
  if (!isLocale(locale)) notFound();

  return {
    locale,
    messages: await loadMessages(locale),
    formats,
  };
});

/** One JSON file per namespace in messages/<locale>/ (identical keys in every language: `npm run i18n:check`). */
const NAMESPACES = [
  "common",
  "navigation",
  "public",
  "auth",
  "panels",
  "account",
  "roles",
  "audit",
  "academic",
  "classAccess",
  "studentAcademic",
  "studentProgress",
  "studentMistakes",
  "studentTools",
  "content",
  "quiz",
  "test",
  "dev",
] as const;

async function loadMessages(locale: string) {
  const entries = await Promise.all(
    NAMESPACES.map(
      async (namespace) =>
        [namespace, (await import(`../../messages/${locale}/${namespace}.json`)).default] as const,
    ),
  );
  return Object.fromEntries(entries);
}
