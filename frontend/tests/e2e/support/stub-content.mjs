// TEST-ONLY: the content governance API (C0) for the stub API, in memory per stub world. It mirrors the
// contract the frontend relies on: the routes and response shapes (`{ item, versions }`, `PagedResponse`),
// the four permissions (reads need any; writes the one named per action; C.2 adds `content.preview`), author-only actions, reviewer ≠
// author for every role (SuperAdmin included), the read rules (a Draft only for its author and SuperAdmin;
// Retracted only for reviewers and the author), opaque tokens (409 when stale), the state machine, the
// default-language rule at submit and the `content.*` error codes. Class scope and the anchor
// publishability rule are the real API's (integration-tested); the stub treats every anchor as published.
// L4: MCQ questions are content items too (`contentType: "McqQuestion"`, the question on each version, created and
// saved through /api/v1/content/questions, an exact-duplicate warning, completeness at submit, no preview or files).
// L6.2: CQs likewise (`contentType: "CqQuestion"`, `cqQuestion` on each version, /api/v1/content/cq-questions, 1–10
// sub-questions of 1–20 marks, a prompt and a model answer per sub-question in the default language at submit; no
// duplicate warning, preview or files). Never in a Student response.
// L2.1: a TextNote version has a kind (inherited by a new version, changed only in a Draft); items have a position per
// anchor; GET/PUT /api/v1/content/anchors/{kind}/{id}/lessons[/order] read and reorder the lessons (any content
// permission reads; content.author reorders with the order token; 409 content.order.conflict when stale, 422
// content.order.items_mismatch unless every listed lesson is named once). Students see kinds, the authors' order and,
// with an entitlement (test-only `entitled` seed flag), the published version's files.
// L3.1: video lessons (`contentType: "Video"`, Topic and Subtopic only; `video` on each version without the provider's
// id). /api/v1/content/videos creates and saves; …/upload reserves a one-time fake upload address for the declared
// `sizeBytes` (the caller's own Draft, with its token; the new video replaces the Draft's; 400 content.video.too_large
// above the limit). L3.2a: the address speaks tus 1.0.0 like the API's fake provider (HEAD answers the offset; PATCH
// appends a chunk under Cloudflare's chunk rules; the last byte makes it Processing), the first …/refresh after that
// makes it Ready (600 s), …/video removes it, …/preview answers the fake
// provider's placeholder for a Ready video. Submit, approve and restore need a Ready video (422 content.video.not_ready);
// a new version keeps a usable video. L3.2b-1: a published video lesson is read by Students (title and description,
// never the video's ids) and played through createStudentContentStub's playback route.
// Not production code.

import { createHash, randomBytes, randomUUID } from "node:crypto";

const PATH =
  /^\/api\/v1\/content\/items(?:\/([^/]+)(?:\/(archive|preview|versions)(?:\/([^/]+)(?:\/([a-z-]+)(?:\/([^/]+))?)?)?)?)?$/;
const QUESTION_PATH =
  /^\/api\/v1\/content\/questions(?:\/([^/]+)\/(?:versions\/([^/]+)|(duplicates)))?$/;
const CQ_PATH = /^\/api\/v1\/content\/cq-questions(?:\/([^/]+)\/versions\/([^/]+))?$/;
const LESSONS_PATH = /^\/api\/v1\/content\/anchors\/([^/]+)\/([^/]+)\/lessons(\/order)?$/;
const VIDEO_PATH =
  /^\/api\/v1\/content\/videos(?:\/([^/]+)\/versions\/([^/]+)(?:\/(upload|refresh|preview|video))?)?$/;
const VIDEO_UPLOAD_PATH = /^\/api\/v1\/content\/video-uploads\/fake\/([0-9a-f]{64})$/;
const VIDEO_MAX_BYTES = 2 * 1024 * 1024 * 1024;
const VIDEO_MAX_SECONDS = 60 * 60;
const VIDEO_USABLE = ["AwaitingUpload", "Processing", "Ready"];
/** Cloudflare Stream's tus chunk rules, as the API's fake provider applies them (L3.2a). */
const VIDEO_MIN_CHUNK = 5 * 1024 * 1024;
const VIDEO_CHUNK_MULTIPLE = 256 * 1024;
const LESSON_KINDS = [
  "Note",
  "Overview",
  "LearningObjectives",
  "Explanation",
  "Definition",
  "Formula",
  "FormulaSheet",
  "Example",
  "Application",
  "CommonMistakes",
  "StepByStep",
];
const KINDS = ["Class", "Subject", "Chapter", "Topic", "Subtopic"];
const DIFFICULTIES = ["Easy", "Medium", "Hard"];
const CATEGORIES = ["FactualError", "Inappropriate", "Copyright", "Other"];
const LANGUAGES = ["bn", "en"];
const DEFAULT_LANGUAGE = "bn";
const AUTHOR = "content.author";
const REVIEW = "content.review";
const WITHDRAW = "content.withdraw";
const PREVIEW = "content.preview";
// OB-61 files: the API's own types (by name and signature), size and per-version limits.
const ASSET_MAX_BYTES = 25 * 1024 * 1024;
const ASSET_MAX_PER_VERSION = 20;
const ASSET_TYPES = {
  pdf: { kind: "Pdf", mime: "application/pdf", signature: [0x25, 0x50, 0x44, 0x46, 0x2d] },
  png: {
    kind: "Png",
    mime: "image/png",
    signature: [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a],
  },
  jpg: { kind: "Jpeg", mime: "image/jpeg", signature: [0xff, 0xd8, 0xff] },
  jpeg: { kind: "Jpeg", mime: "image/jpeg", signature: [0xff, 0xd8, 0xff] },
  webp: { kind: "Webp", mime: "image/webp", signature: [0x52, 0x49, 0x46, 0x46] },
};

/** The raw request body (a multipart upload or a tus chunk; never parsed as JSON). */
const readBytes = (req) =>
  new Promise((resolve, reject) => {
    const chunks = [];
    req.on("data", (chunk) => chunks.push(chunk));
    req.on("end", () => resolve(Buffer.concat(chunks)));
    req.on("error", reject);
  });

/** The single `file` part of a multipart body: its (UTF-8) file name and bytes, or undefined. */
const filePart = (contentType, body) => {
  const boundary = /boundary=(?:"([^"]+)"|([^;]+))/i.exec(contentType ?? "");
  if (!boundary) return undefined;
  const delimiter = Buffer.from(`--${boundary[1] ?? boundary[2]}`);
  const start = body.indexOf(delimiter);
  const headerEnd = body.indexOf("\r\n\r\n", start);
  const end = body.indexOf(Buffer.concat([Buffer.from("\r\n"), delimiter]), headerEnd);
  if (start < 0 || headerEnd < 0 || end < 0) return undefined;
  const headers = body.subarray(start + delimiter.length, headerEnd).toString("utf8");
  const disposition = /content-disposition:[^\r\n]*name="file"[^\r\n]*filename="([^"]*)"/i.exec(
    headers,
  );
  if (!disposition) return undefined;
  return { fileName: disposition[1], bytes: body.subarray(headerEnd + 4, end) };
};

let counter = 5000;
const token = () => String(++counter);

export function createContentStub({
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
    world.content ??= { items: new Map() };
    return world.content;
  };

  const isPath = (pathname) =>
    PATH.test(pathname) ||
    QUESTION_PATH.test(pathname) ||
    CQ_PATH.test(pathname) ||
    LESSONS_PATH.test(pathname) ||
    VIDEO_PATH.test(pathname) ||
    VIDEO_UPLOAD_PATH.test(pathname);

  const invalid = (res, field) =>
    send(res, 400, {
      status: 400,
      title: "validation.failed",
      code: "validation.failed",
      errors: { [field]: [`The ${field} is invalid.`] },
    });

  const visible = (version, viewer) => {
    if (viewer.isSuperAdmin || version.authorId === viewer.userId) return true;
    if (version.state === "Draft") return false;
    if (version.state === "Archived" && !version.submittedAt) return false;
    if (version.state === "Retracted" || version.state === "Archived") return viewer.canReview;
    return true;
  };

  /** Metadata only: never the bytes or a storage location. */
  // eslint-disable-next-line @typescript-eslint/no-unused-vars -- the bytes are dropped on purpose
  const publicAsset = ({ bytes, ...asset }) => asset;

  /**
   * A version as the API sends it: its languages always; its full text (`translations`) only when `withText` (in an
   * item response the open and the Published version; GET …/versions/{versionId} always), `null` otherwise.
   */
  /** L3.1: the video as the API sends it: never the provider's id or the upload token. */
  // eslint-disable-next-line @typescript-eslint/no-unused-vars -- the provider's details are dropped on purpose
  const videoResponse = ({ providerId, uploadToken, uploaded, ...video }) => ({
    ...video,
    uploadExpiresAt: video.status === "AwaitingUpload" ? video.uploadExpiresAt : null,
  });

  const versionResponse = ({ assets, question, cqQuestion, video, ...version }, withText) => ({
    ...version,
    video: video ? videoResponse(video) : null,
    question: withText && question ? questionResponse(question) : null,
    cqQuestion: withText && cqQuestion ? cqResponse(cqQuestion) : null,
    languages: version.translations
      .map((translation) => translation.languageCode)
      .sort((a, b) => (a < b ? -1 : a > b ? 1 : 0)),
    translations: withText ? version.translations : null,
    version: version.token,
    assets: assets.map(publicAsset),
  });
  const carriesText = (version) =>
    version.state === "Draft" || version.state === "Submitted" || version.state === "Published";

  const detail = (item, viewer) => {
    const versions = item.versions
      .filter((version) => visible(version, viewer))
      .sort((a, b) => b.number - a.number);
    const titled =
      versions.find((version) => version.id === item.publishedVersionId) ?? versions[0];
    const text =
      titled?.translations.find((translation) => translation.languageCode === DEFAULT_LANGUAGE) ??
      titled?.translations[0];
    return {
      item: {
        id: item.id,
        contentType: item.contentType ?? "TextNote",
        anchorKind: item.anchorKind,
        anchorId: item.anchorId,
        classId: item.classId,
        status: item.status,
        publishedVersionId: item.publishedVersionId,
        isPreview: item.isPreview,
        title: text?.title ?? null,
        titleLanguage: text?.languageCode ?? null,
        createdAt: item.createdAt,
        version: item.token,
        kind: titled?.kind ?? null,
        sortOrder: item.sortOrder ?? 0,
      },
      versions: versions.map((version) => versionResponse(version, carriesText(version))),
    };
  };

  /** Translations as the API validates them (enabled, distinct, non-blank after trimming). */
  const translationsOf = (body) => {
    const list = body?.translations;
    if (!Array.isArray(list) || list.length === 0) return undefined;
    const seen = new Set();
    const result = [];
    for (const entry of list) {
      const languageCode = entry?.languageCode;
      const title = typeof entry?.title === "string" ? entry.title.trim().normalize("NFC") : "";
      const text = typeof entry?.body === "string" ? entry.body.trim().normalize("NFC") : "";
      if (
        !LANGUAGES.includes(languageCode) ||
        seen.has(languageCode) ||
        !title ||
        title.length > 200 ||
        !text ||
        text.length > 50_000
      )
        return undefined;
      seen.add(languageCode);
      result.push({ languageCode, title, body: text });
    }
    return result.sort((a, b) => a.languageCode.localeCompare(b.languageCode));
  };

  const questionResponse = (question) => ({
    difficulty: question.difficulty,
    tags: [...question.tags],
    options: question.options.map((option, index) => ({
      id: option.id,
      position: index + 1,
      isCorrect: option.isCorrect,
      texts: option.texts.map((text) => ({ ...text })),
    })),
    explanations: question.explanations.map((text) => ({ ...text })),
  });

  /** L6.2: a CQ as the API sends it (admin only): parts in order, total marks. */
  const cqResponse = (cq) => ({
    difficulty: cq.difficulty,
    tags: [...cq.tags],
    totalMarks: cq.parts.reduce((total, part) => total + part.marks, 0),
    parts: cq.parts.map((part, index) => ({
      id: part.id,
      position: index + 1,
      marks: part.marks,
      prompts: part.prompts.map((text) => ({ ...text })),
      modelAnswers: part.modelAnswers.map((text) => ({ ...text })),
      markingGuides: part.markingGuides.map((text) => ({ ...text })),
    })),
  });

  /** L4: texts in distinct enabled languages, non-blank and within `max` after trimming. */
  const textsOf = (list, max, allowEmpty) => {
    if (!Array.isArray(list) || (!allowEmpty && list.length === 0)) return undefined;
    const seen = new Set();
    const result = [];
    for (const entry of list) {
      const text = typeof entry?.text === "string" ? entry.text.trim().normalize("NFC") : "";
      if (
        !LANGUAGES.includes(entry?.languageCode) ||
        seen.has(entry.languageCode) ||
        !text ||
        text.length > max
      )
        return undefined;
      seen.add(entry.languageCode);
      result.push({ languageCode: entry.languageCode, text });
    }
    return result;
  };

  /** L4 (shared by L6.2): the difficulty and normalized tags of a question request, or `undefined`. */
  const difficultyAndTagsOf = (body) => {
    if (
      !DIFFICULTIES.includes(body?.difficulty) ||
      !Array.isArray(body?.tags) ||
      body.tags.length > 10
    )
      return undefined;
    const tags = body.tags.map((tag) =>
      typeof tag === "string" ? tag.trim().normalize("NFC").toLowerCase().replace(/\s+/g, " ") : "",
    );
    if (
      tags.some((tag) => !/^[\p{L}\p{M}\p{N}][\p{L}\p{M}\p{N} -]{0,39}$/u.test(tag)) ||
      new Set(tags).size !== tags.length
    )
      return undefined;
    return { difficulty: body.difficulty, tags };
  };

  /** L4: the question part of a create or save request as the API validates it, or `undefined`. */
  const questionOf = (body) => {
    const meta = difficultyAndTagsOf(body);
    if (!meta) return undefined;
    const { tags } = meta;
    const list = body?.options;
    if (
      !Array.isArray(list) ||
      list.length < 2 ||
      list.length > 8 ||
      !list.some((option) => option?.isCorrect === true)
    )
      return undefined;
    const options = [];
    for (const option of list) {
      const texts = textsOf(option?.texts, 1000, false);
      if (typeof option?.isCorrect !== "boolean" || !texts) return undefined;
      options.push({ id: randomUUID(), isCorrect: option.isCorrect, texts });
    }
    const explanations = textsOf(body?.explanations ?? [], 5000, true);
    if (!explanations) return undefined;
    return { difficulty: body.difficulty, tags, options, explanations };
  };

  /** L6.2: the CQ part of a create or save request as the API validates it (L6-D11), or `undefined`. */
  const cqOf = (body) => {
    const base = difficultyAndTagsOf(body);
    const list = body?.parts;
    if (!base || !Array.isArray(list) || list.length < 1 || list.length > 10) return undefined;
    const parts = [];
    for (const part of list) {
      if (!Number.isInteger(part?.marks) || part.marks < 1 || part.marks > 20) return undefined;
      const prompts = textsOf(part?.prompts, 2000, false);
      const modelAnswers = textsOf(part?.modelAnswers ?? [], 10_000, true);
      const markingGuides = textsOf(part?.markingGuides ?? [], 5000, true);
      if (!prompts || !modelAnswers || !markingGuides) return undefined;
      parts.push({ id: randomUUID(), marks: part.marks, prompts, modelAnswers, markingGuides });
    }
    return { difficulty: base.difficulty, tags: base.tags, parts };
  };

  const copyCq = (cq) =>
    cq && {
      ...cq,
      tags: [...cq.tags],
      parts: cq.parts.map((part) => ({
        ...part,
        id: randomUUID(),
        prompts: part.prompts.map((text) => ({ ...text })),
        modelAnswers: part.modelAnswers.map((text) => ({ ...text })),
        markingGuides: part.markingGuides.map((text) => ({ ...text })),
      })),
    };

  const copyQuestion = (question) =>
    question && {
      ...question,
      tags: [...question.tags],
      options: question.options.map((option) => ({
        ...option,
        id: randomUUID(),
        texts: option.texts.map((text) => ({ ...text })),
      })),
      explanations: question.explanations.map((text) => ({ ...text })),
    };

  const duplicateKey = (text) => text.normalize("NFC").toLowerCase().replace(/\s+/g, " ").trim();

  const newVersion = (item, authorId, translations, sourceVersionId = null) => {
    const version = {
      id: randomUUID(),
      number: item.versions.reduce((max, existing) => Math.max(max, existing.number), 0) + 1,
      state: "Draft",
      authorId,
      sourceVersionId,
      requiredLanguageCode: null,
      createdAt: new Date().toISOString(),
      submittedAt: null,
      retractedAt: null,
      publishedAt: null,
      supersededAt: null,
      withdrawnAt: null,
      withdrawnBy: null,
      withdrawalCategory: null,
      withdrawalReason: null,
      archivedAt: null,
      translations,
      decisions: [],
      assets: [],
      kind: null,
      token: token(),
    };
    item.versions.push(version);
    return version;
  };

  async function handle(req, res, cookies, url) {
    const session = sessionFromAccess(cookies);
    if (!session) return problem(res, 401, "auth.unauthenticated");
    const user = users.get(session.userId);
    const permissions = permissionsOf(user.role, user.world);
    const has = (code) => permissions.includes(code);
    const viewer = {
      userId: user.id,
      isSuperAdmin: user.role === "SuperAdmin",
      canReview: has(REVIEW),
    };
    const content = state(user.world);
    const now = new Date().toISOString();
    const videoUpload = VIDEO_UPLOAD_PATH.exec(url.pathname);
    if (videoUpload) return fakeVideoUpload(req, res, cookies, { videoUpload, content, has, now });
    const videoPath = VIDEO_PATH.exec(url.pathname);
    if (videoPath) return videos(req, res, cookies, { videoPath, content, viewer, has, user, now });
    const lessonsPath = LESSONS_PATH.exec(url.pathname);
    if (lessonsPath) return lessons(req, res, cookies, { lessonsPath, content, has, viewer });
    const cqPath = CQ_PATH.exec(url.pathname);
    if (cqPath) return cqQuestions(req, res, cookies, { cqPath, content, viewer, has, user, now });
    const questionPath = QUESTION_PATH.exec(url.pathname);
    if (questionPath)
      return questions(req, res, cookies, { questionPath, content, has, viewer, user, now });
    const [, itemId, sub, versionId, operation, assetId] = PATH.exec(url.pathname);

    if (operation === "assets")
      return assets(req, res, cookies, {
        content,
        has,
        viewer,
        user,
        itemId,
        versionId,
        assetId,
        now,
      });
    if (assetId) return problem(res, 404, "stub.not_found");

    if (req.method === "GET") {
      if (![AUTHOR, REVIEW, WITHDRAW, PREVIEW].some(has))
        return problem(res, 403, "auth.forbidden");
      if (!itemId) {
        const anchorKind = url.searchParams.get("anchorKind");
        const anchorId = url.searchParams.get("anchorId");
        if (!KINDS.includes(anchorKind) || !anchorId) return invalid(res, "anchorKind");
        const page = Number(url.searchParams.get("page") ?? 1);
        const pageSize = Number(url.searchParams.get("pageSize") ?? 20);
        const all = [...content.items.values()]
          .filter((item) => item.anchorKind === anchorKind && item.anchorId === anchorId)
          .filter((item) => {
            const contentType = url.searchParams.get("contentType");
            return !contentType || (item.contentType ?? "TextNote") === contentType;
          })
          .filter((item) => item.versions.some((version) => visible(version, viewer)))
          .filter((item) => {
            const kind = url.searchParams.get("kind");
            return !kind || detail(item, viewer).item.kind === kind;
          })
          .sort((a, b) => b.createdAt.localeCompare(a.createdAt));
        const items = all
          .slice((page - 1) * pageSize, page * pageSize)
          .map((item) => detail(item, viewer).item);
        return send(res, 200, {
          items,
          page,
          pageSize,
          totalCount: all.length,
          totalPages: Math.ceil(all.length / pageSize),
        });
      }
      const item = content.items.get(itemId);
      if (!item || !item.versions.some((version) => visible(version, viewer)))
        return problem(res, 404, "content.item.not_found");
      if (sub === "versions" && versionId && !operation) {
        // One version with its full text: only a version of this item the caller may see.
        const one = item.versions.find(
          (version) => version.id === versionId && visible(version, viewer),
        );
        if (!one) return problem(res, 404, "content.version.not_found");
        return send(res, 200, versionResponse(one, true));
      }
      return send(res, 200, detail(item, viewer));
    }

    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    const need = (code) => (has(code) ? true : (problem(res, 403, "auth.forbidden"), false));

    if (req.method === "POST" && !itemId) {
      if (!need(AUTHOR)) return;
      const translations = translationsOf(body);
      if (!KINDS.includes(body?.anchorKind) || !body?.anchorId || !translations)
        return invalid(res, "translations");
      if (body?.kind !== undefined && !LESSON_KINDS.includes(body.kind))
        return invalid(res, "kind");
      const item = {
        id: randomUUID(),
        anchorKind: body.anchorKind,
        anchorId: body.anchorId,
        classId:
          body.anchorKind === "Class" ? body.anchorId : "00000000-0000-7000-8000-000000001006",
        status: "Active",
        publishedVersionId: null,
        isPreview: false,
        createdAt: now,
        token: token(),
        versions: [],
        sortOrder: nextSortOrder(content, body.anchorKind, body.anchorId),
      };
      newVersion(item, user.id, translations).kind = body.kind ?? "Note";
      content.items.set(item.id, item);
      return send(res, 201, detail(item, viewer));
    }

    const item = content.items.get(itemId);
    if (!item || !item.versions.some((version) => visible(version, viewer)))
      return problem(res, 404, "content.item.not_found");

    if (sub === "archive") {
      if (!need(WITHDRAW)) return;
      if (item.status === "Archived") return problem(res, 422, "content.item.archived");
      if (body?.version !== item.token)
        return problem(res, 409, "content.version.version_conflict");
      if (item.publishedVersionId) return problem(res, 422, "content.item.has_published_version");
      if (
        item.versions.some((version) => version.state === "Draft" || version.state === "Submitted")
      )
        return problem(res, 422, "content.item.has_open_version");
      item.status = "Archived";
      item.token = token();
      return send(res, 200, detail(item, viewer));
    }

    if (sub === "preview") {
      // C.2: set or clear the free-preview designation (the real API audits it).
      if (req.method !== "PUT") return problem(res, 404, "stub.not_found");
      if (!need(PREVIEW)) return;
      if (typeof body?.preview !== "boolean") return invalid(res, "preview");
      if (item.status === "Archived") return problem(res, 422, "content.item.archived");
      if (body?.version !== item.token)
        return problem(res, 409, "content.version.version_conflict");
      if (body.preview === item.isPreview) return send(res, 200, detail(item, viewer));
      if ((item.contentType ?? "TextNote") !== "TextNote")
        return problem(res, 422, "content.preview.not_supported");
      if (body.preview && !item.publishedVersionId)
        return problem(res, 422, "content.preview.not_published");
      item.isPreview = body.preview;
      item.token = token();
      return send(res, 200, detail(item, viewer));
    }

    if (sub === "versions" && !versionId) {
      if (!need(AUTHOR)) return;
      if (item.status === "Archived") return problem(res, 422, "content.item.archived");
      if (body?.version !== item.token)
        return problem(res, 409, "content.version.version_conflict");
      const source = item.versions.find(
        (version) => version.id === body?.sourceVersionId && visible(version, viewer),
      );
      if (!source) return problem(res, 404, "content.version.not_found");
      if (
        item.versions.some((version) => version.state === "Draft" || version.state === "Submitted")
      )
        return problem(res, 409, "content.item.open_version_exists");
      if (source.assets.length > ASSET_MAX_PER_VERSION)
        return problem(res, 422, "content.asset.limit_reached");
      const copy = newVersion(
        item,
        user.id,
        source.translations.map((translation) => ({ ...translation })),
        source.id,
      );
      copy.kind = source.kind ?? null;
      copy.question = copyQuestion(source.question);
      copy.cqQuestion = copyCq(source.cqQuestion);
      if (source.video && VIDEO_USABLE.includes(source.video.status)) copy.video = source.video;
      copy.assets = source.assets.map((asset) => ({
        ...asset,
        id: randomUUID(),
        versionId: copy.id,
        createdBy: user.id,
        createdAt: now,
      }));
      return send(res, 201, detail(item, viewer));
    }

    const version = item.versions.find((candidate) => candidate.id === versionId);
    const required = {
      undefined: AUTHOR,
      submit: AUTHOR,
      retract: AUTHOR,
      archive: AUTHOR,
      "request-revision": REVIEW,
      "approve-and-publish": REVIEW,
      restore: REVIEW,
      withdraw: WITHDRAW,
    }[operation];
    if (!required || !need(required))
      return required ? undefined : problem(res, 404, "stub.not_found");
    if (!version || !visible(version, viewer))
      return problem(res, 404, "content.version.not_found");
    const authorOnly = required === AUTHOR;
    if (authorOnly && version.authorId !== user.id)
      return problem(res, 403, "content.version.author_only");
    if (required === REVIEW && version.authorId === user.id)
      return problem(res, 422, "content.review.self_review_forbidden");
    if (body?.version !== version.token)
      return problem(res, 409, "content.version.version_conflict");
    const refuse = () => problem(res, 422, "content.version.invalid_transition");
    const decide = (kind, text) =>
      version.decisions.push({
        id: randomUUID(),
        kind,
        actorId: user.id,
        text: text ?? null,
        createdAt: now,
      });
    const text = (value) => (typeof value === "string" ? value.trim().normalize("NFC") : "");

    switch (operation) {
      case undefined: {
        if ((item.contentType ?? "TextNote") !== "TextNote")
          return problem(res, 422, "content.item.wrong_content_type");
        if (version.state !== "Draft") return problem(res, 422, "content.version.not_editable");
        const translations = translationsOf(body);
        if (!translations) return invalid(res, "translations");
        if (body?.kind !== undefined && !LESSON_KINDS.includes(body.kind))
          return invalid(res, "kind");
        version.translations = translations;
        if (body?.kind) version.kind = body.kind;
        break;
      }
      case "submit":
        if (version.state !== "Draft") return refuse();
        if (
          !version.translations.some((translation) => translation.languageCode === DEFAULT_LANGUAGE)
        )
          return problem(res, 422, "content.translation.required_language");
        if (
          item.contentType === "McqQuestion" &&
          !version.question?.options.every((option) =>
            option.texts.some((text) => text.languageCode === DEFAULT_LANGUAGE),
          )
        )
          return problem(res, 422, "content.question.incomplete");
        if (
          item.contentType === "CqQuestion" &&
          !version.cqQuestion?.parts.every(
            (part) =>
              part.prompts.some((text) => text.languageCode === DEFAULT_LANGUAGE) &&
              part.modelAnswers.some((text) => text.languageCode === DEFAULT_LANGUAGE),
          )
        )
          return problem(res, 422, "content.cq_question.incomplete");
        if (item.contentType === "Video" && version.video?.status !== "Ready")
          return problem(res, 422, "content.video.not_ready");
        Object.assign(version, {
          state: "Submitted",
          submittedAt: now,
          requiredLanguageCode: DEFAULT_LANGUAGE,
        });
        break;
      case "retract":
        if (version.state !== "Submitted") return refuse();
        Object.assign(version, { state: "Retracted", retractedAt: now });
        break;
      case "archive":
        if (version.state !== "Draft" && version.state !== "Retracted") return refuse();
        Object.assign(version, { state: "Archived", archivedAt: now });
        break;
      case "request-revision":
        if (!text(body?.comment)) return invalid(res, "comment");
        if (version.state !== "Submitted") return refuse();
        decide("RevisionRequested", text(body.comment));
        version.state = "RevisionRequested";
        break;
      case "approve-and-publish": {
        if (version.state !== "Submitted") return refuse();
        if (item.contentType === "Video" && version.video?.status !== "Ready")
          return problem(res, 422, "content.video.not_ready");
        const current = item.versions.find((candidate) => candidate.id === item.publishedVersionId);
        if (current)
          Object.assign(current, { state: "Superseded", supersededAt: now, token: token() });
        decide("Approved");
        Object.assign(version, { state: "Published", publishedAt: now });
        item.publishedVersionId = version.id;
        item.token = token();
        break;
      }
      case "withdraw":
        if (!CATEGORIES.includes(body?.category) || !text(body?.reason))
          return invalid(res, "reason");
        if (version.state !== "Published") return refuse();
        Object.assign(version, {
          state: "Withdrawn",
          withdrawnAt: now,
          withdrawnBy: user.id,
          withdrawalCategory: body.category,
          withdrawalReason: text(body.reason),
        });
        item.publishedVersionId = null;
        item.token = token();
        break;
      case "restore":
        if (!text(body?.reason)) return invalid(res, "reason");
        if (item.publishedVersionId)
          return problem(res, 422, "content.restore.published_version_exists");
        if (version.state !== "Superseded")
          return problem(res, 422, "content.restore.target_not_restorable");
        if (item.contentType === "Video" && version.video?.status !== "Ready")
          return problem(res, 422, "content.video.not_ready");
        decide("Restored", text(body.reason));
        Object.assign(version, { state: "Published", publishedAt: now });
        item.publishedVersionId = version.id;
        item.token = token();
        break;
      default:
        return problem(res, 404, "stub.not_found");
    }
    version.token = token();
    return send(res, 200, detail(item, viewer));
  }

  /** L4: create a question, save a question Draft (author only, Draft only), and the exact-duplicate warning. */
  async function questions(req, res, cookies, { questionPath, content, has, viewer, user, now }) {
    const [, itemId, versionId, duplicates] = questionPath;
    if (duplicates) {
      if (req.method !== "GET") return problem(res, 404, "stub.not_found");
      if (![AUTHOR, REVIEW, WITHDRAW, PREVIEW].some(has))
        return problem(res, 403, "auth.forbidden");
      const item = content.items.get(itemId);
      if (
        !item ||
        item.contentType !== "McqQuestion" ||
        !item.versions.some((version) => visible(version, viewer))
      )
        return problem(res, 404, "content.item.not_found");
      const newest = (candidate) =>
        candidate.versions
          .filter((version) => visible(version, viewer))
          .sort((a, b) => b.number - a.number)[0];
      const keys = new Map(
        newest(item).translations.map((text) => [text.languageCode, duplicateKey(text.body)]),
      );
      const found = [];
      for (const other of content.items.values()) {
        if (
          other.id === item.id ||
          other.contentType !== "McqQuestion" ||
          other.classId !== item.classId
        )
          continue;
        const latest = newest(other);
        for (const text of latest?.translations ?? [])
          if (keys.get(text.languageCode) === duplicateKey(text.body))
            found.push({ itemId: other.id, title: text.title, languageCode: text.languageCode });
      }
      return send(res, 200, found);
    }
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    if (!has(AUTHOR)) return problem(res, 403, "auth.forbidden");
    const translations = translationsOf(body);
    const question = questionOf(body);
    if (!itemId) {
      if (req.method !== "POST") return problem(res, 404, "stub.not_found");
      if (!KINDS.includes(body?.anchorKind) || !body?.anchorId || !translations || !question)
        return invalid(res, "options");
      const item = {
        id: randomUUID(),
        contentType: "McqQuestion",
        anchorKind: body.anchorKind,
        anchorId: body.anchorId,
        classId:
          body.anchorKind === "Class" ? body.anchorId : "00000000-0000-7000-8000-000000001006",
        status: "Active",
        publishedVersionId: null,
        isPreview: false,
        createdAt: now,
        token: token(),
        versions: [],
      };
      newVersion(item, user.id, translations).question = question;
      content.items.set(item.id, item);
      return send(res, 201, detail(item, viewer));
    }
    if (req.method !== "PUT") return problem(res, 404, "stub.not_found");
    const item = content.items.get(itemId);
    if (!item || !item.versions.some((version) => visible(version, viewer)))
      return problem(res, 404, "content.item.not_found");
    const version = item.versions.find(
      (candidate) => candidate.id === versionId && visible(candidate, viewer),
    );
    if (!version) return problem(res, 404, "content.version.not_found");
    if (!translations || !question) return invalid(res, "options");
    if (version.authorId !== user.id) return problem(res, 403, "content.version.author_only");
    if (body?.version !== version.token)
      return problem(res, 409, "content.version.version_conflict");
    if (item.contentType !== "McqQuestion")
      return problem(res, 422, "content.item.wrong_content_type");
    if (version.state !== "Draft") return problem(res, 422, "content.version.not_editable");
    version.translations = translations;
    version.question = question;
    version.token = token();
    return send(res, 200, detail(item, viewer));
  }

  /** L6.2: create a CQ and save a CQ Draft (author only, Draft only); like the question routes, without duplicates. */
  async function cqQuestions(req, res, cookies, { cqPath, content, viewer, has, user, now }) {
    const [, itemId, versionId] = cqPath;
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    if (!has(AUTHOR)) return problem(res, 403, "auth.forbidden");
    const translations = translationsOf(body);
    const cq = cqOf(body);
    if (!itemId) {
      if (req.method !== "POST") return problem(res, 404, "stub.not_found");
      if (!KINDS.includes(body?.anchorKind) || !body?.anchorId || !translations || !cq)
        return invalid(res, "parts");
      const item = {
        id: randomUUID(),
        contentType: "CqQuestion",
        anchorKind: body.anchorKind,
        anchorId: body.anchorId,
        classId:
          body.anchorKind === "Class" ? body.anchorId : "00000000-0000-7000-8000-000000001006",
        status: "Active",
        publishedVersionId: null,
        isPreview: false,
        createdAt: now,
        token: token(),
        versions: [],
      };
      newVersion(item, user.id, translations).cqQuestion = cq;
      content.items.set(item.id, item);
      return send(res, 201, detail(item, viewer));
    }
    if (req.method !== "PUT") return problem(res, 404, "stub.not_found");
    const item = content.items.get(itemId);
    if (!item || !item.versions.some((version) => visible(version, viewer)))
      return problem(res, 404, "content.item.not_found");
    const version = item.versions.find(
      (candidate) => candidate.id === versionId && visible(candidate, viewer),
    );
    if (!version) return problem(res, 404, "content.version.not_found");
    if (!translations || !cq) return invalid(res, "parts");
    if (version.authorId !== user.id) return problem(res, 403, "content.version.author_only");
    if (body?.version !== version.token)
      return problem(res, 409, "content.version.version_conflict");
    if (item.contentType !== "CqQuestion")
      return problem(res, 422, "content.item.wrong_content_type");
    if (version.state !== "Draft") return problem(res, 422, "content.version.not_editable");
    version.translations = translations;
    version.cqQuestion = cq;
    version.token = token();
    return send(res, 200, detail(item, viewer));
  }

  /** L3.1: create and save a video lesson; reserve, refresh, remove and preview its video. */
  async function videos(req, res, cookies, { videoPath, content, viewer, has, user, now }) {
    const [, itemId, versionId, action] = videoPath;
    if (!verifyStateChange(req, res, cookies)) return;
    const body = req.method === "DELETE" ? undefined : await readJson(req);
    const reads = action === "refresh" || action === "preview";
    if (reads ? ![AUTHOR, REVIEW, WITHDRAW, PREVIEW].some(has) : !has(AUTHOR))
      return problem(res, 403, "auth.forbidden");
    if (!itemId) {
      if (req.method !== "POST") return problem(res, 404, "stub.not_found");
      const translations = translationsOf(body);
      if (!KINDS.includes(body?.anchorKind) || !body?.anchorId || !translations)
        return invalid(res, "translations");
      if (body.anchorKind !== "Topic" && body.anchorKind !== "Subtopic")
        return problem(res, 422, "content.video.anchor_not_allowed");
      const item = {
        id: randomUUID(),
        contentType: "Video",
        anchorKind: body.anchorKind,
        anchorId: body.anchorId,
        classId: "00000000-0000-7000-8000-000000001006",
        status: "Active",
        publishedVersionId: null,
        isPreview: false,
        createdAt: now,
        token: token(),
        versions: [],
        sortOrder: nextSortOrder(content, body.anchorKind, body.anchorId),
      };
      newVersion(item, user.id, translations);
      content.items.set(item.id, item);
      return send(res, 201, detail(item, viewer));
    }
    const item = content.items.get(itemId);
    if (!item || !item.versions.some((version) => visible(version, viewer)))
      return problem(res, 404, "content.item.not_found");
    const version = item.versions.find(
      (candidate) => candidate.id === versionId && visible(candidate, viewer),
    );
    if (!version) return problem(res, 404, "content.version.not_found");

    if (reads) {
      if (req.method !== "POST") return problem(res, 404, "stub.not_found");
      const video = version.video;
      if (!video) return problem(res, 404, "content.video.not_found");
      if (action === "refresh") {
        if (video.status === "Processing" && video.uploaded) {
          Object.assign(video, {
            status: "Ready",
            durationSeconds: 600,
            statusChangedAt: now,
            readyAt: now,
          });
        }
        return send(res, 200, videoResponse(video));
      }
      if (video.status !== "Ready") return problem(res, 422, "content.video.not_ready");
      return send(res, 200, {
        provider: "Fake",
        url: `fake://preview/${randomUUID()}`,
        expiresAt: new Date(Date.now() + 10 * 60 * 1000).toISOString(),
      });
    }

    // Writes: the caller's own Draft of a Video item.
    if (version.authorId !== user.id) return problem(res, 403, "content.version.author_only");
    if (action !== "video" && body?.version !== version.token)
      return problem(res, 409, "content.version.version_conflict");
    if (item.contentType !== "Video") return problem(res, 422, "content.item.wrong_content_type");
    if (version.state !== "Draft") return problem(res, 422, "content.version.not_editable");

    if (!action) {
      if (req.method !== "PUT") return problem(res, 404, "stub.not_found");
      const translations = translationsOf(body);
      if (!translations) return invalid(res, "translations");
      version.translations = translations;
      version.token = token();
      return send(res, 200, detail(item, viewer));
    }
    if (action === "video") {
      if (req.method !== "DELETE") return problem(res, 404, "stub.not_found");
      if (!version.video) return problem(res, 404, "content.video.not_found");
      version.video = undefined;
      version.token = token();
      res.writeHead(204, { "Cache-Control": "no-store" });
      return res.end();
    }
    if (req.method !== "POST") return problem(res, 404, "stub.not_found");
    if (!Number.isSafeInteger(body?.sizeBytes) || body.sizeBytes <= 0)
      return invalid(res, "sizeBytes");
    if (body.sizeBytes > VIDEO_MAX_BYTES) return problem(res, 400, "content.video.too_large");
    const uploadToken = createHash("sha256").update(randomUUID()).digest("hex");
    const expiresAt = new Date(Date.now() + 30 * 60 * 1000).toISOString();
    version.video = {
      id: randomUUID(),
      status: "AwaitingUpload",
      failureCode: null,
      maxBytes: VIDEO_MAX_BYTES,
      maxDurationSeconds: VIDEO_MAX_SECONDS,
      sizeBytes: null,
      durationSeconds: null,
      uploadExpiresAt: expiresAt,
      statusChangedAt: now,
      readyAt: null,
      providerId: `fake-${randomUUID()}`,
      uploadToken,
      uploadLength: body.sizeBytes,
      received: 0,
      chunk: undefined,
    };
    version.token = token();
    return send(res, 200, {
      video: videoResponse(version.video),
      uploadUrl: `/api/v1/content/video-uploads/fake/${uploadToken}`,
      uploadExpiresAt: expiresAt,
    });
  }

  /**
   * L3.1, L3.2a: the fake provider's one-time resumable (tus 1.0.0) upload address, like the API's: HEAD answers the
   * offset; PATCH (an authenticated author with the CSRF token) appends a chunk under Cloudflare's chunk rules; the
   * last byte makes the video Processing and spends the address.
   */
  async function fakeVideoUpload(req, res, cookies, { videoUpload, content, has, now }) {
    if (req.method !== "HEAD" && req.method !== "PATCH") return problem(res, 404, "stub.not_found");
    if (req.method === "PATCH" && !verifyStateChange(req, res, cookies)) return;
    if (!has(AUTHOR)) return problem(res, 403, "auth.forbidden");
    const video = [...content.items.values()]
      .flatMap((item) => item.versions)
      .map((version) => version.video)
      .find((candidate) => candidate?.uploadToken === videoUpload[1]);
    const tus = { "Cache-Control": "no-store", "Tus-Resumable": "1.0.0" };
    if (!video || video.status !== "AwaitingUpload") {
      if (req.method === "HEAD") {
        res.writeHead(404, tus);
        return res.end();
      }
      return problem(res, 404, "content.video.not_found");
    }
    if (req.method === "HEAD") {
      res.writeHead(200, {
        ...tus,
        "Upload-Offset": String(video.received),
        "Upload-Length": String(video.uploadLength),
      });
      return res.end();
    }

    const offset = /^[0-9]+$/.test(req.headers["upload-offset"] ?? "")
      ? Number(req.headers["upload-offset"])
      : undefined;
    if (
      req.headers["tus-resumable"] !== "1.0.0" ||
      (req.headers["content-type"] ?? "").toLowerCase() !== "application/offset+octet-stream" ||
      offset === undefined
    )
      return problem(res, 400, "content.video.invalid_upload_chunk");
    if (offset !== video.received) return problem(res, 409, "content.video.upload_offset_mismatch");
    const count = (await readBytes(req)).length;
    const end = offset + count;
    const final = end === video.uploadLength;
    if (
      count === 0 ||
      end > video.uploadLength ||
      (!final &&
        (count < VIDEO_MIN_CHUNK ||
          count % VIDEO_CHUNK_MULTIPLE !== 0 ||
          (video.chunk !== undefined && count !== video.chunk)))
    )
      return problem(res, 400, "content.video.invalid_upload_chunk");
    video.received = end;
    video.chunk ??= final ? undefined : count;
    if (final) {
      Object.assign(video, {
        status: "Processing",
        sizeBytes: end,
        statusChangedAt: now,
        uploadToken: undefined,
        uploaded: true,
      });
    }
    res.writeHead(204, { ...tus, "Upload-Offset": String(end) });
    return res.end();
  }

  /** OB-61: upload (own Draft, 20 at most), download (anyone who may see the version), delete (own Draft). */
  async function assets(
    req,
    res,
    cookies,
    { content, has, viewer, user, itemId, versionId, assetId, now },
  ) {
    if (![AUTHOR, REVIEW, WITHDRAW].some(has)) return problem(res, 403, "auth.forbidden");
    const item = content.items.get(itemId);
    const version = item?.versions.find((candidate) => candidate.id === versionId);
    if (!item || !version || !visible(version, viewer))
      return problem(res, 404, "content.version.not_found");

    if (req.method === "GET") {
      if (!assetId) return problem(res, 404, "stub.not_found");
      const asset = version.assets.find((candidate) => candidate.id === assetId);
      if (!asset) return problem(res, 404, "content.asset.not_found");
      res.writeHead(200, {
        "Cache-Control": "no-store",
        "Content-Type": ASSET_TYPES[asset.fileName.split(".").pop().toLowerCase()].mime,
        "Content-Length": asset.bytes.length,
        "Content-Disposition": `attachment; filename*=UTF-8''${encodeURIComponent(asset.fileName)}`,
        "X-Content-Type-Options": "nosniff",
      });
      return res.end(asset.bytes);
    }

    if (!verifyStateChange(req, res, cookies)) return;
    if (!has(AUTHOR)) return problem(res, 403, "auth.forbidden");
    if (version.authorId !== user.id) return problem(res, 403, "content.version.author_only");
    if (version.state !== "Draft") return problem(res, 422, "content.version.not_editable");

    if (req.method === "DELETE" && assetId) {
      const index = version.assets.findIndex((candidate) => candidate.id === assetId);
      if (index < 0) return problem(res, 404, "content.asset.not_found");
      version.assets.splice(index, 1);
      res.writeHead(204, { "Cache-Control": "no-store" });
      return res.end();
    }
    if (req.method !== "POST" || assetId) return problem(res, 404, "stub.not_found");

    if (version.assets.length >= ASSET_MAX_PER_VERSION)
      return problem(res, 422, "content.asset.limit_reached");
    const part = filePart(req.headers["content-type"], await readBytes(req));
    if (!part || !part.fileName) return problem(res, 400, "content.asset.invalid_upload");
    const type = ASSET_TYPES[part.fileName.split(".").pop().toLowerCase()];
    if (!type || !part.fileName.includes("."))
      return problem(res, 422, "content.asset.unsupported_type");
    if (part.bytes.length === 0) return problem(res, 400, "content.asset.invalid_upload");
    if (part.bytes.length > ASSET_MAX_BYTES) return problem(res, 422, "content.asset.too_large");
    if (!type.signature.every((byte, index) => part.bytes[index] === byte))
      return problem(res, 422, "content.asset.unsupported_type");
    const asset = {
      id: randomUUID(),
      versionId: version.id,
      kind: type.kind,
      fileName: part.fileName.normalize("NFC"),
      sizeBytes: part.bytes.length,
      sha256: createHash("sha256").update(part.bytes).digest("hex"),
      createdBy: user.id,
      createdAt: now,
      bytes: Buffer.from(part.bytes),
    };
    version.assets.push(asset);
    return send(res, 201, publicAsset(asset));
  }

  /**
   * Test setup, like direct SQL: an item with one Published version (authored by nobody in the world), optionally a
   * free preview. `translations`: [{ languageCode, title, body }]. `question` makes it an MCQ question; (L6.3)
   * `cqQuestion` ({ difficulty?, parts: [{ marks, prompts, modelAnswers, markingGuides }] }) a CQ. Returns the item id.
   */
  const nextSortOrder = (content, anchorKind, anchorId) =>
    [...content.items.values()]
      .filter((item) => item.anchorKind === anchorKind && item.anchorId === anchorId)
      .reduce((max, item) => Math.max(max, item.sortOrder ?? 0), 0) + 1;

  const byPosition = (a, b) =>
    (a.sortOrder ?? 0) - (b.sortOrder ?? 0) ||
    a.createdAt.localeCompare(b.createdAt) ||
    a.id.localeCompare(b.id);

  /** L2.1: the order token: a hash of the visible lessons' ids and positions, in order. */
  const orderToken = (list) =>
    createHash("sha256")
      .update(list.map((item) => `${item.id}:${item.sortOrder ?? 0}`).join(","))
      .digest("hex")
      .slice(0, 32);

  /** L2.1: the lessons of an anchor and their order (the real API also locks, scopes and audits). */
  async function lessons(req, res, cookies, { lessonsPath, content, has, viewer }) {
    const [, anchorKind, anchorId, order] = lessonsPath;
    if (!KINDS.includes(anchorKind)) return problem(res, 404, "content.anchor.not_found");
    const visibleLessons = () =>
      [...content.items.values()]
        .filter(
          (item) =>
            item.anchorKind === anchorKind &&
            item.anchorId === decodeURIComponent(anchorId) &&
            item.status === "Active" &&
            (item.contentType ?? "TextNote") === "TextNote" &&
            item.versions.some((version) => visible(version, viewer)),
        )
        .sort(byPosition);
    const answer = () => {
      const list = visibleLessons();
      return {
        anchorKind,
        anchorId: decodeURIComponent(anchorId),
        items: list.map((item) => detail(item, viewer).item),
        version: orderToken(list),
      };
    };
    if (req.method === "GET" && !order) {
      if (![AUTHOR, REVIEW, WITHDRAW, PREVIEW].some(has))
        return problem(res, 403, "auth.forbidden");
      return send(res, 200, answer());
    }
    if (req.method !== "PUT" || !order) return problem(res, 404, "stub.not_found");
    if (!verifyStateChange(req, res, cookies)) return;
    if (!has(AUTHOR)) return problem(res, 403, "auth.forbidden");
    const body = await readJson(req);
    const ids = body?.itemIds;
    if (
      !Array.isArray(ids) ||
      ids.length < 1 ||
      ids.length > 200 ||
      new Set(ids).size !== ids.length ||
      !/^[0-9a-f]{32}$/.test(body?.version ?? "")
    )
      return invalid(res, "itemIds");
    const list = visibleLessons();
    if (orderToken(list) !== body.version) return problem(res, 409, "content.order.conflict");
    const known = new Set(list.map((item) => item.id));
    if (ids.length !== list.length || ids.some((id) => !known.has(id)))
      return problem(res, 422, "content.order.items_mismatch");
    // Only the listed lessons move, among the positions they already hold.
    const slots = list.map((item) => item.sortOrder ?? 0);
    ids.forEach((id, index) => {
      content.items.get(id).sortOrder = slots[index];
    });
    return send(res, 200, answer());
  }

  function seed(
    worldName,
    {
      anchorKind,
      anchorId,
      classId,
      translations,
      isPreview = false,
      question,
      cqQuestion,
      kind,
      files,
      entitled = false,
      video,
    },
  ) {
    const content = state(worldName);
    const now = new Date().toISOString();
    const item = {
      id: randomUUID(),
      anchorKind,
      anchorId,
      classId,
      status: "Active",
      publishedVersionId: null,
      isPreview,
      createdAt: new Date(Date.now() + content.items.size).toISOString(),
      token: token(),
      versions: [],
      sortOrder: nextSortOrder(content, anchorKind, anchorId),
      // TEST-ONLY: stands for an active subscription entitlement of the world's Students (milestone D does not exist).
      entitled,
    };
    if (question) item.contentType = "McqQuestion";
    if (cqQuestion) item.contentType = "CqQuestion";
    // L3.2b-1: a published video lesson; `provider` is TEST-ONLY (which provider's address the playback answers).
    if (video) item.contentType = "Video";
    const version = newVersion(item, "seed", translations);
    if (!question && !cqQuestion) version.kind = kind ?? "Note";
    if (video)
      version.video = {
        id: randomUUID(),
        status: video.status ?? "Ready",
        provider: video.provider ?? "Fake",
      };
    version.assets = (files ?? []).map((file) => ({
      id: randomUUID(),
      versionId: version.id,
      kind: file.kind ?? "Pdf",
      fileName: file.fileName,
      sizeBytes: Buffer.byteLength(file.content ?? "%PDF-1.7 stub"),
      sha256: createHash("sha256")
        .update(file.content ?? "%PDF-1.7 stub")
        .digest("hex"),
      createdBy: "seed",
      createdAt: now,
      bytes: Buffer.from(file.content ?? "%PDF-1.7 stub"),
    }));
    if (cqQuestion)
      version.cqQuestion = {
        difficulty: cqQuestion.difficulty ?? "Medium",
        tags: [],
        parts: cqQuestion.parts.map((part) => ({
          id: randomUUID(),
          marks: part.marks,
          prompts: part.prompts,
          modelAnswers: part.modelAnswers ?? [],
          markingGuides: part.markingGuides ?? [],
        })),
      };
    if (question)
      version.question = {
        difficulty: question.difficulty ?? "Medium",
        tags: question.tags ?? [],
        options: question.options.map((option) => ({
          id: randomUUID(),
          isCorrect: option.isCorrect,
          texts: option.texts,
        })),
        explanations: question.explanations ?? [],
      };
    Object.assign(version, { state: "Published", submittedAt: now, publishedAt: now });
    item.publishedVersionId = version.id;
    content.items.set(item.id, item);
    return item.id;
  }

  return { isPath, handle, seed, itemsOf: (worldName) => state(worldName).items };
}

/**
 * TEST-ONLY: the Student content reads (C.2) — `GET /api/v1/me/content` and `GET /api/v1/me/content/items/{id}` —
 * over the content store above. Like the real API: Student role only; the anchor must be visible to the Student
 * (approved class, published with published ancestors) or the answer is 404; only Active items with a published
 * version are listed, oldest first, titles only; the text needs a preview or an entitlement (the stub has none:
 * subscriptions do not exist yet), else `403 content.subscription_required`; text in the interface language, else
 * the platform default, marked as a fallback.
 * L3.2b-1: published video lessons too, never as a preview (OB-7 (b)); `POST …/video-playback` (Origin and CSRF
 * token) answers a ten-minute address for a Subscribed video lesson whose video is Ready: 404 for anything else that
 * is not a visible published video lesson, 403 content.subscription_required, 422 content.video.playback_not_ready.
 * The limits (429) and an unavailable provider (503) are injected as faults by the tests.
 */
export function createStudentContentStub({
  users,
  sessionFromAccess,
  verifyStateChange,
  approvedClassIdsOf,
  anchorClassOf,
  itemsOf,
  send,
  problem,
}) {
  const LIST = "/api/v1/me/content";
  const ITEM = /^\/api\/v1\/me\/content\/items\/([^/]+)$/;
  const FILE = /^\/api\/v1\/me\/content\/items\/([^/]+)\/files\/([^/]+)$/;
  const PLAYBACK = /^\/api\/v1\/me\/content\/items\/([^/]+)\/video-playback$/;
  const isPath = (pathname) =>
    pathname === LIST || ITEM.test(pathname) || FILE.test(pathname) || PLAYBACK.test(pathname);

  const published = (item) =>
    ["TextNote", "Video"].includes(item.contentType ?? "TextNote") &&
    item.status === "Active" &&
    item.publishedVersionId &&
    item.versions.find((version) => version.id === item.publishedVersionId);

  const choose = (translations, language) =>
    translations.find((translation) => translation.languageCode === language) ??
    translations.find((translation) => translation.languageCode === DEFAULT_LANGUAGE) ??
    [...translations].sort((a, b) => (a.languageCode < b.languageCode ? -1 : 1))[0];

  async function handle(req, res, cookies, url) {
    const session = sessionFromAccess(cookies);
    if (!session) return problem(res, 401, "auth.unauthenticated");
    const user = users.get(session.userId);
    if (user.role !== "Student") return problem(res, 403, "auth.forbidden");
    const playback = PLAYBACK.exec(url.pathname);
    if (playback ? req.method !== "POST" : req.method !== "GET")
      return problem(res, 404, "stub.not_found");
    if (playback && !verifyStateChange(req, res, cookies)) return;
    const approved = approvedClassIdsOf(user);
    const language = String(req.headers["accept-language"] ?? "bn").startsWith("en") ? "en" : "bn";
    const items = [...itemsOf(user.world).values()];
    const contentTypeOf = (item) => item.contentType ?? "TextNote";
    // A video lesson is never a preview (OB-7 (b)).
    const access = (item) =>
      item.entitled
        ? "Subscribed"
        : item.isPreview && contentTypeOf(item) !== "Video"
          ? "Preview"
          : "Locked";
    const readable = (item) => {
      const version = item && published(item);
      return version &&
        approved.includes(item.classId) &&
        anchorClassOf(user.world, item.anchorKind, item.anchorId, approved) === item.classId
        ? version
        : undefined;
    };

    // L3.2b-1: a playback address for a visible, Subscribed video lesson whose published video is Ready.
    if (playback) {
      const item = items.find((candidate) => candidate.id === decodeURIComponent(playback[1]));
      const version = readable(item);
      if (!version || contentTypeOf(item) !== "Video")
        return problem(res, 404, "content.item.not_found");
      if (access(item) !== "Subscribed") return problem(res, 403, "content.subscription_required");
      if (version.video?.status !== "Ready")
        return problem(res, 422, "content.video.playback_not_ready");
      const secret = randomBytes(16).toString("hex");
      res.setHeader("Cache-Control", "no-store");
      return send(res, 200, {
        provider: version.video.provider,
        url:
          version.video.provider === "Fake"
            ? `fake://preview/${secret}`
            : `https://customer-stub.cloudflarestream.com/${secret}/iframe`,
        expiresAt: new Date(Date.now() + 10 * 60 * 1000).toISOString(),
      });
    }

    // L2.1: a file of the published version, for a Student with an entitlement only (a preview never opens files).
    const file = FILE.exec(url.pathname);
    if (file) {
      const item = items.find((candidate) => candidate.id === decodeURIComponent(file[1]));
      const version = readable(item);
      if (!version) return problem(res, 404, "content.item.not_found");
      if (access(item) !== "Subscribed") return problem(res, 403, "content.subscription_required");
      const asset = version.assets.find(
        (candidate) => candidate.id === decodeURIComponent(file[2]),
      );
      if (!asset) return problem(res, 404, "content.asset.not_found");
      res.writeHead(200, {
        "Content-Type": "application/octet-stream",
        "Content-Disposition": `attachment; filename="${asset.fileName}"`,
        "X-Content-Type-Options": "nosniff",
        "Cache-Control": "no-store",
      });
      return res.end(asset.bytes);
    }

    const match = ITEM.exec(url.pathname);
    if (match) {
      const item = items.find((candidate) => candidate.id === decodeURIComponent(match[1]));
      const version = item && published(item);
      if (
        !version ||
        !approved.includes(item.classId) ||
        anchorClassOf(user.world, item.anchorKind, item.anchorId, approved) !== item.classId
      )
        return problem(res, 404, "content.item.not_found");
      if (access(item) === "Locked") return problem(res, 403, "content.subscription_required");
      const text = choose(version.translations, language);
      return send(res, 200, {
        id: item.id,
        contentType: contentTypeOf(item),
        anchorKind: item.anchorKind,
        anchorId: item.anchorId,
        classId: item.classId,
        access: access(item),
        title: text.title,
        body: text.body,
        language: text.languageCode,
        isFallback: text.languageCode !== language,
        publishedAt: version.publishedAt,
        kind: version.kind ?? "Note",
        files:
          access(item) === "Subscribed"
            ? version.assets.map((asset) => ({
                id: asset.id,
                type: asset.kind,
                fileName: asset.fileName,
                sizeBytes: asset.sizeBytes,
              }))
            : [],
      });
    }

    const anchorKind = url.searchParams.get("anchorKind");
    const anchorId = url.searchParams.get("anchorId");
    const page = Number(url.searchParams.get("page") ?? 1);
    const pageSize = Number(url.searchParams.get("pageSize") ?? 20);
    if (
      !KINDS.includes(anchorKind) ||
      !anchorId ||
      !(page >= 1) ||
      !(pageSize >= 1 && pageSize <= 100)
    )
      return send(res, 400, {
        status: 400,
        title: "validation.failed",
        code: "validation.failed",
        errors: { anchorKind: ["The anchorKind is invalid."] },
      });
    if (!anchorClassOf(user.world, anchorKind, anchorId, approved))
      return problem(res, 404, "content.anchor.not_found");
    const all = items
      .filter(
        (item) => item.anchorKind === anchorKind && item.anchorId === anchorId && published(item),
      )
      .sort(
        (a, b) =>
          (a.sortOrder ?? 0) - (b.sortOrder ?? 0) ||
          a.createdAt.localeCompare(b.createdAt) ||
          a.id.localeCompare(b.id),
      );
    return send(res, 200, {
      items: all.slice((page - 1) * pageSize, page * pageSize).map((item) => {
        const text = choose(published(item).translations, language);
        return {
          id: item.id,
          contentType: contentTypeOf(item),
          anchorKind: item.anchorKind,
          anchorId: item.anchorId,
          access: access(item),
          kind: published(item).kind ?? "Note",
          text: {
            title: text.title,
            language: text.languageCode,
            isFallback: text.languageCode !== language,
          },
        };
      }),
      page,
      pageSize,
      totalCount: all.length,
      totalPages: Math.ceil(all.length / pageSize),
    });
  }

  return { isPath, handle };
}
