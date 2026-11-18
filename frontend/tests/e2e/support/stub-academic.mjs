// TEST-ONLY: the academic administration API (L1.2a/L1.2b/L1.2b.1) for the stub API, in memory per
// stub world. It mirrors the real contract the frontend relies on: the routes and response shapes
// (nested `node` detail, `PagedResponse`), `academic.manage` / `academic.publish` (AND for publish
// and unpublish; archiving a Published item also needs it), opaque versions (409 when stale), the
// lifecycle, Rule A (no create/publish/restore below ANY Archived ancestor) and Rule B (no reorder
// under an Archived direct parent), required Bangla translations, soft delete, groups only for
// Classes 9–12, the 100-item limit and the `academic.*` error codes. Not production code.

import { randomUUID } from "node:crypto";

const EDITION = {
  id: "00000000-0000-7000-8000-000000002001",
  code: "NCTB-BN-INITIAL",
  label: "NCTB Bangla Version — Initial Edition",
  board: "NCTB",
  stream: "BanglaVersion",
  primaryLanguageCode: "bn",
  status: "Active",
  isProvisional: true,
  officialTitle: null,
  officialYear: null,
};
const CLASSES = [5, 6, 7, 8, 9, 10, 11, 12].map((grade) => ({
  id: `00000000-0000-7000-8000-00000000${String(1000 + grade).padStart(4, "0")}`,
  grade,
}));
const REQUIRED = ["bn"]; // edition primary language and platform default
const LANGUAGES = ["bn", "en"];
const STATUSES = ["Draft", "Published", "Archived"];
const GROUPS = ["Science", "BusinessStudies", "Humanities"];
const CHILD = { Subject: "Chapter", Chapter: "Topic", Topic: "Subtopic", Subtopic: undefined };
const SEGMENT = {
  subjects: "Subject",
  chapters: "Chapter",
  topics: "Topic",
  subtopics: "Subtopic",
};
const CODE = /^[A-Z0-9][A-Z0-9-]{0,29}$/;
const MAX_CHILDREN = 100;

let counter = 1000;
const nextVersion = () => String(++counter);

export function createAcademicStub({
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
    world.academic ??= { nodes: new Map() };
    return world.academic;
  };

  const invalid = (res, field) =>
    send(res, 400, {
      status: 400,
      title: "validation.failed",
      code: "validation.failed",
      errors: { [field]: [`The ${field} is invalid.`] },
    });

  const notFound = (res, kind) => problem(res, 404, `academic.${kind.toLowerCase()}.not_found`);

  /** Live (non-deleted) node of a kind. */
  const live = (academic, kind, id) => {
    const node = academic.nodes.get(id);
    return node && !node.deleted && node.kind === kind ? node : undefined;
  };

  const children = (academic, node) =>
    [...academic.nodes.values()]
      .filter(
        (child) => !child.deleted && child.parentId === node.id && child.kind === CHILD[node.kind],
      )
      .sort((a, b) => a.displayOrder - b.displayOrder || a.id.localeCompare(b.id));

  const subjectsOf = (academic, classId) =>
    [...academic.nodes.values()]
      .filter((node) => !node.deleted && node.kind === "Subject" && node.classId === classId)
      .sort((a, b) => a.displayOrder - b.displayOrder || a.id.localeCompare(b.id));

  /** The item's ancestors, subject first. */
  const ancestorsOf = (academic, node) => {
    const chain = [];
    let current = node.parentId ? academic.nodes.get(node.parentId) : undefined;
    while (current) {
      chain.unshift(current);
      current = current.parentId ? academic.nodes.get(current.parentId) : undefined;
    }
    return chain;
  };

  const selfOrAncestorArchived = (academic, node) =>
    node.status === "Archived" ||
    ancestorsOf(academic, node).some((ancestor) => ancestor.status === "Archived");

  const display = (node, language) => {
    for (const candidate of [language, "bn"]) {
      if (node.translations[candidate])
        return { name: node.translations[candidate].name, language: candidate };
    }
    const any = Object.keys(node.translations).sort()[0];
    return any
      ? { name: node.translations[any].name, language: any }
      : { name: null, language: null };
  };

  const summary = (academic, node, language) => {
    const shown = display(node, language);
    const languages = Object.keys(node.translations).sort();
    const ancestors = ancestorsOf(academic, node);
    return {
      id: node.id,
      kind: node.kind,
      parentId: node.parentId,
      classId: node.classId,
      editionId: EDITION.id,
      code: node.code,
      groups: node.groups,
      displayOrder: node.displayOrder,
      status: node.status,
      visibility:
        node.status !== "Published"
          ? "NotPublished"
          : ancestors.every((ancestor) => ancestor.status === "Published")
            ? "Visible"
            : "HiddenByAncestor",
      name: shown.name,
      nameLanguage: shown.language,
      isNameFallback: shown.language !== null && shown.language !== language,
      translationLanguages: languages,
      missingLanguages: LANGUAGES.filter((code) => !languages.includes(code)),
      requiredMissing: REQUIRED.filter((code) => !languages.includes(code)),
      childCount: CHILD[node.kind] ? children(academic, node).length : 0,
      version: node.version,
      createdAt: node.createdAt,
      updatedAt: node.updatedAt,
    };
  };

  const detail = (academic, node, language) => ({
    node: summary(academic, node, language),
    translations: Object.entries(node.translations)
      .sort(([a], [b]) => a.localeCompare(b))
      .map(([languageCode, translation]) => ({ languageCode, ...translation })),
    publishedAt: node.publishedAt,
    firstPublishedAt: node.firstPublishedAt,
    ancestors: ancestorsOf(academic, node).map((ancestor) => ({
      kind: ancestor.kind,
      id: ancestor.id,
      name: display(ancestor, language).name,
    })),
  });

  const paged = (items, query, map) => {
    const pageNumber = Number(query.get("page") ?? 1);
    const pageSize = Number(query.get("pageSize") ?? 20);
    const slice = items.slice((pageNumber - 1) * pageSize, pageNumber * pageSize);
    return {
      items: slice.map(map),
      page: pageNumber,
      pageSize,
      totalCount: items.length,
      totalPages: Math.ceil(items.length / pageSize),
    };
  };

  /** Applies the list filters; undefined when a filter value is invalid (400). */
  function filtered(items, query, res) {
    const status = query.get("status");
    const group = query.get("group");
    const missing = query.get("missingLanguage");
    if (status && !STATUSES.includes(status)) return invalid(res, "status");
    if (group && !GROUPS.includes(group)) return invalid(res, "group");
    if (missing && !LANGUAGES.includes(missing)) return invalid(res, "missingLanguage");
    return items.filter(
      (node) =>
        (!status || node.status === status) &&
        (!group || node.groups.includes(group)) &&
        (!missing || !node.translations[missing]),
    );
  }

  /** Checks a new item's translations; returns them, or undefined after answering 400. */
  function validTranslations(res, translations) {
    if (!Array.isArray(translations) || translations.length === 0)
      return invalid(res, "translations");
    const codes = translations.map((translation) => translation?.languageCode);
    if (new Set(codes).size !== codes.length || codes.some((code) => !LANGUAGES.includes(code)))
      return invalid(res, "translations");
    if (
      translations.some(
        (translation) =>
          typeof translation.name !== "string" ||
          !translation.name.trim() ||
          translation.name.trim().length > 200,
      )
    ) {
      return invalid(res, "translations");
    }
    return translations;
  }

  function newNode(
    kind,
    { classId, parentId, code = null, groups = [], displayOrder, translations },
  ) {
    const now = new Date().toISOString();
    return {
      id: randomUUID(),
      kind,
      classId,
      parentId,
      code,
      groups,
      displayOrder,
      status: "Draft",
      deleted: false,
      createdAt: now,
      updatedAt: null,
      publishedAt: null,
      firstPublishedAt: null,
      version: nextVersion(),
      translations: Object.fromEntries(
        translations.map((translation) => [
          translation.languageCode,
          {
            name: translation.name.trim(),
            description: translation.description?.trim() || null,
            version: nextVersion(),
          },
        ]),
      ),
    };
  }

  const touch = (node) => {
    node.version = nextVersion();
    node.updatedAt = new Date().toISOString();
  };

  function reorder(res, siblings, items) {
    if (
      !Array.isArray(items) ||
      items.length === 0 ||
      new Set(items.map((item) => item?.id)).size !== items.length
    ) {
      return invalid(res, "items");
    }
    const byId = new Map(siblings.map((node) => [node.id, node]));
    if (items.length !== siblings.length || items.some((item) => !byId.has(item.id))) {
      return problem(res, 409, "academic.reorder.siblings_mismatch");
    }
    if (items.some((item) => byId.get(item.id).version !== item.version))
      return problem(res, 409, "academic.node.version_conflict");
    items.forEach((item, index) => {
      const node = byId.get(item.id);
      if (node.displayOrder !== index + 1) {
        node.displayOrder = index + 1;
        touch(node);
      }
    });
    return true;
  }

  return async function handleAcademic(req, res, cookies, url) {
    const session = sessionFromAccess(cookies);
    if (!session) return problem(res, 401, "auth.unauthenticated");
    const user = users.get(session.userId);
    const permissions = permissionsOf(user.role, user.world);
    if (!permissions.includes("academic.manage")) return problem(res, 403, "auth.forbidden");
    const canPublish = permissions.includes("academic.publish");
    if (req.method !== "GET" && !verifyStateChange(req, res, cookies)) return;
    const academic = state(user.world);
    const language = String(req.headers["accept-language"] ?? "bn").startsWith("en") ? "en" : "bn";
    const segments = url.pathname
      .replace("/api/v1/academic/", "")
      .split("/")
      .map(decodeURIComponent);
    const query = url.searchParams;
    const body =
      req.method === "GET" || req.method === "DELETE" ? {} : ((await readJson(req)) ?? {});

    // Reference data.
    if (req.method === "GET" && segments[0] === "editions" && segments.length === 1) {
      return send(res, 200, {
        items: [EDITION],
        page: 1,
        pageSize: 100,
        totalCount: 1,
        totalPages: 1,
      });
    }
    if (req.method === "GET" && segments[0] === "classes" && segments.length === 1) {
      const count = (classId, status) =>
        subjectsOf(academic, classId).filter((node) => node.status === status).length;
      return send(res, 200, {
        items: CLASSES.map((schoolClass) => ({
          id: schoolClass.id,
          grade: schoolClass.grade,
          supportsGroups: schoolClass.grade >= 9,
          subjectCounts: {
            draft: count(schoolClass.id, "Draft"),
            published: count(schoolClass.id, "Published"),
            archived: count(schoolClass.id, "Archived"),
          },
        })),
        page: 1,
        pageSize: 100,
        totalCount: CLASSES.length,
        totalPages: 1,
      });
    }

    // A class's subjects.
    if (segments[0] === "classes" && segments[2] === "subjects") {
      const schoolClass = CLASSES.find((candidate) => candidate.id === segments[1]);
      if (!schoolClass) return problem(res, 404, "academic.class.not_found");
      const subjects = subjectsOf(academic, schoolClass.id);
      if (req.method === "GET" && segments.length === 3) {
        const items = filtered(subjects, query, res);
        if (items)
          send(
            res,
            200,
            paged(items, query, (node) => summary(academic, node, language)),
          );
        return;
      }
      if (req.method === "POST" && segments.length === 3) {
        const code = String(body.code ?? "")
          .trim()
          .toUpperCase();
        if (!CODE.test(code)) return invalid(res, "code");
        const groups = body.groups ?? [];
        if (!Array.isArray(groups) || groups.some((group) => !GROUPS.includes(group)))
          return invalid(res, "groups");
        const translations = validTranslations(res, body.translations);
        if (!translations) return;
        if (groups.length > 0 && schoolClass.grade < 9)
          return problem(res, 422, "academic.subject.groups_not_allowed");
        if (subjects.some((node) => node.code === code))
          return problem(res, 409, "academic.subject.code_taken");
        if (subjects.length >= MAX_CHILDREN)
          return problem(res, 422, "academic.node.child_limit_reached");
        const node = newNode("Subject", {
          classId: schoolClass.id,
          parentId: null,
          code,
          groups: [...new Set(groups)],
          displayOrder: Math.max(0, ...subjects.map((subject) => subject.displayOrder)) + 1,
          translations,
        });
        academic.nodes.set(node.id, node);
        return send(res, 201, detail(academic, node, language), {
          Location: `/api/v1/academic/subjects/${node.id}`,
        });
      }
      if (req.method === "PUT" && segments[3] === "order") {
        if (reorder(res, subjects, body.items) === true) {
          send(
            res,
            200,
            paged(
              subjectsOf(academic, schoolClass.id),
              new URLSearchParams("pageSize=100"),
              (node) => summary(academic, node, language),
            ),
          );
        }
        return;
      }
    }

    const kind = SEGMENT[segments[0]];
    if (!kind) return problem(res, 404, "stub.not_found");
    const node = live(academic, kind, segments[1] ?? "");

    // Children of an item: list, create, reorder.
    const childKind = CHILD[kind];
    const childSegment = Object.entries(SEGMENT).find(([, value]) => value === childKind)?.[0];
    if (childKind && segments[2] === childSegment) {
      if (!node) return notFound(res, kind);
      const siblings = children(academic, node);
      if (req.method === "GET" && segments.length === 3) {
        const items = filtered(siblings, query, res);
        if (items)
          send(
            res,
            200,
            paged(items, query, (child) => summary(academic, child, language)),
          );
        return;
      }
      if (req.method === "POST" && segments.length === 3) {
        const translations = validTranslations(res, body.translations);
        if (!translations) return;
        if (selfOrAncestorArchived(academic, node))
          return problem(res, 422, "academic.node.parent_archived");
        if (siblings.length >= MAX_CHILDREN)
          return problem(res, 422, "academic.node.child_limit_reached");
        const child = newNode(childKind, {
          classId: node.classId,
          parentId: node.id,
          displayOrder: Math.max(0, ...siblings.map((sibling) => sibling.displayOrder)) + 1,
          translations,
        });
        academic.nodes.set(child.id, child);
        return send(res, 201, detail(academic, child, language), {
          Location: `/api/v1/academic/${childSegment}/${child.id}`,
        });
      }
      if (req.method === "PUT" && segments[3] === "order") {
        if (node.status === "Archived") return problem(res, 422, "academic.node.parent_archived");
        if (reorder(res, siblings, body.items) === true) {
          send(
            res,
            200,
            paged(children(academic, node), new URLSearchParams("pageSize=100"), (child) =>
              summary(academic, child, language),
            ),
          );
        }
        return;
      }
    }

    if (!node) return notFound(res, kind);
    const parent = node.parentId ? academic.nodes.get(node.parentId) : undefined;

    // One item.
    if (req.method === "GET" && segments.length === 2)
      return send(res, 200, detail(academic, node, language));
    if (req.method === "PUT" && segments.length === 2 && kind === "Subject") {
      const code = String(body.code ?? "")
        .trim()
        .toUpperCase();
      if (!CODE.test(code) || !Array.isArray(body.groups) || typeof body.version !== "string")
        return invalid(res, "code");
      if (node.version !== body.version) return problem(res, 409, "academic.node.version_conflict");
      if (node.status === "Archived") return problem(res, 422, "academic.node.archived_read_only");
      const grade = CLASSES.find((candidate) => candidate.id === node.classId).grade;
      if (body.groups.length > 0 && grade < 9)
        return problem(res, 422, "academic.subject.groups_not_allowed");
      if (
        code !== node.code &&
        subjectsOf(academic, node.classId).some((other) => other.code === code)
      ) {
        return problem(res, 409, "academic.subject.code_taken");
      }
      const groups = [...new Set(body.groups)];
      if (code !== node.code || groups.join() !== node.groups.join()) {
        node.code = code;
        node.groups = groups;
        touch(node);
      }
      return send(res, 200, detail(academic, node, language));
    }

    // Translations.
    if (segments[2] === "translations" && segments[3]) {
      const code = segments[3];
      if (!LANGUAGES.includes(code)) return invalid(res, "languageCode");
      const existing = node.translations[code];
      if (req.method === "PUT") {
        if (typeof body.name !== "string" || !body.name.trim() || body.name.trim().length > 200)
          return invalid(res, "name");
        if (existing ? body.version !== existing.version : body.version != null)
          return problem(res, 409, "academic.node.version_conflict");
        if (node.status === "Archived")
          return problem(res, 422, "academic.node.archived_read_only");
        const description = body.description?.trim() || null;
        if (
          !existing ||
          existing.name !== body.name.trim() ||
          existing.description !== description
        ) {
          node.translations[code] = { name: body.name.trim(), description, version: nextVersion() };
        }
        return send(res, 200, detail(academic, node, language));
      }
      if (req.method === "DELETE") {
        const version = query.get("version");
        if (!version) return invalid(res, "version");
        if (!existing) return problem(res, 404, "academic.translation.not_found");
        if (existing.version !== version)
          return problem(res, 409, "academic.node.version_conflict");
        if (node.status === "Archived")
          return problem(res, 422, "academic.node.archived_read_only");
        if (node.status === "Published" && REQUIRED.includes(code))
          return problem(res, 422, "academic.translation.required_language");
        delete node.translations[code];
        return send(res, 200, detail(academic, node, language));
      }
    }

    // Lifecycle.
    const operation = segments[2];
    if (
      req.method === "POST" &&
      ["publish", "unpublish", "archive", "restore"].includes(operation)
    ) {
      if ((operation === "publish" || operation === "unpublish") && !canPublish)
        return problem(res, 403, "auth.forbidden");
      if (typeof body.version !== "string") return invalid(res, "version");
      if (node.version !== body.version) return problem(res, 409, "academic.node.version_conflict");
      const allowed = {
        publish: node.status === "Draft",
        unpublish: node.status === "Published",
        archive: node.status !== "Archived",
        restore: node.status === "Archived",
      }[operation];
      if (!allowed) return problem(res, 422, "academic.node.invalid_transition");
      if (operation === "archive" && node.status === "Published" && !canPublish)
        return problem(res, 403, "auth.forbidden");
      if (
        (operation === "publish" || operation === "restore") &&
        parent &&
        selfOrAncestorArchived(academic, parent)
      ) {
        return problem(res, 422, "academic.node.parent_archived");
      }
      if (operation === "publish" && REQUIRED.some((code) => !node.translations[code])) {
        return problem(res, 422, "academic.node.translation_required");
      }
      const now = new Date().toISOString();
      node.status = {
        publish: "Published",
        unpublish: "Draft",
        archive: "Archived",
        restore: "Draft",
      }[operation];
      if (operation === "publish") {
        node.publishedAt = now;
        node.firstPublishedAt ??= now;
      }
      touch(node);
      return send(res, 200, detail(academic, node, language));
    }

    // Soft delete.
    if (req.method === "DELETE" && segments.length === 2) {
      const version = query.get("version");
      if (!version) return invalid(res, "version");
      if (node.version !== version) return problem(res, 409, "academic.node.version_conflict");
      if (node.firstPublishedAt) return problem(res, 422, "academic.node.previously_published");
      if (node.status !== "Draft") return problem(res, 422, "academic.node.invalid_transition");
      if (CHILD[kind] && children(academic, node).length > 0)
        return problem(res, 422, "academic.node.has_children");
      node.deleted = true;
      return send(res, 204);
    }

    return problem(res, 404, "stub.not_found");
  };
}
