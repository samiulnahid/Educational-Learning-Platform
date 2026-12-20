import {
  type MistakePage,
  type MistakeSummary,
  parseMistakePage,
  parseMistakeSummary,
  parseRevisionAttempt,
  type RevisionAttempt,
} from "@/features/student-mistakes/schemas";
import type { ApiClient } from "@/lib/api/client";
import type { paths } from "@/lib/api/schema";

/**
 * My mistakes and revision practice (L8a; docs/api/README.md). The signed-in Student's own MCQ mistakes in the classes
 * the API currently approves, one per question version, and revision attempts of the open ones. The API decides
 * everything: who may call (Student role only), which classes count, which test answers are released, which mistakes
 * can be practised (never a question reserved for tests; a subscription or the free-preview exception), the question
 * selection and the grading. This code only displays its answers. Never cached by the browser (`no-store`).
 */

export const MISTAKE_PATHS = {
  summary: "/api/v1/me/mistakes/summary",
  mistakes: "/api/v1/me/mistakes",
  startRevision: "/api/v1/me/revision-attempts",
  revision: "/api/v1/me/revision-attempts/{attemptId}",
  submitRevision: "/api/v1/me/revision-attempts/{attemptId}/submit",
} as const satisfies Record<string, keyof paths>;

export const MISTAKE_PAGE_SIZE = 20;

/** The error codes the mistake views explain themselves (`studentMistakes.errors.<code with "_">`). */
export const MISTAKE_ERROR_CODES = [
  "assessment.revision.no_questions",
  "assessment.revision.not_found",
  "assessment.revision.already_submitted",
  "assessment.revision.invalid_answer",
  "assessment.revision.questions_changed",
  "content.subscription_required",
] as const;

export type MistakeStatusFilter = "Open" | "Resolved" | null;

type Signal = { signal?: AbortSignal };

const revisionPath = (id: string) =>
  MISTAKE_PATHS.revision.replace("{attemptId}", encodeURIComponent(id));

export async function getMyMistakeSummary(
  client: Pick<ApiClient, "get">,
  options?: Signal,
): Promise<MistakeSummary> {
  return parseMistakeSummary(await client.get<unknown>(MISTAKE_PATHS.summary, options));
}

export async function listMyMistakes(
  client: Pick<ApiClient, "get">,
  filter: { classId: string; status: MistakeStatusFilter; page: number },
  options?: Signal,
): Promise<MistakePage> {
  return parseMistakePage(
    await client.get<unknown>(MISTAKE_PATHS.mistakes, {
      query: {
        classId: filter.classId,
        ...(filter.status ? { status: filter.status } : {}),
        page: filter.page,
        pageSize: MISTAKE_PAGE_SIZE,
      },
      ...options,
    }),
  );
}

/** Starts a revision of the class's open mistakes, or answers the one already in progress. */
export async function startRevision(
  client: Pick<ApiClient, "post">,
  input: { classId: string; questionCount: number },
): Promise<RevisionAttempt> {
  return parseRevisionAttempt(await client.post<unknown>(MISTAKE_PATHS.startRevision, input));
}

export async function getRevision(
  client: Pick<ApiClient, "get">,
  id: string,
  options?: Signal,
): Promise<RevisionAttempt> {
  return parseRevisionAttempt(await client.get<unknown>(revisionPath(id), options));
}

export async function submitRevision(
  client: Pick<ApiClient, "post">,
  id: string,
  answers: { position: number; optionIds: string[] }[],
): Promise<RevisionAttempt> {
  return parseRevisionAttempt(
    await client.post<unknown>(
      MISTAKE_PATHS.submitRevision.replace("{attemptId}", encodeURIComponent(id)),
      { answers },
    ),
  );
}
