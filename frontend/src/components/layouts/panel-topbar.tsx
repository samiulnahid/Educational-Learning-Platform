"use client";

import { useState } from "react";
import Link from "next/link";
import { ExternalLinkIcon, MenuIcon } from "lucide-react";

import { PanelBreadcrumbs } from "@/components/layouts/panel-breadcrumbs";
import { PanelNav } from "@/components/layouts/panel-nav";
import { SiteLogo } from "@/components/layouts/site-logo";
import { Button } from "@/components/ui/button";
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
  SheetTrigger,
} from "@/components/ui/sheet";
import { panelConfigs } from "@/config/navigation";
import type { PanelArea } from "@/lib/auth/roles";

/** Top bar of a panel: mobile menu (below `lg`), breadcrumbs and global actions. */
export function PanelTopbar({ area }: { area: PanelArea }) {
  const [menuOpen, setMenuOpen] = useState(false);
  const config = panelConfigs[area];

  return (
    <header className="sticky top-0 z-30 flex h-16 items-center gap-3 border-b bg-background/95 px-4 backdrop-blur supports-backdrop-filter:bg-background/80 sm:px-6">
      <Sheet open={menuOpen} onOpenChange={setMenuOpen}>
        <SheetTrigger asChild>
          <Button variant="ghost" size="icon" className="lg:hidden" aria-label="Open navigation">
            <MenuIcon aria-hidden="true" />
          </Button>
        </SheetTrigger>
        <SheetContent side="left" className="w-72 bg-sidebar p-0 text-sidebar-foreground">
          <SheetHeader className="border-b p-4">
            <SheetTitle className="sr-only">{config.title} navigation</SheetTitle>
            <SheetDescription className="sr-only">Panel navigation links</SheetDescription>
            <SiteLogo
              href={config.basePath}
              label={config.title}
              onClick={() => setMenuOpen(false)}
            />
          </SheetHeader>
          <div className="p-3">
            <PanelNav area={area} onNavigate={() => setMenuOpen(false)} />
          </div>
        </SheetContent>
      </Sheet>

      <div className="min-w-0 flex-1">
        <PanelBreadcrumbs area={area} />
      </div>

      <Button asChild variant="outline" size="sm">
        <Link href="/">
          <span className="hidden sm:inline">View website</span>
          <span className="sm:hidden">Website</span>
          <ExternalLinkIcon data-icon="inline-end" aria-hidden="true" />
        </Link>
      </Button>
    </header>
  );
}
