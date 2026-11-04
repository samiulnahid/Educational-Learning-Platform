import { ArrowLeftIcon } from "lucide-react";
import { getTranslations } from "next-intl/server";

import { LanguageSwitcher } from "@/components/layouts/language-switcher";
import { SiteLogo } from "@/components/layouts/site-logo";
import { MAIN_CONTENT_ID, SkipLink } from "@/components/layouts/skip-link";
import { Link } from "@/i18n/link";
import { enableStaticLocale } from "@/i18n/server";

export default async function AuthLayout({
  children,
  params,
}: {
  children: React.ReactNode;
  params: Promise<{ locale: string }>;
}) {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "auth.shared" });
  return (
    <div className="flex min-h-dvh flex-col bg-secondary/40">
      <SkipLink />
      <header className="page-container flex h-16 items-center justify-between">
        <SiteLogo />
        <div className="flex items-center gap-3">
          <Link
            href="/"
            className="hidden items-center gap-1.5 text-sm font-medium text-muted-foreground hover:text-foreground sm:inline-flex"
          >
            <ArrowLeftIcon className="size-4" aria-hidden="true" />
            {t("backToWebsite")}
          </Link>
          <LanguageSwitcher />
        </div>
      </header>
      <main
        id={MAIN_CONTENT_ID}
        tabIndex={-1}
        className="flex flex-1 items-start justify-center px-4 py-8 outline-none sm:items-center sm:py-12"
      >
        <div className="w-full max-w-md">{children}</div>
      </main>
    </div>
  );
}
