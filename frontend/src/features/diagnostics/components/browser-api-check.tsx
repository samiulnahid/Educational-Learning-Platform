"use client";

import { useState } from "react";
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
        message: getUserFacingMessage(error),
        code: isApiError(error) ? error.code : undefined,
        reference: isApiError(error) ? error.correlationId : undefined,
      });
    }
  }

  return (
    <div className="space-y-4">
      <Button onClick={runCheck} disabled={state.status === "loading"}>
        <PlayIcon data-icon="inline-start" aria-hidden="true" />
        {state.status === "idle" ? "Run browser check" : "Run again"}
      </Button>
      {state.status === "loading" ? (
        <LoadingState label="Calling the API from the browser…" />
      ) : null}
      {state.status === "success" ? (
        <ApiCheckResult info={state.info} health={state.health} />
      ) : null}
      {state.status === "error" ? (
        <ErrorState
          title="The browser could not reach the API"
          message={`${state.message}${state.code ? ` (${state.code})` : ""}`}
          reference={state.reference}
          onRetry={runCheck}
          headingLevel="h3"
        />
      ) : null}
    </div>
  );
}
