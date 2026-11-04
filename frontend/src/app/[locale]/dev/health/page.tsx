import type { Metadata } from "next";
import { connection } from "next/server";
import { getTranslations } from "next-intl/server";
import { Suspense } from "react";

import { ErrorState } from "@/components/shared/error-state";
import { getConfiguredApiBaseUrl } from "@/config/env";
import { LoadingState } from "@/components/shared/loading-state";
import { PageHeader } from "@/components/shared/page-header";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { ApiCheckResult } from "@/features/diagnostics/components/api-check-result";
import { BrowserApiCheck } from "@/features/diagnostics/components/browser-api-check";
import { serverApiClient } from "@/lib/api/server";
import { getUserFacingMessage, isApiError } from "@/lib/api/errors";
import { getSystemHealth, getSystemInfo } from "@/services/system";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "dev.health" });
  return { title: t("metaTitle") };
}

export default async function DevHealthPage({ params }: { params: Promise<{ locale: string }> }) {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "dev.health" });
  const apiBaseUrl = getConfiguredApiBaseUrl();
  return (
    <div className="space-y-8">
      <PageHeader title={t("title")} description={t("description")} />

      <div className="grid gap-6 lg:grid-cols-2">
        <Card>
          <CardHeader>
            <CardTitle>
              <h2>{t("server.title")}</h2>
            </CardTitle>
            <CardDescription>{t("server.description")}</CardDescription>
          </CardHeader>
          <CardContent>
            <section aria-label={t("server.sectionLabel")} data-testid="server-check">
              <Suspense fallback={<LoadingState label={t("server.loading")} />}>
                <ServerApiCheck />
              </Suspense>
            </section>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>
              <h2>{t("browser.title")}</h2>
            </CardTitle>
            <CardDescription>
              {t.rich("browser.description", {
                url: apiBaseUrl ?? t("browser.notConfigured"),
                code: (chunks) => (
                  <code translate={apiBaseUrl ? "no" : undefined} className="font-mono text-xs">
                    {chunks}
                  </code>
                ),
              })}
            </CardDescription>
          </CardHeader>
          <CardContent>
            <section aria-label={t("browser.sectionLabel")} data-testid="browser-check">
              <BrowserApiCheck />
            </section>
          </CardContent>
        </Card>
      </div>
    </div>
  );
}

/** Runs at request time (never during the build), so it always reflects the live API. */
async function ServerApiCheck() {
  await connection();
  const t = await getTranslations("dev.health.server");
  const tErrors = await getTranslations("common.apiErrors");

  const result = await Promise.all([
    getSystemInfo(serverApiClient, { cache: "no-store" }),
    getSystemHealth(serverApiClient, { cache: "no-store" }),
  ]).then(
    ([info, health]) => ({ ok: true as const, info, health }),
    (error: unknown) => ({ ok: false as const, error }),
  );

  if (!result.ok) {
    const { error } = result;
    return (
      <ErrorState
        title={t("errorTitle")}
        message={
          <>
            {getUserFacingMessage(error, tErrors)}
            {isApiError(error) ? (
              <>
                {" ("}
                <code translate="no">{error.code}</code>
                {")"}
              </>
            ) : null}
          </>
        }
        reference={isApiError(error) ? error.correlationId : undefined}
        headingLevel="h3"
      />
    );
  }

  return <ApiCheckResult info={result.info} health={result.health} />;
}
