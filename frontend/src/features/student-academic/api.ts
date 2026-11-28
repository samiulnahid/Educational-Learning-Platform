import type { ApiClient } from "@/lib/api/client";
import type { components, paths } from "@/lib/api/schema";
import type { Page } from "@/features/academic/api";
import {
  parseMyChapterPage,
  parseMyClassPage,
  parseMySubjectDetail,
  parseMySubjectPage,
  parseMyTopicPage,
} from "@/features/student-academic/schemas";

/**
 * Student academic browsing (C.1c; API C.1a, docs/api/README.md): the published structure of the
 * signed-in Student's approved classes, loaded level by level (classes → subjects → chapters →
 * topics with their subtopics). The API decides everything: who may call (Student role only), which
 * classes the Student has (approved access, active account, confirmed email) and what is visible
 * (published items with published ancestors). This code only displays the answers; hiding or
 * showing something here is never authorization. Types come from the generated OpenAPI schema and
 * every answer is checked at runtime (`client.invalid_response` otherwise).
 */

type Schemas = components["schemas"];

export type MyClass = Schemas["LearningPlatform.Contracts.Academic.StudentClassResponse"];
export type MyText = Schemas["LearningPlatform.Contracts.Academic.StudentAcademicTextResponse"];
export type MySubject = Schemas["LearningPlatform.Contracts.Academic.StudentSubjectResponse"];
export type MySubjectDetail =
  Schemas["LearningPlatform.Contracts.Academic.StudentSubjectDetailResponse"];
export type MyChapter = Schemas["LearningPlatform.Contracts.Academic.StudentChapterResponse"];
export type MyTopic = Schemas["LearningPlatform.Contracts.Academic.StudentTopicResponse"];
export type MySubtopic = Schemas["LearningPlatform.Contracts.Academic.StudentSubtopicResponse"];

export type { Page };

export const STUDENT_ACADEMIC_PATHS = {
  classes: "/api/v1/me/academic/classes",
  classSubjects: "/api/v1/me/academic/classes/{classId}/subjects",
  subject: "/api/v1/me/academic/subjects/{subjectId}",
  subjectChapters: "/api/v1/me/academic/subjects/{subjectId}/chapters",
  chapterTopics: "/api/v1/me/academic/chapters/{chapterId}/topics",
} as const satisfies Record<string, keyof paths>;

/** The page size of every Student list (the API allows 1–100; a topic carries at most 100 subtopics). */
export const STUDENT_PAGE_SIZE = 20;

/** A Student has at most eight classes (Classes 5–12), so one page always holds them all. */
export const MY_CLASSES_PAGE_SIZE = 20;

type Signal = { signal?: AbortSignal };

const enc = encodeURIComponent;
const pageQuery = (page: number, pageSize = STUDENT_PAGE_SIZE) => ({ page, pageSize });

export async function listMyClasses(client: Pick<ApiClient, "get">, options?: Signal) {
  return parseMyClassPage(
    await client.get<unknown>(STUDENT_ACADEMIC_PATHS.classes, {
      query: pageQuery(1, MY_CLASSES_PAGE_SIZE),
      ...options,
    }),
  );
}

export async function listMySubjects(
  client: Pick<ApiClient, "get">,
  classId: string,
  page: number,
  options?: Signal,
) {
  return parseMySubjectPage(
    await client.get<unknown>(
      STUDENT_ACADEMIC_PATHS.classSubjects.replace("{classId}", enc(classId)),
      {
        query: pageQuery(page),
        ...options,
      },
    ),
  );
}

export async function getMySubject(
  client: Pick<ApiClient, "get">,
  subjectId: string,
  options?: Signal,
) {
  return parseMySubjectDetail(
    await client.get<unknown>(
      STUDENT_ACADEMIC_PATHS.subject.replace("{subjectId}", enc(subjectId)),
      options,
    ),
  );
}

export async function listMyChapters(
  client: Pick<ApiClient, "get">,
  subjectId: string,
  page: number,
  options?: Signal,
) {
  return parseMyChapterPage(
    await client.get<unknown>(
      STUDENT_ACADEMIC_PATHS.subjectChapters.replace("{subjectId}", enc(subjectId)),
      { query: pageQuery(page), ...options },
    ),
  );
}

export async function listMyTopics(
  client: Pick<ApiClient, "get">,
  chapterId: string,
  page: number,
  options?: Signal,
) {
  return parseMyTopicPage(
    await client.get<unknown>(
      STUDENT_ACADEMIC_PATHS.chapterTopics.replace("{chapterId}", enc(chapterId)),
      { query: pageQuery(page), ...options },
    ),
  );
}
