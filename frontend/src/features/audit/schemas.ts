import { z } from "@/lib/zod";

import type { AuditFilters, AuditLogDetail, AuditLogPage } from "@/features/audit/api";
import { AUDIT_ACTIONS, AUDIT_ENTITY_TYPES, AUDIT_OUTCOMES } from "@/features/audit/labels";
import { ApiError, CLIENT_ERROR_CODES } from "@/lib/api/errors";

/**
 * Runtime checks of the audit API's responses and the filter form (S2.4).
 *
 * Responses (as S2.2, decision P9): a response of the wrong shape (or not JSON at all) becomes
 * `client.invalid_response`: the page shows its error state with a retry, never a partial view. The
 * action, outcome, role and entity type stay plain strings, so codes newer than this frontend are
 * shown as themselves instead of failing the page. Extra fields are ignored.
 *
 * The filter form mirrors the API's query validation (S2.3, decision D4); the API stays the
 * authority.
 */

/** A GUID in its canonical text form (any version: the backend's ids are not all RFC 4122). */
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const EMPTY_GUID = "00000000-0000-0000-0000-000000000000";

/** The stored lengths of `entity_type` and `entity_id` (AuditLog.EntityTypeMaxLength, …). */
export const ENTITY_TYPE_MAX_LENGTH = 100;
export const ENTITY_ID_MAX_LENGTH = 100;

const guid = z.string().regex(GUID);
const instant = z.string().refine((value) => !Number.isNaN(Date.parse(value)));
const optionalText = z
  .string()
  .nullish()
  .transform((value) => value ?? null);

const summarySchema = z.object({
  id: guid,
  occurredAt: instant,
  action: z.string().min(1),
  outcome: z.string().min(1),
  actorUserId: guid.nullish().transform((value) => value ?? null),
  actorRole: optionalText,
  entityType: optionalText,
  entityId: optionalText,
});

/** Any JSON value (objects, arrays, text, numbers, booleans); `null` when absent. */
const json = z
  .unknown()
  .optional()
  .transform((value) => value ?? null);

const detailSchema = summarySchema.extend({
  ipAddress: optionalText,
  userAgent: optionalText,
  correlationId: optionalText,
  changes: json,
  metadata: json,
});

/** A page: at most the requested page size, ids unique, and the page size the API used. */
function pageSchema(pageSize: number) {
  return z
    .object({
      items: z.array(summarySchema).max(pageSize),
      nextCursor: z
        .string()
        .min(1)
        .nullish()
        .transform((value) => value ?? null),
      pageSize: z.literal(pageSize),
    })
    .refine((page) => new Set(page.items.map((item) => item.id)).size === page.items.length);
}

export function parseAuditLogPage(data: unknown, pageSize: number): AuditLogPage {
  return parseOrThrow(pageSchema(pageSize), data);
}

export function parseAuditLogDetail(data: unknown): AuditLogDetail {
  return parseOrThrow(detailSchema, data) as AuditLogDetail;
}

function parseOrThrow<T>(schema: z.ZodType<T>, data: unknown): T {
  const result = schema.safeParse(data);
  if (result.success) return result.data;
  throw new ApiError({
    status: 200,
    code: CLIENT_ERROR_CODES.invalidResponse,
    title: "The server returned an invalid response",
    cause: result.error,
  });
}

// ---- Filter form ------------------------------------------------------------------------------

export type AuditFilterValidationKey =
  "actorInvalid" | "entityIdTooLong" | "entityIdNeedsType" | "dateInvalid" | "toBeforeFrom";

/** The form's values: every field a string, `""` meaning "no filter". Dates are `YYYY-MM-DD` (UTC). */
export type AuditFilterValues = {
  action: "" | (typeof AUDIT_ACTIONS)[number];
  outcome: "" | (typeof AUDIT_OUTCOMES)[number];
  actorUserId: string;
  entityType: "" | (typeof AUDIT_ENTITY_TYPES)[number];
  entityId: string;
  from: string;
  to: string;
};

export const EMPTY_AUDIT_FILTERS: AuditFilterValues = {
  action: "",
  outcome: "",
  actorUserId: "",
  entityType: "",
  entityId: "",
  from: "",
  to: "",
};

const DATE = /^\d{4}-\d{2}-\d{2}$/;

/** A real calendar date in `YYYY-MM-DD` (what `<input type="date">` produces). */
export function isCalendarDate(value: string): boolean {
  if (!DATE.test(value)) return false;
  const date = new Date(`${value}T00:00:00Z`);
  return !Number.isNaN(date.getTime()) && date.toISOString().startsWith(value);
}

export function createAuditFilterSchema(t: (key: AuditFilterValidationKey) => string) {
  const date = z
    .string()
    .refine((value) => value === "" || isCalendarDate(value), t("dateInvalid"));
  return z
    .object({
      action: z.union([z.literal(""), z.enum(AUDIT_ACTIONS)]),
      outcome: z.union([z.literal(""), z.enum(AUDIT_OUTCOMES)]),
      actorUserId: z
        .string()
        .trim()
        .refine(
          (value) => value === "" || (GUID.test(value) && value !== EMPTY_GUID),
          t("actorInvalid"),
        ),
      entityType: z.union([z.literal(""), z.enum(AUDIT_ENTITY_TYPES)]),
      entityId: z.string().trim().max(ENTITY_ID_MAX_LENGTH, t("entityIdTooLong")),
      from: date,
      to: date,
    })
    .refine((values) => values.entityId === "" || values.entityType !== "", {
      path: ["entityId"],
      message: t("entityIdNeedsType"),
    })
    .refine(
      (values) =>
        !isCalendarDate(values.from) || !isCalendarDate(values.to) || values.from <= values.to,
      { path: ["to"], message: t("toBeforeFrom") },
    );
}

/**
 * The last instant of a UTC day for the inclusive `to` filter, at the API's precision: .NET reads 7
 * fractional digits (100 ns ticks) and PostgreSQL keeps microseconds, so an event at 23:59:59.9995
 * is still inside the day (`.999` would leave out its last half millisecond).
 */
export const END_OF_UTC_DAY = "T23:59:59.9999999Z";

/**
 * The API's filters for valid form values: empty fields are left out; `from` is the start of its
 * UTC day and `to` the end of its UTC day (both inclusive, as the API compares them).
 */
export function toAuditFilters(values: AuditFilterValues): AuditFilters {
  const filters: AuditFilters = {};
  if (values.action) filters.action = values.action;
  if (values.outcome) filters.outcome = values.outcome;
  const actor = values.actorUserId.trim();
  if (actor) filters.actorUserId = actor.toLowerCase();
  if (values.entityType) filters.entityType = values.entityType;
  const entityId = values.entityId.trim();
  if (entityId) filters.entityId = entityId;
  if (values.from) filters.from = `${values.from}T00:00:00.000Z`;
  if (values.to) filters.to = `${values.to}${END_OF_UTC_DAY}`;
  return filters;
}

export const DATE_FILTER_FIELDS = ["from", "to"] as const;

export type DateFilterField = (typeof DATE_FILTER_FIELDS)[number];

/**
 * The date fields whose input the browser could not read (`validity.badInput`, for example a date
 * typed only partly). Such a field's value is `""`, which would otherwise mean "no filter": it must
 * be reported as an invalid date instead.
 */
export function unreadableDateFields(
  validity: Partial<Record<DateFilterField, Pick<ValidityState, "badInput"> | undefined>>,
): DateFilterField[] {
  return DATE_FILTER_FIELDS.filter((field) => validity[field]?.badInput === true);
}

/** Whether any filter is set. */
export const hasAuditFilters = (filters: AuditFilters) => Object.keys(filters).length > 0;
