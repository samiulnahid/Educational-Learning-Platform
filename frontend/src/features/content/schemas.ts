import { z } from "@/lib/zod";

import { parseOrThrow } from "@/features/academic/schemas";

/**
 * Runtime checks of the content API's answers (as the academic module does): a response of the wrong
 * shape becomes `client.invalid_response`, so a page shows its error state instead of a partial view.
 * Then the form schemas, mirroring the API's request validation (the API stays the authority).
 */

const nullableString = z.string().nullable().optional();

const anchorKind = z.enum(["Class", "Subject", "Chapter", "Topic", "Subtopic"]);
const versionState = z.enum([
  "Draft",
  "Submitted",
  "Retracted",
  "RevisionRequested",
  "Published",
  "Superseded",
  "Withdrawn",
  "Archived",
]);

/** L2.1: the kind of a lesson (see LESSON_KINDS in api.ts). */
const lessonKind = z.enum([
  "Note",
  "Overview",
  "LearningObjectives",
  "Explanation",
  "Definition",
  "Formula",
  "FormulaSheet",
  "Example",
  "Application",
  "CommonMistakes",
  "StepByStep",
]);

const itemSummarySchema = z.object({
  id: z.string().min(1),
  // L4/L6.2: a question is a content item too (its label is the title); every other type is refused.
  contentType: z.enum(["TextNote", "McqQuestion", "CqQuestion", "Video"]),
  anchorKind,
  anchorId: z.string().min(1),
  classId: z.string().min(1),
  status: z.enum(["Active", "Archived"]),
  publishedVersionId: nullableString,
  isPreview: z.boolean(),
  title: nullableString,
  titleLanguage: nullableString,
  createdAt: z.string(),
  version: z.string().min(1),
  // L2.1: the kind of the item's lesson (null for questions); its position among the lessons of its anchor.
  kind: lessonKind.nullable().optional(),
  sortOrder: z.number().int().default(0),
});

/** OB-61: one file of a version, as metadata (unknown fields such as storage details are dropped). */
const assetSchema = z.object({
  id: z.string().min(1),
  versionId: z.string().min(1),
  kind: z.enum(["Pdf", "Png", "Jpeg", "Webp"]),
  fileName: z.string().min(1),
  sizeBytes: z.number().int().min(1),
  sha256: z.string().regex(/^[0-9a-f]{64}$/),
  createdBy: z.string().min(1),
  createdAt: z.string(),
});

/** L4: a text in one language of a question part (option, explanation). */
const questionTextSchema = z.object({ languageCode: z.string().min(1), text: z.string() });

/** L4: the question part of a version (admin only: it carries the answer key). */
const questionSchema = z.object({
  difficulty: z.enum(["Easy", "Medium", "Hard"]),
  tags: z.array(z.string()),
  options: z.array(
    z.object({
      id: z.string().min(1),
      position: z.number().int().min(1),
      isCorrect: z.boolean(),
      texts: z.array(questionTextSchema),
    }),
  ),
  explanations: z.array(questionTextSchema),
});

/** L6.2: the CQ of a version (admin only: it carries the model answers and marking guides). */
const cqQuestionSchema = z.object({
  difficulty: z.enum(["Easy", "Medium", "Hard"]),
  tags: z.array(z.string()),
  totalMarks: z.number().int().min(0),
  parts: z.array(
    z.object({
      id: z.string().min(1),
      position: z.number().int().min(1),
      marks: z.number().int().min(1),
      prompts: z.array(questionTextSchema),
      modelAnswers: z.array(questionTextSchema),
      markingGuides: z.array(questionTextSchema),
    }),
  ),
});

/**
 * L3.1: the video of a version. The provider's own id is never sent; `uploadExpiresAt` only while the upload is
 * awaited. Statuses: Reserved (being prepared), AwaitingUpload, Processing, Ready, Failed, Abandoned.
 */
const videoSchema = z.object({
  id: z.string().min(1),
  status: z.enum(["Reserved", "AwaitingUpload", "Processing", "Ready", "Failed", "Abandoned"]),
  failureCode: z
    .enum(["ProviderError", "TooLarge", "TooLong", "Missing", "NotAttached"])
    .nullable()
    .optional(),
  maxBytes: z.number().int().min(1),
  maxDurationSeconds: z.number().int().min(1),
  sizeBytes: z.number().int().min(0).nullable().optional(),
  durationSeconds: z.number().int().min(0).nullable().optional(),
  uploadExpiresAt: nullableString,
  statusChangedAt: z.string(),
  readyAt: nullableString,
});

const videoUploadSchema = z.object({
  video: videoSchema,
  uploadUrl: z.string().min(1),
  uploadExpiresAt: z.string(),
});

const videoPreviewSchema = z.object({
  provider: z.string().min(1),
  url: z.string().min(1),
  expiresAt: z.string(),
});

const versionSchema = z.object({
  id: z.string().min(1),
  number: z.number().int().min(1),
  state: versionState,
  authorId: z.string().min(1),
  sourceVersionId: nullableString,
  requiredLanguageCode: nullableString,
  createdAt: z.string(),
  submittedAt: nullableString,
  retractedAt: nullableString,
  publishedAt: nullableString,
  supersededAt: nullableString,
  withdrawnAt: nullableString,
  withdrawnBy: nullableString,
  withdrawalCategory: z
    .enum(["FactualError", "Inappropriate", "Copyright", "Other"])
    .nullable()
    .optional(),
  withdrawalReason: nullableString,
  archivedAt: nullableString,
  // The languages the version has text in; always sent.
  languages: z.array(z.string().min(1)),
  // The full text: in an item response only for the open (Draft, Submitted) and the Published version, `null` for
  // the others (read on demand with GET …/versions/{versionId}, which always sends it).
  translations: z
    .array(z.object({ languageCode: z.string().min(1), title: z.string(), body: z.string() }))
    .nullable(),
  decisions: z.array(
    z.object({
      id: z.string().min(1),
      kind: z.enum(["Approved", "RevisionRequested", "Restored"]),
      actorId: z.string().min(1),
      text: nullableString,
      createdAt: z.string(),
    }),
  ),
  version: z.string().min(1),
  // L2.1: the kind of a TextNote version (null for questions; absent in answers from an older API).
  kind: lessonKind.nullable().optional(),
  // OB-61: file metadata only (never bytes or storage locations). Absent in answers from an older API.
  assets: z.array(assetSchema).default([]),
  // L4: the question of an McqQuestion version (null for a TextNote, and for a version whose text is not sent).
  question: questionSchema.nullable().optional(),
  // L6.2: the CQ of a CqQuestion version (null otherwise, and for a version whose text is not sent).
  cqQuestion: cqQuestionSchema.nullable().optional(),
  // L3.1: the video of a Video version (null otherwise, and while none is attached).
  video: videoSchema.nullable().optional(),
});

const itemDetailSchema = z.object({ item: itemSummarySchema, versions: z.array(versionSchema) });

const itemPageSchema = z.object({
  items: z.array(itemSummarySchema),
  page: z.number().int(),
  pageSize: z.number().int(),
  totalCount: z.number().int(),
  totalPages: z.number().int(),
});

export type ContentItemSummary = z.infer<typeof itemSummarySchema>;
export type ContentVersion = z.infer<typeof versionSchema>;
export type ContentItemDetail = z.infer<typeof itemDetailSchema>;
export type ContentItemPage = z.infer<typeof itemPageSchema>;

export type ContentAsset = z.infer<typeof assetSchema>;
export type McqQuestion = z.infer<typeof questionSchema>;
export type CqQuestion = z.infer<typeof cqQuestionSchema>;
export type ContentVideo = z.infer<typeof videoSchema>;
export type ContentVideoUpload = z.infer<typeof videoUploadSchema>;
export type ContentVideoPreview = z.infer<typeof videoPreviewSchema>;
export type VideoStatus = ContentVideo["status"];

export const parseVideo = (data: unknown) => parseOrThrow(videoSchema, data);
export const parseVideoUpload = (data: unknown) => parseOrThrow(videoUploadSchema, data);
export const parseVideoPreview = (data: unknown) => parseOrThrow(videoPreviewSchema, data);

const duplicatesSchema = z.array(
  z.object({ itemId: z.string().min(1), title: nullableString, languageCode: z.string().min(1) }),
);
export type QuestionDuplicate = z.infer<typeof duplicatesSchema>[number];
export const parseDuplicates = (data: unknown) => parseOrThrow(duplicatesSchema, data);

/** L2.1: the lessons of an anchor in order, as far as the caller can see them, with the order's token. */
const lessonOrderSchema = z.object({
  anchorKind,
  anchorId: z.string().min(1),
  items: z.array(itemSummarySchema),
  version: z.string().min(1),
});
export type LessonOrder = z.infer<typeof lessonOrderSchema>;
export const parseLessonOrder = (data: unknown) => parseOrThrow(lessonOrderSchema, data);

export const parseItemDetail = (data: unknown) => parseOrThrow(itemDetailSchema, data);
export const parseVersion = (data: unknown) => parseOrThrow(versionSchema, data);
export const parseAsset = (data: unknown) => parseOrThrow(assetSchema, data);
export const parseItemPage = (data: unknown) => parseOrThrow(itemPageSchema, data);

// ---- Forms (the API's limits: TextNoteText) ----------------------------------------------------------

export const TITLE_MAX_LENGTH = 200;
export const BODY_MAX_LENGTH = 50_000;
export const DECISION_TEXT_MAX_LENGTH = 2000;

export type ContentValidationKey =
  | "titleRequired"
  | "titleTooLong"
  | "bodyRequired"
  | "bodyTooLong"
  | "textRequired"
  | "textTooLong"
  | "translationIncomplete"
  | "defaultLanguageRequired"
  | "categoryRequired";

/** Characters as the API counts them: after trimming and Unicode NFC normalization. */
export const normalized = (value: string) => value.trim().normalize("NFC");

/** One language of a TextNote; both fields empty means "no translation in this language". */
const languageSchema = z.object({ title: z.string(), body: z.string() });

/**
 * The editor: one title and Markdown body per content language. A language is either complete (title and
 * body) or left empty; the platform default language is required (it is needed to submit), the
 * others are optional (C1).
 */
export function createTextNoteSchema(
  t: (key: ContentValidationKey) => string,
  languages: readonly string[],
  defaultLanguage: string,
) {
  return z
    .object({ translations: z.record(z.string(), languageSchema) })
    .superRefine((values, context) => {
      for (const language of languages) {
        const entry = values.translations[language] ?? { title: "", body: "" };
        const title = normalized(entry.title);
        const body = normalized(entry.body);
        const empty = title.length === 0 && body.length === 0;
        if (empty && language !== defaultLanguage) continue;
        if (title.length === 0) {
          context.addIssue({
            code: "custom",
            path: ["translations", language, "title"],
            message: t(
              language === defaultLanguage && empty ? "defaultLanguageRequired" : "titleRequired",
            ),
          });
        } else if (title.length > TITLE_MAX_LENGTH) {
          context.addIssue({
            code: "custom",
            path: ["translations", language, "title"],
            message: t("titleTooLong"),
          });
        }
        if (body.length === 0) {
          context.addIssue({
            code: "custom",
            path: ["translations", language, "body"],
            message: t("bodyRequired"),
          });
        } else if (body.length > BODY_MAX_LENGTH) {
          context.addIssue({
            code: "custom",
            path: ["translations", language, "body"],
            message: t("bodyTooLong"),
          });
        }
      }
    });
}

export type TextNoteFormValues = { translations: Record<string, { title: string; body: string }> };

/** The translations to send: every complete language, normalized as the API normalizes them. */
export function toTranslationInputs(values: TextNoteFormValues, languages: readonly string[]) {
  return languages.flatMap((languageCode) => {
    const entry = values.translations[languageCode];
    if (!entry) return [];
    const title = normalized(entry.title);
    const body = normalized(entry.body);
    return title.length > 0 && body.length > 0 ? [{ languageCode, title, body }] : [];
  });
}

/** A reason or comment (1–2,000 characters after normalization). */
export function createDecisionTextSchema(t: (key: ContentValidationKey) => string) {
  return z
    .string()
    .transform(normalized)
    .refine((value) => value.length > 0, t("textRequired"))
    .refine((value) => value.length <= DECISION_TEXT_MAX_LENGTH, t("textTooLong"));
}
