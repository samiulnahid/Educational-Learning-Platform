import Link from "next/link";

import { PublicMobileNav } from "@/components/layouts/public-mobile-nav";
import { SiteLogo } from "@/components/layouts/site-logo";
import { Button } from "@/components/ui/button";
import { publicAuthLinks, publicNav } from "@/config/navigation";

export function PublicHeader() {
  return (
    <header className="sticky top-0 z-40 border-b bg-background/95 backdrop-blur supports-backdrop-filter:bg-background/80">
      <div className="page-container flex h-16 items-center justify-between gap-4">
        <SiteLogo />

        <nav aria-label="Main" className="hidden md:block">
          <ul className="flex items-center gap-1">
            {publicNav.map((link) => (
              <li key={link.href}>
                <Link
                  href={link.href}
                  className="rounded-md px-3 py-2 text-sm font-medium text-muted-foreground transition-colors hover:bg-muted hover:text-foreground"
                >
                  {link.title}
                </Link>
              </li>
            ))}
          </ul>
        </nav>

        <div className="hidden items-center gap-2 md:flex">
          <Button asChild variant="ghost">
            <Link href={publicAuthLinks.login.href}>{publicAuthLinks.login.title}</Link>
          </Button>
          <Button asChild>
            <Link href={publicAuthLinks.register.href}>{publicAuthLinks.register.title}</Link>
          </Button>
        </div>

        <PublicMobileNav />
      </div>
    </header>
  );
}
