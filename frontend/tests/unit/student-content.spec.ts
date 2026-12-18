import { expect, test } from "@playwright/test";

import {
  CONTENT_ACCESS,
  getMyContentItem,
  listMyContent,
  STUDENT_CONTENT_PAGE_SIZE,
  STUDENT_CONTENT_PATHS,
  SUBSCRIPTION_REQUIRED,
} from "@/features/student-content/api";
import { isSubscriptionRequired, myContentItemHref } from "@/features/student-content/labels";
import { studentContentKeys } from "@/features/student-content/queries";
import { createApiClient } from "@/lib/api/client";
import { ApiError, CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";

import bnStudent from "../../messages/bn/studentAcademic.json";
import enStudent from "../../messages/en/studentAcademic.json";
import { BASE_URL } from "./support/fake-api";

/** C.2: Student published-content reading — the API layer, its parsing, links, the locked error and the wording. */

const ID = "0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";
const CLASS_6 = "00000000-0000-7000-8000-000000001006";

const listItem = (access: string) => ({
  id: ID,
  contentType: "TextNote",
  anchorKind: "Chapter",
  anchorId: ID,
  access,
  kind: "Note",
  text: { title: "পাঠ", language: "bn", isFallback: false },
});
const detail = {
  id: ID,
  contentType: "TextNote",
  anchorKind: "Class",
  anchorId: CLASS_6,
  classId: CLASS_6,
  access: "Preview",
  title: "Lesson",
  body: "**Text**",
  language: "en",
  isFallback: true,
  publishedAt: "2026-12-14T08:00:00Z",
  kind: "Note",
  files: [],
};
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

test("a list and a lesson are read at their own routes, the list by anchor with one standard page", async () => {
  const { client, calls } = recordingClient((url) =>
    url.pathname === STUDENT_CONTENT_PATHS.items
      ? { status: 200, body: page(CONTENT_ACCESS.map(listItem)) }
      : { status: 200, body: detail },
  );

  const list = await listMyContent(client, "Chapter", ID, 2);
  const lesson = await getMyContentItem(client, ID);

  expect(calls.map((url) => url.pathname)).toEqual([
    "/api/v1/me/content",
    `/api/v1/me/content/items/${ID}`,
  ]);
  expect(Object.fromEntries(calls[0]!.searchParams)).toEqual({
    anchorKind: "Chapter",
    anchorId: ID,
    page: "2",
    pageSize: String(STUDENT_CONTENT_PAGE_SIZE),
  });
  expect(list.items.map((item) => item.access)).toEqual(["Preview", "Subscribed", "Locked"]);
  expect(lesson.body).toBe("**Text**");
  expect(lesson.isFallback).toBe(true);
});

test("an answer of the wrong shape is client.invalid_response (an unknown access, a missing title, no body)", async () => {
  for (const body of [
    page([listItem("Free")]),
    page([{ ...listItem("Preview"), text: { language: "bn", isFallback: false } }]),
  ]) {
    const { client } = recordingClient(() => ({ status: 200, body }));
    const error = await listMyContent(client, "Class", CLASS_6, 1).catch(
      (caught: unknown) => caught,
    );
    expect(isApiError(error) && error.code === CLIENT_ERROR_CODES.invalidResponse).toBe(true);
  }
  const { client } = recordingClient(() => ({ status: 200, body: { ...detail, body: undefined } }));
  const error = await getMyContentItem(client, ID).catch((caught: unknown) => caught);
  expect(isApiError(error) && error.code === CLIENT_ERROR_CODES.invalidResponse).toBe(true);
});

test("only 403 content.subscription_required is the locked state", () => {
  expect(SUBSCRIPTION_REQUIRED).toBe("content.subscription_required");
  expect(
    isSubscriptionRequired(new ApiError({ status: 403, code: SUBSCRIPTION_REQUIRED, title: "x" })),
  ).toBe(true);
  expect(
    isSubscriptionRequired(new ApiError({ status: 403, code: "auth.forbidden", title: "x" })),
  ).toBe(false);
  expect(
    isSubscriptionRequired(
      new ApiError({ status: 404, code: "content.item.not_found", title: "x" }),
    ),
  ).toBe(false);
  expect(isSubscriptionRequired(new Error("x"))).toBe(false);
});

test("links, keys and paths", () => {
  expect(myContentItemHref(ID)).toBe(`/student/content/${ID}`);
  expect(studentContentKeys.list("Topic", ID, 1)[0]).toBe(studentContentKeys.all[0]);
  expect(studentContentKeys.item(ID)).toEqual(["student-content", "item", ID]);
  expect(STUDENT_CONTENT_PATHS.item).toBe("/api/v1/me/content/items/{itemId}");
});

test("the lesson texts exist in both languages, differ, and promise nothing that does not exist", () => {
  for (const catalog of [enStudent, bnStudent]) {
    for (const access of CONTENT_ACCESS)
      expect(catalog.content.access[access], access).toBeTruthy();
    for (const key of [
      "show",
      "hide",
      "showFor",
      "hideFor",
      "lockedTitle",
      "lockedDescription",
      "lockedNote",
    ] as const)
      expect(catalog.content[key], key).toBeTruthy();
  }
  expect(bnStudent.content.lockedTitle).not.toBe(enStudent.content.lockedTitle);
  // No price, plan, payment or purchase is offered: subscriptions do not exist yet (milestone D).
  expect(enStudent.content.lockedDescription).toContain("not available");
  expect(JSON.stringify(enStudent.content)).not.toMatch(/৳|BDT|\bbuy\b|\bprice\b|\bpay\b/i);
  // The accessible name of the toggle contains its visible text (WCAG 2.5.3).
  expect(enStudent.content.showFor.toLowerCase()).toContain(enStudent.content.show.toLowerCase());
  expect(bnStudent.content.showFor).toContain(bnStudent.content.show);
});
