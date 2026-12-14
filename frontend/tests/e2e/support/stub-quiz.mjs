// TEST-ONLY: the practice-quiz API (L5) for the stub API, in memory per stub world. It mirrors the contract the frontend
// relies on: the admin routes (`quiz.manage` writes, `content.preview` designates a free preview, reads need either),
// Draft-only edits, the publish check (enough published questions for the rules; a default-language title), opaque
// tokens (409 when stale), and the Student routes (approved class first; a free preview or — never in the stub — an
// entitlement second, else `403 content.subscription_required`; one attempt in progress per Student and quiz; a random
// selection and option order; the key and explanations only after submission; grading on the server, once).
// Simplification: the pool is the published questions anchored at the quiz's anchor (or anywhere in the class for a
// Class quiz); the real API also takes the anchor's subtree and checks visibility (integration-tested). Not production code.

import { randomUUID } from "node:crypto";

const ADMIN = /^\/api\/v1\/quizzes(?:\/([^/]+)(?:\/(publish|unpublish|archive|preview))?)?$/;
const MINE = "/api/v1/me/quizzes";
const START = /^\/api\/v1\/me\/quizzes\/([^/]+)\/attempts$/;
const ATTEMPT = /^\/api\/v1\/me\/quiz-attempts\/([^/]+)(\/submit)?$/;
const KINDS = ["Class", "Subject", "Chapter", "Topic", "Subtopic"];
const DIFFICULTIES = ["Easy", "Medium", "Hard"];
const LANGUAGES = ["bn", "en"];
const DEFAULT_LANGUAGE = "bn";
const MANAGE = "quiz.manage";
const PREVIEW = "content.preview";

let counter = 9000;
const token = () => String(++counter);

const shuffle = (list) => {
  const copy = [...list];
  for (let index = copy.length - 1; index > 0; index--) {
    const other = Math.floor(Math.random() * (index + 1));
    [copy[index], copy[other]] = [copy[other], copy[index]];
  }
  return copy;
};

/** Stand-in administrators for seeded quizzes (reviewer ≠ author): never a signed-in stub user. */
const OTHER_AUTHOR = "00000000-0000-7000-8000-00000000a001";
const OTHER_REVIEWER = "00000000-0000-7000-8000-00000000a002";

export function createQuizStub({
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
    world.quizzes ??= { quizzes: new Map(), attempts: new Map() };
    return world.quizzes;
  };
  const isPath = (pathname) =>
    ADMIN.test(pathname) || pathname === MINE || START.test(pathname) || ATTEMPT.test(pathname);
  const invalid = (res, field) =>
    send(res, 400, {
      status: 400,
      title: "validation.failed",
      code: "validation.failed",
      errors: { [field]: [`The ${field} is invalid.`] },
    });

  /** Published McqQuestion items of the pool (the published version with its question). */
  const pool = (worldName, quiz) =>
    [...itemsOf(worldName).values()]
      .filter(
        (item) =>
          item.contentType === "McqQuestion" &&
          item.status === "Active" &&
          item.publishedVersionId &&
          item.classId === quiz.classId &&
          (quiz.anchorKind === "Class" ||
            (item.anchorKind === quiz.anchorKind && item.anchorId === quiz.anchorId)),
      )
      .map((item) => ({
        item,
        version: item.versions.find((version) => version.id === item.publishedVersionId),
      }));

  const select = (rules, candidates, random) => {
    let remaining = random ? shuffle(candidates) : [...candidates];
    const picked = [];
    for (const rule of [...rules].sort((a, b) => (a.difficulty ? 0 : 1) - (b.difficulty ? 0 : 1))) {
      const matching = remaining.filter(
        (entry) => !rule.difficulty || entry.version.question.difficulty === rule.difficulty,
      );
      if (matching.length < rule.questionCount) return undefined;
      const take = matching.slice(0, rule.questionCount);
      picked.push(...take);
      remaining = remaining.filter((entry) => !take.includes(entry));
    }
    return random ? shuffle(picked) : picked;
  };

  const response = (worldName, quiz) => {
    const candidates = pool(worldName, quiz);
    return {
      id: quiz.id,
      classId: quiz.classId,
      anchorKind: quiz.anchorKind,
      anchorId: quiz.anchorId,
      status: quiz.status,
      isPreview: quiz.isPreview,
      translations: quiz.translations,
      rules: quiz.rules.map((rule, index) => ({
        position: index + 1,
        difficulty: rule.difficulty,
        questionCount: rule.questionCount,
        available: candidates.filter(
          (entry) => !rule.difficulty || entry.version.question.difficulty === rule.difficulty,
        ).length,
      })),
      questionCount: quiz.rules.reduce((sum, rule) => sum + rule.questionCount, 0),
      createdBy: quiz.createdBy,
      createdAt: quiz.createdAt,
      publishedAt: quiz.publishedAt,
      publishedBy: quiz.publishedBy,
      version: quiz.token,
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
  const rulesOf = (body) => {
    const list = body?.rules;
    if (!Array.isArray(list) || list.length < 1 || list.length > 10) return undefined;
    const rules = list.map((rule) => ({
      difficulty: rule?.difficulty ?? null,
      questionCount: rule?.questionCount,
    }));
    if (
      rules.some(
        (rule) =>
          !Number.isInteger(rule.questionCount) ||
          rule.questionCount < 1 ||
          rule.questionCount > 50 ||
          (rule.difficulty !== null && !DIFFICULTIES.includes(rule.difficulty)),
      ) ||
      rules.reduce((sum, rule) => sum + rule.questionCount, 0) > 100
    )
      return undefined;
    return rules;
  };

  async function handle(req, res, cookies, url) {
    const session = sessionFromAccess(cookies);
    if (!session) return problem(res, 401, "auth.unauthenticated");
    const user = users.get(session.userId);
    const store = state(user.world);
    if (ADMIN.test(url.pathname)) return admin(req, res, cookies, url, user, store);
    return student(req, res, cookies, url, user, store);
  }

  async function admin(req, res, cookies, url, user, store) {
    const permissions = permissionsOf(user.role, user.world);
    const has = (code) => permissions.includes(code);
    const [, id, action] = ADMIN.exec(url.pathname);
    if (req.method === "GET") {
      if (!has(MANAGE) && !has(PREVIEW)) return problem(res, 403, "auth.forbidden");
      if (id) {
        const quiz = store.quizzes.get(id);
        return quiz
          ? send(res, 200, response(user.world, quiz))
          : problem(res, 404, "assessment.quiz.not_found");
      }
      const anchorKind = url.searchParams.get("anchorKind");
      const anchorId = url.searchParams.get("anchorId");
      if (!KINDS.includes(anchorKind) || !anchorId) return invalid(res, "anchorKind");
      const page = Number(url.searchParams.get("page") ?? 1);
      const pageSize = Number(url.searchParams.get("pageSize") ?? 20);
      const all = [...store.quizzes.values()]
        .filter((quiz) => quiz.anchorKind === anchorKind && quiz.anchorId === anchorId)
        .sort((a, b) => b.createdAt.localeCompare(a.createdAt));
      return send(res, 200, {
        items: all
          .slice((page - 1) * pageSize, page * pageSize)
          .map((quiz) => response(user.world, quiz)),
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
    const now = new Date().toISOString();

    if (!id) {
      if (req.method !== "POST") return problem(res, 404, "stub.not_found");
      const translations = textsOf(body);
      const rules = rulesOf(body);
      if (!KINDS.includes(body?.anchorKind) || !body?.anchorId || !translations || !rules)
        return invalid(res, "rules");
      const quiz = {
        id: randomUUID(),
        classId:
          body.anchorKind === "Class" ? body.anchorId : "00000000-0000-7000-8000-000000001006",
        anchorKind: body.anchorKind,
        anchorId: body.anchorId,
        status: "Draft",
        isPreview: false,
        translations,
        rules,
        createdBy: user.id,
        createdAt: new Date(Date.now() + store.quizzes.size).toISOString(),
        publishedAt: null,
        publishedBy: null,
        token: token(),
      };
      store.quizzes.set(quiz.id, quiz);
      return send(res, 201, response(user.world, quiz));
    }
    const quiz = store.quizzes.get(id);
    if (!quiz) return problem(res, 404, "assessment.quiz.not_found");
    // The API's order (QuizHandlers.RunAsync): who may act (the author edits; another administrator publishes), then the token.
    if (!action && req.method === "PUT" && quiz.createdBy !== user.id)
      return problem(res, 403, "assessment.quiz.author_only");
    if (action === "publish" && quiz.createdBy === user.id)
      return problem(res, 422, "assessment.quiz.self_publish_forbidden");
    if (body?.version !== quiz.token) return problem(res, 409, "assessment.quiz.version_conflict");
    if (quiz.status === "Archived") return problem(res, 422, "assessment.quiz.archived");

    if (!action) {
      if (req.method !== "PUT") return problem(res, 404, "stub.not_found");
      const translations = textsOf(body);
      const rules = rulesOf(body);
      if (!translations || !rules) return invalid(res, "rules");
      if (quiz.status !== "Draft") return problem(res, 422, "assessment.quiz.not_editable");
      Object.assign(quiz, { translations, rules });
    } else if (action === "publish") {
      if (quiz.status !== "Draft") return problem(res, 422, "assessment.quiz.invalid_transition");
      if (!quiz.translations.some((text) => text.languageCode === DEFAULT_LANGUAGE))
        return problem(res, 422, "assessment.quiz.title_required_language");
      if (!select(quiz.rules, pool(user.world, quiz), false))
        return problem(res, 422, "assessment.quiz.not_enough_questions");
      Object.assign(quiz, { status: "Published", publishedAt: now, publishedBy: user.id });
    } else if (action === "unpublish") {
      if (quiz.status !== "Published")
        return problem(res, 422, "assessment.quiz.invalid_transition");
      // Like the API: leaving Published clears the publisher (a republish needs a reviewer again).
      Object.assign(quiz, { status: "Draft", isPreview: false, publishedBy: null });
    } else if (action === "archive") {
      Object.assign(quiz, { status: "Archived", isPreview: false, publishedBy: null });
    } else {
      if (req.method !== "PUT" || typeof body?.preview !== "boolean")
        return invalid(res, "preview");
      if (body.preview && quiz.status !== "Published")
        return problem(res, 422, "assessment.quiz.preview_not_published");
      quiz.isPreview = body.preview;
    }
    quiz.token = token();
    return send(res, 200, response(user.world, quiz));
  }

  async function student(req, res, cookies, url, user, store) {
    if (user.role !== "Student") return problem(res, 403, "auth.forbidden");
    const approved = approvedClassIdsOf(user);
    const language = String(req.headers["accept-language"] ?? "bn").startsWith("en") ? "en" : "bn";
    const choose = (texts, key = "text") =>
      texts.find((text) => text.languageCode === language) ??
      texts.find((text) => text.languageCode === DEFAULT_LANGUAGE) ??
      texts[0] ?? { languageCode: DEFAULT_LANGUAGE, [key]: "" };
    const visible = (quiz) =>
      quiz &&
      quiz.status === "Published" &&
      approved.includes(quiz.classId) &&
      anchorClassOf(user.world, quiz.anchorKind, quiz.anchorId, approved) === quiz.classId;
    const access = (quiz) => (quiz.isPreview ? "Preview" : "Locked");
    const attempts = [...store.attempts.values()].filter(
      (attempt) => attempt.studentId === user.id,
    );

    const attemptResponse = (attempt) => {
      const quiz = store.quizzes.get(attempt.quizId);
      const submitted = attempt.status === "Submitted";
      const title = choose(quiz.translations, "title");
      return {
        id: attempt.id,
        quizId: quiz.id,
        quizTitle: title.title,
        status: attempt.status,
        startedAt: attempt.startedAt,
        submittedAt: attempt.submittedAt,
        questionCount: attempt.questions.length,
        correctCount: submitted
          ? attempt.questions.filter((question) => question.isCorrect).length
          : null,
        questions: attempt.questions.map((question, index) => {
          const stem = choose(
            question.version.translations.map((text) => ({
              languageCode: text.languageCode,
              text: text.body,
            })),
          );
          const options = question.order.map((optionId) =>
            question.version.question.options.find((option) => option.id === optionId),
          );
          const explanation = question.version.question.explanations.length
            ? choose(question.version.question.explanations).text
            : null;
          return {
            position: index + 1,
            stem: stem.text,
            language: stem.languageCode,
            isFallback: stem.languageCode !== language,
            selectMultiple:
              question.version.question.options.filter((option) => option.isCorrect).length > 1,
            options: options.map((option) => ({ id: option.id, text: choose(option.texts).text })),
            selectedOptionIds: submitted ? question.selected : null,
            isCorrect: submitted ? question.isCorrect : null,
            correctOptionIds: submitted
              ? question.version.question.options
                  .filter((option) => option.isCorrect)
                  .map((option) => option.id)
              : null,
            explanation: submitted ? explanation : null,
          };
        }),
      };
    };

    if (url.pathname === MINE) {
      if (req.method !== "GET") return problem(res, 404, "stub.not_found");
      const anchorKind = url.searchParams.get("anchorKind");
      const anchorId = url.searchParams.get("anchorId");
      if (!KINDS.includes(anchorKind) || !anchorId) return invalid(res, "anchorKind");
      if (!anchorClassOf(user.world, anchorKind, anchorId, approved))
        return problem(res, 404, "content.anchor.not_found");
      const page = Number(url.searchParams.get("page") ?? 1);
      const pageSize = Number(url.searchParams.get("pageSize") ?? 20);
      const all = [...store.quizzes.values()]
        .filter(
          (quiz) => quiz.anchorKind === anchorKind && quiz.anchorId === anchorId && visible(quiz),
        )
        .sort((a, b) => a.createdAt.localeCompare(b.createdAt));
      return send(res, 200, {
        items: all.slice((page - 1) * pageSize, page * pageSize).map((quiz) => {
          const title = choose(quiz.translations, "title");
          const mine = attempts.filter((attempt) => attempt.quizId === quiz.id);
          const last = mine
            .filter((attempt) => attempt.status === "Submitted")
            .sort((a, b) => b.submittedAt.localeCompare(a.submittedAt))[0];
          return {
            id: quiz.id,
            anchorKind: quiz.anchorKind,
            anchorId: quiz.anchorId,
            classId: quiz.classId,
            access: access(quiz),
            title: title.title,
            description: title.description ?? null,
            language: title.languageCode,
            isFallback: title.languageCode !== language,
            questionCount: quiz.rules.reduce((sum, rule) => sum + rule.questionCount, 0),
            inProgressAttemptId:
              mine.find((attempt) => attempt.status === "InProgress")?.id ?? null,
            lastResult: last
              ? {
                  attemptId: last.id,
                  correctCount: last.questions.filter((question) => question.isCorrect).length,
                  questionCount: last.questions.length,
                  submittedAt: last.submittedAt,
                }
              : null,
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
      const quiz = store.quizzes.get(decodeURIComponent(start[1]));
      if (!visible(quiz)) return problem(res, 404, "assessment.quiz.not_found");
      if (access(quiz) === "Locked") return problem(res, 403, "content.subscription_required");
      const open = attempts.find(
        (attempt) => attempt.quizId === quiz.id && attempt.status === "InProgress",
      );
      if (open) return send(res, 200, attemptResponse(open));
      const picked = select(quiz.rules, pool(user.world, quiz), true);
      if (!picked) return problem(res, 409, "assessment.attempt.questions_changed");
      const attempt = {
        id: randomUUID(),
        quizId: quiz.id,
        studentId: user.id,
        status: "InProgress",
        startedAt: new Date().toISOString(),
        submittedAt: null,
        questions: picked.map((entry) => ({
          version: entry.version,
          order: shuffle(entry.version.question.options.map((option) => option.id)),
          selected: null,
          isCorrect: null,
        })),
      };
      store.attempts.set(attempt.id, attempt);
      return send(res, 200, attemptResponse(attempt));
    }

    const match = ATTEMPT.exec(url.pathname);
    const attempt = store.attempts.get(decodeURIComponent(match[1]));
    const quiz = attempt && store.quizzes.get(attempt.quizId);
    if (!attempt || attempt.studentId !== user.id || !approved.includes(quiz.classId))
      return problem(res, 404, "assessment.attempt.not_found");
    if (attempt.status === "InProgress" && !visible(quiz))
      return problem(res, 404, "assessment.attempt.not_found");
    if (!match[2]) {
      if (req.method !== "GET") return problem(res, 404, "stub.not_found");
      return send(res, 200, attemptResponse(attempt));
    }
    if (req.method !== "POST") return problem(res, 404, "stub.not_found");
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    if (!Array.isArray(body?.answers)) return invalid(res, "answers");
    if (attempt.status === "Submitted")
      return problem(res, 409, "assessment.attempt.already_submitted");
    const answers = new Map();
    for (const answer of body.answers) {
      const question = attempt.questions[answer?.position - 1];
      const ids = answer?.optionIds;
      if (
        !question ||
        answers.has(answer.position) ||
        !Array.isArray(ids) ||
        new Set(ids).size !== ids.length ||
        ids.some((id) => !question.order.includes(id)) ||
        (ids.length > 1 &&
          question.version.question.options.filter((option) => option.isCorrect).length < 2)
      )
        return problem(res, 400, "assessment.attempt.invalid_answer");
      answers.set(answer.position, ids);
    }
    attempt.questions.forEach((question, index) => {
      const selected = answers.get(index + 1) ?? [];
      const correct = question.version.question.options
        .filter((option) => option.isCorrect)
        .map((option) => option.id);
      question.selected = selected;
      question.isCorrect =
        selected.length === correct.length && selected.every((id) => correct.includes(id));
    });
    Object.assign(attempt, { status: "Submitted", submittedAt: new Date().toISOString() });
    return send(res, 200, attemptResponse(attempt));
  }

  /**
   * A quiz created by another administrator (`createdBy`, default a fixed stand-in id), like direct SQL: Published by a
   * third one (optionally a free preview) or, with `status: "Draft"`, waiting for review. The rules are not checked
   * against the pool.
   */
  function seed(
    worldName,
    {
      anchorKind,
      anchorId,
      classId,
      translations,
      rules,
      isPreview = false,
      status = "Published",
      createdBy = OTHER_AUTHOR,
    },
  ) {
    const published = status === "Published";
    const quiz = {
      id: randomUUID(),
      classId,
      anchorKind,
      anchorId,
      status,
      isPreview: published && isPreview,
      translations: translations.map((text) => ({ description: null, ...text })),
      rules: rules.map((rule) => ({
        difficulty: rule.difficulty ?? null,
        questionCount: rule.questionCount,
      })),
      createdBy,
      createdAt: new Date(Date.now() + state(worldName).quizzes.size).toISOString(),
      publishedAt: published ? new Date().toISOString() : null,
      publishedBy: published ? OTHER_REVIEWER : null,
      token: token(),
    };
    state(worldName).quizzes.set(quiz.id, quiz);
    return quiz.id;
  }

  return { isPath, handle, seed };
}
