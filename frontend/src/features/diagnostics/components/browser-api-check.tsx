"use client";

import { useState } from "react";
import { useTranslations } from "next-intl";
import { PlayIcon } from "lucide-react";

import { ErrorState } from "@/components/shared/error-state";
import { LoadingState } from "@/components/shared/loading-state";
import { Button } from "@/components/ui/button";
import { ApiCheckResult } from "@/features/diagnostics/components/api-check-result";
import { apiClient } from "@/lib/api/client";
import { getUserFacingMessage, isApiError } from "@/lib/api/errors";
import {
  getSystemHealth,
  getSystemInfo,
  type HealthReport,
  type SystemInfo,
} from "@/services/system";

type CheckState =
  | { status: "idle" }
  | { status: "loading" }
  | { status: "success"; info: SystemInfo; health: HealthReport }
  | { status: "error"; message: string; code?: string; reference?: string };

/**
 * Calls the API directly from the browser (cross-origin, with credentials), which exercises
 * NEXT_PUBLIC_API_BASE_URL and the API's CORS policy. Started by a button rather than an effect.
 */
export function BrowserApiCheck() {
  const [state, setState] = useState<CheckState>({ status: "idle" });
  const t = useTranslations("dev.health.browser");
  const tErrors = useTranslations("common.apiErrors");

  async function runCheck() {
    setState({ status: "loading" });
    try {
      const [info, health] = await Promise.all([
        getSystemInfo(apiClient),
        getSystemHealth(apiClient),
      ]);
      setState({ status: "success", info, health });
    } catch (error) {
      setState({
        status: "error",
        message: getUserFacingMessage(error, tErrors),
        code: isApiError(error) ? error.code : undefined,
        reference: isApiError(error) ? error.correlationId : undefined,
      });
    }
  }

  return (
    <div className="space-y-4">
      <Button onClick={runCheck} disabled={state.status === "loading"}>
        <PlayIcon data-icon="inline-start" aria-hidden="true" />
        {state.status === "idle" ? t("run") : t("runAgain")}
      </Button>
      {state.status === "loading" ? <LoadingState label={t("loading")} /> : null}
      {state.status === "success" ? (
        <ApiCheckResult info={state.info} health={state.health} />
      ) : null}
      {state.status === "error" ? (
        <ErrorState
          title={t("errorTitle")}
          message={
            <>
              {state.message}
              {state.code ? (
                <>
                  {" ("}
                  <code translate="no">{state.code}</code>
                  {")"}
                </>
              ) : null}
            </>
          }
          reference={state.reference}
          onRetry={runCheck}
          headingLevel="h3"
        />
      ) : null}
    </div>
  );
}
