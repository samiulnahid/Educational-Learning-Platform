import { expect, test } from "@playwright/test";

import {
  CONTENT_ACCESS,
  getMyContentItem,
  listMyContent,
  RATE_LIMIT_EXCEEDED,
  requestMyVideoPlayback,
  STUDENT_CONTENT_PAGE_SIZE,
  STUDENT_CONTENT_PATHS,
  SUBSCRIPTION_REQUIRED,
  VIDEO_PLAYBACK_NOT_READY,
  VIDEO_PROVIDER_UNAVAILABLE,
} from "@/features/student-content/api";
import { groupLessonsByKind } from "@/features/student-content/components/student-content";
import {
  isOpenablePlayback,
  isSubscriptionRequired,
  myContentItemHref,
  playbackProblem,
} from "@/features/student-content/labels";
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
  const methods: string[] = [];
  const client = createApiClient({
    baseUrl: () => BASE_URL,
    fetch: async (input, init) => {
      const url = new URL(String(input));
      calls.push(url);
      methods.push(init?.method ?? "GET");
      const { status, body } = reply(url);
      return new Response(body === undefined ? null : JSON.stringify(body), {
        status,
        headers: {
          "Content-Type": status >= 400 ? "application/problem+json" : "application/json",
        },
      });
    },
  });
  return { client, calls, methods };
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

// ---- L3.2b-1: video lessons and playback ----------------------------------------------------------------

const playback = {
  provider: "Fake",
  url: "fake://preview/0123456789abcdef0123456789abcdef",
  expiresAt: "2026-12-19T10:10:00Z",
};

test("a video lesson is parsed in a list and as a lesson; another content type is refused", async () => {
  const video = { ...listItem("Subscribed"), contentType: "Video" };
  const { client } = recordingClient((url) =>
    url.pathname === STUDENT_CONTENT_PATHS.items
      ? { status: 200, body: page([video]) }
      : { status: 200, body: { ...detail, contentType: "Video", access: "Subscribed" } },
  );
  expect((await listMyContent(client, "Topic", ID, 1)).items[0]?.contentType).toBe("Video");
  expect((await getMyContentItem(client, ID)).contentType).toBe("Video");

  const { client: wrong } = recordingClient(() => ({
    status: 200,
    body: page([{ ...video, contentType: "McqQuestion" }]),
  }));
  const error = await listMyContent(wrong, "Topic", ID, 1).catch((caught: unknown) => caught);
  expect(isApiError(error) && error.code === CLIENT_ERROR_CODES.invalidResponse).toBe(true);
});

test("playback is a POST to the lesson's own playback route, its answer checked", async () => {
  const { client, calls, methods } = recordingClient(() => ({ status: 200, body: playback }));
  expect(await requestMyVideoPlayback(client, ID)).toEqual(playback);
  expect(calls.map((url) => url.pathname)).toEqual([
    `/api/v1/me/content/items/${ID}/video-playback`,
  ]);
  expect(methods).toEqual(["POST"]);
  expect(STUDENT_CONTENT_PATHS.videoPlayback).toBe(
    "/api/v1/me/content/items/{itemId}/video-playback",
  );

  const { client: broken } = recordingClient(() => ({
    status: 200,
    body: { ...playback, url: "" },
  }));
  const error = await requestMyVideoPlayback(broken, ID).catch((caught: unknown) => caught);
  expect(isApiError(error) && error.code === CLIENT_ERROR_CODES.invalidResponse).toBe(true);
});

test("each refusal of a playback request has its own message", () => {
  const refused = (status: number, code: string) => new ApiError({ status, code, title: "x" });
  expect(playbackProblem(refused(403, SUBSCRIPTION_REQUIRED))).toBe("locked");
  expect(playbackProblem(refused(404, "content.item.not_found"))).toBe("unavailable");
  expect(playbackProblem(refused(422, VIDEO_PLAYBACK_NOT_READY))).toBe("notReady");
  expect(playbackProblem(refused(503, VIDEO_PROVIDER_UNAVAILABLE))).toBe("providerUnavailable");
  expect(playbackProblem(refused(429, RATE_LIMIT_EXCEEDED))).toBe("tooMany");
  expect(playbackProblem(refused(403, "auth.csrf_invalid"))).toBe("error");
  expect(playbackProblem(refused(0, CLIENT_ERROR_CODES.network))).toBe("error");
  expect(playbackProblem(new Error("x"))).toBe("error");
});

test("only a real provider's https address is opened; the development fake's is a placeholder", () => {
  expect(isOpenablePlayback(playback)).toBe(false);
  // The development fake is never linked, even with a Cloudflare-looking address.
  expect(
    isOpenablePlayback({
      provider: "Fake",
      url: "https://customer-a.cloudflarestream.com/t/iframe",
    }),
  ).toBe(false);
});

test("only an https address on a Cloudflare Stream customer host is opened", () => {
  const opens = (url: string) => isOpenablePlayback({ provider: "CloudflareStream", url });

  // Legitimate playback addresses (customer codes of 1 to 64 lowercase letters and digits).
  for (const url of [
    "https://customer-a.cloudflarestream.com/t/iframe",
    "https://customer-f33zs165nr7gyfy4.cloudflarestream.com/eyJhbGciOiJSUzI1NiJ9.abc_-def/iframe",
    `https://customer-${"a1".repeat(32)}.cloudflarestream.com/t/iframe`,
    "https://customer-abc123.cloudflarestream.com:443/t/iframe",
    // URL normalizes the host to lowercase.
    "https://CUSTOMER-ABC123.CLOUDFLARESTREAM.COM/t/iframe",
  ]) {
    expect(opens(url), url).toBe(true);
  }

  for (const url of [
    // Other schemes.
    "http://customer-a.cloudflarestream.com/t/iframe",
    "javascript:alert(1)",
    "data:text/html,<script>alert(1)</script>",
    "ftp://customer-a.cloudflarestream.com/t",
    "fake://preview/0123abcd",
    // Lookalike and unrelated hosts.
    "https://cloudflarestream.com.attacker.example/t/iframe",
    "https://customer-a.cloudflarestream.com.attacker.example/t/iframe",
    "https://customer-a.cloudflarestream.com./t/iframe",
    "https://attacker.example/customer-a.cloudflarestream.com/t",
    "https://evilcloudflarestream.com/t",
    "https://customer-a.evilcloudflarestream.com/t",
    "https://cloudflarestream.com/t/iframe",
    "https://www.cloudflarestream.com/t/iframe",
    "https://videodelivery.net/t",
    "https://example.com/t",
    // Not a customer host the API can produce.
    "https://customer-.cloudflarestream.com/t",
    "https://customer-a_b.cloudflarestream.com/t",
    "https://customer-a.b.cloudflarestream.com/t",
    "https://x.customer-a.cloudflarestream.com/t",
    `https://customer-${"a".repeat(65)}.cloudflarestream.com/t`,
    // Credentials, another port, malformed.
    "https://user:secret@customer-a.cloudflarestream.com/t",
    "https://customer-a.cloudflarestream.com@attacker.example/t",
    "https://customer-a.cloudflarestream.com:8443/t",
    "customer-a.cloudflarestream.com/t/iframe",
    "//customer-a.cloudflarestream.com/t",
    "https://",
    "not a url",
    "",
  ]) {
    expect(opens(url), url).toBe(false);
  }
});

test("video lessons are one group of their own, in the authors' order", () => {
  const lesson = (id: string, contentType: "TextNote" | "Video", kind: string) =>
    ({ ...listItem("Subscribed"), id, contentType, kind }) as Parameters<
      typeof groupLessonsByKind
    >[0][number];
  const groups = groupLessonsByKind([
    lesson("a", "Video", "Note"),
    lesson("b", "TextNote", "Note"),
    lesson("c", "Video", "Note"),
  ]);
  expect(groups.map((group) => [group.kind, group.lessons.map((item) => item.id)])).toEqual([
    ["Video", ["a", "c"]],
    ["Note", ["b"]],
  ]);
});

test("the video texts exist in both languages and differ", () => {
  for (const catalog of [enStudent, bnStudent]) {
    for (const key of [
      "descriptionLabel",
      "videoHeading",
      "playHelp",
      "play",
      "playPending",
      "playOpen",
      "playExpires",
      "playPlaceholder",
    ] as const)
      expect(catalog.content[key], key).toBeTruthy();
    for (const problem of [
      "locked",
      "unavailable",
      "notReady",
      "providerUnavailable",
      "tooMany",
      "error",
    ] as const)
      expect(catalog.content.playErrors[problem], problem).toBeTruthy();
    expect(catalog.content.kinds.Video).toBeTruthy();
    expect(catalog.content.playExpires).toContain("{date}");
  }
  expect(bnStudent.content.play).not.toBe(enStudent.content.play);
  expect(bnStudent.content.playErrors.tooMany).not.toBe(enStudent.content.playErrors.tooMany);
  for (const value of Object.values(bnStudent.content.playErrors)) expect(value).toMatch(/[ঀ-৿]/);
});
