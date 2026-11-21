// TEST-ONLY: the class-access management API (S4.3/S4.4) and the user list it needs, for the stub API,
// in memory per stub world. It mirrors the real contract the frontend relies on: `GET /api/v1/users`
// (`users.read`; role filter, search, newest first, `PagedResponse`), `GET /api/v1/users/{id}`, and
// `GET/PUT /api/v1/users/{id}/class-access` (`users.manage-class-access`, CSRF on `PUT`; full-set
// replacement; `400 validation.failed`, `404 identity.user.not_found`,
// `422 identity.class_access.superadmin_implicit`; the response with `classIds`, `effectiveClassIds` and
// `student`). Its effective classes copy the server's rule only so the page can be exercised; the
// real decision is the API's, which the real-API specs verify. Not production code.

const CLASS_IDS = [5, 6, 7, 8, 9, 10, 11, 12].map(
  (grade) => `00000000-0000-7000-8000-00000000${String(1000 + grade).padStart(4, "0")}`,
);
const MANAGED = ["AcademicAdmin", "Marketing", "Student"];
const SORTED = (classIds) => CLASS_IDS.filter((classId) => classIds.includes(classId));

export function createClassAccessStub({
  worldOf,
  users,
  sessionFromAccess,
  verifyStateChange,
  permissionsOf,
  send,
  problem,
  readJson,
}) {
  const state = (worldName) => {
    const world = worldOf(worldName);
    world.classAccess ??= { staff: new Map(), student: new Map(), profiles: new Map() };
    return world.classAccess;
  };

  const invitationPending = (user) => user.password == null;

  /** The stub's copy of the server rule (S4.2): usable, not deleted, and a confirmed email for Students. */
  const eligible = (user, now = new Date()) =>
    !user.deleted &&
    (user.status === "Active" ||
      (user.status === "Suspended" &&
        user.suspendedUntil != null &&
        new Date(user.suspendedUntil) <= now)) &&
    (user.role !== "Student" || user.emailConfirmed);

  const stored = (store, user) =>
    user.role === "Student"
      ? [...(store.student.get(user.id) ?? new Map())]
          .filter(([, status]) => status === "Approved")
          .map(([classId]) => classId)
      : [...(store.staff.get(user.id) ?? new Set())];

  const accessView = (store, user) => {
    const classIds = SORTED(stored(store, user));
    const profile = store.profiles.get(user.id);
    return {
      userId: user.id,
      role: user.role,
      classIds,
      effectiveClassIds: eligible(user) ? classIds : [],
      student:
        user.role === "Student"
          ? { declaredClassId: profile?.declared ?? null, primaryClassId: profile?.primary ?? null }
          : null,
    };
  };

  const summary = (user) => ({
    id: user.id,
    email: user.email,
    fullName: user.fullName,
    role: user.role,
    status: user.status,
    suspendedUntil: user.suspendedUntil,
    emailConfirmed: user.emailConfirmed,
    invitationPending: invitationPending(user),
    lastLoginAt: null,
    createdAt: user.createdAt,
  });

  const detail = (user) => ({
    ...summary(user),
    statusReason: user.status === "Active" ? null : "Test reason",
    statusChangedAt: null,
    invitationExpiresAt: null,
    preferredLanguage: user.preferredLanguage,
    lockedOutUntil: user.lockedOutUntil ?? null,
    createdBy: null,
  });

  /** A user of the caller's world (worlds isolate parallel tests), not deleted. */
  const target = (caller, id) => {
    const user = users.get(id);
    return user && !user.deleted && user.world === caller.world ? user : undefined;
  };

  const invalid = (res) =>
    send(res, 400, {
      status: 400,
      title: "validation.failed",
      code: "validation.failed",
      errors: { classIds: ["The class ids are invalid."] },
    });

  async function handle(req, res, cookies, url) {
    const session = sessionFromAccess(cookies);
    if (!session) return problem(res, 401, "auth.unauthenticated");
    const caller = users.get(session.userId);
    const permissions = permissionsOf(caller.role, caller.world);
    const [, , , , id, action] = url.pathname.split("/").map(decodeURIComponent);

    // GET /api/v1/users and GET /api/v1/users/{id} (users.read).
    if (req.method === "GET" && action === undefined) {
      if (!permissions.includes("users.read")) return problem(res, 403, "auth.forbidden");
      if (id !== undefined) {
        const user = target(caller, id);
        return user ? send(res, 200, detail(user)) : problem(res, 404, "identity.user.not_found");
      }
      const query = url.searchParams;
      const page = Number(query.get("page") ?? 1);
      const pageSize = Number(query.get("pageSize") ?? 20);
      const search = (query.get("search") ?? "").trim().toLowerCase();
      const role = query.get("role");
      if (!(page >= 1) || !(pageSize >= 1 && pageSize <= 100) || search.length > 100) {
        return send(res, 400, {
          status: 400,
          title: "validation.failed",
          code: "validation.failed",
        });
      }
      const matches = [...users.values()]
        .filter((user) => user.world === caller.world && !user.deleted)
        .filter((user) => !role || user.role === role)
        .filter(
          (user) =>
            !search ||
            user.email.toLowerCase().includes(search) ||
            user.fullName.toLowerCase().includes(search),
        )
        .sort((a, b) => b.createdAt.localeCompare(a.createdAt) || a.id.localeCompare(b.id));
      return send(res, 200, {
        items: matches.slice((page - 1) * pageSize, page * pageSize).map(summary),
        page,
        pageSize,
        totalCount: matches.length,
        totalPages: Math.ceil(matches.length / pageSize),
      });
    }

    // GET/PUT /api/v1/users/{id}/class-access (users.manage-class-access, SuperAdmin only).
    if (action === "class-access" && (req.method === "GET" || req.method === "PUT")) {
      if (!permissions.includes("users.manage-class-access")) {
        return problem(res, 403, "auth.forbidden");
      }
      if (req.method === "PUT" && !verifyStateChange(req, res, cookies)) return;
      let classIds;
      if (req.method === "PUT") {
        const body = await readJson(req);
        classIds = body?.classIds;
        if (
          !Array.isArray(classIds) ||
          classIds.length > CLASS_IDS.length ||
          new Set(classIds).size !== classIds.length ||
          classIds.some((classId) => !CLASS_IDS.includes(classId))
        ) {
          return invalid(res);
        }
      }
      const user = target(caller, id);
      if (!user) return problem(res, 404, "identity.user.not_found");
      if (user.role === "SuperAdmin") {
        return problem(res, 422, "identity.class_access.superadmin_implicit");
      }
      if (!MANAGED.includes(user.role)) {
        return problem(res, 422, "identity.class_access.role_not_eligible");
      }
      const store = state(caller.world);
      if (classIds) {
        if (user.role === "Student") {
          const rows = store.student.get(user.id) ?? new Map();
          for (const [classId, status] of rows) {
            if (status === "Approved" && !classIds.includes(classId)) rows.set(classId, "Revoked");
          }
          for (const classId of classIds) rows.set(classId, "Approved");
          store.student.set(user.id, rows);
          const profile = store.profiles.get(user.id);
          if (profile?.primary && !classIds.includes(profile.primary)) profile.primary = null;
        } else {
          store.staff.set(user.id, new Set(classIds));
        }
      }
      return send(res, 200, accessView(store, user));
    }

    return problem(res, 404, "resource.not_found");
  }

  /** `studentClassAccess` of `/me` (S4.3, D-C): effective approved classes only; `null` for other roles. */
  function meFields(user) {
    if (user.role !== "Student") return null;
    const store = state(user.world);
    const approved = eligible(user) ? SORTED(stored(store, user)) : [];
    const profile = store.profiles.get(user.id);
    return {
      declaredClassId: profile?.declared ?? null,
      approvedClassIds: approved,
      primaryClassId:
        profile?.primary && approved.includes(profile.primary) ? profile.primary : null,
    };
  }

  /**
   * Test setup, like direct SQL: a user's stored classes (staff `classIds`; Student `approved` and
   * `revoked`) and a Student's `declared` and `primary` class. Returns the access view.
   */
  function setAccess(worldName, userId, body) {
    const user = users.get(userId);
    if (!user || user.world !== worldName) return undefined;
    const store = state(worldName);
    if (user.role === "Student") {
      const rows = new Map();
      for (const classId of body.revoked ?? []) rows.set(classId, "Revoked");
      for (const classId of body.approved ?? []) rows.set(classId, "Approved");
      store.student.set(user.id, rows);
      if ("declared" in body || "primary" in body) {
        store.profiles.set(user.id, {
          declared: body.declared ?? null,
          primary: body.primary ?? null,
        });
      }
    } else {
      store.staff.set(user.id, new Set(body.classIds ?? []));
    }
    return accessView(store, user);
  }

  const getAccess = (worldName, userId) => {
    const user = users.get(userId);
    return user && user.world === worldName ? accessView(state(worldName), user) : undefined;
  };

  return {
    handle,
    meFields,
    setAccess,
    getAccess,
    isPath: (path) => /^\/api\/v1\/users(\/[^/]+(\/class-access)?)?$/.test(path),
  };
}
