import { expect, test } from "@playwright/test";

import {
  ACADEMIC_ERROR_CODES,
  CHILD_KIND,
  KIND_SEGMENTS,
  changeLifecycle,
  createChild,
  deleteNode,
  getNode,
  listChildren,
  listSubjects,
  removeTranslation,
  reorderChildren,
  reorderSubjects,
  saveTranslation,
} from "@/features/academic/api";
import {
  academicErrorMessage,
  academicMessageKey,
  classLabelKey,
  isConflict,
  nodeHref,
} from "@/features/academic/labels";
import {
  createNodeSchema,
  createSubjectSettingsSchema,
  createTranslationSchema,
  parseDetail,
  parseNodePage,
} from "@/features/academic/schemas";
import { NOT_EFFECTIVE_YET } from "@/features/roles/permission-set";
import { panelConfigs, visibleSections } from "@/config/navigation";
import { createApiClient } from "@/lib/api/client";
import { ApiError, CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";
import { PERMISSIONS } from "@/lib/auth/permissions";

import bnAcademic from "../../messages/bn/academic.json";
import enAcademic from "../../messages/en/academic.json";
import bnAudit from "../../messages/bn/audit.json";
import enAudit from "../../messages/en/audit.json";
import { BASE_URL } from "./support/fake-api";

/** L1.3: the academic feature's API layer, response checks, form rules, labels and wiring. */

const ID = "0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";
const node = {
  id: ID,
  kind: "Chapter",
  parentId: "0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5c",
  classId: "00000000-0000-7000-8000-000000001009",
  editionId: "00000000-0000-7000-8000-000000002001",
  code: null,
  groups: [],
  displayOrder: 1,
  status: "Draft",
  visibility: "NotPublished",
  name: "অধ্যায়",
  nameLanguage: "bn",
  isNameFallback: true,
  translationLanguages: ["bn"],
  missingLanguages: ["en"],
  requiredMissing: [],
  childCount: 0,
  version: "731",
  createdAt: "2026-11-18T10:00:00Z",
  updatedAt: null,
};
const detail = {
  node,
  translations: [{ languageCode: "bn", name: "অধ্যায়", description: null, version: "732" }],
  publishedAt: null,
  firstPublishedAt: null,
  ancestors: [{ kind: "Subject", id: node.parentId, name: "গণিত" }],
};
const page = { items: [node], page: 1, pageSize: 20, totalCount: 1, totalPages: 1 };

type Call = { method: string; url: URL; body: unknown };

/** An API client whose fetch records every request and answers with `reply`. */
function recordingClient(reply: (call: Call) => unknown) {
  const calls: Call[] = [];
  const client = createApiClient({
    baseUrl: () => BASE_URL,
    fetch: async (input, init) => {
      const call = {
        method: init?.method ?? "GET",
        url: new URL(String(input)),
        body: init?.body ? JSON.parse(String(init.body)) : undefined,
      };
      calls.push(call);
      const body = reply(call);
      return new Response(body === undefined ? null : JSON.stringify(body), {
        status: body === undefined ? 204 : 200,
        headers: { "Content-Type": "application/json" },
      });
    },
  });
  return { client, calls };
}

const t = (catalog: Record<string, unknown>) => (key: string) =>
  key
    .split(".")
    .reduce<unknown>(
      (value, part) => (value as Record<string, unknown>)?.[part],
      catalog,
    ) as string;

// ---- API paths and payloads ----------------------------------------------------------------------

test.describe("api", () => {
  test("lists send paging and filters; child lists use the parent's route", async () => {
    const { client, calls } = recordingClient(() => page);

    await listSubjects(client, "class-1", {
      page: 2,
      status: "Published",
      group: "Science",
      missingLanguage: "en",
    });
    await listChildren(client, "Subject", "s-1", {
      page: 1,
      group: "Science",
      missingLanguage: "bn",
    });
    await listChildren(client, "Chapter", "c-1", { page: 1 });
    await listChildren(client, "Topic", "t-1", { page: 1 });

    expect(calls.map((call) => call.url.pathname)).toEqual([
      "/api/v1/academic/classes/class-1/subjects",
      "/api/v1/academic/subjects/s-1/chapters",
      "/api/v1/academic/chapters/c-1/topics",
      "/api/v1/academic/topics/t-1/subtopics",
    ]);
    expect(Object.fromEntries(calls[0]!.url.searchParams)).toEqual({
      page: "2",
      pageSize: "20",
      status: "Published",
      missingLanguage: "en",
      group: "Science",
    });
    // Groups exist for subjects only.
    expect(calls[1]!.url.searchParams.has("group")).toBe(false);
  });

  test("writes carry the item's version and go to the documented routes", async () => {
    const { client, calls } = recordingClient((call) =>
      call.method === "DELETE" && !call.url.pathname.includes("translations")
        ? undefined
        : call.url.pathname.endsWith("order")
          ? page
          : detail,
    );

    await getNode(client, "Topic", ID);
    await createChild(client, "Topic", ID, [{ languageCode: "bn", name: "ক", description: null }]);
    await saveTranslation(client, "Chapter", ID, "en", {
      name: "One",
      description: null,
      version: null,
    });
    await removeTranslation(client, "Chapter", ID, "en", "9");
    await changeLifecycle(client, "Subtopic", ID, "restore", "12");
    await deleteNode(client, "Chapter", ID, "13");
    await reorderSubjects(client, "class-1", "edition-1", [{ id: ID, version: "1" }]);
    await reorderChildren(client, "Subject", "s-1", [{ id: ID, version: "1" }]);

    expect(calls.map((call) => `${call.method} ${call.url.pathname}${call.url.search}`)).toEqual([
      `GET /api/v1/academic/topics/${ID}`,
      `POST /api/v1/academic/topics/${ID}/subtopics`,
      `PUT /api/v1/academic/chapters/${ID}/translations/en`,
      `DELETE /api/v1/academic/chapters/${ID}/translations/en?version=9`,
      `POST /api/v1/academic/subtopics/${ID}/restore`,
      `DELETE /api/v1/academic/chapters/${ID}?version=13`,
      "PUT /api/v1/academic/classes/class-1/subjects/order",
      "PUT /api/v1/academic/subjects/s-1/chapters/order",
    ]);
    expect(calls[2]!.body).toEqual({ name: "One", description: null, version: null });
    expect(calls[4]!.body).toEqual({ version: "12" });
    expect(calls[6]!.body).toEqual({ editionId: "edition-1", items: [{ id: ID, version: "1" }] });
  });

  test("a subtopic has no children", () => {
    expect(CHILD_KIND.Subtopic).toBeUndefined();
    expect(Object.values(KIND_SEGMENTS)).toEqual(["subjects", "chapters", "topics", "subtopics"]);
  });
});

// ---- Response checks ------------------------------------------------------------------------------

test.describe("response checks", () => {
  test("valid answers pass; a wrong shape is client.invalid_response", () => {
    expect(parseDetail(detail).node.version).toBe("731");
    expect(parseNodePage(page).items).toHaveLength(1);
    for (const bad of [
      { ...detail, node: { ...node, status: "Hidden" } },
      { ...detail, ancestors: "x" },
      "<html>",
    ]) {
      let error: unknown;
      try {
        parseDetail(bad);
      } catch (caught) {
        error = caught;
      }
      expect(isApiError(error) && error.code === CLIENT_ERROR_CODES.invalidResponse).toBe(true);
    }
  });
});

// ---- Form rules (mirror of the API) ----------------------------------------------------------------

test.describe("forms", () => {
  const key = (k: string) => k;

  test("a new item needs the Bangla name; English is optional; lengths count characters after NFC", () => {
    const schema = createNodeSchema(key, false);
    const valid = {
      code: "",
      groups: [],
      bnName: "  আলো ",
      bnDescription: "",
      enName: "",
      enDescription: "",
    };
    expect(schema.parse(valid).bnName).toBe("আলো");
    expect(schema.safeParse({ ...valid, bnName: "   " }).error?.issues[0]?.message).toBe(
      "nameRequired",
    );
    expect(schema.safeParse({ ...valid, bnName: "ক".repeat(201) }).error?.issues[0]?.message).toBe(
      "nameTooLong",
    );
    expect(
      schema.safeParse({ ...valid, enDescription: "x".repeat(2001) }).error?.issues[0]?.message,
    ).toBe("descriptionTooLong");
    expect(schema.safeParse({ ...valid, bnName: "Café" }).data?.bnName).toBe("Café");
  });

  test("subject codes are upper-cased and follow the API's pattern", () => {
    const schema = createSubjectSettingsSchema(key);
    expect(schema.parse({ code: " phy-2 ", groups: [] }).code).toBe("PHY-2");
    expect(schema.safeParse({ code: "", groups: [] }).error?.issues[0]?.message).toBe(
      "codeRequired",
    );
    for (const code of ["-PHY", "PHY 1", "পদার্থ", "A".repeat(31)]) {
      expect(schema.safeParse({ code, groups: [] }).success, code).toBe(false);
    }
    expect(
      createNodeSchema(key, true).safeParse({
        code: "136",
        groups: ["Science"],
        bnName: "ক",
        bnDescription: "",
        enName: "",
        enDescription: "",
      }).success,
    ).toBe(true);
  });

  test("a translation needs a name", () => {
    const schema = createTranslationSchema(key);
    expect(schema.safeParse({ name: "", description: "" }).success).toBe(false);
    expect(schema.safeParse({ name: "One", description: "" }).success).toBe(true);
  });
});

// ---- Labels, errors and wiring ---------------------------------------------------------------------

test.describe("labels and wiring", () => {
  test("every academic error code has its own message in both languages", () => {
    for (const catalog of [enAcademic, bnAcademic]) {
      expect(Object.keys(catalog.errors).sort()).toEqual(
        ACADEMIC_ERROR_CODES.map(academicMessageKey).sort(),
      );
    }
    const error = new ApiError({ status: 422, code: "academic.node.parent_archived", title: "x" });
    expect(academicErrorMessage(error, t(enAcademic), () => "api")).toBe(
      enAcademic.errors.academic_node_parent_archived,
    );
    expect(academicErrorMessage(error, t(bnAcademic), () => "api")).toMatch(/[ঀ-৿]/);
    // Other errors use the shared API message.
    expect(
      academicErrorMessage(
        new ApiError({ status: 500, code: "server.error", title: "x" }),
        t(enAcademic),
        () => "api",
      ),
    ).toBe("api");
    expect(
      isConflict(new ApiError({ status: 409, code: "academic.node.version_conflict", title: "x" })),
    ).toBe(true);
    expect(
      isConflict(new ApiError({ status: 409, code: "academic.subject.code_taken", title: "x" })),
    ).toBe(false);
  });

  test("classes 5–12 are interface labels by grade in both languages; Bangla in Bangla script", () => {
    for (let grade = 5; grade <= 12; grade++) {
      expect(t(enAcademic)(classLabelKey(grade))).toBe(`Class ${grade}`);
      expect(t(bnAcademic)(classLabelKey(grade))).toMatch(/শ্রেণি$/);
    }
  });

  test("item links follow the levels' segments", () => {
    expect(nodeHref("Subject", ID)).toBe(`/admin/academic/subjects/${ID}`);
    expect(nodeHref("Subtopic", ID)).toBe(`/admin/academic/subtopics/${ID}`);
  });

  test("the navigation entry needs academic.manage; the permissions are no longer 'not effective yet'", () => {
    const shown = (permissions: string[]) =>
      visibleSections(panelConfigs.admin, permissions).flatMap((section) =>
        section.items.map((item) => item.href),
      );
    expect(shown([])).not.toContain("/admin/academic");
    expect(shown([PERMISSIONS.academicManage])).toContain("/admin/academic");
    expect(NOT_EFFECTIVE_YET).not.toContain(PERMISSIONS.academicManage);
    expect(NOT_EFFECTIVE_YET).not.toContain(PERMISSIONS.academicPublish);
  });

  test("the audit log labels the academic actions and entity types in both languages", () => {
    for (const catalog of [enAudit, bnAudit]) {
      for (const action of [
        "node_created",
        "node_published",
        "translation_removed",
        "children_reordered",
      ]) {
        expect(catalog.actions[`academic_${action}` as keyof typeof catalog.actions]).toBeTruthy();
      }
      for (const type of ["subject", "chapter", "topic", "subtopic", "class"]) {
        expect(catalog.entityTypes[type as keyof typeof catalog.entityTypes]).toBeTruthy();
      }
    }
  });
});
