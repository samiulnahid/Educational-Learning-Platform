import {
  BookmarkIcon,
  BookOpenIcon,
  GraduationCapIcon,
  LibraryBigIcon,
  SchoolIcon,
  KeyRoundIcon,
  LayoutDashboardIcon,
  MegaphoneIcon,
  NotebookPenIcon,
  NotebookTextIcon,
  ScrollTextIcon,
  ShieldCheckIcon,
  ShieldUserIcon,
  TrendingUpIcon,
  type LucideIcon,
} from "lucide-react";

import { stripLocale } from "@/i18n/paths";
import { hasPermission, PERMISSIONS } from "@/lib/auth/permissions";
import type { PanelArea } from "@/lib/auth/roles";

/*
 * Navigation is defined here, per area, and nowhere else.
 * Rule: only add a link once its page exists. Future module pages are added together with the
 * module that builds them, so there are never dead links.
 *
 * Labels are message keys in the `navigation` namespace (messages/<locale>/navigation.json), never
 * literal text: components translate them with useTranslations("navigation").
 */

/** A key in messages/<locale>/navigation.json, e.g. "public.about". */
export type NavigationMessageKey = string;

export type NavLink = {
  labelKey: NavigationMessageKey;
  href: string;
};

export type PanelNavItem = NavLink & {
  icon: LucideIcon;
  /**
   * Shown only when the signed-in user's `/me` permissions include this code (S2.2). Hiding a link is
   * never authorization: the page checks the permission on the server, and the API on every request.
   */
  requiredPermission?: string;
  /** Further path prefixes that belong to this item (marked active there too), e.g. its detail pages. */
  matches?: string[];
};

export type PanelNavSection = {
  /** Optional visible group heading (message key). */
  titleKey?: NavigationMessageKey;
  items: readonly PanelNavItem[];
};

export type PanelConfig = {
  area: PanelArea;
  /** Panel name (message key), shown in the sidebar header and as the first breadcrumb. */
  titleKey: NavigationMessageKey;
  basePath: `/${PanelArea}`;
  icon: LucideIcon;
  sections: readonly PanelNavSection[];
};

/** Public header links. In-page anchors point at sections of the home page. */
export const publicNav: readonly NavLink[] = [
  { labelKey: "public.about", href: "/#about" },
  { labelKey: "public.benefits", href: "/#benefits" },
  { labelKey: "public.features", href: "/#features" },
];

/**
 * Account links on public pages. Only sign-in: accounts are created by invitation (security-zone
 * S1-E), so there is no public sign-up link. `/register` explains this and is linked from the login
 * page only.
 */
export const publicAuthLinks = {
  login: { labelKey: "auth.login", href: "/login" },
} as const satisfies Record<string, NavLink>;

export const panelConfigs: Record<PanelArea, PanelConfig> = {
  student: {
    area: "student",
    titleKey: "panels.student",
    basePath: "/student",
    icon: GraduationCapIcon,
    sections: [
      {
        items: [
          { labelKey: "panels.dashboard", href: "/student", icon: LayoutDashboardIcon },
          {
            labelKey: "panels.myClasses",
            href: "/student/classes",
            icon: BookOpenIcon,
            matches: ["/student/subjects"],
          },
          {
            labelKey: "panels.myProgress",
            href: "/student/progress",
            icon: TrendingUpIcon,
          },
          {
            labelKey: "panels.myMistakes",
            href: "/student/mistakes",
            icon: NotebookPenIcon,
            matches: ["/student/revision-attempts"],
          },
          { labelKey: "panels.myBookmarks", href: "/student/bookmarks", icon: BookmarkIcon },
          { labelKey: "panels.myNotes", href: "/student/notes", icon: NotebookTextIcon },
          { labelKey: "panels.security", href: "/student/security", icon: KeyRoundIcon },
        ],
      },
    ],
  },
  admin: {
    area: "admin",
    titleKey: "panels.admin",
    basePath: "/admin",
    icon: ShieldCheckIcon,
    sections: [
      {
        items: [
          { labelKey: "panels.dashboard", href: "/admin", icon: LayoutDashboardIcon },
          {
            labelKey: "panels.roles",
            href: "/admin/roles",
            icon: ShieldUserIcon,
            requiredPermission: PERMISSIONS.rolesManage,
          },
          {
            labelKey: "panels.audit",
            href: "/admin/audit-logs",
            icon: ScrollTextIcon,
            requiredPermission: PERMISSIONS.auditRead,
          },
          {
            labelKey: "panels.academic",
            href: "/admin/academic",
            icon: LibraryBigIcon,
            requiredPermission: PERMISSIONS.academicManage,
          },
          {
            labelKey: "panels.classAccess",
            href: "/admin/class-access",
            icon: SchoolIcon,
            requiredPermission: PERMISSIONS.usersManageClassAccess,
          },
          { labelKey: "panels.security", href: "/admin/security", icon: KeyRoundIcon },
        ],
      },
    ],
  },
  marketing: {
    area: "marketing",
    titleKey: "panels.marketing",
    basePath: "/marketing",
    icon: MegaphoneIcon,
    sections: [
      {
        items: [
          { labelKey: "panels.dashboard", href: "/marketing", icon: LayoutDashboardIcon },
          { labelKey: "panels.security", href: "/marketing/security", icon: KeyRoundIcon },
        ],
      },
    ],
  },
};

/**
 * The sections with only the items the user may see: an item with `requiredPermission` needs that
 * code in `permissions` (the user's `/me` permissions). Sections left empty are dropped.
 */
export function visibleSections(
  config: PanelConfig,
  permissions: readonly string[],
): PanelNavSection[] {
  return config.sections
    .map((section) => ({
      ...section,
      items: section.items.filter(
        (item) =>
          item.requiredPermission === undefined ||
          hasPermission({ permissions }, item.requiredPermission),
      ),
    }))
    .filter((section) => section.items.length > 0);
}

/** The nav item that matches the current path: exact match for the panel root, prefix match below it. */
export function findActiveNavItem(
  config: PanelConfig,
  rawPathname: string,
): PanelNavItem | undefined {
  // Panels are served at /student but rendered internally at /{locale}/student (proxy rewrite).
  // Comparing without the locale keeps the server render and the browser in agreement (F4.1 fix).
  const pathname = stripLocale(rawPathname);
  const items = config.sections.flatMap((section) => section.items);
  return items
    .filter((item) =>
      item.href === config.basePath
        ? pathname === item.href
        : pathname.startsWith(item.href) ||
          (item.matches ?? []).some((prefix) => pathname.startsWith(prefix)),
    )
    .sort((a, b) => b.href.length - a.href.length)[0];
}
