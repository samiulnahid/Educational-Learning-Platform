import { ACADEMIC_ERROR_CODES, KIND_SEGMENTS, type NodeKind } from "@/features/academic/api";
import { type ApiErrorMessageKey, getUserFacingMessage, isApiError } from "@/lib/api/errors";

/**
 * Interface labels of the academic structure (L1.3). Stable API identifiers become message keys in
 * the `academic` namespace; dots and hyphens would nest or break keys, so they become `_`. Class names
 * are interface labels by grade (`academic.classes.grade9`), never stored text (L1-B §2).
 */
export function academicMessageKey(code: string): string {
  return code.replace(/[^A-Za-z0-9]/g, "_");
}

export const classLabelKey = (grade: number) => `classes.grade${grade}`;

/** The admin page of an item: `/admin/academic/subjects/{id}` and so on (the API's segments). */
export const nodeHref = (kind: NodeKind, id: string) =>
  `/admin/academic/${KIND_SEGMENTS[kind]}/${id}`;
export const classHref = (classId: string) => `/admin/academic/classes/${classId}`;

const KNOWN = new Set<string>(ACADEMIC_ERROR_CODES);

export function isAcademicErrorCode(code: string): boolean {
  return KNOWN.has(code);
}

/**
 * A message that is safe to show: for the academic error codes the interface's own bilingual text
 * (`academic.errors.<code>`), otherwise the shared API error message (client errors, 5xx, the API's
 * localized detail). Never stack traces or server internals.
 */
export function academicErrorMessage(
  error: unknown,
  t: (key: string) => string,
  tApi: (key: ApiErrorMessageKey) => string,
): string {
  if (isApiError(error) && isAcademicErrorCode(error.code)) {
    return t(`errors.${academicMessageKey(error.code)}`);
  }
  return getUserFacingMessage(error, tApi);
}

/** Whether a failed write lost against a newer change (reload, then try again). */
export const isConflict = (error: unknown) =>
  isApiError(error) &&
  (error.code === "academic.node.version_conflict" ||
    error.code === "academic.reorder.siblings_mismatch");
