import type { Metadata } from "next";
import { LayoutGridIcon } from "lucide-react";

import { EmptyState } from "@/components/shared/empty-state";
import { PageHeader } from "@/components/shared/page-header";

export const metadata: Metadata = {
  title: "Dashboard",
};

export default function AdminDashboardPage() {
  return (
    <div className="grid gap-8">
      <PageHeader title="Dashboard" description="Platform administration overview." />
      <EmptyState
        icon={LayoutGridIcon}
        title="No management tools yet"
        description="Academic, content, user and subscription management will appear here as each platform module is enabled."
      />
    </div>
  );
}
