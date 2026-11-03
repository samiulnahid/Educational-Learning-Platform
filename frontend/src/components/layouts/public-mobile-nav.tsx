"use client";

import Link from "next/link";
import { MenuIcon } from "lucide-react";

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

/** Slide-in navigation for small screens. Every link closes the drawer. */
export function PublicMobileNav() {
  return (
    <Sheet>
      <SheetTrigger asChild>
        <Button variant="ghost" size="icon" className="md:hidden" aria-label="Open menu">
          <MenuIcon aria-hidden="true" />
        </Button>
      </SheetTrigger>
      <SheetContent side="right" className="w-full max-w-xs">
        <SheetHeader className="border-b">
          <SheetTitle className="sr-only">Menu</SheetTitle>
          <SheetDescription className="sr-only">Site navigation</SheetDescription>
          <SheetClose asChild>
            <SiteLogo />
          </SheetClose>
        </SheetHeader>
        <nav aria-label="Mobile" className="px-4">
          <ul className="grid gap-1">
            {publicNav.map((link) => (
              <li key={link.href}>
                <SheetClose asChild>
                  <Link
                    href={link.href}
                    className="block rounded-md px-3 py-2.5 text-base font-medium hover:bg-muted"
                  >
                    {link.title}
                  </Link>
                </SheetClose>
              </li>
            ))}
          </ul>
        </nav>
        <div className="mt-auto grid gap-2 border-t p-4">
          <SheetClose asChild>
            <Button asChild variant="outline" size="lg">
              <Link href={publicAuthLinks.login.href}>{publicAuthLinks.login.title}</Link>
            </Button>
          </SheetClose>
          <SheetClose asChild>
            <Button asChild size="lg">
              <Link href={publicAuthLinks.register.href}>{publicAuthLinks.register.title}</Link>
            </Button>
          </SheetClose>
        </div>
      </SheetContent>
    </Sheet>
  );
}
