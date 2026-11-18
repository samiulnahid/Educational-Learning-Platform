import type { ApiClient } from "@/lib/api/client";
import type { components, paths } from "@/lib/api/schema";
import {
  parseClasses,
  parseDetail,
  parseEditions,
  parseNodePage,
} from "@/features/academic/schemas";

/**
 * The academic structure administration API (L1.2a/L1.2b; docs/api/README.md). Every call needs
 * `academic.manage`; publishing and unpublishing also `academic.publish` — the API decides, never this
 * code. Types come from the generated OpenAPI schema; every answer is checked at runtime (as the roles
 * and audit modules do): anything else is `client.invalid_response`. Writes run in the browser through
 * `apiClient` (anti-forgery token, refresh on `401`) and carry the item's opaque `version`.
 */

type Schemas = components["schemas"];

export type EditionResponse =
  Schemas["LearningPlatform.Contracts.Academic.CurriculumEditionResponse"];
export type ClassSummary = Schemas["LearningPlatform.Contracts.Academic.ClassSummaryResponse"];
export type NodeSummary =
  Schemas["LearningPlatform.Contracts.Academic.AcademicNodeSummaryResponse"];
export type NodeDetail = Schemas["LearningPlatform.Contracts.Academic.AcademicNodeDetailResponse"];
export type TranslationResponse =
  Schemas["LearningPlatform.Contracts.Academic.AcademicTranslationResponse"];
export type AncestorResponse =
  Schemas["LearningPlatform.Contracts.Academic.AcademicAncestorResponse"];
export type TranslationInput =
  Schemas["LearningPlatform.Contracts.Academic.AcademicTranslationInput"];

export type Page<T> = {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
};

/** The four levels below a class, as the API names them (`kind`). */
export const NODE_KINDS = ["Subject", "Chapter", "Topic", "Subtopic"] as const;
export type NodeKind = (typeof NODE_KINDS)[number];

export const NODE_STATUSES = ["Draft", "Published", "Archived"] as const;
export type NodeStatus = (typeof NODE_STATUSES)[number];

export const SUBJECT_GROUPS = ["Science", "BusinessStudies", "Humanities"] as const;
export type SubjectGroup = (typeof SUBJECT_GROUPS)[number];

export const CONTENT_LANGUAGES = ["bn", "en"] as const;
export type ContentLanguage = (typeof CONTENT_LANGUAGES)[number];

/** The URL segment of each level (API and admin pages use the same plural names). */
export const KIND_SEGMENTS: Record<NodeKind, string> = {
  Subject: "subjects",
  Chapter: "chapters",
  Topic: "topics",
  Subtopic: "subtopics",
};

/** The level below each level; a subtopic has none. */
export const CHILD_KIND: Record<NodeKind, NodeKind | undefined> = {
  Subject: "Chapter",
  Chapter: "Topic",
  Topic: "Subtopic",
  Subtopic: undefined,
};

/** The page size of every academic list (the API's maximum is 100; a parent holds at most 100 children). */
export const ACADEMIC_PAGE_SIZE = 20;

/** A reorder sends all siblings at once, so the reorder view loads one page of up to 100. */
export const REORDER_PAGE_SIZE = 100;

/** The academic error codes the interface explains itself (`academic.errors.<code with "_">`). */
export const ACADEMIC_ERROR_CODES = [
  "academic.class.not_found",
  "academic.edition.not_found",
  "academic.edition.not_active",
  "academic.subject.not_found",
  "academic.chapter.not_found",
  "academic.topic.not_found",
  "academic.subtopic.not_found",
  "academic.node.parent_archived",
  "academic.subject.code_taken",
  "academic.subject.groups_not_allowed",
  "academic.node.version_conflict",
  "academic.node.invalid_transition",
  "academic.node.translation_required",
  "academic.node.archived_read_only",
  "academic.node.has_children",
  "academic.node.previously_published",
  "academic.node.referenced",
  "academic.node.child_limit_reached",
  "academic.translation.not_found",
  "academic.translation.required_language",
  "academic.reorder.siblings_mismatch",
] as const;

export const ACADEMIC_PATHS = {
  editions: "/api/v1/academic/editions",
  classes: "/api/v1/academic/classes",
  classSubjects: "/api/v1/academic/classes/{classId}/subjects",
  classSubjectsOrder: "/api/v1/academic/classes/{classId}/subjects/order",
  subject: "/api/v1/academic/subjects/{id}",
} as const satisfies Record<string, keyof paths>;

export type ListFilters = {
  page: number;
  pageSize?: number;
  status?: NodeStatus;
  missingLanguage?: ContentLanguage;
  /** Subjects only. */
  group?: SubjectGroup;
  /** Subjects only. */
  editionId?: string;
};

export type LifecycleOperation = "publish" | "unpublish" | "archive" | "restore";

const enc = encodeURIComponent;
const nodePath = (kind: NodeKind, id: string) =>
  `/api/v1/academic/${KIND_SEGMENTS[kind]}/${enc(id)}`;

/** The children route of a parent: `/subjects/{id}/chapters`, `/chapters/{id}/topics`, `/topics/{id}/subtopics`. */
function childrenPath(parentKind: NodeKind, parentId: string): string {
  const child = CHILD_KIND[parentKind];
  if (!child) throw new Error("A subtopic has no children.");
  return `${nodePath(parentKind, parentId)}/${KIND_SEGMENTS[child]}`;
}

function listQuery(filters: ListFilters) {
  return {
    page: filters.page,
    pageSize: filters.pageSize ?? ACADEMIC_PAGE_SIZE,
    status: filters.status,
    missingLanguage: filters.missingLanguage,
    group: filters.group,
    editionId: filters.editionId,
  };
}

type Signal = { signal?: AbortSignal };

export async function listEditions(client: Pick<ApiClient, "get">, options?: Signal) {
  return parseEditions(
    await client.get<unknown>(ACADEMIC_PATHS.editions, {
      query: { page: 1, pageSize: 100 },
      ...options,
    }),
  );
}

export async function listClasses(client: Pick<ApiClient, "get">, options?: Signal) {
  return parseClasses(
    await client.get<unknown>(ACADEMIC_PATHS.classes, {
      query: { page: 1, pageSize: 100 },
      ...options,
    }),
  );
}

export async function listSubjects(
  client: Pick<ApiClient, "get">,
  classId: string,
  filters: ListFilters,
  options?: Signal,
) {
  return parseNodePage(
    await client.get<unknown>(ACADEMIC_PATHS.classSubjects.replace("{classId}", enc(classId)), {
      query: listQuery(filters),
      ...options,
    }),
  );
}

export async function listChildren(
  client: Pick<ApiClient, "get">,
  parentKind: NodeKind,
  parentId: string,
  filters: ListFilters,
  options?: Signal,
) {
  return parseNodePage(
    await client.get<unknown>(childrenPath(parentKind, parentId), {
      query: listQuery({ ...filters, group: undefined, editionId: undefined }),
      ...options,
    }),
  );
}

export async function getNode(
  client: Pick<ApiClient, "get">,
  kind: NodeKind,
  id: string,
  options?: Signal,
) {
  return parseDetail(await client.get<unknown>(nodePath(kind, id), options));
}

export type CreateSubjectInput = {
  editionId: string;
  code: string;
  groups: SubjectGroup[];
  translations: TranslationInput[];
};

export async function createSubject(client: ApiClient, classId: string, input: CreateSubjectInput) {
  return parseDetail(
    await client.post<unknown>(
      ACADEMIC_PATHS.classSubjects.replace("{classId}", enc(classId)),
      input,
    ),
  );
}

/** A chapter under a subject, a topic under a chapter or a subtopic under a topic. */
export async function createChild(
  client: ApiClient,
  parentKind: NodeKind,
  parentId: string,
  translations: TranslationInput[],
) {
  return parseDetail(
    await client.post<unknown>(childrenPath(parentKind, parentId), { translations }),
  );
}

export async function updateSubject(
  client: ApiClient,
  id: string,
  input: { code: string; groups: SubjectGroup[]; version: string },
) {
  return parseDetail(await client.put<unknown>(nodePath("Subject", id), input));
}

/** Adds (`version` null) or replaces (the translation's own version) one translation. */
export async function saveTranslation(
  client: ApiClient,
  kind: NodeKind,
  id: string,
  language: ContentLanguage,
  input: { name: string; description: string | null; version: string | null },
) {
  return parseDetail(
    await client.put<unknown>(`${nodePath(kind, id)}/translations/${enc(language)}`, input),
  );
}

export async function removeTranslation(
  client: ApiClient,
  kind: NodeKind,
  id: string,
  language: ContentLanguage,
  version: string,
) {
  return parseDetail(
    await client.delete<unknown>(`${nodePath(kind, id)}/translations/${enc(language)}`, {
      query: { version },
    }),
  );
}

export async function changeLifecycle(
  client: ApiClient,
  kind: NodeKind,
  id: string,
  operation: LifecycleOperation,
  version: string,
) {
  return parseDetail(await client.post<unknown>(`${nodePath(kind, id)}/${operation}`, { version }));
}

/** Soft delete (`204`); the API refuses anything that was ever published or still has children. */
export async function deleteNode(client: ApiClient, kind: NodeKind, id: string, version: string) {
  await client.delete<unknown>(nodePath(kind, id), { query: { version } });
}

export type ReorderItem = { id: string; version: string };

export async function reorderSubjects(
  client: ApiClient,
  classId: string,
  editionId: string,
  items: ReorderItem[],
) {
  return parseNodePage(
    await client.put<unknown>(
      ACADEMIC_PATHS.classSubjectsOrder.replace("{classId}", enc(classId)),
      {
        editionId,
        items,
      },
    ),
  );
}

export async function reorderChildren(
  client: ApiClient,
  parentKind: NodeKind,
  parentId: string,
  items: ReorderItem[],
) {
  return parseNodePage(
    await client.put<unknown>(`${childrenPath(parentKind, parentId)}/order`, { items }),
  );
}
