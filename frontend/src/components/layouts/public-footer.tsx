import { useTranslations } from "next-intl";

import { SiteLogo } from "@/components/layouts/site-logo";
import { publicAuthLinks, publicNav } from "@/config/navigation";
import { siteConfig } from "@/config/site";
import { Link } from "@/i18n/link";

export function PublicFooter() {
  const t = useTranslations("navigation");
  const tCommon = useTranslations("common");
  const description = tCommon("site.description", {
    from: tCommon("classes.ordinal", { number: siteConfig.classRange.from }),
    to: tCommon("classes.ordinal", { number: siteConfig.classRange.to }),
  });
  return (
    <footer className="border-t bg-muted/40">
      <div className="page-container grid gap-8 py-10 md:grid-cols-[2fr_1fr_1fr]">
        <div className="space-y-3">
          <SiteLogo />
          <p className="max-w-sm text-sm text-muted-foreground">{description}</p>
        </div>

        <nav aria-labelledby="footer-explore">
          <h2 id="footer-explore" className="mb-3 text-sm font-semibold">
            {t("footer.explore")}
          </h2>
          <ul className="grid gap-2 text-sm">
            {publicNav.map((link) => (
              <li key={link.href}>
                <Link href={link.href} className="text-muted-foreground hover:text-foreground">
                  {t(link.labelKey)}
                </Link>
              </li>
            ))}
          </ul>
        </nav>

        <nav aria-labelledby="footer-account">
          <h2 id="footer-account" className="mb-3 text-sm font-semibold">
            {t("footer.account")}
          </h2>
          <ul className="grid gap-2 text-sm">
            {Object.values(publicAuthLinks).map((link) => (
              <li key={link.href}>
                <Link href={link.href} className="text-muted-foreground hover:text-foreground">
                  {t(link.labelKey)}
                </Link>
              </li>
            ))}
          </ul>
        </nav>
      </div>
      <div className="border-t">
        <p className="page-container py-4 text-xs text-muted-foreground">
          {t("footer.rights", { name: siteConfig.name })}
        </p>
      </div>
    </footer>
  );
}
