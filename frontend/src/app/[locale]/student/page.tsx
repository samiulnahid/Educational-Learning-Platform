import type { Metadata } from "next";
import { BookOpenIcon } from "lucide-react";

import { EmptyState } from "@/components/shared/empty-state";
import { PageHeader } from "@/components/shared/page-header";

export const metadata: Metadata = {
  title: "Dashboard",
};

export default function StudentDashboardPage() {
  return (
    <div className="grid gap-8">
      <PageHeader title="Dashboard" description="Your learning overview." />
      <EmptyState
        icon={BookOpenIcon}
        title="Nothing to show yet"
        description="Your subjects, lessons and progress will appear here once learning content is available for your class."
      />
    </div>
  );
}
