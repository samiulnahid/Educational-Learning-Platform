// TEST-ONLY: the Student results and progress API (L7a) for the stub API, in memory per stub world. It mirrors the
// contract the frontend relies on: Student role only (`403 auth.forbidden` otherwise), the Student's current approved
// classes on every request (a class outside them is `404 academic.class.not_found`; a revoked class's progress and
// history disappear), the history's exact `kind` names and page bounds (`400`), newest first, and `no-store`.
// Simplification: the numbers are SEEDED per Student (like direct SQL), not computed from the quiz and test stubs; the
// real aggregation (latest attempt, roll-up, release gating, MCQ and CQ apart) is integration-tested against the real
// API. Not production code.

const SUMMARY = "/api/v1/me/progress";
const CLASS = /^\/api\/v1\/me\/progress\/classes\/([^/]+)$/;
const ATTEMPTS = "/api/v1/me/attempts";
const KINDS = ["Quiz", "Test"];
const MAX_PAGE_SIZE = 100;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const EMPTY_GUID = "00000000-0000-0000-0000-000000000000";

const zeroTotals = () => ({
  practice: { available: 0, attempted: 0, correctCount: 0, questionCount: 0 },
  tests: {
    available: 0,
    attempted: 0,
    awaitingResults: 0,
    mcqCorrectCount: 0,
    mcqQuestionCount: 0,
    cqMarks: 0,
    cqMaxMarks: 0,
  },
});

/** The stub's class ids end in the grade (`…001006` is Class 6), like the reference data's. */
const gradeOf = (classId) => Number(classId.slice(-2));

export function createProgressStub({
  worldOf,
  users,
  sessionFromAccess,
  approvedClassIdsOf,
  send,
  problem,
}) {
  const state = (worldName) => {
    const world = worldOf(worldName);
    world.progress ??= new Map();
    return world.progress;
  };
  const isPath = (pathname) =>
    pathname === SUMMARY || CLASS.test(pathname) || pathname === ATTEMPTS;
  const answer = (res, status, body) => {
    res.setHeader("Cache-Control", "no-store");
    return send(res, status, body);
  };
  const invalid = (res, field) =>
    answer(res, 400, {
      type: "https://tools.ietf.org/html/rfc9110#section-15.5.1",
      title: "One or more validation errors occurred.",
      status: 400,
      code: "validation.failed",
      errors: { [field]: ["Invalid."] },
    });

  /** Stores a Student's seeded progress: `{ classes: [{ classId, grade?, totals?, subjects? }], attempts: [...] }`. */
  function seed(worldName, userId, spec) {
    state(worldName).set(userId, {
      classes: (spec.classes ?? []).map((entry) => ({
        classId: entry.classId,
        grade: entry.grade ?? gradeOf(entry.classId),
        totals: entry.totals ?? zeroTotals(),
        subjects: entry.subjects ?? [],
      })),
      attempts: spec.attempts ?? [],
    });
  }

  function handle(req, res, cookies, url) {
    const session = sessionFromAccess(cookies);
    if (!session) return problem(res, 401, "auth.unauthenticated");
    const user = users.get(session.userId);
    if (user.role !== "Student") return problem(res, 403, "auth.forbidden");
    if (req.method !== "GET") return problem(res, 405, "stub.method_not_allowed");
    const approved = approvedClassIdsOf(user);
    const mine = state(user.world).get(user.id) ?? { classes: [], attempts: [] };
    const classOf = (classId) =>
      mine.classes.find((entry) => entry.classId === classId) ?? {
        classId,
        grade: gradeOf(classId),
        totals: zeroTotals(),
        subjects: [],
      };

    if (url.pathname === SUMMARY) {
      return answer(res, 200, {
        classes: approved
          .map((classId) => classOf(classId))
          .sort((a, b) => a.grade - b.grade)
          .map(({ classId, grade, totals }) => ({ classId, grade, totals })),
      });
    }

    const classMatch = CLASS.exec(url.pathname);
    if (classMatch) {
      const classId = decodeURIComponent(classMatch[1]);
      if (!approved.includes(classId)) return problem(res, 404, "academic.class.not_found");
      return answer(res, 200, classOf(classId));
    }

    const kind = url.searchParams.get("kind");
    const classId = url.searchParams.get("classId");
    const page = Number(url.searchParams.get("page") ?? 1);
    const pageSize = Number(url.searchParams.get("pageSize") ?? 20);
    if (kind !== null && !KINDS.includes(kind)) return invalid(res, "Kind");
    if (classId !== null && (!GUID.test(classId) || classId === EMPTY_GUID))
      return invalid(res, "ClassId");
    if (!Number.isInteger(page) || page < 1) return invalid(res, "Page");
    if (!Number.isInteger(pageSize) || pageSize < 1 || pageSize > MAX_PAGE_SIZE)
      return invalid(res, "PageSize");
    if (classId !== null && !approved.includes(classId))
      return problem(res, 404, "academic.class.not_found");
    const all = mine.attempts
      .filter((attempt) => approved.includes(attempt.classId))
      .filter((attempt) => classId === null || attempt.classId === classId)
      .filter((attempt) => kind === null || attempt.kind === kind)
      .sort(
        (a, b) => b.startedAt.localeCompare(a.startedAt) || b.attemptId.localeCompare(a.attemptId),
      );
    return answer(res, 200, {
      items: all.slice((page - 1) * pageSize, page * pageSize),
      page,
      pageSize,
      totalCount: all.length,
      totalPages: Math.ceil(all.length / pageSize),
    });
  }

  return { isPath, handle, seed };
}
