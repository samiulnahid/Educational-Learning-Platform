import type { Metadata } from "next";

import { PanelShell } from "@/components/layouts/panel-shell";
import { siteConfig } from "@/config/site";

export const metadata: Metadata = {
  title: { default: "Marketing", template: `%s · Marketing | ${siteConfig.name}` },
  robots: { index: false, follow: false },
};

export default function MarketingLayout({ children }: { children: React.ReactNode }) {
  return <PanelShell area="marketing">{children}</PanelShell>;
}
