import {
  GraduationCapIcon,
  LayoutDashboardIcon,
  MegaphoneIcon,
  ShieldCheckIcon,
  type LucideIcon,
} from "lucide-react";

import type { PanelArea } from "@/lib/auth/roles";

/*
 * Navigation is defined here, per area, and nowhere else.
 * Rule: only add a link once its page exists. Future module pages are added together with the
 * module that builds them, so there are never dead links.
 */

export type NavLink = {
  title: string;
  href: string;
};

export type PanelNavItem = NavLink & {
  icon: LucideIcon;
};

export type PanelNavSection = {
  /** Optional visible group heading. */
  title?: string;
  items: readonly PanelNavItem[];
};

export type PanelConfig = {
  area: PanelArea;
  /** Shown in the sidebar header and as the first breadcrumb. */
  title: string;
  basePath: `/${PanelArea}`;
  icon: LucideIcon;
  sections: readonly PanelNavSection[];
};

/** Public header links. In-page anchors point at sections of the home page. */
export const publicNav: readonly NavLink[] = [
  { title: "About", href: "/#about" },
  { title: "Benefits", href: "/#benefits" },
  { title: "Features", href: "/#features" },
];

export const publicAuthLinks = {
  login: { title: "Log in", href: "/login" },
  register: { title: "Create account", href: "/register" },
} as const satisfies Record<string, NavLink>;

export const panelConfigs: Record<PanelArea, PanelConfig> = {
  student: {
    area: "student",
    title: "Student",
    basePath: "/student",
    icon: GraduationCapIcon,
    sections: [{ items: [{ title: "Dashboard", href: "/student", icon: LayoutDashboardIcon }] }],
  },
  admin: {
    area: "admin",
    title: "Admin",
    basePath: "/admin",
    icon: ShieldCheckIcon,
    sections: [{ items: [{ title: "Dashboard", href: "/admin", icon: LayoutDashboardIcon }] }],
  },
  marketing: {
    area: "marketing",
    title: "Marketing",
    basePath: "/marketing",
    icon: MegaphoneIcon,
    sections: [{ items: [{ title: "Dashboard", href: "/marketing", icon: LayoutDashboardIcon }] }],
  },
};

/** The nav item that matches the current path: exact match for the panel root, prefix match below it. */
export function findActiveNavItem(config: PanelConfig, pathname: string): PanelNavItem | undefined {
  const items = config.sections.flatMap((section) => section.items);
  return items
    .filter((item) =>
      item.href === config.basePath ? pathname === item.href : pathname.startsWith(item.href),
    )
    .sort((a, b) => b.href.length - a.href.length)[0];
}
