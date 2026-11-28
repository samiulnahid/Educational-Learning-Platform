// TEST-ONLY: the content governance API (C0) for the stub API, in memory per stub world. It mirrors the
// contract the frontend relies on: the routes and response shapes (`{ item, versions }`, `PagedResponse`),
// the three permissions (reads need any; writes the one named per action), author-only actions, reviewer ≠
// author for every role (SuperAdmin included), the read rules (a Draft only for its author and SuperAdmin;
// Retracted only for reviewers and the author), opaque tokens (409 when stale), the state machine, the
// default-language rule at submit and the `content.*` error codes. Class scope and the anchor
// publishability rule are the real API's (integration-tested); the stub treats every anchor as published.
// Not production code.

import { randomUUID } from "node:crypto";

const PATH =
  /^\/api\/v1\/content\/items(?:\/([^/]+)(?:\/(archive|versions)(?:\/([^/]+)(?:\/([a-z-]+))?)?)?)?$/;
const KINDS = ["Class", "Subject", "Chapter", "Topic", "Subtopic"];
const CATEGORIES = ["FactualError", "Inappropriate", "Copyright", "Other"];
const LANGUAGES = ["bn", "en"];
const DEFAULT_LANGUAGE = "bn";
const AUTHOR = "content.author";
const REVIEW = "content.review";
const WITHDRAW = "content.withdraw";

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

  const isPath = (pathname) => PATH.test(pathname);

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
        contentType: "TextNote",
        anchorKind: item.anchorKind,
        anchorId: item.anchorId,
        classId: item.classId,
        status: item.status,
        publishedVersionId: item.publishedVersionId,
        title: text?.title ?? null,
        titleLanguage: text?.languageCode ?? null,
        createdAt: item.createdAt,
        version: item.token,
      },
      versions: versions.map((version) => ({ ...version, version: version.token })),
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
    const [, itemId, sub, versionId, operation] = PATH.exec(url.pathname);
    const now = new Date().toISOString();

    if (req.method === "GET") {
      if (![AUTHOR, REVIEW, WITHDRAW].some(has)) return problem(res, 403, "auth.forbidden");
      if (!itemId) {
        const anchorKind = url.searchParams.get("anchorKind");
        const anchorId = url.searchParams.get("anchorId");
        if (!KINDS.includes(anchorKind) || !anchorId) return invalid(res, "anchorKind");
        const page = Number(url.searchParams.get("page") ?? 1);
        const pageSize = Number(url.searchParams.get("pageSize") ?? 20);
        const all = [...content.items.values()]
          .filter((item) => item.anchorKind === anchorKind && item.anchorId === anchorId)
          .filter((item) => item.versions.some((version) => visible(version, viewer)))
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
      const item = {
        id: randomUUID(),
        anchorKind: body.anchorKind,
        anchorId: body.anchorId,
        classId:
          body.anchorKind === "Class" ? body.anchorId : "00000000-0000-7000-8000-000000001006",
        status: "Active",
        publishedVersionId: null,
        createdAt: now,
        token: token(),
        versions: [],
      };
      newVersion(item, user.id, translations);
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
      newVersion(
        item,
        user.id,
        source.translations.map((translation) => ({ ...translation })),
        source.id,
      );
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
        if (version.state !== "Draft") return problem(res, 422, "content.version.not_editable");
        const translations = translationsOf(body);
        if (!translations) return invalid(res, "translations");
        version.translations = translations;
        break;
      }
      case "submit":
        if (version.state !== "Draft") return refuse();
        if (
          !version.translations.some((translation) => translation.languageCode === DEFAULT_LANGUAGE)
        )
          return problem(res, 422, "content.translation.required_language");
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

  return { isPath, handle };
}
