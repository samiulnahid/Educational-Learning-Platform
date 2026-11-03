import type { Metadata } from "next";
import { UsersIcon } from "lucide-react";

import { EmptyState } from "@/components/shared/empty-state";
import { PageHeader } from "@/components/shared/page-header";

export const metadata: Metadata = {
  title: "Dashboard",
};

export default function MarketingDashboardPage() {
  return (
    <div className="grid gap-8">
      <PageHeader title="Dashboard" description="Your marketing overview." />
      <EmptyState
        icon={UsersIcon}
        title="Nothing to show yet"
        description="Your students, referral details and coupons will appear here once those features are available."
      />
    </div>
  );
}
