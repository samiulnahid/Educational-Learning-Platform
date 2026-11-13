import type { ApiClient } from "@/lib/api/client";
import type { components, paths } from "@/lib/api/schema";
import { parseAuditLogDetail, parseAuditLogPage } from "@/features/audit/schemas";

/**
 * The audit-log read API (SZ-07, S2.3; security-zone §9). Both endpoints require `audit.read`, which
 * only SuperAdmin holds; the API decides, never this code. Types come from the generated OpenAPI
 * schema. Responses are checked at runtime (as S2.2, decision P9): anything else is
 * `client.invalid_response`. Read-only: there is nothing to change, export or delete.
 */

type Schemas = components["schemas"];

export type AuditLogSummary = Schemas["LearningPlatform.Contracts.Audit.AuditLogSummaryResponse"];
export type AuditLogDetail = Schemas["LearningPlatform.Contracts.Audit.AuditLogDetailResponse"];
export type AuditLogPage = Schemas["LearningPlatform.Contracts.Audit.AuditLogPageResponse"];

export const AUDIT_PATHS = {
  list: "/api/v1/audit-logs",
  detail: "/api/v1/audit-logs/{id}",
} as const satisfies Record<string, keyof paths>;

/** The page size limits of the API (default 20, 1–100) and the sizes offered by the page. */
export const AUDIT_PAGE_SIZES = [20, 50, 100] as const;
export const AUDIT_DEFAULT_PAGE_SIZE = 20;
export const AUDIT_MAX_PAGE_SIZE = 100;

/** The API's filters, already validated and converted (see `toAuditFilters`). Absent = no filter. */
export type AuditFilters = {
  action?: string;
  outcome?: string;
  actorUserId?: string;
  entityType?: string;
  entityId?: string;
  /** UTC ISO 8601 with `Z`, inclusive. */
  from?: string;
  /** UTC ISO 8601 with `Z`, inclusive. */
  to?: string;
};

export type AuditListRequest = {
  filters: AuditFilters;
  pageSize: number;
  /** The previous page's `nextCursor`, unchanged; absent for the first page. */
  cursor?: string;
};

type ReadOptions = { signal?: AbortSignal };

/**
 * `GET /api/v1/audit-logs`: newest first, summary fields only. The cursor is opaque and only valid
 * with the same filters, so the filters are always sent along with it.
 */
export async function listAuditLogs(
  client: Pick<ApiClient, "get">,
  { filters, pageSize, cursor }: AuditListRequest,
  options?: ReadOptions,
): Promise<AuditLogPage> {
  const data = await client.get<unknown>(AUDIT_PATHS.list, {
    ...options,
    query: { ...filters, pageSize, cursor },
  });
  return parseAuditLogPage(data, pageSize);
}

/** `GET /api/v1/audit-logs/{id}`: every field; `404 audit.log.not_found` for an unknown id. */
export async function getAuditLog(
  client: Pick<ApiClient, "get">,
  id: string,
  options?: ReadOptions,
): Promise<AuditLogDetail> {
  const data = await client.get<unknown>(
    AUDIT_PATHS.detail.replace("{id}", encodeURIComponent(id)),
    options,
  );
  return parseAuditLogDetail(data);
}

/** Error codes of the audit API the page handles itself. */
export const AUDIT_ERROR_CODES = {
  cursorInvalid: "audit.cursor_invalid",
  notFound: "audit.log.not_found",
} as const;
