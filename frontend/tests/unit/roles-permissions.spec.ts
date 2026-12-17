import { expect, test } from "@playwright/test";
import { QueryClient } from "@tanstack/react-query";

import {
  listPermissions,
  listRoles,
  type PermissionResponse,
  ROLE_PATHS,
  updateRolePermissions,
} from "@/features/roles/api";
import { permissionMessageKey } from "@/features/roles/labels";
import {
  buildPermissionSet,
  changeCounts,
  groupPermissions,
  hasChanges,
  isNotEffectiveYet,
  NOT_EFFECTIVE_YET,
  roleKindOf,
} from "@/features/roles/permission-set";
import {
  createPermissionSetSchema,
  isDelegableTo,
  parsePermissions,
  parseRole,
  parseRoles,
} from "@/features/roles/schemas";
import { panelConfigs, visibleSections } from "@/config/navigation";
import { ApiError, isApiError } from "@/lib/api/errors";
import { hasPermission, PERMISSIONS } from "@/lib/auth/permissions";
import {
  catalogMayBeStale,
  isUncertainOutcome,
  permissionsQueryKey,
  reloadAfterSave,
  reloadRoles,
  rolesQueryKey,
} from "@/features/roles/queries";
import { meQueryKey } from "@/features/auth/queries";
import { createApiClient } from "@/lib/api/client";

import bnRoles from "../../messages/bn/roles.json";
import enRoles from "../../messages/en/roles.json";
import { BASE_URL, setup } from "./support/fake-api";

/**
 * Test fixture mirroring the backend catalog (code, group, the roles it may be granted to under the
 * per-role delegation policy OB-59, order); not production data.
 */
const CATALOG: PermissionResponse[] = (
  [
    ["users.read", "users", ["AcademicAdmin"]],
    ["users.invite", "users", []],
    ["users.manage-status", "users", ["AcademicAdmin"]],
    ["roles.manage", "roles", []],
    ["sessions.manage", "sessions", []],
    ["audit.read", "audit", []],
    ["marketing.manage", "marketing", ["Marketing"]],
    ["settings.manage", "settings", []],
    ["academic.manage", "academic", ["AcademicAdmin"]],
    ["academic.publish", "academic", ["AcademicAdmin"]],
    ["users.manage-class-access", "users", []],
    ["exam.manage", "exam", ["AcademicAdmin"]], // L6.1
    ["exam.grade", "exam", ["AcademicAdmin"]],
  ] as const
).map(([code, group, delegableTo], index) => ({
  id: `00000000-0000-7000-8000-${String(101 + index).padStart(12, "0")}`,
  code,
  group,
  isDelegable: delegableTo.length > 0,
  delegableTo: [...delegableTo],
}));

const MARKETING_ID = "00000000-0000-7000-8000-000000000003";

const ROLES = [
  ["00000000-0000-7000-8000-000000000001", "SuperAdmin", false, CATALOG.map((p) => p.code)],
  ["00000000-0000-7000-8000-000000000002", "AcademicAdmin", true, ["users.read"]],
  [MARKETING_ID, "Marketing", true, []],
  ["00000000-0000-7000-8000-000000000004", "Student", false, []],
].map(([id, name, isEditable, permissions]) => ({
  id: id as string,
  name: name as string,
  isEditable: isEditable as boolean,
  permissions: permissions as string[],
}));

test.describe("role API calls (S2.1c contract)", () => {
  test("the paths are the generated ones", () => {
    expect(ROLE_PATHS).toEqual({
      roles: "/api/v1/roles",
      rolePermissions: "/api/v1/roles/{id}/permissions",
      permissions: "/api/v1/permissions",
    });
  });

  test("the reads are plain GETs without a CSRF token", async () => {
    const api = setup((call) => ({
      status: 200,
      body: call.path === "/api/v1/roles" ? ROLES : CATALOG,
    }));

    expect(await listRoles(api.client)).toEqual(ROLES);
    expect(await listPermissions(api.client)).toEqual(CATALOG);
    expect(api.calls.map((call) => [call.method, call.path, call.csrf])).toEqual([
      ["GET", "/api/v1/roles", null],
      ["GET", "/api/v1/permissions", null],
    ]);
  });

  test("the update is a PUT with the anti-forgery token and an encoded role id", async () => {
    const api = setup(() => ({ status: 200, body: ROLES[2] }));

    await updateRolePermissions(api.client, MARKETING_ID, []);
    await updateRolePermissions(api.client, "a b/c?", ["users.read"]);

    const puts = api.calls.filter((call) => call.method === "PUT");
    expect(puts.map((call) => call.path)).toEqual([
      `/api/v1/roles/${MARKETING_ID}/permissions`,
      "/api/v1/roles/a%20b%2Fc%3F/permissions",
    ]);
    expect(puts.every((call) => call.csrf === "token-1")).toBe(true);
  });

  test("the update sends the complete set as { permissions }", async () => {
    const bodies: unknown[] = [];
    const client = createApiClient({
      baseUrl: () => BASE_URL,
      fetch: async (_input, init) => {
        bodies.push(JSON.parse(String(init?.body)));
        return new Response(JSON.stringify(ROLES[2]), {
          status: 200,
          headers: { "Content-Type": "application/json" },
        });
      },
    });
    const selection = ["users.read", "marketing.manage"];

    await updateRolePermissions(client, MARKETING_ID, selection);
    await updateRolePermissions(client, MARKETING_ID, []);

    expect(bodies).toEqual([
      { permissions: ["users.read", "marketing.manage"] },
      { permissions: [] },
    ]);
    expect(selection).toEqual(["users.read", "marketing.manage"]); // the caller's array is not reused
  });
});

test.describe("role query keys", () => {
  test("are stable and distinct from the current user's", () => {
    expect(rolesQueryKey).toEqual(["roles"]);
    expect(permissionsQueryKey).toEqual(["permissions"]);
    expect(rolesQueryKey[0]).not.toBe(meQueryKey[0]);
    expect(permissionsQueryKey[0]).not.toBe(rolesQueryKey[0]);
  });

  test("a save reloads the roles only, not the catalog", async () => {
    const queryClient = new QueryClient();
    queryClient.setQueryData(rolesQueryKey, []);
    queryClient.setQueryData(permissionsQueryKey, CATALOG);

    await reloadRoles(queryClient);

    expect(queryClient.getQueryState(rolesQueryKey)?.isInvalidated).toBe(true);
    expect(queryClient.getQueryState(permissionsQueryKey)?.isInvalidated).toBe(false);
  });
});

test.describe("buildPermissionSet", () => {
  test("returns catalog order whatever the selection order", () => {
    expect(buildPermissionSet(["academic.manage", "users.read"], CATALOG, "AcademicAdmin")).toEqual(
      ["users.read", "academic.manage"],
    );
  });

  test("lists each code once", () => {
    expect(buildPermissionSet(["users.read", "users.read"], CATALOG, "AcademicAdmin")).toEqual([
      "users.read",
    ]);
  });

  test("leaves out unknown and SuperAdmin-only codes", () => {
    expect(
      buildPermissionSet(
        ["users.unknown", "USERS.READ", "roles.manage", "audit.read", "users.invite", "users.read"],
        CATALOG,
        "AcademicAdmin",
      ),
    ).toEqual(["users.read"]);
  });

  test("leaves out codes delegable only to the other role (OB-59)", () => {
    expect(
      buildPermissionSet(["marketing.manage", "users.read"], CATALOG, "AcademicAdmin"),
    ).toEqual(["users.read"]);
    expect(
      buildPermissionSet(
        [
          "users.read",
          "users.manage-status",
          "academic.manage",
          "academic.publish",
          "marketing.manage",
        ],
        CATALOG,
        "Marketing",
      ),
    ).toEqual(["marketing.manage"]);
  });

  test("allows the empty set", () => {
    expect(buildPermissionSet([], CATALOG, "AcademicAdmin")).toEqual([]);
    expect(buildPermissionSet(new Set<string>(), CATALOG, "Marketing")).toEqual([]);
  });
});

test.describe("isDelegableTo (per-role delegation policy, OB-59)", () => {
  const byCode = (code: string) => CATALOG.find((p) => p.code === code)!;

  test("academic and user permissions go to AcademicAdmin only", () => {
    for (const code of [
      "users.read",
      "users.manage-status",
      "academic.manage",
      "academic.publish",
    ]) {
      expect(isDelegableTo(byCode(code), "AcademicAdmin"), code).toBe(true);
      expect(isDelegableTo(byCode(code), "Marketing"), code).toBe(false);
    }
  });

  test("users.manage-class-access is SuperAdmin-only: no role can be given it or send it (S4.1b)", () => {
    const entry = byCode("users.manage-class-access");
    expect(entry.isDelegable).toBe(false);
    for (const role of ["AcademicAdmin", "Marketing", "Student", "SuperAdmin"]) {
      expect(isDelegableTo(entry, role), role).toBe(false);
    }
    expect(buildPermissionSet(["users.manage-class-access"], CATALOG, "AcademicAdmin")).toEqual([]);
    expect(buildPermissionSet(["users.manage-class-access"], CATALOG, "Marketing")).toEqual([]);
    for (const role of ["AcademicAdmin", "Marketing"]) {
      expect(
        createPermissionSetSchema(CATALOG, role).safeParse({
          permissions: ["users.manage-class-access"],
        }).success,
        role,
      ).toBe(false);
    }
  });

  test("marketing permissions go to Marketing only; SuperAdmin-only ones to nobody", () => {
    expect(isDelegableTo(byCode("marketing.manage"), "Marketing")).toBe(true);
    expect(isDelegableTo(byCode("marketing.manage"), "AcademicAdmin")).toBe(false);
    expect(isDelegableTo(byCode("audit.read"), "AcademicAdmin")).toBe(false);
    expect(isDelegableTo(byCode("audit.read"), "Marketing")).toBe(false);
  });

  test("a non-delegable entry is never delegable, whatever its role list says", () => {
    expect(isDelegableTo({ isDelegable: false, delegableTo: ["Marketing"] }, "Marketing")).toBe(
      false,
    );
  });
});

test.describe("hasChanges", () => {
  test("ignores order and duplicates", () => {
    expect(hasChanges(["users.read", "marketing.manage"], ["marketing.manage", "users.read"])).toBe(
      false,
    );
    expect(hasChanges(["users.read"], ["users.read", "users.read"])).toBe(false);
    expect(hasChanges([], [])).toBe(false);
  });

  test("detects an addition, a removal and a swap", () => {
    expect(hasChanges([], ["users.read"])).toBe(true);
    expect(hasChanges(["users.read"], [])).toBe(true);
    expect(hasChanges(["users.read"], ["marketing.manage"])).toBe(true);
  });
});

test.describe("groupPermissions", () => {
  test("keeps the group order and the catalog order inside each group", () => {
    expect(
      groupPermissions(CATALOG).map(({ group, permissions }) => [
        group,
        permissions.map((permission) => permission.code),
      ]),
    ).toEqual([
      ["users", ["users.read", "users.invite", "users.manage-status", "users.manage-class-access"]],
      ["roles", ["roles.manage"]],
      ["sessions", ["sessions.manage"]],
      ["audit", ["audit.read"]],
      ["marketing", ["marketing.manage"]],
      ["settings", ["settings.manage"]],
      ["academic", ["academic.manage", "academic.publish"]],
      ["exam", ["exam.manage", "exam.grade"]],
    ]);
  });

  test("contains every permission exactly once", () => {
    const codes = groupPermissions(CATALOG).flatMap(({ permissions }) =>
      permissions.map((permission) => permission.code),
    );
    expect(codes.toSorted()).toEqual(CATALOG.map((permission) => permission.code).toSorted());
  });

  test("handles an empty catalog", () => {
    expect(groupPermissions([])).toEqual([]);
  });
});

test.describe("not effective yet (decision D2)", () => {
  test("is exactly users.read, users.manage-status and marketing.manage (academic since L1.3, exam.grade since L6.3)", () => {
    expect([...NOT_EFFECTIVE_YET].toSorted()).toEqual([
      "marketing.manage",
      "users.manage-status",
      "users.read",
    ]);
    expect(isNotEffectiveYet("users.read")).toBe(true);
    expect(isNotEffectiveYet("academic.manage")).toBe(false);
    expect(isNotEffectiveYet("audit.read")).toBe(false);
    expect(isNotEffectiveYet("exam.grade")).toBe(false);
  });

  test("lists only delegable permissions", () => {
    const delegable = CATALOG.filter((p) => p.isDelegable).map((p) => p.code);
    expect(NOT_EFFECTIVE_YET.every((code) => delegable.includes(code))).toBe(true);
  });
});

test.describe("response shape checks (decision P9)", () => {
  const invalid = (run: () => unknown) => {
    try {
      run();
    } catch (error) {
      return isApiError(error) && error.code === "client.invalid_response" && error.status === 200;
    }
    return false;
  };

  test("valid responses pass unchanged; extra fields are dropped", () => {
    expect(parseRoles(ROLES)).toEqual(ROLES);
    expect(parsePermissions(CATALOG)).toEqual(CATALOG);
    expect(parsePermissions([{ ...CATALOG[0], description: "x" }])).toEqual([CATALOG[0]]);
    expect(parseRoles([])).toEqual([]);
  });

  test("anything else is client.invalid_response (never retried as transient)", () => {
    for (const data of [
      "<html>Not the API</html>",
      null,
      {},
      [{ id: MARKETING_ID }],
      [{ ...ROLES[0], isEditable: "false" }],
      [{ ...ROLES[0], permissions: ["users.read", 5] }],
      [{ ...ROLES[0], name: "" }],
      [ROLES[0], ROLES[0]],
    ]) {
      expect(
        invalid(() => parseRoles(data)),
        JSON.stringify(data),
      ).toBe(true);
    }
    for (const data of [
      "text",
      [{ ...CATALOG[0], isDelegable: undefined }],
      [{ ...CATALOG[0], delegableTo: undefined }],
      [{ ...CATALOG[0], delegableTo: "AcademicAdmin" }],
      [{ ...CATALOG[0], delegableTo: [""] }],
      [{ ...CATALOG[0], code: "" }],
      [CATALOG[0], CATALOG[0]],
    ]) {
      expect(
        invalid(() => parsePermissions(data)),
        JSON.stringify(data),
      ).toBe(true);
    }
  });

  test("a malformed read fails the call itself", async () => {
    const api = setup(() => ({ status: 200, body: [{ id: MARKETING_ID }] }));
    await expect(listRoles(api.client)).rejects.toMatchObject({ code: "client.invalid_response" });
  });
});

test.describe("role presentation", () => {
  test("follows the API's data: SuperAdmin by name, the others by isEditable", () => {
    expect(ROLES.map(roleKindOf)).toEqual(["superAdmin", "editable", "editable", "none"]);
    expect(roleKindOf({ name: "SuperAdmin", isEditable: true })).toBe("superAdmin");
    expect(roleKindOf({ name: "NewRole", isEditable: false })).toBe("none");
  });
});

test.describe("permission labels", () => {
  test("message keys have no dots or hyphens", () => {
    expect(permissionMessageKey("users.manage-status")).toBe("users_manage_status");
    expect(permissionMessageKey("roles.manage")).toBe("roles_manage");
  });

  test("every catalog code and group has a label and description in both languages", () => {
    for (const catalog of [bnRoles, enRoles]) {
      const labels = catalog.permissions as Record<string, { label: string; description: string }>;
      for (const { code, group } of CATALOG) {
        expect(labels[permissionMessageKey(code)]?.label, code).toBeTruthy();
        expect(labels[permissionMessageKey(code)]?.description, code).toBeTruthy();
        expect((catalog.groups as Record<string, string>)[group], group).toBeTruthy();
      }
    }
  });
});

test.describe("permission-based navigation (S2.2)", () => {
  const labels = (permissions: string[]) =>
    visibleSections(panelConfigs.admin, permissions).flatMap((section) =>
      section.items.map((item) => item.labelKey),
    );

  test("Roles & Permissions is shown only with roles.manage", () => {
    expect(labels([PERMISSIONS.rolesManage])).toEqual([
      "panels.dashboard",
      "panels.roles",
      "panels.security",
    ]);
    expect(labels([])).toEqual(["panels.dashboard", "panels.security"]);
    expect(labels(["users.read", "ROLES.MANAGE", "roles.manage "])).toEqual([
      "panels.dashboard",
      "panels.security",
    ]);
  });

  test("other panels are unchanged", () => {
    for (const area of ["student", "marketing"] as const) {
      expect(visibleSections(panelConfigs[area], [])).toEqual(panelConfigs[area].sections);
    }
  });

  test("hasPermission is exact and safe for missing data", () => {
    expect(hasPermission({ permissions: ["roles.manage"] }, "roles.manage")).toBe(true);
    expect(hasPermission({ permissions: ["roles.manage"] }, "roles")).toBe(false);
    expect(hasPermission({ permissions: null }, "roles.manage")).toBe(false);
    expect(hasPermission(undefined, "roles.manage")).toBe(false);
  });
});

// ---- S2.2c ------------------------------------------------------------------------------------

const apiError = (status: number, code: string) => new ApiError({ status, code, title: code });

test.describe("edit form schema (mirrors the API's request validation)", () => {
  const schema = createPermissionSetSchema(CATALOG, "AcademicAdmin");
  const valid = (permissions: unknown) => schema.safeParse({ permissions }).success;

  test("accepts any set of codes delegable to the role, including the empty set", () => {
    expect(valid([])).toBe(true);
    expect(valid(["users.read"])).toBe(true);
    expect(valid(["academic.manage", "users.read", "users.manage-status"])).toBe(true);
  });

  test("rejects codes delegable only to the other role (OB-59)", () => {
    expect(valid(["marketing.manage"])).toBe(false);
    expect(valid(["users.read", "marketing.manage"])).toBe(false);

    const marketing = createPermissionSetSchema(CATALOG, "Marketing");
    expect(marketing.safeParse({ permissions: ["marketing.manage"] }).success).toBe(true);
    for (const code of [
      "users.read",
      "users.manage-status",
      "academic.manage",
      "academic.publish",
    ]) {
      expect(marketing.safeParse({ permissions: [code] }).success, code).toBe(false);
    }
  });

  test("rejects duplicates, unknown and SuperAdmin-only codes, and too many entries", () => {
    expect(valid(["users.read", "users.read"])).toBe(false);
    expect(valid(["users.unknown"])).toBe(false);
    expect(valid(["USERS.READ"])).toBe(false);
    for (const code of [
      "users.invite",
      "roles.manage",
      "sessions.manage",
      "audit.read",
      "settings.manage",
    ]) {
      expect(valid([code]), code).toBe(false);
    }
    expect(valid(Array.from({ length: CATALOG.length + 1 }, () => "users.read"))).toBe(false);
    expect(valid(undefined)).toBe(false);
  });

  test("with an empty catalog nothing at all is valid but the empty set", () => {
    const empty = createPermissionSetSchema([], "AcademicAdmin");
    expect(empty.safeParse({ permissions: [] }).success).toBe(true);
    expect(empty.safeParse({ permissions: ["users.read"] }).success).toBe(false);
  });
});

test.describe("change summary", () => {
  test("counts additions and removals, ignoring order and duplicates", () => {
    expect(changeCounts([], [])).toEqual({ added: 0, removed: 0 });
    expect(changeCounts(["users.read"], ["users.read", "marketing.manage"])).toEqual({
      added: 1,
      removed: 0,
    });
    expect(changeCounts(["users.read", "marketing.manage"], ["users.manage-status"])).toEqual({
      added: 1,
      removed: 2,
    });
    expect(changeCounts(["users.read"], ["users.read", "users.read"])).toEqual({
      added: 0,
      removed: 0,
    });
  });
});

test.describe("save outcomes", () => {
  test("no answer, a 5xx or an unusable answer may still have been committed", () => {
    expect(isUncertainOutcome(apiError(0, "client.network_error"))).toBe(true);
    expect(isUncertainOutcome(apiError(0, "client.aborted"))).toBe(true);
    expect(isUncertainOutcome(apiError(500, "server.error"))).toBe(true);
    expect(isUncertainOutcome(apiError(503, "server.unavailable"))).toBe(true);
    expect(isUncertainOutcome(apiError(200, "client.invalid_response"))).toBe(true);
    expect(isUncertainOutcome(new Error("unexpected"))).toBe(true);
  });

  test("4xx answers are refusals", () => {
    for (const [status, code] of [
      [400, "validation.failed"],
      [401, "auth.unauthenticated"],
      [403, "auth.forbidden"],
      [403, "auth.csrf_invalid"],
      [404, "identity.role.not_found"],
      [422, "identity.role.permission_not_delegable"],
    ] as const) {
      expect(isUncertainOutcome(apiError(status, code)), code).toBe(false);
    }
  });

  test("only 400 and 422 suggest an outdated catalog", () => {
    expect(catalogMayBeStale(apiError(400, "validation.failed"))).toBe(true);
    expect(catalogMayBeStale(apiError(422, "identity.role.not_editable"))).toBe(true);
    expect(catalogMayBeStale(apiError(404, "identity.role.not_found"))).toBe(false);
    expect(catalogMayBeStale(apiError(500, "server.error"))).toBe(false);
    expect(catalogMayBeStale(undefined)).toBe(false);
  });
});

test.describe("reload after a save (decision P8)", () => {
  const seeded = () => {
    const queryClient = new QueryClient();
    queryClient.setQueryData(rolesQueryKey, ROLES);
    queryClient.setQueryData(permissionsQueryKey, CATALOG);
    return queryClient;
  };
  const invalidated = (queryClient: QueryClient) => [
    queryClient.getQueryState(rolesQueryKey)?.isInvalidated ?? false,
    queryClient.getQueryState(permissionsQueryKey)?.isInvalidated ?? false,
  ];

  test("after success and after any failure the roles are reloaded", async () => {
    for (const error of [
      undefined,
      apiError(500, "server.error"),
      apiError(0, "client.network_error"),
      apiError(404, "identity.role.not_found"),
    ]) {
      const queryClient = seeded();
      await reloadAfterSave(queryClient, error);
      expect(invalidated(queryClient), String(error)).toEqual([true, false]);
    }
  });

  test("after a 400 or 422 the catalog is reloaded too", async () => {
    for (const error of [
      apiError(400, "validation.failed"),
      apiError(422, "identity.role.permission_not_delegable"),
    ]) {
      const queryClient = seeded();
      await reloadAfterSave(queryClient, error);
      expect(invalidated(queryClient)).toEqual([true, true]);
    }
  });

  test("nothing is reloaded when the session ended", async () => {
    const queryClient = seeded();
    await reloadAfterSave(queryClient, apiError(401, "auth.session_invalid"));
    expect(invalidated(queryClient)).toEqual([false, false]);
  });
});

test.describe("PUT answer check", () => {
  test("the committed role is checked like the reads", async () => {
    expect(parseRole(ROLES[1])).toEqual(ROLES[1]);
    const api = setup(() => ({ status: 200, body: { id: MARKETING_ID } }));
    await expect(updateRolePermissions(api.client, MARKETING_ID, [])).rejects.toMatchObject({
      code: "client.invalid_response",
    });
  });
});
