import { expect, test } from "@playwright/test";

import { panelConfigs, visibleSections } from "@/config/navigation";
import {
  ACCOUNTS_PAGE_SIZE,
  CLASS_ACCESS_PATHS,
  getClassAccess,
  listAccounts,
  replaceClassAccess,
} from "@/features/class-access/api";
import {
  accountNotes,
  diff,
  effectiveLabel,
  hasChanges,
  inOrder,
  isLockedOut,
  needsConfirmation,
  revokesPrimaryClass,
} from "@/features/class-access/class-set";
import { classAccessKeys, isUncertainOutcome } from "@/features/class-access/queries";
import {
  createClassSetSchema,
  parseAccountDetail,
  parseAccountPage,
  parseClassAccess,
} from "@/features/class-access/schemas";
import { createApiClient } from "@/lib/api/client";
import { ApiError, CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";
import { PERMISSIONS } from "@/lib/auth/permissions";

import bnAudit from "../../messages/bn/audit.json";
import enAudit from "../../messages/en/audit.json";
import bnClassAccess from "../../messages/bn/classAccess.json";
import enClassAccess from "../../messages/en/classAccess.json";
import bnNavigation from "../../messages/bn/navigation.json";
import enNavigation from "../../messages/en/navigation.json";
import { BASE_URL } from "./support/fake-api";

/** S4.4: the class-access page's API layer, parsing, display helpers, navigation and wording. */

const CLASS = (grade: number) =>
  `00000000-0000-7000-8000-00000000${String(1000 + grade).padStart(4, "0")}`;
const ORDERED = [5, 6, 7, 8, 9, 10, 11, 12].map(CLASS);
const ID = "0193a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b";

const account = {
  id: ID,
  email: "ada@example.test",
  fullName: "Ada",
  role: "AcademicAdmin",
  status: "Active",
  suspendedUntil: null as string | null,
  emailConfirmed: true,
  invitationPending: false,
  lastLoginAt: null,
  createdAt: "2026-11-20T10:00:00+00:00",
};
const staffAccess = {
  userId: ID,
  role: "AcademicAdmin",
  classIds: [CLASS(6), CLASS(9)],
  effectiveClassIds: [CLASS(6), CLASS(9)],
  student: null,
};
const studentAccess = {
  userId: ID,
  role: "Student",
  classIds: [CLASS(7)],
  effectiveClassIds: [],
  student: { declaredClassId: CLASS(6), primaryClassId: CLASS(7) },
};

function recordingClient(
  reply: (url: URL, init?: RequestInit) => { status: number; body?: unknown },
) {
  const calls: { url: URL; method: string; body?: unknown }[] = [];
  const client = createApiClient({
    baseUrl: () => BASE_URL,
    fetch: async (input, init) => {
      const url = new URL(String(input));
      calls.push({
        url,
        method: init?.method ?? "GET",
        body: init?.body ? JSON.parse(String(init.body)) : undefined,
      });
      const { status, body } = reply(url, init);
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

// ---- API and parsing -----------------------------------------------------------------------------

test.describe("API calls", () => {
  test("the account list asks for one role, one page of 20, and the trimmed search only when given", async () => {
    const { client, calls } = recordingClient(() => ({
      status: 200,
      body: { items: [account], page: 1, pageSize: 20, totalCount: 1, totalPages: 1 },
    }));

    await listAccounts(client, { role: "Student", search: "  ada  ", page: 2 });
    await listAccounts(client, { role: "Marketing", search: " ", page: 1 });

    expect(calls[0]!.url.pathname).toBe(CLASS_ACCESS_PATHS.users);
    expect(Object.fromEntries(calls[0]!.url.searchParams)).toEqual({
      role: "Student",
      page: "2",
      pageSize: String(ACCOUNTS_PAGE_SIZE),
      search: "ada",
    });
    expect(calls[1]!.url.searchParams.has("search")).toBe(false);
  });

  test("class access is read and replaced at the account's path, with the complete set", async () => {
    const { client, calls } = recordingClient(() => ({ status: 200, body: staffAccess }));

    await getClassAccess(client, ID);
    await replaceClassAccess(client, ID, [CLASS(6), CLASS(9)]);

    expect(calls.map((call) => [call.method, call.url.pathname])).toEqual([
      ["GET", `/api/v1/users/${ID}/class-access`],
      ["PUT", `/api/v1/users/${ID}/class-access`],
    ]);
    expect(calls[1]!.body).toEqual({ classIds: [CLASS(6), CLASS(9)] });
  });

  test("a refusal keeps the API's code; a malformed answer is client.invalid_response", async () => {
    const refused = recordingClient(() => ({
      status: 422,
      body: { status: 422, code: "identity.class_access.superadmin_implicit", title: "x" },
    }));
    const error = await getClassAccess(refused.client, ID).catch((caught: unknown) => caught);
    expect(isApiError(error) && error.code).toBe("identity.class_access.superadmin_implicit");

    const malformed = recordingClient(() => ({
      status: 200,
      body: { ...staffAccess, classIds: "x" },
    }));
    expect(
      invalidResponse(await getClassAccess(malformed.client, ID).catch((e: unknown) => e)),
    ).toBe(true);
  });
});

test.describe("response checks", () => {
  test("valid staff and Student answers pass, with or without Student fields as the role says", () => {
    expect(parseClassAccess(staffAccess)).toEqual(staffAccess);
    expect(parseClassAccess(studentAccess)).toEqual(studentAccess);
    expect(
      parseAccountPage({ items: [account], page: 1, pageSize: 20, totalCount: 1, totalPages: 1 })
        .items,
    ).toHaveLength(1);
    expect(parseAccountDetail({ ...account, statusReason: null, lockedOutUntil: null }).id).toBe(
      ID,
    );
  });

  const broken: [string, unknown][] = [
    ["effective classes that are not stored", { ...staffAccess, effectiveClassIds: [CLASS(12)] }],
    ["duplicate classes", { ...staffAccess, classIds: [CLASS(6), CLASS(6)] }],
    [
      "Student fields on a staff account",
      { ...staffAccess, student: { declaredClassId: null, primaryClassId: null } },
    ],
    ["a Student without its fields", { ...studentAccess, student: null }],
    ["a role that holds no class access", { ...staffAccess, role: "SuperAdmin" }],
    ["no effective classes", { ...staffAccess, effectiveClassIds: undefined }],
  ];
  for (const [name, body] of broken) {
    test(`refuses ${name}`, () => {
      expect(
        invalidResponse(
          (() => {
            try {
              parseClassAccess(body);
            } catch (error) {
              return error;
            }
          })(),
        ),
      ).toBe(true);
    });
  }

  test("refuses an account with an unknown status", () => {
    expect(() =>
      parseAccountPage({
        items: [{ ...account, status: "Locked" }],
        page: 1,
        pageSize: 20,
        totalCount: 1,
        totalPages: 1,
      }),
    ).toThrow(ApiError);
  });

  test("the editor accepts only distinct canonical classes", () => {
    const schema = createClassSetSchema(ORDERED);
    expect(schema.safeParse({ classIds: [] }).success).toBe(true);
    expect(schema.safeParse({ classIds: [CLASS(5), CLASS(12)] }).success).toBe(true);
    expect(schema.safeParse({ classIds: [CLASS(5), CLASS(5)] }).success).toBe(false);
    expect(schema.safeParse({ classIds: [ID] }).success).toBe(false);
  });
});

// ---- Set helpers and confirmation (D-5) ----------------------------------------------------------

test.describe("class sets", () => {
  test("order, difference and change detection follow the canonical grade order", () => {
    expect(inOrder([CLASS(9), CLASS(5), ID], ORDERED)).toEqual([CLASS(5), CLASS(9)]);
    expect(diff([CLASS(6), CLASS(9)], [CLASS(9), CLASS(7)], ORDERED)).toEqual({
      added: [CLASS(7)],
      removed: [CLASS(6)],
    });
    expect(hasChanges([CLASS(6), CLASS(9)], [CLASS(9), CLASS(6)])).toBe(false);
    expect(hasChanges([CLASS(6)], [CLASS(6), CLASS(7)])).toBe(true);
  });

  test("only a save that removes or revokes a class needs confirmation", () => {
    expect(needsConfirmation([CLASS(6)], [CLASS(6), CLASS(7)])).toBe(false); // pure addition
    expect(needsConfirmation([], [CLASS(6)])).toBe(false);
    expect(needsConfirmation([CLASS(6), CLASS(7)], [CLASS(7)])).toBe(true);
    expect(needsConfirmation([CLASS(6)], [])).toBe(true); // clearing
    expect(needsConfirmation([CLASS(6)], [CLASS(7)])).toBe(true); // replacing
  });

  test("the dialog mentions the primary class only when it is revoked", () => {
    expect(revokesPrimaryClass(studentAccess, [])).toBe(true);
    expect(revokesPrimaryClass(studentAccess, [CLASS(7), CLASS(8)])).toBe(false);
    expect(revokesPrimaryClass(staffAccess, [])).toBe(false);
    expect(
      revokesPrimaryClass({ student: { declaredClassId: null, primaryClassId: null } }, []),
    ).toBe(false);
  });
});

// ---- Account notes: display only, never a decision (D-2) -----------------------------------------

test.describe("account notes", () => {
  const now = new Date("2026-11-20T12:00:00Z");
  const notes = (changes: Partial<typeof account>, role = "AcademicAdmin") =>
    accountNotes({ ...account, role, ...changes }, now);

  test("each stored state gives its explanation, an active account none", () => {
    expect(notes({})).toEqual([]);
    expect(notes({ status: "Suspended" })).toEqual(["suspended"]);
    expect(notes({ status: "Suspended", suspendedUntil: "2026-11-21T00:00:00Z" })).toEqual([
      "suspendedUntil",
    ]);
    expect(notes({ status: "Suspended", suspendedUntil: "2026-11-19T00:00:00Z" })).toEqual([
      "suspensionEnded",
    ]);
    expect(notes({ status: "Blocked" })).toEqual(["blocked"]);
    expect(notes({ status: "Disabled" })).toEqual(["disabled"]);
    expect(notes({ invitationPending: true, emailConfirmed: false })).toEqual([
      "invitationPending",
    ]);
  });

  test("an unconfirmed email is a note for Students only (staff need none, as the server's rule)", () => {
    expect(notes({ emailConfirmed: false }, "Student")).toEqual(["emailUnconfirmed"]);
    expect(notes({ emailConfirmed: false }, "AcademicAdmin")).toEqual([]);
  });

  test("every note has a text in both languages", () => {
    for (const catalog of [enClassAccess, bnClassAccess]) {
      for (const key of [
        "suspended",
        "suspendedUntil",
        "suspensionEnded",
        "blocked",
        "disabled",
        "emailUnconfirmed",
        "invitationPending",
      ]) {
        expect(catalog.account.notes[key as keyof typeof catalog.account.notes]).toBeTruthy();
      }
    }
  });
});

// ---- Effective-classes label: never "can use now" without a possible sign-in (M1, L1) ------------

test.describe("effective-classes label", () => {
  const now = new Date("2026-11-21T12:00:00Z");
  const label = (invitationPending: boolean, lockedOutUntil: string | null) =>
    effectiveLabel({ invitationPending, lockedOutUntil }, now);

  test("pending invitation, a running lockout, both, or neither", () => {
    expect(label(false, null)).toBe("effective");
    expect(label(true, null)).toBe("effectiveAfterSignIn");
    expect(label(false, "2026-11-21T12:30:00Z")).toBe("effectiveAfterLockout");
    expect(label(true, "2026-11-21T12:30:00Z")).toBe("effectiveAfterInvitationAndLockout");
  });

  test("a lockout counts only while its end is in the future", () => {
    expect(isLockedOut({ lockedOutUntil: "2026-11-21T12:00:01Z" }, now)).toBe(true);
    expect(isLockedOut({ lockedOutUntil: "2026-11-21T12:00:00Z" }, now)).toBe(false);
    expect(isLockedOut({ lockedOutUntil: "2026-11-20T00:00:00Z" }, now)).toBe(false);
    expect(isLockedOut({ lockedOutUntil: null }, now)).toBe(false);
    expect(label(false, "2026-11-20T00:00:00Z")).toBe("effective");
  });

  test('every label and the lockout note exist in both languages and differ from "can use now"', () => {
    for (const catalog of [enClassAccess, bnClassAccess]) {
      const { access } = catalog;
      for (const key of [
        "effectiveAfterSignIn",
        "effectiveAfterLockout",
        "effectiveAfterInvitationAndLockout",
      ] as const) {
        expect(access[key]).toBeTruthy();
        expect(access[key]).not.toBe(access.effective);
      }
      expect(catalog.account.notes.lockedOut).toContain("{until}");
    }
    expect(enClassAccess.access.effectiveAfterSignIn).toBe(
      "Classes this account gets once it signs in",
    );
  });
});

// ---- Queries -------------------------------------------------------------------------------------

test.describe("queries", () => {
  test("keys are per account, and only answers without a clear refusal are uncertain", () => {
    expect(classAccessKeys.access(ID)).toEqual(["class-access", "access", ID]);
    expect(classAccessKeys.account(ID)).toEqual(["class-access", "account", ID]);
    expect(
      isUncertainOutcome(new ApiError({ status: 0, code: "client.network_error", title: "x" })),
    ).toBe(true);
    expect(
      isUncertainOutcome(new ApiError({ status: 503, code: "server.error", title: "x" })),
    ).toBe(true);
    expect(
      isUncertainOutcome(
        new ApiError({ status: 200, code: CLIENT_ERROR_CODES.invalidResponse, title: "x" }),
      ),
    ).toBe(true);
    expect(
      isUncertainOutcome(
        new ApiError({ status: 422, code: "identity.class_access.role_not_eligible", title: "x" }),
      ),
    ).toBe(false);
    expect(
      isUncertainOutcome(new ApiError({ status: 403, code: "auth.forbidden", title: "x" })),
    ).toBe(false);
  });
});

// ---- Navigation and wording ------------------------------------------------------------------------

test.describe("navigation and wording", () => {
  const labels = (permissions: string[]) =>
    visibleSections(panelConfigs.admin, permissions).flatMap((section) =>
      section.items.map((item) => item.labelKey),
    );

  test("Class access is shown only with users.manage-class-access, at /admin/class-access", () => {
    expect(PERMISSIONS.usersManageClassAccess).toBe("users.manage-class-access");
    expect(labels([PERMISSIONS.usersManageClassAccess])).toEqual([
      "panels.dashboard",
      "panels.classAccess",
      "panels.security",
    ]);
    expect(labels(["users.read", "academic.manage", "USERS.MANAGE-CLASS-ACCESS"])).not.toContain(
      "panels.classAccess",
    );
    const item = panelConfigs.admin.sections[0]!.items.find(
      (entry) => entry.labelKey === "panels.classAccess",
    );
    expect(item?.href).toBe("/admin/class-access");
  });

  test("the approved Bangla terms (owner decision D-4) and their English counterparts", () => {
    expect(bnNavigation.panels.classAccess).toBe("শ্রেণির প্রবেশাধিকার");
    expect(enNavigation.panels.classAccess).toBe("Class access");
    expect(bnClassAccess.access.storedStaff).toBe("নির্ধারিত শ্রেণি");
    expect(bnClassAccess.access.storedStudent).toBe("অনুমোদিত শ্রেণি");
    expect(bnClassAccess.access.declared).toBe("উল্লেখ করা শ্রেণি");
    expect(bnClassAccess.access.primary).toBe("প্রধান শ্রেণি");
    expect(bnAudit.actions.identity_class_access_changed).toBe(
      "শ্রেণির প্রবেশাধিকার পরিবর্তন করা হয়েছে",
    );
    expect(enAudit.actions.identity_class_access_changed).toBe("Class access changed");
    // The word the owner replaced is gone from the class-access texts.
    expect(JSON.stringify(bnClassAccess)).not.toContain("বরাদ্দ");
    expect(JSON.stringify(bnAudit.actions)).not.toContain("বরাদ্দ");
  });

  test("Bangla texts are in Bangla script and use Western digits only through number formats", () => {
    const values = (node: unknown): string[] =>
      typeof node === "string" ? [node] : Object.values(node as object).flatMap(values);
    for (const value of values(bnClassAccess)) {
      expect(value).not.toMatch(/[০-৯]/);
    }
    expect(bnClassAccess.page.title).toMatch(/[ঀ-৿]/);
  });
});
