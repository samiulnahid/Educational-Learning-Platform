"use client";

import { MenuIcon } from "lucide-react";
import { useTranslations } from "next-intl";

import { SiteLogo } from "@/components/layouts/site-logo";
import { Button } from "@/components/ui/button";
import {
  Sheet,
  SheetClose,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from "@/components/ui/sheet";
import { publicAuthLinks, publicNav } from "@/config/navigation";
import { Link } from "@/i18n/link";

/** Slide-in navigation for small screens. Every link closes the drawer. */
export function PublicMobileNav() {
  const t = useTranslations("navigation");
  const tActions = useTranslations("common.actions");
  return (
    <Sheet>
      <SheetTrigger asChild>
        <Button variant="ghost" size="icon" className="md:hidden" aria-label={t("public.openMenu")}>
          <MenuIcon aria-hidden="true" />
        </Button>
      </SheetTrigger>
      <SheetContent side="right" className="w-full max-w-xs" closeLabel={tActions("close")}>
        <SheetHeader className="border-b">
          <SheetTitle className="sr-only">{t("public.menuTitle")}</SheetTitle>
          <SheetDescription className="sr-only">{t("public.menuDescription")}</SheetDescription>
          <SheetClose asChild>
            <SiteLogo />
          </SheetClose>
        </SheetHeader>
        <nav aria-label={t("public.mobileLabel")} className="px-4">
          <ul className="grid gap-1">
            {publicNav.map((link) => (
              <li key={link.href}>
                <SheetClose asChild>
                  <Link
                    href={link.href}
                    className="block rounded-md px-3 py-2.5 text-base font-medium hover:bg-muted"
                  >
                    {t(link.labelKey)}
                  </Link>
                </SheetClose>
              </li>
            ))}
          </ul>
        </nav>
        <div className="mt-auto grid gap-2 border-t p-4">
          <SheetClose asChild>
            <Button asChild variant="outline" size="lg">
              <Link href={publicAuthLinks.login.href}>{t(publicAuthLinks.login.labelKey)}</Link>
            </Button>
          </SheetClose>
          <SheetClose asChild>
            <Button asChild size="lg">
              <Link href={publicAuthLinks.register.href}>
                {t(publicAuthLinks.register.labelKey)}
              </Link>
            </Button>
          </SheetClose>
        </div>
      </SheetContent>
    </Sheet>
  );
}
