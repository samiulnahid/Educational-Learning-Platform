import type { ReactNode } from "react";
import { useTranslations } from "next-intl";

import { PanelNav } from "@/components/layouts/panel-nav";
import { PanelTopbar } from "@/components/layouts/panel-topbar";
import { SiteLogo } from "@/components/layouts/site-logo";
import { MAIN_CONTENT_ID, SkipLink } from "@/components/layouts/skip-link";
import { panelConfigs } from "@/config/navigation";
import type { PanelArea } from "@/lib/auth/roles";
import type { CurrentUser } from "@/services/auth";

type PanelShellProps = {
  area: PanelArea;
  /** The signed-in user, from the layout's `requirePanel` (server-side `GET /me`). */
  user: CurrentUser;
  children: ReactNode;
};

/**
 * Shared layout of the Student, Admin and Marketing panels: a fixed sidebar from `lg` upwards,
 * a drawer below it, a sticky top bar and the page content area.
 *
 * The panel layouts check the session and role before rendering it (`requirePanel`, S1.7b). That
 * decides what is shown, not what is allowed: the API authorizes every request.
 */
export function PanelShell({ area, user, children }: PanelShellProps) {
  const t = useTranslations("navigation");
  const config = panelConfigs[area];

  return (
    <div className="min-h-dvh bg-muted/30 lg:grid lg:grid-cols-[16rem_1fr]">
      <SkipLink />

      <aside className="hidden border-r bg-sidebar text-sidebar-foreground lg:sticky lg:top-0 lg:flex lg:h-dvh lg:flex-col">
        <div className="flex h-16 items-center border-b px-4">
          <SiteLogo href={config.basePath} label={t(config.titleKey)} />
        </div>
        <div className="flex-1 overflow-y-auto p-3">
          <PanelNav area={area} permissions={user.permissions} />
        </div>
      </aside>

      <div className="flex min-w-0 flex-col">
        <PanelTopbar area={area} user={user} />
        <main
          id={MAIN_CONTENT_ID}
          tabIndex={-1}
          className="flex-1 px-4 py-6 outline-none sm:px-6 lg:px-8 lg:py-8"
        >
          <div className="mx-auto w-full max-w-6xl">{children}</div>
        </main>
      </div>
    </div>
  );
}
