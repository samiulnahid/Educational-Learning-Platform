// TEST-ONLY: the Student tools API (L9a) for the stub API, in memory per stub world. It mirrors the contract the
// frontend relies on: Student role only (`403 auth.forbidden` otherwise), the Student's current approved classes on
// every request (a target or note of another class is Unavailable or `404`, reading such a note `204` as when there
// is none; another class's list is `404 academic.class.not_found`; the unfiltered lists show a bookmark or note of a
// class no longer approved as a bare placeholder without target, class, grade or note text), idempotent bookmarks
// (`200`), removal `204` (also when nothing is left; a bookmark or note by id: only the Student's own, always `204`), the target's
// not-found error for an Unavailable target, plain-text notes (trimmed, NFC, 1–5,000 characters) with optimistic
// versions (`409 student_tools.note.version_conflict`), the 1,000 limits (`422`), the exact `kind` names and bounds
// (`400`), newest first, no title or other fact of an Unavailable target, the upcoming tests across the approved
// classes by opening time, anti-forgery checks on writes and `no-store`.
// Simplification: the targets (lessons, practice quizzes and tests with their state now) and the upcoming tests are
// SEEDED per world or Student (like direct SQL), not derived from the content, quiz and test stubs; the real visibility,
// access and window rules are integration-tested against the real API. Not production code.

const BOOKMARKS = "/api/v1/me/bookmarks";
const BOOKMARK = /^\/api\/v1\/me\/bookmarks\/(lessons|quizzes|tests)\/([^/]+)$/;
const BOOKMARK_ANY = /^\/api\/v1\/me\/bookmarks\/[^/]+\/[^/]+$/;
const BOOKMARK_ID = /^\/api\/v1\/me\/bookmarks\/([^/]+)$/;
const NOTES = "/api/v1/me/notes";
const NOTE = /^\/api\/v1\/me\/notes\/([^/]+)$/;
const NOTE_ID = /^\/api\/v1\/me\/notes\/by-id\/([^/]+)$/;
const UPCOMING = "/api/v1/me/tests/upcoming";
const KINDS = ["Lesson", "Quiz", "Test"];
const KIND_OF = { lessons: "Lesson", quizzes: "Quiz", tests: "Test" };
const NOT_FOUND = {
  Lesson: "content.item.not_found",
  Quiz: "assessment.quiz.not_found",
  Test: "assessment.test.not_found",
};
const MAX_PAGE_SIZE = 100;
const NOTE_MAX = 5000;
const LIMIT = 1000;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const EMPTY_GUID = "00000000-0000-0000-0000-000000000000";

/** The stub's class ids end in the grade (`…001006` is Class 6), like the reference data's. */
const gradeOf = (classId) => Number(classId.slice(-2));

export function createStudentToolsStub({
  worldOf,
  users,
  sessionFromAccess,
  verifyStateChange,
  approvedClassIdsOf,
  send,
  problem,
  readJson,
}) {
  let sequence = 0;
  const state = (worldName) => {
    const world = worldOf(worldName);
    world.studentTools ??= {
      targets: new Map(),
      bookmarks: new Map(),
      notes: new Map(),
      upcoming: new Map(),
    };
    return world.studentTools;
  };
  const isPath = (pathname) =>
    pathname === BOOKMARKS ||
    BOOKMARK_ANY.test(pathname) ||
    BOOKMARK_ID.test(pathname) ||
    pathname === NOTES ||
    NOTE.test(pathname) ||
    NOTE_ID.test(pathname) ||
    pathname === UPCOMING;
  const answer = (res, status, body) => {
    res.setHeader("Cache-Control", "no-store");
    return send(res, status, body);
  };
  const refuse = (res, status, code) => {
    res.setHeader("Cache-Control", "no-store");
    return problem(res, status, code);
  };
  const invalid = (res, field) =>
    answer(res, 400, {
      type: "https://tools.ietf.org/html/rfc9110#section-15.5.1",
      title: "One or more validation errors occurred.",
      status: 400,
      code: "validation.failed",
      errors: { [field]: ["Invalid."] },
    });
  const now = () => new Date(Date.now() + sequence++).toISOString();

  /**
   * Seeds a world's targets (`targets: [{ kind, id, classId, state, title, language?, isFallback?, subjectId?,
   * lessonKind? }]`, `state` one of Available, Locked, Unavailable) and, for a Student, their bookmarks
   * (`[{ kind, targetId, createdAt? }]`), notes (`[{ itemId, body, version?, updatedAt? }]`) and upcoming tests (the
   * StudentTestResponse shape).
   */
  function seed(worldName, userId, spec) {
    const store = state(worldName);
    for (const target of spec.targets ?? [])
      store.targets.set(`${target.kind}:${target.id}`, target);
    // World-wide: every Student of the world holds this many bookmarks already.
    if (spec.extraBookmarks !== undefined) store.extraBookmarks = spec.extraBookmarks;
    if (!userId) return;
    if (spec.bookmarks) {
      store.bookmarks.set(
        userId,
        spec.bookmarks.map((bookmark) => ({
          id: crypto.randomUUID(),
          kind: bookmark.kind,
          targetId: bookmark.targetId,
          classId: store.targets.get(`${bookmark.kind}:${bookmark.targetId}`).classId,
          createdAt: bookmark.createdAt ?? now(),
        })),
      );
    }
    if (spec.notes) {
      store.notes.set(
        userId,
        new Map(
          spec.notes.map((note) => {
            const at = note.updatedAt ?? now();
            return [
              note.itemId,
              {
                id: note.id ?? crypto.randomUUID(),
                itemId: note.itemId,
                classId: store.targets.get(`Lesson:${note.itemId}`).classId,
                body: note.body,
                version: note.version ?? 1,
                createdAt: note.createdAt ?? at,
                updatedAt: at,
              },
            ];
          }),
        ),
      );
    }
    if (spec.upcoming) store.upcoming.set(userId, spec.upcoming);
  }

  /** The target's state for this Student now: Unavailable outside the approved classes or when seeded so. */
  const viewOf = (store, approved, kind, targetId) => {
    const target = store.targets.get(`${kind}:${targetId}`);
    if (!target || !approved.includes(target.classId) || target.state === "Unavailable")
      return { state: "Unavailable", target: null };
    return { state: target.state, target };
  };

  const bookmarkView = (store, approved, bookmark) => {
    if (!approved.includes(bookmark.classId)) {
      // A class no longer approved: only the Student's own facts, nothing of the target or class.
      return {
        id: bookmark.id,
        kind: bookmark.kind,
        targetId: null,
        classId: null,
        grade: null,
        state: "Unavailable",
        title: null,
        language: null,
        isFallback: null,
        subjectId: null,
        lessonKind: null,
        createdAt: bookmark.createdAt,
      };
    }
    const { state: targetState, target } = viewOf(
      store,
      approved,
      bookmark.kind,
      bookmark.targetId,
    );
    return {
      id: bookmark.id,
      kind: bookmark.kind,
      targetId: bookmark.targetId,
      classId: bookmark.classId,
      grade: gradeOf(bookmark.classId),
      state: targetState,
      title: target?.title ?? null,
      language: target ? (target.language ?? "en") : null,
      isFallback: target ? (target.isFallback ?? false) : null,
      subjectId: target?.subjectId ?? null,
      lessonKind: target && bookmark.kind === "Lesson" ? (target.lessonKind ?? "Note") : null,
      createdAt: bookmark.createdAt,
    };
  };

  const noteView = (store, approved, note) => {
    if (!approved.includes(note.classId)) {
      // A class no longer approved: only the note's own id and times, nothing of its text, lesson or class.
      return {
        id: note.id,
        itemId: null,
        classId: null,
        grade: null,
        body: null,
        version: null,
        createdAt: note.createdAt,
        updatedAt: note.updatedAt,
        lessonState: "Unavailable",
        lessonTitle: null,
        language: null,
        isFallback: null,
        subjectId: null,
      };
    }
    const { state: lessonState, target } = viewOf(store, approved, "Lesson", note.itemId);
    return {
      ...note,
      grade: gradeOf(note.classId),
      lessonState,
      lessonTitle: target?.title ?? null,
      language: target ? (target.language ?? "en") : null,
      isFallback: target ? (target.isFallback ?? false) : null,
      subjectId: target?.subjectId ?? null,
    };
  };

  const paging = (url) => {
    const page = Number(url.searchParams.get("page") ?? 1);
    const pageSize = Number(url.searchParams.get("pageSize") ?? 20);
    if (!Number.isInteger(page) || page < 1) return { field: "Page" };
    if (!Number.isInteger(pageSize) || pageSize < 1 || pageSize > MAX_PAGE_SIZE)
      return { field: "PageSize" };
    return { page, pageSize };
  };
  const pageOf = (items, page, pageSize) => ({
    items: items.slice((page - 1) * pageSize, page * pageSize),
    page,
    pageSize,
    totalCount: items.length,
    totalPages: Math.ceil(items.length / pageSize),
  });

  /** The NFC, trimmed note or null (like StudentToolRules.NormalizeNote). */
  const normalize = (text) => {
    if (typeof text !== "string" || !text.isWellFormed() || text.includes("\0")) return null;
    const value = text.trim().normalize("NFC");
    return value.length === 0 || value.length > NOTE_MAX ? null : value;
  };

  async function handle(req, res, cookies, url) {
    const session = sessionFromAccess(cookies);
    if (!session) return refuse(res, 401, "auth.unauthenticated");
    const user = users.get(session.userId);
    if (user.role !== "Student") return refuse(res, 403, "auth.forbidden");
    const approved = approvedClassIdsOf(user);
    const store = state(user.world);
    const mine = store.bookmarks.get(user.id) ?? [];
    store.bookmarks.set(user.id, mine);
    const notes = store.notes.get(user.id) ?? new Map();
    store.notes.set(user.id, notes);
    const classFilter = (field = "ClassId") => {
      const classId = url.searchParams.get("classId");
      if (classId === null) return { classes: approved };
      if (!GUID.test(classId) || classId === EMPTY_GUID) return { invalid: field };
      if (!approved.includes(classId)) return { missing: true };
      return { classes: [classId] };
    };

    if (req.method === "GET" && url.pathname === UPCOMING) {
      const paged = paging(url);
      if (paged.field) return invalid(res, paged.field);
      const all = (store.upcoming.get(user.id) ?? [])
        .filter((test) => approved.includes(test.classId))
        .sort((a, b) => a.opensAt.localeCompare(b.opensAt) || a.id.localeCompare(b.id));
      return answer(res, 200, pageOf(all, paged.page, paged.pageSize));
    }

    if (req.method === "GET" && url.pathname === BOOKMARKS) {
      const scope = classFilter();
      if (scope.invalid) return invalid(res, scope.invalid);
      if (scope.missing) return refuse(res, 404, "academic.class.not_found");
      const kind = url.searchParams.get("kind");
      if (kind !== null && !KINDS.includes(kind)) return invalid(res, "Kind");
      const paged = paging(url);
      if (paged.field) return invalid(res, paged.field);
      const all = mine
        .filter(
          (bookmark) =>
            url.searchParams.get("classId") === null || scope.classes.includes(bookmark.classId),
        )
        .filter((bookmark) => kind === null || bookmark.kind === kind)
        .sort((a, b) => b.createdAt.localeCompare(a.createdAt) || b.id.localeCompare(a.id))
        .map((bookmark) => bookmarkView(store, approved, bookmark));
      return answer(res, 200, pageOf(all, paged.page, paged.pageSize));
    }

    const byId = BOOKMARK_ID.exec(url.pathname);
    if (byId) {
      if (req.method !== "DELETE") return refuse(res, 405, "stub.method_not_allowed");
      if (!verifyStateChange(req, res, cookies)) return;
      const index = mine.findIndex((bookmark) => bookmark.id === decodeURIComponent(byId[1]));
      if (index >= 0) mine.splice(index, 1);
      return answer(res, 204);
    }

    const bookmarkMatch = BOOKMARK.exec(url.pathname);
    if (BOOKMARK_ANY.test(url.pathname) && !bookmarkMatch)
      return refuse(res, 404, "stub.not_found");
    if (bookmarkMatch) {
      const kind = KIND_OF[bookmarkMatch[1]];
      const targetId = decodeURIComponent(bookmarkMatch[2]);
      const existing = mine.find(
        (bookmark) => bookmark.kind === kind && bookmark.targetId === targetId,
      );
      if (req.method === "GET") {
        return answer(
          res,
          200,
          existing && approved.includes(existing.classId)
            ? { bookmarked: true, bookmarkId: existing.id, createdAt: existing.createdAt }
            : { bookmarked: false, bookmarkId: null, createdAt: null },
        );
      }
      if (req.method === "PUT") {
        if (!verifyStateChange(req, res, cookies)) return;
        const { target } = viewOf(store, approved, kind, targetId);
        if (!target) return refuse(res, 404, NOT_FOUND[kind]);
        if (existing) return answer(res, 200, bookmarkView(store, approved, existing));
        if (mine.length + (store.extraBookmarks ?? 0) >= LIMIT)
          return refuse(res, 422, "student_tools.bookmark.limit_reached");
        const bookmark = {
          id: crypto.randomUUID(),
          kind,
          targetId,
          classId: target.classId,
          createdAt: now(),
        };
        mine.push(bookmark);
        return answer(res, 200, bookmarkView(store, approved, bookmark));
      }
      if (req.method === "DELETE") {
        if (!verifyStateChange(req, res, cookies)) return;
        if (!existing) return answer(res, 204);
        if (!approved.includes(existing.classId)) return refuse(res, 404, NOT_FOUND[kind]);
        mine.splice(mine.indexOf(existing), 1);
        return answer(res, 204);
      }
    }

    if (req.method === "GET" && url.pathname === NOTES) {
      const scope = classFilter();
      if (scope.invalid) return invalid(res, scope.invalid);
      if (scope.missing) return refuse(res, 404, "academic.class.not_found");
      const paged = paging(url);
      if (paged.field) return invalid(res, paged.field);
      const all = [...notes.values()]
        .filter(
          (note) =>
            url.searchParams.get("classId") === null || scope.classes.includes(note.classId),
        )
        .sort((a, b) => b.updatedAt.localeCompare(a.updatedAt) || b.id.localeCompare(a.id))
        .map((note) => noteView(store, approved, note));
      return answer(res, 200, pageOf(all, paged.page, paged.pageSize));
    }

    const noteById = NOTE_ID.exec(url.pathname);
    if (noteById) {
      if (req.method !== "DELETE") return refuse(res, 405, "stub.method_not_allowed");
      if (!verifyStateChange(req, res, cookies)) return;
      const id = decodeURIComponent(noteById[1]);
      const own = [...notes.values()].find((note) => note.id === id);
      if (own) notes.delete(own.itemId);
      return answer(res, 204);
    }

    const noteMatch = NOTE.exec(url.pathname);
    if (noteMatch) {
      const itemId = decodeURIComponent(noteMatch[1]);
      const existing = notes.get(itemId);
      const mineNow = existing && approved.includes(existing.classId) ? existing : undefined;
      if (req.method === "GET") {
        if (!mineNow) return answer(res, 204);
        return answer(res, 200, noteView(store, approved, mineNow));
      }
      if (req.method === "DELETE") {
        if (!verifyStateChange(req, res, cookies)) return;
        if (!mineNow) return refuse(res, 404, "student_tools.note.not_found");
        notes.delete(itemId);
        return answer(res, 204);
      }
      if (req.method === "PUT") {
        if (!verifyStateChange(req, res, cookies)) return;
        const body = (await readJson(req)) ?? {};
        const extra = Object.keys(body).filter((key) => !["body", "version"].includes(key));
        if (extra.length > 0) return invalid(res, extra[0]);
        const text = normalize(body.body);
        if (text === null) return invalid(res, "Body");
        const version = body.version ?? null;
        if (version !== null && (!Number.isInteger(version) || version < 1))
          return invalid(res, "Version");
        const { target } = viewOf(store, approved, "Lesson", itemId);
        if (!target) return refuse(res, 404, "content.item.not_found");
        const at = now();
        if (version === null) {
          if (existing) return refuse(res, 409, "student_tools.note.version_conflict");
          if (notes.size >= LIMIT) return refuse(res, 422, "student_tools.note.limit_reached");
          const note = {
            id: crypto.randomUUID(),
            itemId,
            classId: target.classId,
            body: text,
            version: 1,
            createdAt: at,
            updatedAt: at,
          };
          notes.set(itemId, note);
          return answer(res, 200, noteView(store, approved, note));
        }
        if (!existing) return refuse(res, 404, "student_tools.note.not_found");
        if (existing.version !== version)
          return refuse(res, 409, "student_tools.note.version_conflict");
        Object.assign(existing, { body: text, version: version + 1, updatedAt: at });
        return answer(res, 200, noteView(store, approved, existing));
      }
    }

    return refuse(res, 405, "stub.method_not_allowed");
  }

  /** TEST-ONLY: changes a note behind the browser's back (another window), like a second session. */
  function touchNote(worldName, userId, itemId, body) {
    const note = state(worldName).notes.get(userId)?.get(itemId);
    if (!note) return false;
    Object.assign(note, { body, version: note.version + 1, updatedAt: now() });
    return true;
  }

  function setTargetState(worldName, kind, id, targetState) {
    const target = state(worldName).targets.get(`${kind}:${id}`);
    if (!target) return false;
    target.state = targetState;
    return true;
  }

  return { isPath, handle, seed, touchNote, setTargetState };
}
