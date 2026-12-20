import { expect, test } from "@playwright/test";

import {
  AUDIT_DEFAULT_PAGE_SIZE,
  AUDIT_MAX_PAGE_SIZE,
  AUDIT_PAGE_SIZES,
  AUDIT_PATHS,
  getAuditLog,
  listAuditLogs,
} from "@/features/audit/api";
import {
  AUDIT_ACTIONS,
  AUDIT_ENTITY_TYPES,
  AUDIT_OUTCOMES,
  auditMessageKey,
  isKnownAction,
} from "@/features/audit/labels";
import {
  currentCursor,
  FIRST_PAGE,
  hasPreviousPage,
  nextPage,
  pageNumber,
  previousPage,
} from "@/features/audit/pagination";
import {
  auditLogPageQueryKey,
  auditLogQueryKey,
  auditLogsQueryKey,
} from "@/features/audit/queries";
import {
  type AuditFilterValues,
  createAuditFilterSchema,
  EMPTY_AUDIT_FILTERS,
  END_OF_UTC_DAY,
  unreadableDateFields,
  hasAuditFilters,
  isCalendarDate,
  parseAuditLogDetail,
  parseAuditLogPage,
  toAuditFilters,
} from "@/features/audit/schemas";
import { panelConfigs, visibleSections } from "@/config/navigation";
import { createApiClient } from "@/lib/api/client";
import { CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";
import { PERMISSIONS } from "@/lib/auth/permissions";

import bnAudit from "../../messages/bn/audit.json";
import enAudit from "../../messages/en/audit.json";
import bnNavigation from "../../messages/bn/navigation.json";
import enNavigation from "../../messages/en/navigation.json";
import { BASE_URL } from "./support/fake-api";

/** The 66 action codes recorded in PROJECT_STATUS.md (S2.3, L1.2, S4.3, C0, OB-61, C.2, L5, L6.1; test fixture, not production data). */
const BACKEND_ACTIONS = [
  "academic.children_reordered",
  "academic.node_archived",
  "academic.node_created",
  "academic.node_deleted",
  "academic.node_published",
  "academic.node_restored",
  "academic.node_unpublished",
  "academic.node_updated",
  "academic.translation_removed",
  "academic.translation_saved",
  "assessment.cq_part_graded",
  "assessment.question_released",
  "assessment.question_reserved",
  "assessment.quiz_archived",
  "assessment.quiz_created",
  "assessment.quiz_preview_cleared",
  "assessment.quiz_preview_set",
  "assessment.quiz_published",
  "assessment.quiz_unpublished",
  "assessment.quiz_updated",
  "assessment.test_archived",
  "assessment.test_attempt_expired",
  "assessment.test_attempt_grader_assigned",
  "assessment.test_attempt_grader_unassigned",
  "assessment.test_attempt_started",
  "assessment.test_attempt_submitted",
  "assessment.test_created",
  "assessment.test_preview_cleared",
  "assessment.test_preview_set",
  "assessment.test_published",
  "assessment.test_results_released",
  "assessment.test_unpublished",
  "assessment.test_updated",
  "auth.lockout",
  "auth.other_sessions_revoked",
  "auth.password_changed",
  "auth.password_reset_completed",
  "auth.password_reset_failed",
  "auth.password_reset_requested",
  "auth.refresh_token_reused",
  "auth.session_revoked",
  "auth.sign_in",
  "auth.sign_in_failed",
  "auth.sign_out",
  "content.asset_deleted",
  "content.asset_uploaded",
  "content.draft_updated",
  "content.item_archived",
  "content.item_created",
  "content.item_preview_cleared",
  "content.item_preview_set",
  "content.items_reordered",
  "content.revision_requested",
  "content.version_archived",
  "content.version_created",
  "content.version_published",
  "content.version_restored",
  "content.version_retracted",
  "content.version_submitted",
  "content.version_withdrawn",
  "content.video_playback_issued",
  "content.video_playback_rate_limited",
  "content.video_removed",
  "content.video_status_changed",
  "content.video_upload_reserved",
  "identity.class_access_changed",
  "identity.invitation_accept_failed",
  "identity.invitation_accepted",
  "identity.invitation_created",
  "identity.invitation_resent",
  "identity.role_permissions_changed",
  "identity.student_class_access_changed",
  "identity.superadmin_bootstrap_refused",
  "identity.superadmin_bootstrapped",
  "identity.user_sessions_revoked",
  "identity.user_status_changed",
];

const ID = "0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";
const summary = {
  id: ID,
  occurredAt: "2026-11-12T04:49:18.790444+00:00",
  action: "identity.role_permissions_changed",
  outcome: "Success",
  actorUserId: ID,
  actorRole: "SuperAdmin",
  entityType: "role",
  entityId: "00000000-0000-7000-8000-000000000002",
};

/** An API client whose fetch records each URL and answers with `reply`. */
function recordingClient(reply: (url: URL) => { status: number; body?: unknown }) {
  const urls: URL[] = [];
  const client = createApiClient({
    baseUrl: () => BASE_URL,
    fetch: async (input) => {
      const url = new URL(String(input));
      urls.push(url);
      const { status, body } = reply(url);
      return new Response(body === undefined ? null : JSON.stringify(body), {
        status,
        headers: {
          "Content-Type": status >= 400 ? "application/problem+json" : "application/json",
        },
      });
    },
  });
  return { client, urls };
}

const invalid = (error: unknown) =>
  isApiError(error) && error.code === CLIENT_ERROR_CODES.invalidResponse && error.status === 200;

// ---- Labels (decision D5) ----------------------------------------------------------------------

test.describe("action, outcome and entity-type labels", () => {
  test("the frontend knows exactly the 47 backend action codes", () => {
    expect([...AUDIT_ACTIONS]).toEqual(BACKEND_ACTIONS);
    expect(new Set(AUDIT_ACTIONS).size).toBe(76);
  });

  test("every action has a label in both languages, and nothing else is in the catalog", () => {
    for (const catalog of [enAudit, bnAudit]) {
      expect(Object.keys(catalog.actions).sort()).toEqual(
        BACKEND_ACTIONS.map(auditMessageKey).sort(),
      );
      for (const value of Object.values(catalog.actions)) expect(value.trim()).not.toBe("");
    }
    // Labels are distinct, so the filter's options and the list never show two equal names.
    expect(new Set(Object.values(enAudit.actions)).size).toBe(76);
    expect(new Set(Object.values(bnAudit.actions)).size).toBe(76);
    // Bangla labels are in Bangla script; English labels have none.
    for (const value of Object.values(bnAudit.actions)) expect(value).toMatch(/[ঀ-৿]/);
    for (const value of Object.values(enAudit.actions)) expect(value).not.toMatch(/[ঀ-৿]/);
  });

  test("outcomes and entity types have labels in both languages", () => {
    for (const catalog of [enAudit, bnAudit]) {
      expect(Object.keys(catalog.outcomes)).toEqual([...AUDIT_OUTCOMES]);
      expect(Object.keys(catalog.entityTypes)).toEqual([...AUDIT_ENTITY_TYPES]);
    }
    expect(enNavigation.panels.audit).toBe("Audit log");
    expect(bnNavigation.panels.audit).toMatch(/[ঀ-৿]/);
  });

  test("message keys have no dots; unknown codes are recognized as unknown", () => {
    expect(auditMessageKey("auth.sign_in")).toBe("auth_sign_in");
    expect(auditMessageKey("identity.user_status_changed")).toBe("identity_user_status_changed");
    expect(isKnownAction("auth.sign_in")).toBe(true);
    expect(isKnownAction("billing.invoice_paid")).toBe(false);
    expect(isKnownAction("AUTH.SIGN_IN")).toBe(false);
  });
});

// ---- API calls (S2.3 contract) -----------------------------------------------------------------

test.describe("audit API calls", () => {
  test("the paths are the generated ones; the limits are the API's", () => {
    expect(AUDIT_PATHS).toEqual({ list: "/api/v1/audit-logs", detail: "/api/v1/audit-logs/{id}" });
    expect(AUDIT_DEFAULT_PAGE_SIZE).toBe(20);
    expect(AUDIT_MAX_PAGE_SIZE).toBe(100);
    expect(AUDIT_PAGE_SIZES.every((size) => size >= 1 && size <= AUDIT_MAX_PAGE_SIZE)).toBe(true);
  });

  test("the list sends the filters, page size and cursor as query parameters", async () => {
    const { client, urls } = recordingClient(() => ({
      status: 200,
      body: { items: [summary], nextCursor: "next", pageSize: 50 },
    }));
    const page = await listAuditLogs(client, {
      filters: { action: "auth.sign_in", from: "2026-11-01T00:00:00.000Z" },
      pageSize: 50,
      cursor: "abc+/=",
    });
    expect(page.items).toHaveLength(1);
    expect(page.nextCursor).toBe("next");
    expect(urls[0]!.pathname).toBe("/api/v1/audit-logs");
    expect(Object.fromEntries(urls[0]!.searchParams)).toEqual({
      action: "auth.sign_in",
      from: "2026-11-01T00:00:00.000Z",
      pageSize: "50",
      cursor: "abc+/=",
    });
  });

  test("the first page sends no cursor and no empty filters", async () => {
    const { client, urls } = recordingClient(() => ({
      status: 200,
      body: { items: [], nextCursor: null, pageSize: 20 },
    }));
    await listAuditLogs(client, { filters: {}, pageSize: 20 });
    expect(urls[0]!.search).toBe("?pageSize=20");
  });

  test("the detail encodes the id", async () => {
    const { client, urls } = recordingClient(() => ({
      status: 200,
      body: {
        ...summary,
        ipAddress: null,
        userAgent: null,
        correlationId: null,
        changes: null,
        metadata: null,
      },
    }));
    await getAuditLog(client, ID);
    await getAuditLog(client, "a/b").catch(() => undefined);
    expect(urls[0]!.pathname).toBe(`/api/v1/audit-logs/${ID}`);
    expect(urls[1]!.pathname).toBe("/api/v1/audit-logs/a%2Fb");
  });

  test("API errors keep their code (cursor refused, not found)", async () => {
    const { client } = recordingClient((url) =>
      url.pathname.endsWith("audit-logs")
        ? { status: 400, body: { status: 400, code: "audit.cursor_invalid", title: "x" } }
        : { status: 404, body: { status: 404, code: "audit.log.not_found", title: "x" } },
    );
    await expect(
      listAuditLogs(client, { filters: {}, pageSize: 20, cursor: "c" }),
    ).rejects.toMatchObject({
      status: 400,
      code: "audit.cursor_invalid",
    });
    await expect(getAuditLog(client, ID)).rejects.toMatchObject({
      status: 404,
      code: "audit.log.not_found",
    });
  });
});

// ---- Response checks ---------------------------------------------------------------------------

test.describe("response checks", () => {
  test("a valid page passes; nulls and missing optional fields become null", () => {
    const page = parseAuditLogPage(
      {
        items: [
          summary,
          {
            id: ID.replace("b", "c"),
            occurredAt: "2026-11-12T00:00:00Z",
            action: "x.y",
            outcome: "Failure",
          },
        ],
        nextCursor: "n",
        pageSize: 20,
        extra: true,
      },
      20,
    );
    expect(page.items[1]).toEqual({
      id: ID.replace("b", "c"),
      occurredAt: "2026-11-12T00:00:00Z",
      action: "x.y",
      outcome: "Failure",
      actorUserId: null,
      actorRole: null,
      entityType: null,
      entityId: null,
    });
    expect(page).not.toHaveProperty("extra");
    // Codes newer than this frontend are accepted (and shown as themselves).
    expect(
      parseAuditLogPage(
        { items: [{ ...summary, action: "billing.paid", outcome: "Partial" }], pageSize: 20 },
        20,
      ).nextCursor,
    ).toBeNull();
  });

  test("anything else is client.invalid_response", () => {
    const bad: unknown[] = [
      undefined,
      "<html>",
      [],
      { items: "x", pageSize: 20 },
      { items: [{ ...summary, id: "not-a-guid" }], pageSize: 20 },
      { items: [{ ...summary, occurredAt: "yesterday" }], pageSize: 20 },
      { items: [{ ...summary, action: "" }], pageSize: 20 },
      { items: [{ ...summary, actorUserId: 5 }], pageSize: 20 },
      { items: [summary, summary], pageSize: 20 }, // duplicate ids
      {
        items: Array.from({ length: 21 }, (_, i) => ({
          ...summary,
          id: ID.slice(0, -2) + String(i).padStart(2, "0"),
        })),
        pageSize: 20,
      },
      { items: [], pageSize: 50 }, // not the size asked for
      { items: [], nextCursor: "", pageSize: 20 },
    ];
    for (const data of bad) {
      let error: unknown;
      try {
        parseAuditLogPage(data, 20);
      } catch (caught) {
        error = caught;
      }
      expect(invalid(error), JSON.stringify(data)?.slice(0, 80)).toBe(true);
    }
  });

  test("the detail keeps changes and metadata as returned, and checks the rest", () => {
    const detail = parseAuditLogDetail({
      ...summary,
      ipAddress: "203.0.113.7",
      userAgent: "UA",
      correlationId: "c",
      changes: { added: [], removed: ["users.read"] },
      metadata: { email: "a***@example.com" },
    });
    expect(detail.changes).toEqual({ added: [], removed: ["users.read"] });
    expect(detail.metadata).toEqual({ email: "a***@example.com" });
    expect(parseAuditLogDetail(summary).changes).toBeNull();
    expect(() => parseAuditLogDetail({ ...summary, ipAddress: 7 })).toThrow();
    expect(() => parseAuditLogDetail({ ...summary, id: undefined })).toThrow();
  });
});

// ---- Filter form (mirrors the API's query validation) ------------------------------------------

test.describe("filter form", () => {
  const schema = createAuditFilterSchema((key) => key);
  const check = (changes: Partial<AuditFilterValues>) => {
    const result = schema.safeParse({ ...EMPTY_AUDIT_FILTERS, ...changes });
    return result.success
      ? "ok"
      : result.error.issues.map((issue) => `${issue.path.join(".")}:${issue.message}`);
  };

  test("accepts no filters, and every filter together", () => {
    expect(check({})).toBe("ok");
    expect(
      check({
        action: "auth.sign_in",
        outcome: "Failure",
        actorUserId: ` ${ID.toUpperCase()} `,
        entityType: "user",
        entityId: "u1",
        from: "2026-11-01",
        to: "2026-11-01",
      }),
    ).toBe("ok");
  });

  test("refuses what the API refuses", () => {
    expect(check({ actorUserId: "not-an-id" })).toEqual(["actorUserId:actorInvalid"]);
    expect(check({ actorUserId: "00000000-0000-0000-0000-000000000000" })).toEqual([
      "actorUserId:actorInvalid",
    ]);
    expect(check({ entityId: "u1" })).toEqual(["entityId:entityIdNeedsType"]);
    expect(check({ entityType: "user", entityId: "x".repeat(101) })).toEqual([
      "entityId:entityIdTooLong",
    ]);
    expect(check({ from: "2026-02-30" })).toEqual(["from:dateInvalid"]);
    expect(check({ to: "12/11/2026" })).toEqual(["to:dateInvalid"]);
    expect(check({ from: "2026-11-05", to: "2026-11-04" })).toEqual(["to:toBeforeFrom"]);
    expect(check({ action: "auth.unknown" as AuditFilterValues["action"] })).not.toBe("ok");
    expect(check({ outcome: "success" as AuditFilterValues["outcome"] })).not.toBe("ok");
    expect(check({ entityType: "invoice" as AuditFilterValues["entityType"] })).not.toBe("ok");
  });

  test("converts to the API's filters: UTC day bounds, trimmed values, nothing empty", () => {
    expect(toAuditFilters(EMPTY_AUDIT_FILTERS)).toEqual({});
    expect(hasAuditFilters(toAuditFilters(EMPTY_AUDIT_FILTERS))).toBe(false);
    expect(
      toAuditFilters({
        action: "auth.sign_in",
        outcome: "Success",
        actorUserId: ` ${ID.toUpperCase()} `,
        entityType: "role",
        entityId: " r1 ",
        from: "2026-11-01",
        to: "2026-11-03",
      }),
    ).toEqual({
      action: "auth.sign_in",
      outcome: "Success",
      actorUserId: ID,
      entityType: "role",
      entityId: "r1",
      from: "2026-11-01T00:00:00.000Z",
      to: "2026-11-03T23:59:59.9999999Z",
    });
  });

  test("the inclusive end of day has the API's full precision (C1)", () => {
    expect(END_OF_UTC_DAY).toBe("T23:59:59.9999999Z");
    // 7 fractional digits: .NET's 100 ns ticks; PostgreSQL keeps microseconds (23:59:59.999999).
    expect(/\.(\d+)Z$/.exec(END_OF_UTC_DAY)![1]).toHaveLength(7);
    expect(toAuditFilters({ ...EMPTY_AUDIT_FILTERS, to: "2026-12-31" }).to).toBe(
      "2026-12-31T23:59:59.9999999Z",
    );
    // Still the same UTC day, and it covers the last microsecond (the old .999 bound did not).
    const bound = toAuditFilters({ ...EMPTY_AUDIT_FILTERS, to: "2026-12-31" }).to!;
    expect(bound.startsWith("2026-12-31T23:59:59.")).toBe(true);
    const fraction = Number(`0.${/\.(\d+)Z$/.exec(bound)![1]}`);
    expect(fraction).toBeGreaterThanOrEqual(0.999999);
    expect(fraction).toBeLessThan(1);
  });

  test("a date the browser could not read is reported, never treated as no filter (C2)", () => {
    const ok = { badInput: false };
    const bad = { badInput: true };
    expect(unreadableDateFields({})).toEqual([]);
    expect(unreadableDateFields({ from: ok, to: ok })).toEqual([]);
    expect(unreadableDateFields({ from: bad, to: ok })).toEqual(["from"]);
    expect(unreadableDateFields({ from: ok, to: bad })).toEqual(["to"]);
    expect(unreadableDateFields({ from: bad, to: bad })).toEqual(["from", "to"]);
    expect(unreadableDateFields({ from: undefined, to: bad })).toEqual(["to"]);
  });

  test("calendar dates are real dates in YYYY-MM-DD", () => {
    expect(isCalendarDate("2026-11-12")).toBe(true);
    expect(isCalendarDate("2028-02-29")).toBe(true);
    expect(isCalendarDate("2026-02-29")).toBe(false);
    expect(isCalendarDate("2026-1-1")).toBe(false);
    expect(isCalendarDate("")).toBe(false);
  });
});

// ---- Cursor paging -----------------------------------------------------------------------------

test.describe("cursor paging", () => {
  test("follows cursors forward and back", () => {
    expect(pageNumber(FIRST_PAGE)).toBe(1);
    expect(currentCursor(FIRST_PAGE)).toBeUndefined();
    expect(hasPreviousPage(FIRST_PAGE)).toBe(false);
    expect(previousPage(FIRST_PAGE)).toBe(FIRST_PAGE);

    const second = nextPage(FIRST_PAGE, "c1");
    const third = nextPage(second, "c2");
    expect([pageNumber(third), currentCursor(third), hasPreviousPage(third)]).toEqual([
      3,
      "c2",
      true,
    ]);
    expect(previousPage(third)).toEqual(second);
    expect(currentCursor(previousPage(previousPage(third)))).toBeUndefined();
    expect(FIRST_PAGE.cursors).toEqual([undefined]); // never mutated
  });

  test("query keys separate filters, sizes and cursors, under one root", () => {
    const base = { filters: { action: "auth.sign_in" }, pageSize: 20 };
    const keys = [
      auditLogPageQueryKey(base),
      auditLogPageQueryKey({ ...base, cursor: "c1" }),
      auditLogPageQueryKey({ ...base, pageSize: 50 }),
      auditLogPageQueryKey({ ...base, filters: {} }),
      auditLogQueryKey(ID),
    ].map((key) => JSON.stringify(key));
    expect(new Set(keys).size).toBe(5);
    for (const key of keys)
      expect(key.startsWith(JSON.stringify(auditLogsQueryKey).slice(0, -1))).toBe(true);
  });
});

// ---- Navigation --------------------------------------------------------------------------------

test.describe("navigation", () => {
  const labels = (permissions: string[]) =>
    visibleSections(panelConfigs.admin, permissions).flatMap((section) =>
      section.items.map((item) => item.labelKey),
    );

  test("Audit log is shown only with audit.read", () => {
    expect(labels([PERMISSIONS.rolesManage, PERMISSIONS.auditRead])).toEqual([
      "panels.dashboard",
      "panels.roles",
      "panels.audit",
      "panels.security",
    ]);
    expect(labels([PERMISSIONS.auditRead])).toEqual([
      "panels.dashboard",
      "panels.audit",
      "panels.security",
    ]);
    expect(labels(["users.read", "AUDIT.READ", "audit.read "])).toEqual([
      "panels.dashboard",
      "panels.security",
    ]);
    const item = panelConfigs.admin.sections[0]!.items.find(
      (entry) => entry.labelKey === "panels.audit",
    );
    expect(item?.href).toBe("/admin/audit-logs");
  });
});
