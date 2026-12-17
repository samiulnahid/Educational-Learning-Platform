// TEST-ONLY: the timed-test API (L6.1) for the stub API, in memory per stub world. It mirrors the contract the frontend
// relies on: the admin routes (`exam.manage` writes and reserves questions, `content.preview` designates a free preview,
// reads need either), Draft-only edits by the author, publication by another administrator only (a default-language
// title, a window that has not closed, every question published and reserved; the published version of each is pinned),
// unpublishing only before any attempt, opaque tokens (409 when stale); and the Student routes (approved class first; a
// free preview or — never in the stub — an entitlement second, else `403 content.subscription_required`; the window, the
// attempt limit and the deadline min(start + duration, close) on the server's clock with no grace period; one answer
// saved at a time; the score, key and explanations only once the window has closed). Time is the stub's wall clock; the
// control route `/__stub/worlds/{world}/tests/{id}/close` closes a window now (the passage of time, for release tests).
// L6.3: CQ items too (no reservation; never in practice quizzes): typed answers per part (at most 5,000 characters),
// one assigned `exam.grade` grader per attempt (blind; never a CQ's author), whole marks and a comment until the
// explicit release (`exam.manage`, after the close, every part graded); MCQ and CQ results separate; model answers only
// after release, marking guides never to Students. Per-user throttling and size limits are integration-tested only.
// Simplification: the candidates are the published questions anchored at the test's anchor (or anywhere in the class
// for a Class test); the real API also takes the anchor's subtree and checks visibility (integration-tested). Not
// production code.

import { randomUUID } from "node:crypto";

const ADMIN =
  /^\/api\/v1\/tests(?:\/([^/]+)(?:\/(publish|unpublish|archive|preview|release-results|grading))?)?$/;
const GRADING = /^\/api\/v1\/grading\/attempts\/([^/]+)(?:\/(claim|unassign)|\/parts\/([^/]+))?$/;
const CQ_ANSWER = /^\/api\/v1\/me\/test-attempts\/([^/]+)\/cq-answers\/([^/]+)\/parts\/([^/]+)$/;
const CANDIDATES = "/api/v1/tests/question-candidates";
const RESERVATION = /^\/api\/v1\/tests\/question-reservations\/([^/]+)$/;
const MINE = "/api/v1/me/tests";
const START = /^\/api\/v1\/me\/tests\/([^/]+)\/attempts$/;
const ATTEMPT = /^\/api\/v1\/me\/test-attempts\/([^/]+)(?:\/(submit)|\/answers\/([^/]+))?$/;
const KINDS = ["Class", "Subject", "Chapter", "Topic", "Subtopic"];
const LANGUAGES = ["bn", "en"];
const DEFAULT_LANGUAGE = "bn";
const MANAGE = "exam.manage";
const PREVIEW = "content.preview";
const GRADE = "exam.grade";
const CLASS_6 = "00000000-0000-7000-8000-000000001006";

let counter = 20000;
const token = () => String(++counter);

const shuffle = (list) => {
  const copy = [...list];
  for (let index = copy.length - 1; index > 0; index--) {
    const other = Math.floor(Math.random() * (index + 1));
    [copy[index], copy[other]] = [copy[other], copy[index]];
  }
  return copy;
};

/** Stand-in administrators for seeded tests (reviewer ≠ author): never a signed-in stub user. */
const OTHER_AUTHOR = "00000000-0000-7000-8000-00000000b001";
const OTHER_REVIEWER = "00000000-0000-7000-8000-00000000b002";

export function createTestStub({
  worldOf,
  users,
  sessionFromAccess,
  verifyStateChange,
  permissionsOf,
  approvedClassIdsOf,
  anchorClassOf,
  itemsOf,
  send,
  problem,
  readJson,
}) {
  const state = (worldName) => {
    const world = worldOf(worldName);
    world.tests ??= { tests: new Map(), attempts: new Map(), reserved: new Set() };
    return world.tests;
  };
  const isPath = (pathname) =>
    ADMIN.test(pathname) ||
    pathname === CANDIDATES ||
    RESERVATION.test(pathname) ||
    pathname === MINE ||
    START.test(pathname) ||
    ATTEMPT.test(pathname) ||
    GRADING.test(pathname) ||
    CQ_ANSWER.test(pathname);
  /** Whether a question is reserved for tests (the practice-quiz pool leaves it out). */
  const isReserved = (worldName, itemId) => state(worldName).reserved.has(itemId);
  const invalid = (res, field) =>
    send(res, 400, {
      status: 400,
      title: "validation.failed",
      code: "validation.failed",
      errors: { [field]: [`The ${field} is invalid.`] },
    });
  const languageOf = (req) =>
    String(req.headers["accept-language"] ?? "bn").startsWith("en") ? "en" : "bn";
  const choose = (texts, language, key = "text") =>
    texts.find((text) => text.languageCode === language) ??
    texts.find((text) => text.languageCode === DEFAULT_LANGUAGE) ??
    texts[0] ?? { languageCode: DEFAULT_LANGUAGE, [key]: "" };
  const published = (item) =>
    item?.versions.find((version) => version.id === item.publishedVersionId);
  const isQuestion = (item) =>
    (item?.contentType === "McqQuestion" || item?.contentType === "CqQuestion") &&
    item.status === "Active";
  const isCq = (worldName, itemId) => itemsOf(worldName).get(itemId)?.contentType === "CqQuestion";
  const hasCq = (worldName, test) =>
    test.questions.some((question) => isCq(worldName, question.itemId));
  /** The CQ parts of an attempt (answers, marks, comments). */
  const cqParts = (attempt) => attempt.questions.flatMap((question) => question.parts ?? []);
  /** Finishes an attempt with its saved answers: MCQs are marked, CQ parts wait for a grader. */
  const finishAttempt = (attempt, now) => {
    const expired = now >= Date.parse(attempt.deadlineAt);
    for (const question of attempt.questions) {
      if (question.parts) continue;
      const correct = question.version.question.options
        .filter((option) => option.isCorrect)
        .map((option) => option.id);
      question.isCorrect =
        question.selected.length === correct.length &&
        question.selected.every((optionId) => correct.includes(optionId));
    }
    Object.assign(attempt, {
      status: expired ? "Expired" : "Submitted",
      finishedAt: expired ? attempt.deadlineAt : new Date(now).toISOString(),
    });
  };
  /** Lazy finalization, like the API: an attempt past its deadline is finished when it is next read. */
  const settleAny = (attempt, now) => {
    if (attempt.status === "InProgress" && now >= Date.parse(attempt.deadlineAt))
      finishAttempt(attempt, now);
  };

  const response = (worldName, test, language) => {
    const store = state(worldName);
    const items = itemsOf(worldName);
    return {
      id: test.id,
      classId: test.classId,
      anchorKind: test.anchorKind,
      anchorId: test.anchorId,
      status: test.status,
      isPreview: test.isPreview,
      translations: test.translations,
      durationMinutes: test.durationMinutes,
      opensAt: test.opensAt,
      closesAt: test.closesAt,
      maxAttempts: test.maxAttempts,
      questions: test.questions.map((question, index) => {
        const item = items.get(question.itemId);
        const version = published(item) ?? item?.versions.find((v) => v.id === question.versionId);
        return {
          position: index + 1,
          itemId: question.itemId,
          versionId: question.versionId,
          publishedVersionId: item?.status === "Active" ? (item.publishedVersionId ?? null) : null,
          title: version ? choose(version.translations, language, "title").title : null,
          difficulty: (version?.question ?? version?.cqQuestion)?.difficulty ?? null,
          isReserved: store.reserved.has(question.itemId),
          contentType: item?.contentType ?? "McqQuestion",
        };
      }),
      questionCount: test.questions.length,
      attemptCount: [...store.attempts.values()].filter((attempt) => attempt.testId === test.id)
        .length,
      createdBy: test.createdBy,
      createdAt: test.createdAt,
      publishedAt: test.publishedAt,
      publishedBy: test.publishedBy,
      version: test.token,
      hasCqQuestions: hasCq(worldName, test),
      resultsReleasedAt: test.releasedAt ?? null,
    };
  };

  const textsOf = (body) => {
    const list = body?.translations;
    if (!Array.isArray(list) || list.length === 0) return undefined;
    const seen = new Set();
    const result = [];
    for (const entry of list) {
      const title = typeof entry?.title === "string" ? entry.title.trim().normalize("NFC") : "";
      const description =
        typeof entry?.description === "string" ? entry.description.trim().normalize("NFC") : null;
      if (
        !LANGUAGES.includes(entry?.languageCode) ||
        seen.has(entry.languageCode) ||
        !title ||
        title.length > 200
      )
        return undefined;
      seen.add(entry.languageCode);
      result.push({ languageCode: entry.languageCode, title, description: description || null });
    }
    return result;
  };
  /** The settings and question ids of a create or update body (the validators' limits), else undefined. */
  const settingsOf = (body) => {
    const opens = Date.parse(body?.opensAt ?? "");
    const closes = Date.parse(body?.closesAt ?? "");
    const ids = body?.questionItemIds;
    if (
      !Number.isInteger(body?.durationMinutes) ||
      body.durationMinutes < 1 ||
      body.durationMinutes > 600 ||
      !Number.isInteger(body?.maxAttempts) ||
      body.maxAttempts < 1 ||
      body.maxAttempts > 10 ||
      Number.isNaN(opens) ||
      Number.isNaN(closes) ||
      opens >= closes ||
      !Array.isArray(ids) ||
      ids.length < 1 ||
      ids.length > 100 ||
      new Set(ids).size !== ids.length
    )
      return undefined;
    return {
      durationMinutes: body.durationMinutes,
      maxAttempts: body.maxAttempts,
      opensAt: new Date(opens).toISOString(),
      closesAt: new Date(closes).toISOString(),
      questions: ids.map((itemId) => ({ itemId, versionId: null })),
    };
  };
  /** Every question an active MCQ question of the class (else 422 question_invalid). */
  const questionsValid = (worldName, classId, questions) =>
    questions.every((question) => {
      const item = itemsOf(worldName).get(question.itemId);
      return isQuestion(item) && item.classId === classId;
    });

  async function handle(req, res, cookies, url) {
    const session = sessionFromAccess(cookies);
    if (!session) return problem(res, 401, "auth.unauthenticated");
    const user = users.get(session.userId);
    const store = state(user.world);
    if (url.pathname === CANDIDATES) return candidates(req, res, url, user);
    if (GRADING.test(url.pathname)) return grading(req, res, cookies, url, user, store);
    if (RESERVATION.test(url.pathname)) return reservation(req, res, cookies, url, user, store);
    if (ADMIN.test(url.pathname)) return admin(req, res, cookies, url, user, store);
    return student(req, res, cookies, url, user, store);
  }

  function candidates(req, res, url, user) {
    if (req.method !== "GET") return problem(res, 404, "stub.not_found");
    if (!permissionsOf(user.role, user.world).includes(MANAGE))
      return problem(res, 403, "auth.forbidden");
    const anchorKind = url.searchParams.get("anchorKind");
    const anchorId = url.searchParams.get("anchorId");
    if (!KINDS.includes(anchorKind) || !anchorId) return invalid(res, "anchorKind");
    const language = languageOf(req);
    const rows = [...itemsOf(user.world).values()]
      .filter(
        (item) =>
          isQuestion(item) &&
          item.publishedVersionId &&
          (anchorKind === "Class"
            ? item.classId === anchorId
            : item.anchorKind === anchorKind && item.anchorId === anchorId),
      )
      .sort((a, b) => a.createdAt.localeCompare(b.createdAt))
      .map((item) => {
        const version = published(item);
        return {
          itemId: item.id,
          versionId: version.id,
          title: choose(version.translations, language, "title").title,
          difficulty: (version.question ?? version.cqQuestion).difficulty,
          isReserved: isReserved(user.world, item.id),
          contentType: item.contentType,
        };
      });
    return send(res, 200, rows);
  }

  async function reservation(req, res, cookies, url, user, store) {
    if (req.method !== "PUT") return problem(res, 404, "stub.not_found");
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    if (!permissionsOf(user.role, user.world).includes(MANAGE))
      return problem(res, 403, "auth.forbidden");
    if (typeof body?.reserved !== "boolean") return invalid(res, "reserved");
    const itemId = decodeURIComponent(RESERVATION.exec(url.pathname)[1]);
    const item = itemsOf(user.world).get(itemId);
    if (!item) return problem(res, 404, "content.item.not_found");
    if (item.contentType !== "McqQuestion")
      return problem(res, 422, "assessment.reservation.not_a_question");
    if (!body.reserved) {
      const now = Date.now();
      const inUse = [...store.tests.values()].some(
        (test) =>
          test.status === "Published" &&
          Date.parse(test.closesAt) > now &&
          test.questions.some((question) => question.itemId === itemId),
      );
      if (inUse) return problem(res, 422, "assessment.reservation.in_use");
      store.reserved.delete(itemId);
    } else store.reserved.add(itemId);
    return send(res, 200, { itemId, isReserved: body.reserved });
  }

  async function admin(req, res, cookies, url, user, store) {
    const permissions = permissionsOf(user.role, user.world);
    const has = (code) => permissions.includes(code);
    const language = languageOf(req);
    const [, id, action] = ADMIN.exec(url.pathname);
    if (action === "grading") {
      if (req.method !== "GET") return problem(res, 404, "stub.not_found");
      if (!has(GRADE) && !has(MANAGE)) return problem(res, 403, "auth.forbidden");
      const test = store.tests.get(id);
      if (!test) return problem(res, 404, "assessment.test.not_found");
      return send(res, 200, queue(user, store, test));
    }
    if (req.method === "GET") {
      if (!has(MANAGE) && !has(PREVIEW)) return problem(res, 403, "auth.forbidden");
      if (id) {
        const test = store.tests.get(id);
        return test
          ? send(res, 200, response(user.world, test, language))
          : problem(res, 404, "assessment.test.not_found");
      }
      const anchorKind = url.searchParams.get("anchorKind");
      const anchorId = url.searchParams.get("anchorId");
      if (!KINDS.includes(anchorKind) || !anchorId) return invalid(res, "anchorKind");
      const page = Number(url.searchParams.get("page") ?? 1);
      const pageSize = Number(url.searchParams.get("pageSize") ?? 20);
      const all = [...store.tests.values()]
        .filter((test) => test.anchorKind === anchorKind && test.anchorId === anchorId)
        .sort((a, b) => b.createdAt.localeCompare(a.createdAt));
      return send(res, 200, {
        items: all
          .slice((page - 1) * pageSize, page * pageSize)
          .map((test) => response(user.world, test, language)),
        page,
        pageSize,
        totalCount: all.length,
        totalPages: Math.ceil(all.length / pageSize),
      });
    }
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    const required = action === "preview" ? PREVIEW : MANAGE;
    if (!has(required)) return problem(res, 403, "auth.forbidden");
    const now = new Date();

    if (!id) {
      if (req.method !== "POST") return problem(res, 404, "stub.not_found");
      const translations = textsOf(body);
      const settings = settingsOf(body);
      if (!KINDS.includes(body?.anchorKind) || !body?.anchorId || !translations || !settings)
        return invalid(res, "questionItemIds");
      const classId = body.anchorKind === "Class" ? body.anchorId : CLASS_6;
      if (!questionsValid(user.world, classId, settings.questions))
        return problem(res, 422, "assessment.test.question_invalid");
      const test = {
        id: randomUUID(),
        classId,
        anchorKind: body.anchorKind,
        anchorId: body.anchorId,
        status: "Draft",
        isPreview: false,
        translations,
        ...settings,
        createdBy: user.id,
        createdAt: new Date(Date.now() + store.tests.size).toISOString(),
        publishedAt: null,
        publishedBy: null,
        token: token(),
      };
      store.tests.set(test.id, test);
      return send(res, 201, response(user.world, test, language));
    }
    const test = store.tests.get(id);
    if (!test) return problem(res, 404, "assessment.test.not_found");
    // The API's order (TestHandlers.RunAsync): who may act (the author edits; another administrator publishes), then the token.
    if (!action && req.method === "PUT" && test.createdBy !== user.id)
      return problem(res, 403, "assessment.test.author_only");
    if (action === "publish" && test.createdBy === user.id)
      return problem(res, 422, "assessment.test.self_publish_forbidden");
    if (body?.version !== test.token) return problem(res, 409, "assessment.test.version_conflict");
    if (test.status === "Archived") return problem(res, 422, "assessment.test.archived");
    const attempted = [...store.attempts.values()].some((attempt) => attempt.testId === test.id);

    if (!action) {
      if (req.method !== "PUT") return problem(res, 404, "stub.not_found");
      const translations = textsOf(body);
      const settings = settingsOf(body);
      if (!translations || !settings) return invalid(res, "questionItemIds");
      if (test.status !== "Draft") return problem(res, 422, "assessment.test.not_editable");
      if (!questionsValid(user.world, test.classId, settings.questions))
        return problem(res, 422, "assessment.test.question_invalid");
      Object.assign(test, { translations, ...settings });
    } else if (action === "publish") {
      if (test.status !== "Draft") return problem(res, 422, "assessment.test.invalid_transition");
      if (!test.translations.some((text) => text.languageCode === DEFAULT_LANGUAGE))
        return problem(res, 422, "assessment.test.title_required_language");
      if (Date.parse(test.closesAt) <= now.getTime())
        return problem(res, 422, "assessment.test.window_passed");
      const items = itemsOf(user.world);
      if (!test.questions.every((question) => published(items.get(question.itemId))))
        return problem(res, 422, "assessment.test.question_unavailable");
      if (
        !test.questions.every(
          (question) => isCq(user.world, question.itemId) || store.reserved.has(question.itemId),
        )
      )
        return problem(res, 422, "assessment.test.question_not_reserved");
      test.questions = test.questions.map((question) => ({
        itemId: question.itemId,
        versionId: items.get(question.itemId).publishedVersionId,
      }));
      Object.assign(test, {
        status: "Published",
        publishedAt: now.toISOString(),
        publishedBy: user.id,
      });
    } else if (action === "unpublish") {
      if (test.status !== "Published")
        return problem(res, 422, "assessment.test.invalid_transition");
      if (attempted) return problem(res, 422, "assessment.test.has_attempts");
      Object.assign(test, {
        status: "Draft",
        isPreview: false,
        publishedAt: null,
        publishedBy: null,
        questions: test.questions.map((question) => ({ ...question, versionId: null })),
      });
    } else if (action === "release-results") {
      if (!hasCq(user.world, test)) return problem(res, 422, "assessment.test.release_not_needed");
      if (test.releasedAt) return problem(res, 409, "assessment.test.already_released");
      const attempts = [...store.attempts.values()].filter((attempt) => attempt.testId === test.id);
      attempts.forEach((attempt) => settleAny(attempt, now.getTime()));
      if (
        now.getTime() < Date.parse(test.closesAt) ||
        attempts.some((attempt) => attempt.status === "InProgress")
      )
        return problem(res, 422, "assessment.test.release_window_open");
      if (attempts.some((attempt) => cqParts(attempt).some((part) => part.marks === null)))
        return problem(res, 422, "assessment.test.release_ungraded");
      test.releasedAt = now.toISOString();
    } else if (action === "archive") {
      Object.assign(test, { status: "Archived", isPreview: false });
    } else {
      if (req.method !== "PUT" || typeof body?.preview !== "boolean")
        return invalid(res, "preview");
      if (body.preview && test.status !== "Published")
        return problem(res, 422, "assessment.test.preview_not_published");
      test.isPreview = body.preview;
    }
    test.token = token();
    return send(res, 200, response(user.world, test, language));
  }

  async function student(req, res, cookies, url, user, store) {
    if (user.role !== "Student") return problem(res, 403, "auth.forbidden");
    const approved = approvedClassIdsOf(user);
    const language = languageOf(req);
    const items = itemsOf(user.world);
    const visible = (test) =>
      test &&
      test.status === "Published" &&
      approved.includes(test.classId) &&
      anchorClassOf(user.world, test.anchorKind, test.anchorId, approved) === test.classId;
    const access = (test) => (test.isPreview ? "Preview" : "Locked");
    const windowState = (test, now) =>
      now < Date.parse(test.opensAt)
        ? "Upcoming"
        : now < Date.parse(test.closesAt)
          ? "Open"
          : "Closed";
    // L6.3: a test with CQs is released only by its explicit release; an MCQ-only test at its close.
    const released = (test, now) =>
      hasCq(user.world, test) ? Boolean(test.releasedAt) : now >= Date.parse(test.closesAt);
    const finish = finishAttempt;
    const settle = settleAny;
    const totals = (attempt) => {
      const parts = cqParts(attempt);
      return {
        mcqQuestionCount: attempt.questions.filter((question) => !question.parts).length,
        cqMarks: parts.reduce((sum, part) => sum + (part.marks ?? 0), 0),
        cqMaxMarks: parts.reduce((sum, part) => sum + part.maxMarks, 0),
      };
    };
    const mine = (testId) =>
      [...store.attempts.values()].filter(
        (attempt) => attempt.studentId === user.id && attempt.testId === testId,
      );

    const attemptResponse = (attempt, now) => {
      const test = store.tests.get(attempt.testId);
      const inProgress = attempt.status === "InProgress";
      const isReleased = !inProgress && released(test, now);
      const withCq = hasCq(user.world, test);
      const sums = totals(attempt);
      return {
        id: attempt.id,
        testId: test.id,
        testTitle: choose(test.translations, language, "title").title,
        status: attempt.status,
        attemptNumber: attempt.attemptNumber,
        startedAt: attempt.startedAt,
        deadlineAt: attempt.deadlineAt,
        finishedAt: attempt.finishedAt,
        serverNow: new Date(now).toISOString(),
        questionCount: attempt.questions.length,
        resultsAvailableAt: test.closesAt,
        resultsReleased: isReleased,
        correctCount: isReleased
          ? attempt.questions.filter((question) => question.isCorrect).length
          : null,
        hasCqQuestions: withCq,
        mcqQuestionCount: sums.mcqQuestionCount,
        cqMarks: withCq && isReleased ? sums.cqMarks : null,
        cqMaxMarks: withCq ? sums.cqMaxMarks : null,
        // Finished but not yet released: nothing about the questions, the answers or the score.
        questions:
          inProgress || isReleased
            ? attempt.questions.map((question, index) => {
                const stem = choose(
                  question.version.translations.map((text) => ({
                    languageCode: text.languageCode,
                    text: text.body,
                  })),
                  language,
                );
                if (question.parts)
                  return {
                    position: index + 1,
                    stem: stem.text,
                    language: stem.languageCode,
                    isFallback: stem.languageCode !== language,
                    selectMultiple: false,
                    options: [],
                    selectedOptionIds: [],
                    isCorrect: null,
                    correctOptionIds: null,
                    explanation: null,
                    contentType: "CqQuestion",
                    cqParts: question.parts.map((part, partIndex) => {
                      const prompt = choose(part.prompts, stem.languageCode);
                      return {
                        partId: part.partId,
                        position: partIndex + 1,
                        maxMarks: part.maxMarks,
                        prompt: prompt.text,
                        language: prompt.languageCode,
                        isFallback: prompt.languageCode !== language,
                        answer: part.answer,
                        // Nothing of the grade or the model answer before release; marking guides never.
                        marks: isReleased ? part.marks : null,
                        comment: isReleased ? part.comment : null,
                        modelAnswer:
                          isReleased && part.modelAnswers.length
                            ? choose(part.modelAnswers, prompt.languageCode).text
                            : null,
                      };
                    }),
                  };
                const options = question.order.map((optionId) =>
                  question.version.question.options.find((option) => option.id === optionId),
                );
                const explanations = question.version.question.explanations;
                return {
                  position: index + 1,
                  stem: stem.text,
                  language: stem.languageCode,
                  isFallback: stem.languageCode !== language,
                  selectMultiple:
                    question.version.question.options.filter((option) => option.isCorrect).length >
                    1,
                  options: options.map((option) => ({
                    id: option.id,
                    text: choose(option.texts, stem.languageCode).text,
                  })),
                  selectedOptionIds: question.selected,
                  isCorrect: isReleased ? question.isCorrect : null,
                  correctOptionIds: isReleased
                    ? options.filter((option) => option.isCorrect).map((option) => option.id)
                    : null,
                  explanation:
                    isReleased && explanations.length
                      ? choose(explanations, stem.languageCode).text
                      : null,
                  contentType: "McqQuestion",
                };
              })
            : [],
      };
    };

    const now = Date.now();
    if (url.pathname === MINE) {
      if (req.method !== "GET") return problem(res, 404, "stub.not_found");
      const anchorKind = url.searchParams.get("anchorKind");
      const anchorId = url.searchParams.get("anchorId");
      if (!KINDS.includes(anchorKind) || !anchorId) return invalid(res, "anchorKind");
      if (!anchorClassOf(user.world, anchorKind, anchorId, approved))
        return problem(res, 404, "content.anchor.not_found");
      const page = Number(url.searchParams.get("page") ?? 1);
      const pageSize = Number(url.searchParams.get("pageSize") ?? 20);
      const all = [...store.tests.values()]
        .filter(
          (test) => test.anchorKind === anchorKind && test.anchorId === anchorId && visible(test),
        )
        .sort(
          (a, b) => a.opensAt.localeCompare(b.opensAt) || a.createdAt.localeCompare(b.createdAt),
        );
      return send(res, 200, {
        items: all.slice((page - 1) * pageSize, page * pageSize).map((test) => {
          const title = choose(test.translations, language, "title");
          const attempts = mine(test.id);
          attempts.forEach((attempt) => settle(attempt, now));
          const last = attempts
            .filter((attempt) => attempt.status !== "InProgress")
            .sort((a, b) => b.finishedAt.localeCompare(a.finishedAt))[0];
          return {
            id: test.id,
            anchorKind: test.anchorKind,
            anchorId: test.anchorId,
            classId: test.classId,
            access: access(test),
            title: title.title,
            description: title.description ?? null,
            language: title.languageCode,
            isFallback: title.languageCode !== language,
            questionCount: test.questions.length,
            durationMinutes: test.durationMinutes,
            opensAt: test.opensAt,
            closesAt: test.closesAt,
            maxAttempts: test.maxAttempts,
            attemptsUsed: attempts.length,
            state: windowState(test, now),
            resultsReleased: released(test, now),
            inProgressAttemptId:
              attempts.find((attempt) => attempt.status === "InProgress")?.id ?? null,
            lastResult:
              released(test, now) && last
                ? {
                    attemptId: last.id,
                    correctCount: last.questions.filter((question) => question.isCorrect).length,
                    questionCount: last.questions.length,
                    finishedAt: last.finishedAt,
                    ...totals(last),
                  }
                : null,
            serverNow: new Date(now).toISOString(),
            hasCqQuestions: hasCq(user.world, test),
          };
        }),
        page,
        pageSize,
        totalCount: all.length,
        totalPages: Math.ceil(all.length / pageSize),
      });
    }

    const start = START.exec(url.pathname);
    if (start) {
      if (req.method !== "POST") return problem(res, 404, "stub.not_found");
      if (!verifyStateChange(req, res, cookies)) return;
      const test = store.tests.get(decodeURIComponent(start[1]));
      if (!visible(test)) return problem(res, 404, "assessment.test.not_found");
      if (access(test) === "Locked") return problem(res, 403, "content.subscription_required");
      const attempts = mine(test.id);
      attempts.forEach((attempt) => settle(attempt, now));
      const open = attempts.find((attempt) => attempt.status === "InProgress");
      if (open) return send(res, 200, attemptResponse(open, now));
      const where = windowState(test, now);
      if (where === "Upcoming") return problem(res, 422, "assessment.test.not_open");
      if (where === "Closed") return problem(res, 422, "assessment.test.closed");
      if (attempts.length >= test.maxAttempts)
        return problem(res, 422, "assessment.test.attempt_limit_reached");
      if (
        !test.questions.every(
          (question) => items.get(question.itemId)?.publishedVersionId === question.versionId,
        )
      )
        return problem(res, 409, "assessment.test.questions_changed");
      const deadline = Math.min(now + test.durationMinutes * 60_000, Date.parse(test.closesAt));
      const attempt = {
        id: randomUUID(),
        testId: test.id,
        studentId: user.id,
        attemptNumber: attempts.length + 1,
        status: "InProgress",
        startedAt: new Date(now).toISOString(),
        deadlineAt: new Date(deadline).toISOString(),
        finishedAt: null,
        questions: shuffle(test.questions).map((question) => {
          const version = items
            .get(question.itemId)
            .versions.find((candidate) => candidate.id === question.versionId);
          if (version.cqQuestion)
            return {
              version,
              order: [],
              selected: [],
              isCorrect: null,
              parts: version.cqQuestion.parts.map((part) => ({
                partId: part.id,
                maxMarks: part.marks,
                prompts: part.prompts,
                modelAnswers: part.modelAnswers,
                markingGuides: part.markingGuides,
                authorId: version.authorId,
                answer: null,
                marks: null,
                comment: null,
                gradedAt: null,
              })),
            };
          return {
            version,
            order: shuffle(version.question.options.map((option) => option.id)),
            selected: [],
            isCorrect: null,
          };
        }),
      };
      store.attempts.set(attempt.id, attempt);
      return send(res, 200, attemptResponse(attempt, now));
    }

    const cqAnswer = CQ_ANSWER.exec(url.pathname);
    if (cqAnswer) {
      const attempt = store.attempts.get(decodeURIComponent(cqAnswer[1]));
      const test = attempt && store.tests.get(attempt.testId);
      if (!attempt || attempt.studentId !== user.id || !approved.includes(test.classId))
        return problem(res, 404, "assessment.test_attempt.not_found");
      if (req.method !== "PUT") return problem(res, 404, "stub.not_found");
      if (!verifyStateChange(req, res, cookies)) return;
      const body = await readJson(req);
      if (attempt.status !== "InProgress")
        return problem(res, 409, "assessment.test_attempt.finished");
      const question = attempt.questions[Number(cqAnswer[2]) - 1];
      const part = question?.parts?.find(
        (entry) => entry.partId === decodeURIComponent(cqAnswer[3]),
      );
      const text =
        typeof body?.text === "string"
          ? body.text.trim().normalize("NFC")
          : body?.text === null
            ? ""
            : undefined;
      if (!part || text === undefined || text.length > 5000)
        return problem(res, 400, "assessment.test_attempt.invalid_cq_answer");
      if (now >= Date.parse(attempt.deadlineAt)) {
        finish(attempt, now);
        return problem(res, 409, "assessment.test_attempt.finished");
      }
      part.answer = text || null;
      return send(res, 200, attemptResponse(attempt, now));
    }

    const [, attemptId, submit, position] = ATTEMPT.exec(url.pathname);
    const attempt = store.attempts.get(decodeURIComponent(attemptId));
    const test = attempt && store.tests.get(attempt.testId);
    if (!attempt || attempt.studentId !== user.id || !approved.includes(test.classId))
      return problem(res, 404, "assessment.test_attempt.not_found");
    if (!submit && position === undefined) {
      if (req.method !== "GET") return problem(res, 404, "stub.not_found");
      settle(attempt, now);
      return send(res, 200, attemptResponse(attempt, now));
    }
    if (!verifyStateChange(req, res, cookies)) return;
    if (submit) {
      if (req.method !== "POST") return problem(res, 404, "stub.not_found");
      if (attempt.status !== "InProgress")
        return problem(res, 409, "assessment.test_attempt.finished");
      finish(attempt, now);
      return send(res, 200, attemptResponse(attempt, now));
    }
    if (req.method !== "PUT") return problem(res, 404, "stub.not_found");
    const body = await readJson(req);
    if (attempt.status !== "InProgress")
      return problem(res, 409, "assessment.test_attempt.finished");
    const question = attempt.questions[Number(position) - 1];
    const ids = body?.optionIds;
    if (
      !question ||
      question.parts ||
      !Array.isArray(ids) ||
      new Set(ids).size !== ids.length ||
      ids.some((optionId) => !question.order.includes(optionId)) ||
      (ids.length > 1 &&
        question.version.question.options.filter((option) => option.isCorrect).length < 2)
    )
      return problem(res, 400, "assessment.test_attempt.invalid_answer");
    // At or after the deadline the attempt is finished with its saved answers instead (no grace period).
    if (now >= Date.parse(attempt.deadlineAt)) {
      finish(attempt, now);
      return problem(res, 409, "assessment.test_attempt.finished");
    }
    question.selected = [...ids];
    return send(res, 200, attemptResponse(attempt, now));
  }

  /** The blind grading queue of a test (finished attempts with CQs, no Student identity). */
  function queue(user, store, test) {
    const now = Date.now();
    const attempts = [...store.attempts.values()].filter((attempt) => attempt.testId === test.id);
    attempts.forEach((attempt) => settleAny(attempt, now));
    const finished = attempts
      .filter((attempt) => attempt.status !== "InProgress" && cqParts(attempt).length > 0)
      .sort((a, b) => a.finishedAt.localeCompare(b.finishedAt));
    const ungraded = finished.reduce(
      (sum, attempt) => sum + cqParts(attempt).filter((part) => part.marks === null).length,
      0,
    );
    const withCq = hasCq(user.world, test);
    return {
      testId: test.id,
      hasCqQuestions: withCq,
      closesAt: test.closesAt,
      resultsReleasedAt: test.releasedAt ?? null,
      attemptCount: finished.length,
      ungradedPartCount: ungraded,
      canRelease:
        withCq &&
        !test.releasedAt &&
        now >= Date.parse(test.closesAt) &&
        ungraded === 0 &&
        !attempts.some((attempt) => attempt.status === "InProgress"),
      attempts: finished.map((attempt) => {
        const parts = cqParts(attempt);
        return {
          attemptId: attempt.id,
          status: attempt.status,
          finishedAt: attempt.finishedAt,
          isAssigned: Boolean(attempt.graderId),
          isAssignedToMe: attempt.graderId === user.id,
          partCount: parts.length,
          gradedCount: parts.filter((part) => part.marks !== null).length,
          marks: parts.reduce((sum, part) => sum + (part.marks ?? 0), 0),
          maxMarks: parts.reduce((sum, part) => sum + part.maxMarks, 0),
        };
      }),
    };
  }

  /** One attempt for its grader: answers, prompts, model answers and marking guides; never the Student. */
  const gradingResponse = (attempt, test, user) => {
    const parts = cqParts(attempt);
    return {
      attemptId: attempt.id,
      testId: test.id,
      status: attempt.status,
      finishedAt: attempt.finishedAt,
      isAssignedToMe: attempt.graderId === user.id,
      resultsReleasedAt: test.releasedAt ?? null,
      marks: parts.reduce((sum, part) => sum + (part.marks ?? 0), 0),
      maxMarks: parts.reduce((sum, part) => sum + part.maxMarks, 0),
      questions: attempt.questions
        .map((question, index) => ({ question, position: index + 1 }))
        .filter(({ question }) => question.parts)
        .map(({ question, position }) => ({
          position,
          versionId: question.version.id,
          stimuli: question.version.translations.map((text) => ({
            languageCode: text.languageCode,
            label: text.title,
            stimulus: text.body,
          })),
          parts: question.parts.map((part, index) => ({
            partId: part.partId,
            position: index + 1,
            maxMarks: part.maxMarks,
            prompts: part.prompts,
            modelAnswers: part.modelAnswers,
            markingGuides: part.markingGuides,
            answer: part.answer,
            marks: part.marks,
            comment: part.comment,
            gradedAt: part.gradedAt,
          })),
        })),
    };
  };

  async function grading(req, res, cookies, url, user, store) {
    const permissions = permissionsOf(user.role, user.world);
    const has = (code) => permissions.includes(code);
    const [, rawId, op, rawPart] = GRADING.exec(url.pathname);
    const attempt = store.attempts.get(decodeURIComponent(rawId));
    const test = attempt && store.tests.get(attempt.testId);
    if (req.method === "GET") {
      if (op || rawPart) return problem(res, 404, "stub.not_found");
      if (!has(GRADE)) return problem(res, 403, "auth.forbidden");
      if (!attempt) return problem(res, 404, "assessment.test_attempt.not_found");
      if (attempt.graderId !== user.id) return problem(res, 403, "assessment.grading.not_assigned");
      return send(res, 200, gradingResponse(attempt, test, user));
    }
    if (!verifyStateChange(req, res, cookies)) return;
    const body = rawPart ? await readJson(req) : undefined;
    if (op === "unassign" ? !has(GRADE) && !has(MANAGE) : !has(GRADE))
      return problem(res, 403, "auth.forbidden");
    if (!attempt) return problem(res, 404, "assessment.test_attempt.not_found");
    settleAny(attempt, Date.now());
    if (attempt.status === "InProgress")
      return problem(res, 422, "assessment.grading.attempt_not_finished");
    if (cqParts(attempt).length === 0) return problem(res, 422, "assessment.grading.no_cq");
    if (test.releasedAt) return problem(res, 422, "assessment.grading.released");
    const ownCq = cqParts(attempt).some((part) => part.authorId === user.id);
    if (op === "claim") {
      if (req.method !== "POST") return problem(res, 404, "stub.not_found");
      if (attempt.graderId && attempt.graderId !== user.id)
        return problem(res, 409, "assessment.grading.already_assigned");
      if (ownCq) return problem(res, 422, "assessment.grading.own_cq");
      attempt.graderId = user.id;
      return send(res, 200, gradingResponse(attempt, test, user));
    }
    if (op === "unassign") {
      if (req.method !== "POST") return problem(res, 404, "stub.not_found");
      if (attempt.graderId !== user.id && !has(MANAGE))
        return problem(res, 403, "assessment.grading.not_assigned");
      attempt.graderId = null;
      return send(res, 200, queue(user, store, test));
    }
    if (req.method !== "PUT") return problem(res, 404, "stub.not_found");
    if (attempt.graderId !== user.id) return problem(res, 403, "assessment.grading.not_assigned");
    const part = cqParts(attempt).find((entry) => entry.partId === decodeURIComponent(rawPart));
    if (!part) return problem(res, 404, "assessment.test_attempt.not_found");
    const comment = typeof body?.comment === "string" ? body.comment.trim().normalize("NFC") : "";
    if (
      !Number.isInteger(body?.marks) ||
      body.marks < 0 ||
      body.marks > part.maxMarks ||
      comment.length > 2000
    )
      return problem(res, 400, "assessment.grading.invalid_grade");
    Object.assign(part, {
      marks: body.marks,
      comment: comment || null,
      gradedAt: new Date().toISOString(),
    });
    return send(res, 200, gradingResponse(attempt, test, user));
  }

  /**
   * A test created by another administrator (`createdBy`, default a fixed stand-in id), like direct SQL. Published
   * (by a third one; the questions are reserved and their published versions pinned; optionally a free preview) or,
   * with `status: "Draft"`, waiting for review. `opensAt`/`closesAt` default to an open window of one day;
   * `attemptCount` adds finished attempts of other Students.
   */
  function seed(
    worldName,
    {
      anchorKind,
      anchorId,
      classId,
      translations,
      questionItemIds,
      durationMinutes = 30,
      opensAt = new Date(Date.now() - 60_000).toISOString(),
      closesAt = new Date(Date.now() + 86_400_000).toISOString(),
      maxAttempts = 1,
      isPreview = false,
      status = "Published",
      createdBy = OTHER_AUTHOR,
      attemptCount = 0,
    },
  ) {
    const store = state(worldName);
    const isPublished = status === "Published";
    const items = itemsOf(worldName);
    if (isPublished)
      questionItemIds
        .filter((itemId) => !isCq(worldName, itemId))
        .forEach((itemId) => store.reserved.add(itemId));
    const test = {
      id: randomUUID(),
      classId,
      anchorKind,
      anchorId,
      status,
      isPreview: isPublished && isPreview,
      translations: translations.map((text) => ({ description: null, ...text })),
      durationMinutes,
      opensAt: new Date(opensAt).toISOString(),
      closesAt: new Date(closesAt).toISOString(),
      maxAttempts,
      questions: questionItemIds.map((itemId) => ({
        itemId,
        versionId: isPublished ? (items.get(itemId)?.publishedVersionId ?? null) : null,
      })),
      createdBy,
      createdAt: new Date(Date.now() + store.tests.size).toISOString(),
      publishedAt: isPublished ? new Date().toISOString() : null,
      publishedBy: isPublished ? OTHER_REVIEWER : null,
      token: token(),
    };
    store.tests.set(test.id, test);
    // Finished attempts of stand-in Students (only counted: they never belong to a signed-in user).
    for (let number = 0; number < attemptCount; number++) {
      const id = randomUUID();
      store.attempts.set(id, {
        id,
        testId: test.id,
        studentId: randomUUID(),
        attemptNumber: 1,
        status: "Submitted",
        startedAt: test.publishedAt,
        deadlineAt: test.publishedAt,
        finishedAt: test.publishedAt,
        questions: [],
      });
    }
    return test.id;
  }

  /** The passage of time: the test's window closes now (attempts in progress end at it), so results are released. */
  function close(worldName, testId) {
    const store = state(worldName);
    const test = store.tests.get(testId);
    if (!test) return false;
    const now = new Date().toISOString();
    test.closesAt = now;
    if (Date.parse(test.opensAt) > Date.parse(now))
      test.opensAt = new Date(Date.now() - 1000).toISOString();
    for (const attempt of store.attempts.values())
      if (attempt.testId === testId && attempt.status === "InProgress" && attempt.deadlineAt > now)
        attempt.deadlineAt = now;
    return true;
  }

  return { isPath, handle, seed, close, isReserved };
}
