import {
  type AttemptHistoryPage,
  type ClassProgress,
  type ProgressSummary,
  parseAttemptHistory,
  parseClassProgress,
  parseProgressSummary,
} from "@/features/student-progress/schemas";
import type { ApiClient } from "@/lib/api/client";
import type { paths } from "@/lib/api/schema";

/**
 * Student results and progress (L7a; docs/api/README.md). Read-only views of the signed-in Student's own practice-quiz
 * and test results in the classes the API currently approves. The API decides everything: who may call (Student role
 * only), which classes count, what is visible, and whether a test's results are released; this code only displays its
 * answers. Never cached by the browser (the API answers `no-store`).
 */

export const PROGRESS_PATHS = {
  summary: "/api/v1/me/progress",
  classProgress: "/api/v1/me/progress/classes/{classId}",
  attempts: "/api/v1/me/attempts",
} as const satisfies Record<string, keyof paths>;

export const ATTEMPT_PAGE_SIZE = 20;

export type AttemptKindFilter = "Quiz" | "Test" | null;

type Signal = { signal?: AbortSignal };

export async function getMyProgress(
  client: Pick<ApiClient, "get">,
  options?: Signal,
): Promise<ProgressSummary> {
  return parseProgressSummary(await client.get<unknown>(PROGRESS_PATHS.summary, options));
}

export async function getMyClassProgress(
  client: Pick<ApiClient, "get">,
  classId: string,
  options?: Signal,
): Promise<ClassProgress> {
  return parseClassProgress(
    await client.get<unknown>(
      PROGRESS_PATHS.classProgress.replace("{classId}", encodeURIComponent(classId)),
      options,
    ),
  );
}

export async function listMyAttempts(
  client: Pick<ApiClient, "get">,
  filter: { kind: AttemptKindFilter; classId: string | null; page: number },
  options?: Signal,
): Promise<AttemptHistoryPage> {
  return parseAttemptHistory(
    await client.get<unknown>(PROGRESS_PATHS.attempts, {
      query: {
        ...(filter.kind ? { kind: filter.kind } : {}),
        ...(filter.classId ? { classId: filter.classId } : {}),
        page: filter.page,
        pageSize: ATTEMPT_PAGE_SIZE,
      },
      ...options,
    }),
  );
}
