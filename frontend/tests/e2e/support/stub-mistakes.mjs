// TEST-ONLY: the Student mistakes and revision API (L8a) for the stub API, in memory per stub world. It mirrors the
// contract the frontend relies on: Student role only (`403 auth.forbidden` otherwise), the Student's current approved
// classes on every request (a class outside them is `404 academic.class.not_found`; a revoked class's mistakes and
// revisions disappear), the exact `status` names and bounds (`400`), newest first, one InProgress revision per class
// (starting again resumes it), the key and explanations only once submitted, grading that resolves a mistake on a
// correct answer and counts another wrong one otherwise, `403 content.subscription_required` when only locked mistakes
// remain and `422 assessment.revision.no_questions` when nothing can be practised, and `no-store`.
// Simplification: the mistakes and their revision states are SEEDED per Student (like direct SQL), not derived from the
// quiz and test stubs; the real derivation, release gating, reserved and updated questions are integration-tested
// against the real API. Not production code.

const SUMMARY = "/api/v1/me/mistakes/summary";
const LIST = "/api/v1/me/mistakes";
const START = "/api/v1/me/revision-attempts";
const ATTEMPT = /^\/api\/v1\/me\/revision-attempts\/([^/]+)$/;
const SUBMIT = /^\/api\/v1\/me\/revision-attempts\/([^/]+)\/submit$/;
const STATUSES = ["Open", "Resolved"];
const MAX_PAGE_SIZE = 100;
const MAX_QUESTIONS = 50;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const EMPTY_GUID = "00000000-0000-0000-0000-000000000000";

/** The stub's class ids end in the grade (`…001006` is Class 6), like the reference data's. */
const gradeOf = (classId) => Number(classId.slice(-2));

export function createMistakesStub({
  worldOf,
  users,
  sessionFromAccess,
  approvedClassIdsOf,
  send,
  problem,
  readJson,
}) {
  let sequence = 0;
  const state = (worldName) => {
    const world = worldOf(worldName);
    world.mistakes ??= { byUser: new Map(), attempts: new Map() };
    return world.mistakes;
  };
  const isPath = (pathname) =>
    pathname === SUMMARY ||
    pathname === LIST ||
    pathname === START ||
    ATTEMPT.test(pathname) ||
    SUBMIT.test(pathname);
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

  /**
   * Stores a Student's seeded mistakes: `[{ versionId, classId, status, wrongCount, lastWrongAt, stem, revision,
   * lastWrongKind, lastWrongAttemptId, question: { selectMultiple, options: [{ id, text }], correctOptionIds,
   * explanation } }]`.
   */
  function seed(worldName, userId, mistakes) {
    state(worldName).byUser.set(
      userId,
      mistakes.map((mistake) => ({
        itemId: mistake.itemId ?? mistake.versionId,
        firstWrongAt: mistake.firstWrongAt ?? mistake.lastWrongAt,
        resolvedAt: mistake.resolvedAt ?? null,
        language: mistake.language ?? "en",
        isFallback: mistake.isFallback ?? false,
        ...mistake,
      })),
    );
  }

  const view = (mistake) => {
    const rest = { ...mistake };
    delete rest.question;
    return { ...rest, revision: rest.status === "Open" ? rest.revision : null };
  };

  const attemptView = (attempt, mine) => ({
    id: attempt.id,
    classId: attempt.classId,
    grade: gradeOf(attempt.classId),
    status: attempt.status,
    startedAt: attempt.startedAt,
    submittedAt: attempt.submittedAt,
    questionCount: attempt.versionIds.length,
    correctCount: attempt.correctCount,
    questions: attempt.versionIds.map((versionId, index) => {
      const mistake = mine.find((entry) => entry.versionId === versionId);
      const submitted = attempt.status === "Submitted";
      const answerOf = attempt.answers?.[index + 1] ?? [];
      return {
        position: index + 1,
        stem: mistake.stem,
        language: mistake.language,
        isFallback: mistake.isFallback,
        selectMultiple: mistake.question.selectMultiple,
        options: mistake.question.options,
        selectedOptionIds: submitted ? answerOf : null,
        isCorrect: submitted ? attempt.results[index] : null,
        correctOptionIds: submitted ? mistake.question.correctOptionIds : null,
        explanation: submitted ? (mistake.question.explanation ?? null) : null,
      };
    }),
  });

  async function handle(req, res, cookies, url) {
    const session = sessionFromAccess(cookies);
    if (!session) return problem(res, 401, "auth.unauthenticated");
    const user = users.get(session.userId);
    if (user.role !== "Student") return problem(res, 403, "auth.forbidden");
    const approved = approvedClassIdsOf(user);
    const store = state(user.world);
    const mine = store.byUser.get(user.id) ?? [];
    const inProgress = (classId) =>
      [...store.attempts.values()].find(
        (attempt) =>
          attempt.userId === user.id &&
          attempt.classId === classId &&
          attempt.status === "InProgress",
      );

    if (req.method === "GET" && url.pathname === SUMMARY) {
      return answer(res, 200, {
        classes: approved
          .map((classId) => {
            const own = mine.filter((mistake) => mistake.classId === classId);
            const open = own.filter((mistake) => mistake.status === "Open");
            return {
              classId,
              grade: gradeOf(classId),
              open: open.length,
              resolved: own.length - open.length,
              revisable: open.filter((mistake) => mistake.revision === "Available").length,
              inProgressRevisionAttemptId: inProgress(classId)?.id ?? null,
            };
          })
          .sort((a, b) => a.grade - b.grade),
      });
    }

    if (req.method === "GET" && url.pathname === LIST) {
      const classId = url.searchParams.get("classId");
      const status = url.searchParams.get("status");
      const page = Number(url.searchParams.get("page") ?? 1);
      const pageSize = Number(url.searchParams.get("pageSize") ?? 20);
      if (classId === null || !GUID.test(classId) || classId === EMPTY_GUID)
        return invalid(res, "ClassId");
      if (status !== null && !STATUSES.includes(status)) return invalid(res, "Status");
      if (!Number.isInteger(page) || page < 1) return invalid(res, "Page");
      if (!Number.isInteger(pageSize) || pageSize < 1 || pageSize > MAX_PAGE_SIZE)
        return invalid(res, "PageSize");
      if (!approved.includes(classId)) return problem(res, 404, "academic.class.not_found");
      const all = mine
        .filter((mistake) => mistake.classId === classId)
        .filter((mistake) => status === null || mistake.status === status)
        .sort(
          (a, b) =>
            b.lastWrongAt.localeCompare(a.lastWrongAt) || a.versionId.localeCompare(b.versionId),
        );
      return answer(res, 200, {
        items: all.slice((page - 1) * pageSize, page * pageSize).map(view),
        page,
        pageSize,
        totalCount: all.length,
        totalPages: Math.ceil(all.length / pageSize),
      });
    }

    if (req.method === "POST" && url.pathname === START) {
      const body = (await readJson(req)) ?? {};
      const extra = Object.keys(body).filter((key) => !["classId", "questionCount"].includes(key));
      if (extra.length > 0) return invalid(res, extra[0]);
      if (
        typeof body.classId !== "string" ||
        !GUID.test(body.classId) ||
        body.classId === EMPTY_GUID
      )
        return invalid(res, "ClassId");
      if (
        !Number.isInteger(body.questionCount) ||
        body.questionCount < 1 ||
        body.questionCount > MAX_QUESTIONS
      )
        return invalid(res, "QuestionCount");
      if (!approved.includes(body.classId)) return problem(res, 404, "academic.class.not_found");
      const existing = inProgress(body.classId);
      if (existing) return answer(res, 200, attemptView(existing, mine));
      const open = mine.filter(
        (mistake) => mistake.classId === body.classId && mistake.status === "Open",
      );
      const available = open.filter((mistake) => mistake.revision === "Available");
      if (available.length === 0)
        return open.some((mistake) => mistake.revision === "Locked")
          ? problem(res, 403, "content.subscription_required")
          : problem(res, 422, "assessment.revision.no_questions");
      sequence += 1;
      const attempt = {
        id: `00000000-0000-7000-8000-${String(0xe00000 + sequence).padStart(12, "0")}`,
        userId: user.id,
        classId: body.classId,
        status: "InProgress",
        startedAt: new Date().toISOString(),
        submittedAt: null,
        correctCount: null,
        versionIds: available.slice(0, body.questionCount).map((mistake) => mistake.versionId),
      };
      store.attempts.set(attempt.id, attempt);
      return answer(res, 200, attemptView(attempt, mine));
    }

    const attemptMatch = ATTEMPT.exec(url.pathname) ?? SUBMIT.exec(url.pathname);
    if (attemptMatch) {
      const attempt = store.attempts.get(decodeURIComponent(attemptMatch[1]));
      if (!attempt || attempt.userId !== user.id || !approved.includes(attempt.classId))
        return problem(res, 404, "assessment.revision.not_found");
      if (req.method === "GET" && ATTEMPT.test(url.pathname))
        return answer(res, 200, attemptView(attempt, mine));
      if (req.method === "POST" && SUBMIT.test(url.pathname)) {
        if (attempt.status !== "InProgress")
          return problem(res, 409, "assessment.revision.already_submitted");
        const body = (await readJson(req)) ?? {};
        const answers = {};
        for (const entry of body.answers ?? []) answers[entry.position] = entry.optionIds ?? [];
        const now = new Date().toISOString();
        attempt.answers = answers;
        attempt.results = attempt.versionIds.map((versionId, index) => {
          const mistake = mine.find((entry) => entry.versionId === versionId);
          const chosen = [...(answers[index + 1] ?? [])].sort();
          const key = [...mistake.question.correctOptionIds].sort();
          const correct = chosen.length === key.length && chosen.every((id, i) => id === key[i]);
          if (correct) {
            mistake.status = "Resolved";
            mistake.resolvedAt = now;
          } else {
            mistake.wrongCount += 1;
            mistake.lastWrongAt = now;
            mistake.lastWrongKind = "Revision";
            mistake.lastWrongAttemptId = attempt.id;
          }
          return correct;
        });
        attempt.status = "Submitted";
        attempt.submittedAt = now;
        attempt.correctCount = attempt.results.filter(Boolean).length;
        return answer(res, 200, attemptView(attempt, mine));
      }
    }
    return problem(res, 405, "stub.method_not_allowed");
  }

  return { isPath, handle, seed };
}
