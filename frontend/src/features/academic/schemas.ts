import { z } from "@/lib/zod";

import type {
  ClassSummary,
  EditionResponse,
  NodeDetail,
  NodeSummary,
  Page,
} from "@/features/academic/api";
import { ApiError, CLIENT_ERROR_CODES } from "@/lib/api/errors";

/**
 * Runtime checks of the academic API's answers (as the roles and audit modules do): a response of
 * the wrong shape becomes `client.invalid_response`, so a page shows its error state instead of a
 * partial view. Extra fields are ignored. Then the form schemas, mirroring the API's request
 * validation (the API stays the authority; its field errors are shown as well).
 */

const nullableString = z.string().nullable().optional();

const nodeSummarySchema = z.object({
  id: z.string().min(1),
  kind: z.enum(["Subject", "Chapter", "Topic", "Subtopic"]),
  parentId: nullableString,
  classId: z.string().min(1),
  editionId: z.string().min(1),
  code: nullableString,
  groups: z.array(z.string()),
  displayOrder: z.number().int(),
  status: z.enum(["Draft", "Published", "Archived"]),
  visibility: z.enum(["Visible", "HiddenByAncestor", "NotPublished"]),
  name: nullableString,
  nameLanguage: nullableString,
  isNameFallback: z.boolean(),
  translationLanguages: z.array(z.string()),
  missingLanguages: z.array(z.string()),
  requiredMissing: z.array(z.string()),
  childCount: z.number().int(),
  version: z.string().min(1),
  createdAt: z.string(),
  updatedAt: nullableString,
});

const detailSchema = z.object({
  node: nodeSummarySchema,
  translations: z.array(
    z.object({
      languageCode: z.string().min(1),
      name: z.string(),
      description: nullableString,
      version: z.string().min(1),
    }),
  ),
  publishedAt: nullableString,
  firstPublishedAt: nullableString,
  ancestors: z.array(
    z.object({ kind: z.string().min(1), id: z.string().min(1), name: nullableString }),
  ),
});

export const pageOf = <T extends z.ZodType>(item: T) =>
  z.object({
    items: z.array(item),
    page: z.number().int(),
    pageSize: z.number().int(),
    totalCount: z.number().int(),
    totalPages: z.number().int(),
  });

const classSchema = z.object({
  id: z.string().min(1),
  grade: z.number().int().min(5).max(12),
  supportsGroups: z.boolean(),
  subjectCounts: z.object({
    draft: z.number().int(),
    published: z.number().int(),
    archived: z.number().int(),
  }),
});

const editionSchema = z.object({
  id: z.string().min(1),
  code: z.string().min(1),
  label: z.string().min(1),
  board: z.string().min(1),
  stream: z.string().min(1),
  primaryLanguageCode: z.string().min(1),
  status: z.string().min(1),
  isProvisional: z.boolean(),
  officialTitle: nullableString,
  officialYear: z.number().int().nullable().optional(),
});

export const parseNodePage = (data: unknown) =>
  parseOrThrow(pageOf(nodeSummarySchema), data) as Page<NodeSummary>;
export const parseDetail = (data: unknown) => parseOrThrow(detailSchema, data) as NodeDetail;
export const parseClasses = (data: unknown) =>
  parseOrThrow(pageOf(classSchema), data) as Page<ClassSummary>;
export const parseEditions = (data: unknown) =>
  parseOrThrow(pageOf(editionSchema), data) as Page<EditionResponse>;

export function parseOrThrow<T>(schema: z.ZodType<T>, data: unknown): T {
  const result = schema.safeParse(data);
  if (result.success) return result.data;
  throw new ApiError({
    status: 200,
    code: CLIENT_ERROR_CODES.invalidResponse,
    title: "The server returned an invalid response",
    cause: result.error,
  });
}

// ---- Forms (the API's limits: L1-B §14) --------------------------------------------------------------

export const NAME_MAX_LENGTH = 200;
export const DESCRIPTION_MAX_LENGTH = 2000;
export const CODE_MAX_LENGTH = 30;

/** The API's subject code pattern, after upper-casing (the API upper-cases too). */
export const SUBJECT_CODE_PATTERN = /^[A-Z0-9][A-Z0-9-]{0,29}$/;

export type AcademicValidationKey =
  "nameRequired" | "nameTooLong" | "descriptionTooLong" | "codeRequired" | "codeInvalid";

/** Characters as the API counts them: after trimming and Unicode NFC normalization. */
const normalized = (value: string) => value.trim().normalize("NFC");

function nameSchema(t: (key: AcademicValidationKey) => string, required: boolean) {
  return z
    .string()
    .transform(normalized)
    .refine((value) => !required || value.length > 0, t("nameRequired"))
    .refine((value) => value.length <= NAME_MAX_LENGTH, t("nameTooLong"));
}

function descriptionSchema(t: (key: AcademicValidationKey) => string) {
  return z
    .string()
    .transform(normalized)
    .refine((value) => value.length <= DESCRIPTION_MAX_LENGTH, t("descriptionTooLong"));
}

/** One translation: a name (1–200 characters) and an optional description (at most 2,000). */
export function createTranslationSchema(t: (key: AcademicValidationKey) => string) {
  return z.object({ name: nameSchema(t, true), description: descriptionSchema(t) });
}

export type TranslationValues = z.input<ReturnType<typeof createTranslationSchema>>;

/**
 * A new item: the Bangla name is required (the edition's primary language and the platform default,
 * so it is needed to publish); English is optional. Subjects add a code and groups.
 */
export function createNodeSchema(t: (key: AcademicValidationKey) => string, withCode: boolean) {
  return z.object({
    code: withCode
      ? z
          .string()
          .transform((value) => value.trim().toUpperCase())
          .refine((value) => value.length > 0, t("codeRequired"))
          .refine(
            (value) => value.length === 0 || SUBJECT_CODE_PATTERN.test(value),
            t("codeInvalid"),
          )
      : z.string().optional(),
    groups: z.array(z.string()),
    bnName: nameSchema(t, true),
    bnDescription: descriptionSchema(t),
    enName: nameSchema(t, false),
    enDescription: descriptionSchema(t),
  });
}

export type NodeFormValues = z.input<ReturnType<typeof createNodeSchema>>;
export type NodeFormOutput = z.output<ReturnType<typeof createNodeSchema>>;

export function createSubjectSettingsSchema(t: (key: AcademicValidationKey) => string) {
  return z.object({
    code: z
      .string()
      .transform((value) => value.trim().toUpperCase())
      .refine((value) => value.length > 0, t("codeRequired"))
      .refine((value) => value.length === 0 || SUBJECT_CODE_PATTERN.test(value), t("codeInvalid")),
    groups: z.array(z.string()),
  });
}

export type SubjectSettingsValues = z.input<ReturnType<typeof createSubjectSettingsSchema>>;
