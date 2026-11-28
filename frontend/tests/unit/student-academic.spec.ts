import { expect, test } from "@playwright/test";

import { findActiveNavItem, panelConfigs } from "@/config/navigation";
import {
  getMySubject,
  listMyChapters,
  listMyClasses,
  listMySubjects,
  listMyTopics,
  MY_CLASSES_PAGE_SIZE,
  STUDENT_ACADEMIC_PATHS,
  STUDENT_PAGE_SIZE,
} from "@/features/student-academic/api";
import {
  isForbidden,
  isNotAvailable,
  myClassesHref,
  myClassHref,
  mySubjectHref,
} from "@/features/student-academic/labels";
import { studentAcademicKeys } from "@/features/student-academic/queries";
import { createApiClient } from "@/lib/api/client";
import { ApiError, CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";

import bnNavigation from "../../messages/bn/navigation.json";
import enNavigation from "../../messages/en/navigation.json";
import bnStudent from "../../messages/bn/studentAcademic.json";
import enStudent from "../../messages/en/studentAcademic.json";
import { BASE_URL } from "./support/fake-api";

/** C.1c: Student academic browsing — the API layer and its parsing, links, errors, navigation and wording. */

const ID = "0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";
const CLASS_6 = "00000000-0000-7000-8000-000000001006";
const text = (name: string, language = "bn", isFallback = false) => ({
  name,
  description: null,
  language,
  isFallback,
});
const page = <T>(items: T[]) => ({
  items,
  page: 1,
  pageSize: 20,
  totalCount: items.length,
  totalPages: 1,
});

function recordingClient(reply: (url: URL) => { status: number; body?: unknown }) {
  const calls: URL[] = [];
  const client = createApiClient({
    baseUrl: () => BASE_URL,
    fetch: async (input) => {
      const url = new URL(String(input));
      calls.push(url);
      const { status, body } = reply(url);
      return new Response(body === undefined ? null : JSON.stringify(body), {
        status,
        headers: {
          "Content-Type": status >= 400 ? "application/problem+json" : "application/json",
        },
      });
    },
  });
  return { client, calls };
}

const invalidResponse = (error: unknown) =>
  isApiError(error) && error.code === CLIENT_ERROR_CODES.invalidResponse && error.status === 200;

test.describe("API calls", () => {
  test("every level is read at its own route, with one page of the standard size", async () => {
    const { client, calls } = recordingClient((url) => {
      if (url.pathname.endsWith("/topics"))
        return {
          status: 200,
          body: page([
            { id: ID, text: text("টপিক"), subtopics: [{ id: ID, text: text("সাবটপিক") }] },
          ]),
        };
      if (url.pathname.endsWith("/chapters"))
        return { status: 200, body: page([{ id: ID, text: text("অধ্যায়") }]) };
      if (url.pathname === STUDENT_ACADEMIC_PATHS.classes)
        return { status: 200, body: page([{ id: CLASS_6, grade: 6 }]) };
      if (url.pathname.endsWith("/subjects"))
        return {
          status: 200,
          body: page([{ id: ID, classId: CLASS_6, text: text("বিষয়"), groups: [] }]),
        };
      return {
        status: 200,
        body: { id: ID, classId: CLASS_6, classGrade: 6, text: text("বিষয়"), groups: ["Science"] },
      };
    });

    await listMyClasses(client);
    await listMySubjects(client, CLASS_6, 2);
    await getMySubject(client, ID);
    await listMyChapters(client, ID, 3);
    const topics = await listMyTopics(client, ID, 1);

    expect(calls.map((url) => url.pathname)).toEqual([
      "/api/v1/me/academic/classes",
      `/api/v1/me/academic/classes/${CLASS_6}/subjects`,
      `/api/v1/me/academic/subjects/${ID}`,
      `/api/v1/me/academic/subjects/${ID}/chapters`,
      `/api/v1/me/academic/chapters/${ID}/topics`,
    ]);
    expect(Object.fromEntries(calls[0]!.searchParams)).toEqual({
      page: "1",
      pageSize: String(MY_CLASSES_PAGE_SIZE),
    });
    expect(Object.fromEntries(calls[1]!.searchParams)).toEqual({
      page: "2",
      pageSize: String(STUDENT_PAGE_SIZE),
    });
    expect(calls[2]!.search).toBe("");
    expect(Object.fromEntries(calls[3]!.searchParams)).toEqual({
      page: "3",
      pageSize: String(STUDENT_PAGE_SIZE),
    });
    expect(topics.items[0]!.subtopics.map((subtopic) => subtopic.text.name)).toEqual(["সাবটপিক"]);
  });

  test("no request ever carries a user id: the API takes the Student from the session", async () => {
    const { client, calls } = recordingClient(() => ({ status: 200, body: page([]) }));

    await listMyClasses(client);
    await listMySubjects(client, CLASS_6, 1);

    for (const url of calls) {
      expect([...url.searchParams.keys()].sort()).toEqual(["page", "pageSize"]);
      expect(url.pathname.startsWith("/api/v1/me/academic/")).toBe(true);
    }
  });

  test("a malformed answer is client.invalid_response, never a partial view", async () => {
    const missingText = recordingClient(() => ({
      status: 200,
      body: page([{ id: ID, classId: CLASS_6, groups: [] }]),
    }));
    expect(
      invalidResponse(
        await listMySubjects(missingText.client, CLASS_6, 1).catch((e: unknown) => e),
      ),
    ).toBe(true);

    const badGrade = recordingClient(() => ({
      status: 200,
      body: page([{ id: CLASS_6, grade: 13 }]),
    }));
    expect(invalidResponse(await listMyClasses(badGrade.client).catch((e: unknown) => e))).toBe(
      true,
    );

    const noSubtopics = recordingClient(() => ({
      status: 200,
      body: page([{ id: ID, text: text("টপিক") }]),
    }));
    expect(
      invalidResponse(await listMyTopics(noSubtopics.client, ID, 1).catch((e: unknown) => e)),
    ).toBe(true);
  });

  test("a refusal keeps the API's status and code", async () => {
    const refused = recordingClient(() => ({
      status: 404,
      body: { status: 404, code: "academic.subject.not_found", title: "x" },
    }));
    const error = await getMySubject(refused.client, ID).catch((caught: unknown) => caught);

    expect(
      isApiError(error) && error.status === 404 && error.code === "academic.subject.not_found",
    ).toBe(true);
    expect(isNotAvailable(error)).toBe(true);
    expect(isForbidden(error)).toBe(false);
  });
});

test.describe("errors and links", () => {
  test("404s are 'not available', 403 is 'forbidden', anything else is neither", () => {
    const error = (status: number, code: string) => new ApiError({ status, code, title: code });

    for (const code of [
      "academic.class.not_found",
      "academic.subject.not_found",
      "academic.chapter.not_found",
    ])
      expect(isNotAvailable(error(404, code))).toBe(true);
    expect(isForbidden(error(403, "auth.forbidden"))).toBe(true);
    expect(isNotAvailable(error(500, "server.error"))).toBe(false);
    expect(isForbidden(error(500, "server.error"))).toBe(false);
    expect(isNotAvailable(new Error("plain"))).toBe(false);
  });

  test("the links stay inside the Student panel", () => {
    expect(myClassesHref).toBe("/student/classes");
    expect(myClassHref(CLASS_6)).toBe(`/student/classes/${CLASS_6}`);
    expect(mySubjectHref(ID)).toBe(`/student/subjects/${ID}`);
  });

  test("query keys separate every level and page", () => {
    expect(studentAcademicKeys.subjects(CLASS_6, 1)).not.toEqual(
      studentAcademicKeys.subjects(CLASS_6, 2),
    );
    expect(studentAcademicKeys.topics(ID, 1)).not.toEqual(studentAcademicKeys.chapters(ID, 1));
    expect(studentAcademicKeys.subject(ID)[0]).toBe(studentAcademicKeys.all[0]);
  });
});

test.describe("navigation", () => {
  test("only the Student panel links to My classes, and it stays active on subject pages", () => {
    const student = panelConfigs.student;
    const item = student.sections
      .flatMap((section) => section.items)
      .find((entry) => entry.href === "/student/classes");
    expect(item?.labelKey).toBe("panels.myClasses");
    for (const area of ["admin", "marketing"] as const) {
      expect(
        panelConfigs[area].sections
          .flatMap((section) => section.items)
          .some((entry) => entry.href.startsWith("/student")),
      ).toBe(false);
    }

    expect(findActiveNavItem(student, "/student/classes")?.href).toBe("/student/classes");
    expect(findActiveNavItem(student, `/bn/student/classes/${CLASS_6}`)?.href).toBe(
      "/student/classes",
    );
    expect(findActiveNavItem(student, `/student/subjects/${ID}`)?.href).toBe("/student/classes");
    expect(findActiveNavItem(student, "/student")?.href).toBe("/student");
    expect(findActiveNavItem(student, "/student/security")?.href).toBe("/student/security");
  });

  test("the navigation label exists in both languages", () => {
    expect(enNavigation.panels.myClasses).toBe("My classes");
    expect(bnNavigation.panels.myClasses).toBe("আমার শ্রেণি");
  });
});

test.describe("wording", () => {
  test("without approved classes, both languages tell the Student to contact an Academic Admin", () => {
    expect(enStudent.classes.emptyDescription).toContain("Academic Admin");
    expect(bnStudent.classes.emptyDescription).toContain("একাডেমিক অ্যাডমিন");
  });

  test("the fallback note names the language, and placeholders match across languages", () => {
    const placeholders = (value: string) =>
      [...value.matchAll(/\{(\w+)\}/g)].map((match) => match[1]).sort();
    expect(placeholders(enStudent.fallback)).toEqual(["language"]);
    expect(placeholders(bnStudent.fallback)).toEqual(["language"]);
    expect(placeholders(bnStudent.subject.topicsLabel)).toEqual(
      placeholders(enStudent.subject.topicsLabel),
    );
    expect(placeholders(bnStudent.class.subjectsLabel)).toEqual(
      placeholders(enStudent.class.subjectsLabel),
    );
  });
});
