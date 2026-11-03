import type { Metadata } from "next";
import { connection } from "next/server";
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

export const metadata: Metadata = {
  title: "API connection check",
};

export default function DevHealthPage() {
  return (
    <div className="space-y-8">
      <PageHeader
        title="API connection check"
        description="Development only. Verifies that the frontend reaches the API from the server and from the browser. Shows sanitized status information only."
      />

      <div className="grid gap-6 lg:grid-cols-2">
        <Card>
          <CardHeader>
            <CardTitle>
              <h2>Server → API</h2>
            </CardTitle>
            <CardDescription>
              Next.js server rendering, through the server API client.
            </CardDescription>
          </CardHeader>
          <CardContent>
            <section aria-label="Server-side check" data-testid="server-check">
              <Suspense fallback={<LoadingState label="Calling the API from the server…" />}>
                <ServerApiCheck />
              </Suspense>
            </section>
          </CardContent>
        </Card>

        <Card>
          <CardHeader>
            <CardTitle>
              <h2>Browser → API</h2>
            </CardTitle>
            <CardDescription>
              A cross-origin request from this page to{" "}
              <code className="font-mono text-xs">
                {getConfiguredApiBaseUrl() ?? "(not configured)"}
              </code>
              , allowed by the API&apos;s CORS policy.
            </CardDescription>
          </CardHeader>
          <CardContent>
            <section aria-label="Browser-side check" data-testid="browser-check">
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
        title="The server could not reach the API"
        message={`${getUserFacingMessage(error)}${isApiError(error) ? ` (${error.code})` : ""}`}
        reference={isApiError(error) ? error.correlationId : undefined}
        headingLevel="h3"
      />
    );
  }

  return <ApiCheckResult info={result.info} health={result.health} />;
}
