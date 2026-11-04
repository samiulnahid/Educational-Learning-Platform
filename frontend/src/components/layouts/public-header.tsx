import { useTranslations } from "next-intl";

import { LanguageSwitcher } from "@/components/layouts/language-switcher";
import { PublicMobileNav } from "@/components/layouts/public-mobile-nav";
import { SiteLogo } from "@/components/layouts/site-logo";
import { Button } from "@/components/ui/button";
import { publicAuthLinks, publicNav } from "@/config/navigation";
import { Link } from "@/i18n/link";

export function PublicHeader() {
  const t = useTranslations("navigation");
  return (
    <header className="sticky top-0 z-40 border-b bg-background/95 backdrop-blur supports-backdrop-filter:bg-background/80">
      <div className="page-container flex h-16 items-center justify-between gap-4">
        <SiteLogo />

        <nav aria-label={t("public.mainLabel")} className="hidden md:block">
          <ul className="flex items-center gap-1">
            {publicNav.map((link) => (
              <li key={link.href}>
                <Link
                  href={link.href}
                  className="rounded-md px-3 py-2 text-sm font-medium text-muted-foreground transition-colors hover:bg-muted hover:text-foreground"
                >
                  {t(link.labelKey)}
                </Link>
              </li>
            ))}
          </ul>
        </nav>

        <div className="hidden items-center gap-2 md:flex">
          <Button asChild variant="ghost">
            <Link href={publicAuthLinks.login.href}>{t(publicAuthLinks.login.labelKey)}</Link>
          </Button>
          <Button asChild>
            <Link href={publicAuthLinks.register.href}>{t(publicAuthLinks.register.labelKey)}</Link>
          </Button>
        </div>

        <div className="flex items-center gap-2">
          <LanguageSwitcher />
          <PublicMobileNav />
        </div>
      </div>
    </header>
  );
}
