import { z } from "@/lib/zod";

import type { AccountDetail, AccountPage, ClassAccessResponse } from "@/features/class-access/api";
import { ApiError, CLIENT_ERROR_CODES } from "@/lib/api/errors";

/**
 * Runtime checks of the class-access API's responses (S4.4, as Roles decision P9). A response of the
 * wrong shape becomes `client.invalid_response`: the page shows its error state with a retry, never
 * a partial or editable view. Extra fields are ignored.
 */

const ACCOUNT_STATUSES = ["Active", "Suspended", "Blocked", "Disabled"] as const;

const id = z.string().min(1);
const instant = z.string().min(1);
const distinct = (values: readonly string[]) => new Set(values).size === values.length;

const accountSchema = z.object({
  id,
  email: z.string().min(1),
  fullName: z.string(),
  role: z.string().min(1),
  status: z.enum(ACCOUNT_STATUSES),
  suspendedUntil: instant.nullish(),
  emailConfirmed: z.boolean(),
  invitationPending: z.boolean(),
});

const accountPageSchema = z.object({
  items: z.array(accountSchema),
  page: z.number().int().min(1),
  pageSize: z.number().int().min(1),
  totalCount: z.number().int().min(0),
  totalPages: z.number().int().min(0),
});

const accountDetailSchema = accountSchema.extend({
  statusReason: z.string().nullish(),
  lockedOutUntil: instant.nullish(),
});

const classAccessSchema = z
  .object({
    userId: id,
    role: z.enum(["AcademicAdmin", "Marketing", "Student"]),
    classIds: z.array(id).refine(distinct),
    effectiveClassIds: z.array(id).refine(distinct),
    student: z
      .object({ declaredClassId: id.nullish(), primaryClassId: id.nullish() })
      .nullable()
      .optional(),
  })
  // The server's effective classes are always a part of the stored ones; Student fields only for Students.
  .refine((value) => value.effectiveClassIds.every((classId) => value.classIds.includes(classId)))
  .refine((value) => (value.role === "Student") === (value.student != null));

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

export function parseAccountPage(data: unknown): AccountPage {
  parseOrThrow(accountPageSchema, data);
  return data as AccountPage;
}

export function parseAccountDetail(data: unknown): AccountDetail {
  parseOrThrow(accountDetailSchema, data);
  return data as AccountDetail;
}

export function parseClassAccess(data: unknown): ClassAccessResponse {
  parseOrThrow(classAccessSchema, data);
  return data as ClassAccessResponse;
}

/**
 * The editor's values: a subset of the canonical classes, without duplicates (mirrors the API's
 * request validation; the API stays the authority).
 */
export function createClassSetSchema(classIds: readonly string[]) {
  const known = new Set(classIds);
  return z.object({
    classIds: z
      .array(z.string())
      .max(classIds.length)
      .refine(distinct)
      .refine((values) => values.every((value) => known.has(value))),
  });
}

export type ClassSetValues = z.infer<ReturnType<typeof createClassSetSchema>>;
