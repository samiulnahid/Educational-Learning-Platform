"use client";

import { useState } from "react";
import { ExternalLinkIcon, MenuIcon } from "lucide-react";
import { useTranslations } from "next-intl";

import { LanguageSwitcher } from "@/components/layouts/language-switcher";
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
import { UserMenu } from "@/features/auth/components/user-menu";
import { Link } from "@/i18n/link";
import type { PanelArea } from "@/lib/auth/roles";
import type { CurrentUser } from "@/services/auth";

/** Top bar of a panel: mobile menu (below `lg`), breadcrumbs, global actions and the user menu. */
export function PanelTopbar({ area, user }: { area: PanelArea; user: CurrentUser }) {
  const t = useTranslations("navigation");
  const tActions = useTranslations("common.actions");
  const [menuOpen, setMenuOpen] = useState(false);
  const config = panelConfigs[area];
  const panelName = t(config.titleKey);

  return (
    <header className="sticky top-0 z-30 flex h-16 items-center gap-3 border-b bg-background/95 px-4 backdrop-blur supports-backdrop-filter:bg-background/80 sm:px-6">
      <Sheet open={menuOpen} onOpenChange={setMenuOpen}>
        <SheetTrigger asChild>
          <Button
            variant="ghost"
            size="icon"
            className="lg:hidden"
            aria-label={t("panels.openNavigation")}
          >
            <MenuIcon aria-hidden="true" />
          </Button>
        </SheetTrigger>
        <SheetContent
          side="left"
          className="w-72 bg-sidebar p-0 text-sidebar-foreground"
          closeLabel={tActions("close")}
        >
          <SheetHeader className="border-b p-4">
            <SheetTitle className="sr-only">
              {t("panels.navigationLabel", { panel: panelName })}
            </SheetTitle>
            <SheetDescription className="sr-only">
              {t("panels.navigationDescription")}
            </SheetDescription>
            <SiteLogo href={config.basePath} label={panelName} onClick={() => setMenuOpen(false)} />
          </SheetHeader>
          <div className="p-3">
            <PanelNav
              area={area}
              permissions={user.permissions}
              onNavigate={() => setMenuOpen(false)}
            />
          </div>
        </SheetContent>
      </Sheet>

      <div className="min-w-0 flex-1">
        <PanelBreadcrumbs area={area} />
      </div>

      {/* Signed in: a switch is also saved as the user's preference (PUT /api/v1/me/language). */}
      <LanguageSwitcher persistPreference />

      <Button asChild variant="outline" size="sm">
        <Link href="/">
          <span className="hidden sm:inline">{t("panels.viewWebsite")}</span>
          <span className="sm:hidden">{t("panels.website")}</span>
          <ExternalLinkIcon data-icon="inline-end" aria-hidden="true" />
        </Link>
      </Button>

      <UserMenu initialUser={user} securityHref={`${config.basePath}/security`} />
    </header>
  );
}
