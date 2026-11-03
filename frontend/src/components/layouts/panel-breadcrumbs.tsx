"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";

import {
  Breadcrumb,
  BreadcrumbItem,
  BreadcrumbLink,
  BreadcrumbList,
  BreadcrumbPage,
  BreadcrumbSeparator,
} from "@/components/ui/breadcrumb";
import { findActiveNavItem, panelConfigs } from "@/config/navigation";
import type { PanelArea } from "@/lib/auth/roles";

/**
 * Breadcrumb foundation: panel → current navigation item. Deeper levels (e.g. Subject → Chapter)
 * are added by the modules that introduce nested pages.
 */
export function PanelBreadcrumbs({ area }: { area: PanelArea }) {
  const pathname = usePathname();
  const config = panelConfigs[area];
  const active = findActiveNavItem(config, pathname);

  return (
    <Breadcrumb>
      <BreadcrumbList>
        <BreadcrumbItem>
          {active ? (
            <BreadcrumbLink asChild>
              <Link href={config.basePath}>{config.title}</Link>
            </BreadcrumbLink>
          ) : (
            <BreadcrumbPage>{config.title}</BreadcrumbPage>
          )}
        </BreadcrumbItem>
        {active ? (
          <>
            <BreadcrumbSeparator />
            <BreadcrumbItem>
              <BreadcrumbPage>{active.title}</BreadcrumbPage>
            </BreadcrumbItem>
          </>
        ) : null}
      </BreadcrumbList>
    </Breadcrumb>
  );
}
