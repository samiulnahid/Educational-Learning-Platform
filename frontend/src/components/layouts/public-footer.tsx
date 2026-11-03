import Link from "next/link";

import { SiteLogo } from "@/components/layouts/site-logo";
import { publicAuthLinks, publicNav } from "@/config/navigation";
import { siteConfig } from "@/config/site";

export function PublicFooter() {
  return (
    <footer className="border-t bg-muted/40">
      <div className="page-container grid gap-8 py-10 md:grid-cols-[2fr_1fr_1fr]">
        <div className="space-y-3">
          <SiteLogo />
          <p className="max-w-sm text-sm text-muted-foreground">{siteConfig.description}</p>
        </div>

        <nav aria-labelledby="footer-explore">
          <h2 id="footer-explore" className="mb-3 text-sm font-semibold">
            Explore
          </h2>
          <ul className="grid gap-2 text-sm">
            {publicNav.map((link) => (
              <li key={link.href}>
                <Link href={link.href} className="text-muted-foreground hover:text-foreground">
                  {link.title}
                </Link>
              </li>
            ))}
          </ul>
        </nav>

        <nav aria-labelledby="footer-account">
          <h2 id="footer-account" className="mb-3 text-sm font-semibold">
            Account
          </h2>
          <ul className="grid gap-2 text-sm">
            {Object.values(publicAuthLinks).map((link) => (
              <li key={link.href}>
                <Link href={link.href} className="text-muted-foreground hover:text-foreground">
                  {link.title}
                </Link>
              </li>
            ))}
          </ul>
        </nav>
      </div>
      <div className="border-t">
        <p className="page-container py-4 text-xs text-muted-foreground">
          © {siteConfig.name}. All rights reserved.
        </p>
      </div>
    </footer>
  );
}
