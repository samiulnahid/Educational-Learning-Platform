"use client";

import { useTranslations } from "next-intl";

import { RouteError } from "@/components/shared/route-error";

export default function StudentError({ error, retry }: { error: unknown; retry: () => void }) {
  const t = useTranslations("common.actions");
  return (
    <RouteError error={error} retry={retry} homeHref="/student" homeLabel={t("backToDashboard")} />
  );
}
