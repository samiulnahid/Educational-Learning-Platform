import type { ApiClient, ApiRequestOptions } from "@/lib/api/client";
import type { components } from "@/lib/api/schema";

/**
 * System endpoints (`/api/v1/system/*`): API reachability and dependency health.
 *
 * Types come from the generated OpenAPI schema (`npm run api:types`). Each function takes the
 * client to use: `serverApiClient` in Server Components, `apiClient` in the browser.
 */

type Schemas = components["schemas"];

export type SystemInfo = Schemas["LearningPlatform.Contracts.System.SystemInfoResponse"];
export type HealthReport = Schemas["LearningPlatform.Contracts.System.HealthReportResponse"];
export type HealthState = Schemas["LearningPlatform.Contracts.System.HealthState"];

type CallOptions = Pick<ApiRequestOptions, "signal" | "cache" | "next">;

export function getSystemInfo(client: ApiClient, options?: CallOptions): Promise<SystemInfo> {
  return client.get<SystemInfo>("/api/v1/system/info", options);
}

/** Always resolves with a report when the API answers; read `status` for the result. */
export function getSystemHealth(client: ApiClient, options?: CallOptions): Promise<HealthReport> {
  return client.get<HealthReport>("/api/v1/system/health", options);
}
