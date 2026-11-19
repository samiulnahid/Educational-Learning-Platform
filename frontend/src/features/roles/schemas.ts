import { z } from "@/lib/zod";

import type { PermissionResponse, RoleResponse } from "@/features/roles/api";
import { ApiError, CLIENT_ERROR_CODES } from "@/lib/api/errors";

/**
 * Runtime checks of the role API's responses (S2.2, decision P9). A response of the wrong shape (or
 * not JSON at all, which the API client returns as text) becomes `client.invalid_response`: the page
 * shows its error state with a retry, never a partial or editable view. Not retried automatically
 * (status 200, not transient). Extra fields are ignored.
 */

const roleSchema = z.object({
  id: z.string().min(1),
  name: z.string().min(1),
  isEditable: z.boolean(),
  permissions: z.array(z.string().min(1)),
});

const permissionSchema = z.object({
  id: z.string().min(1),
  code: z.string().min(1),
  group: z.string().min(1),
  isDelegable: z.boolean(),
  /** The roles SuperAdmin may grant it to (per-role delegation policy, OB-59). */
  delegableTo: z.array(z.string().min(1)),
});

const rolesSchema = z
  .array(roleSchema)
  .refine((roles) => new Set(roles.map((role) => role.id)).size === roles.length);

const permissionsSchema = z
  .array(permissionSchema)
  .refine(
    (permissions) =>
      new Set(permissions.map((permission) => permission.code)).size === permissions.length,
  );

/** The `PUT` answer: the role with the committed set. */
export function parseRole(data: unknown): RoleResponse {
  return parseOrThrow(roleSchema, data);
}

export function parseRoles(data: unknown): RoleResponse[] {
  return parseOrThrow(rolesSchema, data);
}

export function parsePermissions(data: unknown): PermissionResponse[] {
  return parseOrThrow(permissionsSchema, data);
}

/**
 * The edit form's values (S2.2c, decision P3), mirroring the API's request validation for the given
 * catalog and role: at most one entry per catalog permission, no duplicates, and only codes
 * delegable to this role (OB-59; they are known codes). The API stays the authority; this keeps the
 * UI from ever sending anything else.
 */
export function createPermissionSetSchema(
  catalog: readonly PermissionResponse[],
  roleName: string,
) {
  const delegable = new Set(catalog.filter((p) => isDelegableTo(p, roleName)).map((p) => p.code));
  return z.object({
    permissions: z
      .array(z.string())
      .max(catalog.length)
      .refine((codes) => new Set(codes).size === codes.length)
      .refine((codes) => codes.every((code) => delegable.has(code))),
  });
}

export type PermissionSetValues = z.infer<ReturnType<typeof createPermissionSetSchema>>;

/** Whether SuperAdmin may grant the permission to the role named `roleName` (OB-59). */
export function isDelegableTo(
  permission: Pick<PermissionResponse, "isDelegable" | "delegableTo">,
  roleName: string,
): boolean {
  return permission.isDelegable && permission.delegableTo.includes(roleName);
}

function parseOrThrow<T>(schema: z.ZodType<T>, data: unknown): T {
  const result = schema.safeParse(data);
  if (result.success) return result.data;
  throw new ApiError({
    status: 200,
    code: CLIENT_ERROR_CODES.invalidResponse,
    title: "The server returned an invalid response",
    cause: result.error,
  });
}
