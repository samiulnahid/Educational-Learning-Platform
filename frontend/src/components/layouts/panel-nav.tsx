"use client";

import { usePathname } from "next/navigation";
import { useTranslations } from "next-intl";
import { cn } from "cn";

import { findActiveNavItem, panelConfigs } from "@/config/navigation";
import { Link } from "@/i18n/link";
import type { PanelArea } from "@/lib/auth/roles";

type PanelNavProps = {
  area: PanelArea;
  /** Called after a link is chosen, e.g. to close the mobile drawer. */
  onNavigate?: () => void;
};

/** Sidebar links for one panel, with the active item highlighted and marked `aria-current`. */
export function PanelNav({ area, onNavigate }: PanelNavProps) {
  const t = useTranslations("navigation");
  const pathname = usePathname();
  const config = panelConfigs[area];
  const active = findActiveNavItem(config, pathname);

  return (
    <nav
      aria-label={t("panels.navigationLabel", { panel: t(config.titleKey) })}
      className="grid gap-6"
    >
      {config.sections.map((section, index) => (
        <div key={section.titleKey ?? index} className="grid gap-1">
          {section.titleKey ? (
            <p className="px-3 pb-1 text-xs font-semibold tracking-wide text-muted-foreground uppercase">
              {t(section.titleKey)}
            </p>
          ) : null}
          <ul className="grid gap-1">
            {section.items.map((item) => {
              const isActive = item.href === active?.href;
              const Icon = item.icon;
              return (
                <li key={item.href}>
                  <Link
                    href={item.href}
                    onClick={onNavigate}
                    aria-current={isActive ? "page" : undefined}
                    className={cn(
                      "flex items-center gap-3 rounded-lg px-3 py-2 text-sm font-medium transition-colors",
                      isActive
                        ? "bg-sidebar-accent text-sidebar-accent-foreground"
                        : "text-sidebar-foreground/80 hover:bg-sidebar-accent/60 hover:text-sidebar-foreground",
                    )}
                  >
                    <Icon className="size-4 shrink-0" aria-hidden="true" />
                    {t(item.labelKey)}
                  </Link>
                </li>
              );
            })}
          </ul>
        </div>
      ))}
    </nav>
  );
}
