import type { Metadata } from "next";

import { PanelShell } from "@/components/layouts/panel-shell";
import { siteConfig } from "@/config/site";

export const metadata: Metadata = {
  title: { default: "Student", template: `%s · Student | ${siteConfig.name}` },
  robots: { index: false, follow: false },
};

export default function StudentLayout({ children }: { children: React.ReactNode }) {
  return <PanelShell area="student">{children}</PanelShell>;
}
