import type { Metadata } from "next";

import { PanelShell } from "@/components/layouts/panel-shell";
import { siteConfig } from "@/config/site";

export const metadata: Metadata = {
  title: { default: "Admin", template: `%s · Admin | ${siteConfig.name}` },
  robots: { index: false, follow: false },
};

export default function AdminLayout({ children }: { children: React.ReactNode }) {
  return <PanelShell area="admin">{children}</PanelShell>;
}
