import { expect, test } from "@playwright/test";

import {
  CONTENT_ERROR_CODES,
  CONTENT_PATHS,
  createTextNote,
  getLessonOrder,
  LESSON_KINDS,
  LESSON_ORDER_MAX_ITEMS,
  listItems,
  reorderLessons,
  saveDraft,
} from "@/features/content/api";
import { canSaveLessonOrder, moveEntry } from "@/features/content/components/lesson-order";
import { contentKeys } from "@/features/content/queries";
import { parseItemDetail, parseLessonOrder } from "@/features/content/schemas";
import { AUDIT_ACTIONS, AUDIT_ENTITY_TYPES } from "@/features/audit/labels";
import {
  getMyContentItem,
  myContentFilePath,
  STUDENT_CONTENT_PATHS,
} from "@/features/student-content/api";
import { groupLessonsByKind } from "@/features/student-content/components/student-content";
import type { ApiClient } from "@/lib/api/client";
import { createApiClient } from "@/lib/api/client";
import { CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";

import bnAudit from "../../messages/bn/audit.json";
import enAudit from "../../messages/en/audit.json";
import bnContent from "../../messages/bn/content.json";
import enContent from "../../messages/en/content.json";
import bnStudent from "../../messages/bn/studentAcademic.json";
import enStudent from "../../messages/en/studentAcademic.json";
import { BASE_URL } from "./support/fake-api";

/** L2.1: lesson kinds, the audited lesson order, Student grouping and Student files — API layer, parsing and wording. */

const ITEM_ID = "11111111-1111-7111-8111-111111111111";
const ITEM_2 = "22222222-2222-7222-8222-222222222222";
const ANCHOR_ID = "33333333-3333-7333-8333-333333333333";
const ASSET_ID = "44444444-4444-7444-8444-444444444444";
const TOKEN = "0123456789abcdef0123456789abcdef";

const summary = (id: string, kind: string | null, sortOrder: number) => ({
  id,
  contentType: kind ? "TextNote" : "McqQuestion",
  anchorKind: "Chapter",
  anchorId: ANCHOR_ID,
  classId: ANCHOR_ID,
  status: "Active",
  publishedVersionId: null,
  isPreview: false,
  title: "T",
  titleLanguage: "bn",
  createdAt: "2026-12-17T08:00:00Z",
  version: "1",
  kind,
  sortOrder,
});

/** Records the one request a call sends, then stops it. */
function recordingClient() {
  const sent: { method: string; path: string; body: unknown; options?: unknown }[] = [];
  const stop = new Error("recorded");
  const record = (method: string) => async (path: string, bodyOrOptions?: unknown) => {
    sent.push({ method, path, body: method === "GET" ? undefined : bodyOrOptions });
    if (method === "GET") sent[sent.length - 1]!.options = bodyOrOptions;
    throw stop;
  };
  const client = {
    get: record("GET"),
    post: record("POST"),
    put: record("PUT"),
  } as unknown as ApiClient;
  return { client, sent, stop };
}

test("the eleven kinds, in order, exactly as the API names them", () => {
  expect(LESSON_KINDS).toEqual([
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
  expect(LESSON_ORDER_MAX_ITEMS).toBe(200);
});

test("a kind is sent on create and save only when chosen; the list filter asks for TextNotes of that kind", async () => {
  const translations = [{ languageCode: "bn", title: "শিরোনাম", body: "লেখা" }];
  {
    const { client, sent, stop } = recordingClient();
    await expect(
      createTextNote(client, {
        anchorKind: "Chapter",
        anchorId: ANCHOR_ID,
        translations,
        kind: "Formula",
      }),
    ).rejects.toBe(stop);
    expect(sent[0]!.body).toStrictEqual({
      anchorKind: "Chapter",
      anchorId: ANCHOR_ID,
      translations,
      kind: "Formula",
    });
  }
  {
    const { client, sent, stop } = recordingClient();
    await expect(
      saveDraft(client, ITEM_ID, ITEM_2, { version: TOKEN, translations, kind: "Example" }),
    ).rejects.toBe(stop);
    expect(sent[0]!.body).toStrictEqual({ version: TOKEN, translations, kind: "Example" });
  }
  {
    const { client, sent, stop } = recordingClient();
    await expect(
      listItems(client, "Chapter", ANCHOR_ID, 1, { contentType: "TextNote", kind: "Definition" }),
    ).rejects.toBe(stop);
    expect((sent[0]!.options as { query: Record<string, unknown> }).query).toMatchObject({
      contentType: "TextNote",
      kind: "Definition",
    });
  }
  expect(contentKeys.list("Chapter", ANCHOR_ID, 1, "Formula")).not.toEqual(
    contentKeys.list("Chapter", ANCHOR_ID, 1),
  );
});

test("the lesson order is read and saved at its own routes; the body holds exactly the ids in order and the token", async () => {
  expect(CONTENT_PATHS.lessons).toBe("/api/v1/content/anchors/{anchorKind}/{anchorId}/lessons");
  expect(CONTENT_PATHS.lessonsOrder).toBe(
    "/api/v1/content/anchors/{anchorKind}/{anchorId}/lessons/order",
  );
  {
    const { client, sent, stop } = recordingClient();
    await expect(getLessonOrder(client, "Topic", ANCHOR_ID)).rejects.toBe(stop);
    expect(sent[0]!.path).toBe(`/api/v1/content/anchors/Topic/${ANCHOR_ID}/lessons`);
  }
  const { client, sent, stop } = recordingClient();
  await expect(
    reorderLessons(client, "Topic", ANCHOR_ID, {
      itemIds: [ITEM_2, ITEM_ID],
      version: TOKEN,
      anchorId: "x",
    } as never),
  ).rejects.toBe(stop);
  expect(sent[0]!.method).toBe("PUT");
  expect(sent[0]!.path).toBe(`/api/v1/content/anchors/Topic/${ANCHOR_ID}/lessons/order`);
  expect(sent[0]!.body).toStrictEqual({ itemIds: [ITEM_2, ITEM_ID], version: TOKEN });
});

test("an order answer and the kinds of items and versions are parsed; an unknown kind is refused", () => {
  const order = parseLessonOrder({
    anchorKind: "Chapter",
    anchorId: ANCHOR_ID,
    items: [summary(ITEM_ID, "Overview", 1), summary(ITEM_2, "Note", 2)],
    version: TOKEN,
  });
  expect(order.items.map((item) => [item.kind, item.sortOrder])).toEqual([
    ["Overview", 1],
    ["Note", 2],
  ]);
  // A question has no kind; an older answer without kind or position still parses.
  const older: Record<string, unknown> = { ...summary(ITEM_ID, "Note", 1) };
  delete older.kind;
  delete older.sortOrder;
  const detail = parseItemDetail({ item: older, versions: [] });
  expect(detail.item.sortOrder).toBe(0);
  expect(parseItemDetail({ item: summary(ITEM_2, null, 0), versions: [] }).item.kind).toBeNull();
  expect(() =>
    parseLessonOrder({
      anchorKind: "Chapter",
      anchorId: ANCHOR_ID,
      items: [summary(ITEM_ID, "Poem", 1)],
      version: TOKEN,
    }),
  ).toThrow();
});

test("an order of up to 200 lessons can be saved; 201 cannot, and the reason is worded in both languages", () => {
  expect(LESSON_ORDER_MAX_ITEMS).toBe(200);
  expect(canSaveLessonOrder(1)).toBe(true);
  expect(canSaveLessonOrder(LESSON_ORDER_MAX_ITEMS)).toBe(true);
  expect(canSaveLessonOrder(LESSON_ORDER_MAX_ITEMS + 1)).toBe(false);
  for (const catalog of [bnContent, enContent]) {
    // Both numbers go through the shared integer format (Western digits in Bangla too).
    expect(catalog.order.tooMany).toContain("{count, number, integer}");
    expect(catalog.order.tooMany).toContain("{max, number, integer}");
  }
});

test("moving a lesson swaps it with its neighbour and never leaves the list", () => {
  expect(moveEntry(["a", "b", "c"], 1, -1)).toEqual(["b", "a", "c"]);
  expect(moveEntry(["a", "b", "c"], 1, 1)).toEqual(["a", "c", "b"]);
  expect(moveEntry(["a", "b", "c"], 0, -1)).toEqual(["a", "b", "c"]);
  expect(moveEntry(["a", "b", "c"], 2, 1)).toEqual(["a", "b", "c"]);
  const source = ["a", "b"];
  moveEntry(source, 0, 1);
  expect(source).toEqual(["a", "b"]);
});

test("Student lessons are grouped by kind in the order each kind first appears, keeping the authors' order", () => {
  const lesson = (id: string, kind: string) =>
    ({
      id,
      contentType: "TextNote",
      anchorKind: "Chapter",
      anchorId: ANCHOR_ID,
      access: "Preview",
      kind,
      text: { title: id, language: "bn", isFallback: false },
    }) as never;
  const groups = groupLessonsByKind([
    lesson("1", "Overview"),
    lesson("2", "Formula"),
    lesson("3", "Overview"),
    lesson("4", "Example"),
    lesson("5", "Formula"),
  ]);
  expect(groups.map((group) => [group.kind, group.lessons.map((item) => item.id)])).toEqual([
    ["Overview", ["1", "3"]],
    ["Formula", ["2", "5"]],
    ["Example", ["4"]],
  ]);
  expect(groupLessonsByKind([])).toEqual([]);
});

test("a Student lesson carries its kind and its published files; the file path names the lesson and the file", async () => {
  expect(STUDENT_CONTENT_PATHS.file).toBe("/api/v1/me/content/items/{itemId}/files/{assetId}");
  expect(myContentFilePath(ITEM_ID, ASSET_ID)).toBe(
    `/api/v1/me/content/items/${ITEM_ID}/files/${ASSET_ID}`,
  );
  const detail = {
    id: ITEM_ID,
    contentType: "TextNote",
    anchorKind: "Chapter",
    anchorId: ANCHOR_ID,
    classId: ANCHOR_ID,
    access: "Subscribed",
    title: "Lesson",
    body: "Text",
    language: "en",
    isFallback: false,
    publishedAt: null,
    kind: "FormulaSheet",
    files: [{ id: ASSET_ID, type: "Pdf", fileName: "sheet.pdf", sizeBytes: 1234 }],
  };
  const reply = (body: unknown) =>
    createApiClient({
      baseUrl: () => BASE_URL,
      fetch: async () =>
        new Response(JSON.stringify(body), {
          status: 200,
          headers: { "Content-Type": "application/json" },
        }),
    });
  const lesson = await getMyContentItem(reply(detail), ITEM_ID);
  expect(lesson.kind).toBe("FormulaSheet");
  expect(lesson.files.map((file) => file.fileName)).toEqual(["sheet.pdf"]);
  // Without the kind or the file list the answer is of the wrong shape.
  for (const broken of [
    { ...detail, kind: undefined },
    { ...detail, files: undefined },
    { ...detail, files: [{ id: ASSET_ID, type: "Exe", fileName: "x", sizeBytes: 1 }] },
  ]) {
    const error = await getMyContentItem(reply(broken), ITEM_ID).catch((caught: unknown) => caught);
    expect(isApiError(error) && error.code === CLIENT_ERROR_CODES.invalidResponse).toBe(true);
  }
});

test("every kind, the order texts, the order errors, the Student files and the audit labels exist in both languages", () => {
  expect(CONTENT_ERROR_CODES).toContain("content.order.conflict");
  expect(CONTENT_ERROR_CODES).toContain("content.order.items_mismatch");
  for (const [content, student] of [
    [enContent, enStudent],
    [bnContent, bnStudent],
  ] as const) {
    for (const kind of LESSON_KINDS) {
      expect(content.kinds[kind], kind).toBeTruthy();
      expect(student.content.kinds[kind], kind).toBeTruthy();
    }
    for (const key of [
      "title",
      "description",
      "save",
      "reset",
      "moveUp",
      "moveDown",
      "saved",
    ] as const)
      expect(content.order[key], key).toBeTruthy();
    expect(content.errors.content_order_conflict).toBeTruthy();
    expect(content.errors.content_order_items_mismatch).toBeTruthy();
    for (const key of ["files", "filesHelp", "download", "downloadButton", "fileGone"] as const)
      expect(student.content[key], key).toBeTruthy();
    // The accessible name of a download contains its visible text (WCAG 2.5.3).
    expect(student.content.download).toContain(student.content.downloadButton);
  }
  expect(bnContent.kinds.Formula).not.toBe(enContent.kinds.Formula);
  // OB-7: the preview wording never promises files.
  expect(enContent.studentView.help).toContain("never opens them");
  expect(AUDIT_ACTIONS).toContain("content.items_reordered");
  expect(AUDIT_ENTITY_TYPES).toContain("content_anchor");
  for (const audit of [enAudit, bnAudit]) {
    expect(audit.actions.content_items_reordered).toBeTruthy();
    expect(audit.entityTypes.content_anchor).toBeTruthy();
  }
});
