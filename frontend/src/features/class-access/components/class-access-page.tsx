"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";
import { MousePointerClickIcon } from "lucide-react";

import { EmptyState } from "@/components/shared/empty-state";
import { PageHeader } from "@/components/shared/page-header";
import type { AccountSummary } from "@/features/class-access/api";
import { AccountPanel } from "@/features/class-access/components/account-panel";
import { AccountPicker } from "@/features/class-access/components/account-picker";

/**
 * Admin › Class access (S4.4, SZ-04; `/admin/class-access`). The page route has already checked
 * `users.manage-class-access` on the server, so this renders only for SuperAdmin; the API checks it
 * again on every request. Pick an account on the left (stacked above on small screens), then see and
 * change its classes on the right.
 */
export function ClassAccessPage() {
  const t = useTranslations("classAccess");
  const [selected, setSelected] = useState<AccountSummary>();
  return (
    <div className="grid gap-8">
      <PageHeader title={t("page.title")} description={t("page.description")} />
      <div className="grid gap-8 lg:grid-cols-[minmax(0,22rem)_minmax(0,1fr)]">
        <AccountPicker selectedId={selected?.id} onSelect={setSelected} />
        {selected ? (
          <AccountPanel key={selected.id} account={selected} />
        ) : (
          <EmptyState
            icon={MousePointerClickIcon}
            title={t("account.noneSelectedTitle")}
            description={t("account.noneSelectedDescription")}
          />
        )}
      </div>
    </div>
  );
}
