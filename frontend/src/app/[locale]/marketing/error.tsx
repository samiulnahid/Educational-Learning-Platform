"use client";

import { useTranslations } from "next-intl";

import { RouteError } from "@/components/shared/route-error";

export default function MarketingError({ error, retry }: { error: unknown; retry: () => void }) {
  const t = useTranslations("common.actions");
  return (
    <RouteError
      error={error}
      retry={retry}
      homeHref="/marketing"
      homeLabel={t("backToDashboard")}
    />
  );
}
