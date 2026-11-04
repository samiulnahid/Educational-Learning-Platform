"use client";

import { usePathname } from "next/navigation";
import { useTranslations } from "next-intl";

import {
  Breadcrumb,
  BreadcrumbItem,
  BreadcrumbLink,
  BreadcrumbList,
  BreadcrumbPage,
  BreadcrumbSeparator,
} from "@/components/ui/breadcrumb";
import { findActiveNavItem, panelConfigs } from "@/config/navigation";
import { Link } from "@/i18n/link";
import type { PanelArea } from "@/lib/auth/roles";

/**
 * Breadcrumb foundation: panel → current navigation item. Deeper levels (e.g. Subject → Chapter)
 * are added by the modules that introduce nested pages.
 */
export function PanelBreadcrumbs({ area }: { area: PanelArea }) {
  const t = useTranslations("navigation");
  const tA11y = useTranslations("common.a11y");
  const pathname = usePathname();
  const config = panelConfigs[area];
  const active = findActiveNavItem(config, pathname);
  const panelName = t(config.titleKey);

  return (
    <Breadcrumb aria-label={tA11y("breadcrumb")}>
      <BreadcrumbList>
        <BreadcrumbItem>
          {active ? (
            <BreadcrumbLink asChild>
              <Link href={config.basePath}>{panelName}</Link>
            </BreadcrumbLink>
          ) : (
            <BreadcrumbPage>{panelName}</BreadcrumbPage>
          )}
        </BreadcrumbItem>
        {active ? (
          <>
            <BreadcrumbSeparator />
            <BreadcrumbItem>
              <BreadcrumbPage>{t(active.labelKey)}</BreadcrumbPage>
            </BreadcrumbItem>
          </>
        ) : null}
      </BreadcrumbList>
    </Breadcrumb>
  );
}
