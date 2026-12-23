import type { BrowserContext, Page } from "@playwright/test";

import { DEFAULT_STUB_API_PORT, resolvePort } from "../../../scripts/ports.mjs";

/**
 * Helpers for the TEST-ONLY stub API (stub-api.mjs): create users and sessions, read its request log.
 * Every test creates its own users, so parallel tests never share state.
 */

export const STUB_API_URL = `http://localhost:${resolvePort("STUB_API_PORT", DEFAULT_STUB_API_PORT)}`;

export type Role = "SuperAdmin" | "AcademicAdmin" | "Marketing" | "Student";
export type AccountStatus = "Active" | "Suspended" | "Blocked" | "Disabled";
export type Language = "bn" | "en";

export type StubUser = {
  id: string;
  email: string;
  password: string;
  fullName: string;
  role: Role;
  preferredLanguage: Language | null;
  /** S2.5c: the stub's FAKE two-factor state (secret and codes are test data, never real). */
  twoFactor: { enabled: boolean; secret: string | null; recoveryCodes: string[] };
  failures: number;
  lockedOut: boolean;
};

export type StubSession = { sessionId: string; accessToken: string; refreshToken: string };

export type LoggedRequest = {
  method: string;
  path: string;
  source: "browser" | "server";
  cookies: string[];
  csrf: boolean;
  /** The query string, e.g. `?pageSize=20` (empty without one). */
  query: string;
};

/** Names in the page's language, so the "no other language left" checks stay meaningful. */
const NAMES: Record<Language, string> = { bn: "পরীক্ষার ব্যবহারকারী", en: "Test User" };

async function call<T>(method: string, path: string, body?: unknown): Promise<T> {
  const response = await fetch(`${STUB_API_URL}/__stub${path}`, {
    method,
    headers: body === undefined ? undefined : { "Content-Type": "application/json" },
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (!response.ok) throw new Error(`stub ${method} ${path}: ${response.status}`);
  return (response.status === 204 ? undefined : await response.json()) as T;
}

export function createUser(options: {
  role: Role;
  preferredLanguage?: Language | null;
  fullName?: string;
  /** `/api`: the access cookie never reaches the Next.js server (a misconfigured deployment). */
  cookiePath?: string;
  /** An invited account: no password until the invitation is accepted. */
  invited?: boolean;
  /** The stub world (role mappings, faults) the user belongs to; by default its own. */
  world?: string;
  /** A SuperAdmin with two-factor authentication enabled (a fake secret and 10 recovery codes). */
  twoFactor?: boolean;
  /** The two-factor challenge's lifetime in seconds (default 300, as the API). */
  challengeSeconds?: number;
  /** S4.4: the stored account state (default Active, no suspension end, email confirmed unless invited). */
  status?: AccountStatus;
  suspendedUntil?: string | null;
  emailConfirmed?: boolean;
}): Promise<StubUser> {
  return call("POST", "/users", {
    fullName: NAMES[options.preferredLanguage ?? "bn"],
    ...options,
  });
}

export const getUser = (id: string) => call<StubUser>("GET", `/users/${id}`);

/** An account token as the API would put it in an email link (`#token=…`). */
export const issueToken = async (
  userId: string,
  purpose: "reset" | "invitation",
  { expired = false }: { expired?: boolean } = {},
) => (await call<{ token: string }>("POST", "/tokens", { userId, purpose, expired })).token;

/** How many password-reset emails forgot-password "sent" to this user. */
export const resetEmailCount = async (userId: string) =>
  (await call<{ count: number }>("GET", `/users/${userId}/reset-emails`)).count;
/** A session as after a sign-in from another browser (its IP address and user agent, as recorded). */
export const createSession = (
  userId: string,
  client: { ipAddress?: string; userAgent?: string } = {},
) => call<StubSession>("POST", "/sessions", { userId, ...client });
export const revokeSession = (sessionId: string) =>
  call<void>("POST", `/sessions/${sessionId}/revoke`);
export const isSessionRevoked = async (sessionId: string) =>
  (await call<{ revoked: boolean }>("GET", `/sessions/${sessionId}`)).revoked;
export const requestsOf = (userId: string) =>
  call<LoggedRequest[]>("GET", `/requests?userId=${userId}`);

// ---- Roles & Permissions worlds (S2.2) ---------------------------------------------------------

export type EditableRole = "AcademicAdmin" | "Marketing";

/** A new, isolated stub world: its role mappings start empty and it has no faults. */
export const newWorld = () => `world-${crypto.randomUUID()}`;

/** Sets a role's stored permissions in a world directly (test setup, like direct SQL). */
export const setRolePermissions = (world: string, role: EditableRole, permissions: string[]) =>
  call<void>("PUT", `/worlds/${encodeURIComponent(world)}/roles/${role}`, { permissions });

/** The stored mappings of a world, per editable role. */
export const rolePermissionsIn = (world: string) =>
  call<Record<EditableRole, string[]>>("GET", `/worlds/${encodeURIComponent(world)}/roles`);

export type StubFault = {
  method: "GET" | "PUT" | "POST" | "DELETE";
  path: string;
  action: "respond" | "drop" | "invalid" | "delay" | "commit-drop";
  status?: number;
  code?: string;
  body?: unknown;
  delayMs?: number;
  /** How many matching requests it applies to (default 1). */
  times?: number;
};

/** An audit event as the API stores it (S2.3 detail fields); test data only. */
export type StubAuditLog = {
  id: string;
  occurredAt: string;
  action: string;
  outcome: string;
  actorUserId?: string | null;
  actorRole?: string | null;
  entityType?: string | null;
  entityId?: string | null;
  ipAddress?: string | null;
  userAgent?: string | null;
  correlationId?: string | null;
  changes?: unknown;
  metadata?: unknown;
};

/** Replaces the audit events of a world (test setup, like direct SQL). */
export const setAuditLogs = (world: string, rows: StubAuditLog[]) =>
  call<void>("PUT", `/worlds/${encodeURIComponent(world)}/audit-logs`, { rows });

/** Injects a fault for the next matching request(s) of the world's signed-in users. */
export const injectFault = (world: string, fault: StubFault) =>
  call<void>("POST", `/worlds/${encodeURIComponent(world)}/faults`, fault);

/** The cookies the API sets on sign-in (host-only, like production). */
export function sessionCookies(
  session: Pick<StubSession, "accessToken" | "refreshToken">,
  { access = true, refresh = true }: { access?: boolean; refresh?: boolean } = {},
) {
  return [
    ...(access
      ? [
          {
            name: "lp_at",
            value: session.accessToken,
            domain: "localhost",
            path: "/",
            httpOnly: true,
            sameSite: "Lax" as const,
          },
        ]
      : []),
    ...(refresh
      ? [
          {
            name: "lp_rt",
            value: session.refreshToken,
            domain: "localhost",
            path: "/api/v1/auth",
            httpOnly: true,
            sameSite: "Strict" as const,
          },
        ]
      : []),
  ];
}

/**
 * Signs a browser context in as a new user of `role`: the stub creates the user and a session, and
 * the session cookies are placed in the context (as after a real sign-in). `language` is the user's
 * preferred language and the context's `lp_locale`.
 */
export async function signInAs(
  context: BrowserContext,
  role: Role,
  { language = "bn", world }: { language?: Language; world?: string } = {},
) {
  const user = await createUser({ role, preferredLanguage: language, world });
  const session = await createSession(user.id);
  await context.addCookies([
    ...sessionCookies(session),
    { name: "lp_locale", value: language, domain: "localhost", path: "/" },
  ]);
  return { user, session };
}

/**
 * Opens `path`; a role panel path (`/student`, `/admin/security`, …) first signs the context in as a
 * user of the panel's role whose language is `locale` (panels are behind the session check).
 */
export async function openPage(page: Page, path: string, locale: Language) {
  // The panel of the path ("/student/security" → "/student").
  const panel = `/${path.split(/[?#]/)[0]!.split("/")[1]}` as keyof typeof ROLE_FOR_PANEL;
  if (panel in ROLE_FOR_PANEL)
    await signInAs(page.context(), ROLE_FOR_PANEL[panel], { language: locale });
  return page.goto(path);
}

/** The panel each role opens, and a role for each panel. */
export const HOME: Record<Role, "/student" | "/admin" | "/marketing"> = {
  Student: "/student",
  AcademicAdmin: "/admin",
  SuperAdmin: "/admin",
  Marketing: "/marketing",
};
export const ROLE_FOR_PANEL = {
  "/student": "Student",
  "/admin": "AcademicAdmin",
  "/marketing": "Marketing",
} as const satisfies Record<string, Role>;

// ---- Class access (S4.4) -----------------------------------------------------------------------

export type StubClassAccess = {
  userId: string;
  role: Role;
  classIds: string[];
  effectiveClassIds: string[];
  student: { declaredClassId: string | null; primaryClassId: string | null } | null;
};

/** Changes a user's stored account state (test setup, like direct SQL). */
export const setUserState = (
  userId: string,
  state: {
    status?: AccountStatus;
    suspendedUntil?: string | null;
    emailConfirmed?: boolean;
    /** S4.4 follow-up L1: the details' sign-in lockout end (display only). */
    lockedOutUntil?: string | null;
  },
) => call<void>("PUT", `/users/${userId}/state`, state);

/**
 * Sets a user's stored class access in a world directly (test setup, like direct SQL): staff
 * `classIds`; a Student's `approved` and `revoked` classes and its `declared` and `primary` class.
 */
export const setClassAccess = (
  world: string,
  userId: string,
  access: {
    classIds?: string[];
    approved?: string[];
    revoked?: string[];
    declared?: string | null;
    primary?: string | null;
  },
) =>
  call<StubClassAccess>(
    "PUT",
    `/worlds/${encodeURIComponent(world)}/class-access/${encodeURIComponent(userId)}`,
    access,
  );

// ---- Student academic browsing (C.1c) --------------------------------------------------------------

/** A node of a seeded academic tree (test setup): published by default, with names per language. */
export type SeedNode = {
  names: { bn?: string; en?: string };
  descriptions?: { bn?: string; en?: string };
  status?: "Draft" | "Published" | "Archived";
  order?: number;
};
export type SeedSubtopic = SeedNode;
export type SeedTopic = SeedNode & { subtopics?: SeedSubtopic[] };
export type SeedChapter = SeedNode & { topics?: SeedTopic[] };
export type SeedSubject = SeedNode & {
  code?: string;
  classId: string;
  groups?: string[];
  chapters?: SeedChapter[];
};
export type SeededTree = {
  subjects: {
    id: string;
    chapters: { id: string; topics: { id: string; subtopics: { id: string }[] }[] }[];
  }[];
};

/** Writes an academic tree into a world (test setup, like direct SQL) and returns the new ids. */
export const seedAcademicTree = (world: string, subjects: SeedSubject[]) =>
  call<SeededTree>("POST", `/worlds/${encodeURIComponent(world)}/academic-tree`, { subjects });

/** A user's stored class access as the stub API answers it. */
export const classAccessIn = (world: string, userId: string) =>
  call<StubClassAccess>(
    "GET",
    `/worlds/${encodeURIComponent(world)}/class-access/${encodeURIComponent(userId)}`,
  );

/** C.2: a published content item (one Published version), optionally a free preview, like direct SQL. */
export const seedContentItem = (
  world: string,
  item: {
    anchorKind: "Class" | "Subject" | "Chapter" | "Topic" | "Subtopic";
    anchorId: string;
    classId: string;
    translations: { languageCode: string; title: string; body: string }[];
    isPreview?: boolean;
    /** L4: makes it a published MCQ question. */
    question?: {
      difficulty?: "Easy" | "Medium" | "Hard";
      tags?: string[];
      options: { isCorrect: boolean; texts: { languageCode: string; text: string }[] }[];
      explanations?: { languageCode: string; text: string }[];
    };
    /** L2.1: the kind of a TextNote (default Note). */
    kind?: string;
    /** L2.1: files of the published version (PDF by default; `content` is the stub's bytes). */
    files?: { fileName: string; kind?: "Pdf" | "Png" | "Jpeg" | "Webp"; content?: string }[];
    /** L2.1, TEST-ONLY: stands for an active subscription entitlement (milestone D does not exist yet). */
    entitled?: boolean;
    /**
     * L3.2b-1: makes it a published video lesson (Topic or Subtopic) with its video (Ready by default). `provider` is
     * TEST-ONLY: whose address the playback answers (the development fake's placeholder by default).
     */
    video?: { status?: "Ready" | "Processing"; provider?: "Fake" | "CloudflareStream" };
    /** L6.3: makes it a published CQ (no author in the world, so anyone may grade it). */
    cqQuestion?: {
      difficulty?: "Easy" | "Medium" | "Hard";
      parts: {
        marks: number;
        prompts: { languageCode: string; text: string }[];
        modelAnswers?: { languageCode: string; text: string }[];
        markingGuides?: { languageCode: string; text: string }[];
      }[];
    };
  },
) => call<{ id: string }>("POST", `/worlds/${encodeURIComponent(world)}/content-items`, item);

/** L5: a published quiz (optionally a free preview), like direct SQL. */
export const seedQuiz = (
  world: string,
  quiz: {
    anchorKind: "Class" | "Subject" | "Chapter" | "Topic" | "Subtopic";
    anchorId: string;
    classId: string;
    translations: { languageCode: string; title: string; description?: string | null }[];
    rules: { difficulty?: "Easy" | "Medium" | "Hard" | null; questionCount: number }[];
    isPreview?: boolean;
    /** Default "Published" (by another administrator); "Draft" waits for review. */
    status?: "Draft" | "Published";
    /** Default: a stand-in administrator, never the signed-in user. */
    createdBy?: string;
  },
) => call<{ id: string }>("POST", `/worlds/${encodeURIComponent(world)}/quizzes`, quiz);

/**
 * L6.1: a timed test of another administrator, like direct SQL. Published by default (its questions reserved and their
 * published versions pinned; optionally a free preview), or a Draft waiting for review. The window defaults to one that
 * opened a minute ago and closes in a day.
 */
export const seedTest = (
  world: string,
  test: {
    anchorKind: "Class" | "Subject" | "Chapter" | "Topic" | "Subtopic";
    anchorId: string;
    classId: string;
    translations: { languageCode: string; title: string; description?: string | null }[];
    questionItemIds: string[];
    durationMinutes?: number;
    /** UTC instants (ISO 8601). */
    opensAt?: string;
    closesAt?: string;
    maxAttempts?: number;
    isPreview?: boolean;
    status?: "Draft" | "Published";
    /** Default: a stand-in administrator, never the signed-in user. */
    createdBy?: string;
    /** Finished attempts of other Students (counted by the admin view). */
    attemptCount?: number;
  },
) => call<{ id: string }>("POST", `/worlds/${encodeURIComponent(world)}/tests`, test);

type ProgressCounts = {
  practice: { available: number; attempted: number; correctCount: number; questionCount: number };
  tests: {
    available: number;
    attempted: number;
    awaitingResults: number;
    mcqCorrectCount: number;
    mcqQuestionCount: number;
    cqMarks: number;
    cqMaxMarks: number;
  };
};

type ProgressText = {
  name: string;
  description?: string | null;
  language: string;
  isFallback: boolean;
};

/**
 * L7a: a Student's progress and attempt history, like direct SQL. The numbers are seeded, not computed (the real
 * aggregation is integration-tested); the stub still applies the approved classes, the filters and the paging.
 */
export const seedProgress = (
  world: string,
  userId: string,
  progress: {
    classes: {
      classId: string;
      totals?: ProgressCounts;
      subjects?: {
        id: string;
        text: ProgressText;
        totals: ProgressCounts;
        chapters: {
          id: string;
          text: ProgressText;
          totals: ProgressCounts;
          topics: { id: string; text: ProgressText; totals: ProgressCounts }[];
        }[];
      }[];
    }[];
    attempts: {
      kind: "Quiz" | "Test";
      attemptId: string;
      activityId: string;
      classId: string;
      title: string;
      language: string;
      isFallback: boolean;
      status: "InProgress" | "Submitted" | "Expired";
      attemptNumber: number | null;
      questionCount: number;
      startedAt: string;
      finishedAt: string | null;
      resultsAvailable: boolean;
      correctCount: number | null;
      mcqQuestionCount: number | null;
      cqMarks: number | null;
      cqMaxMarks: number | null;
    }[];
  },
) =>
  call<void>(
    "POST",
    `/worlds/${encodeURIComponent(world)}/progress/${encodeURIComponent(userId)}`,
    progress,
  );

export type SeededMistake = {
  versionId: string;
  itemId?: string;
  classId: string;
  status: "Open" | "Resolved";
  wrongCount: number;
  firstWrongAt?: string;
  lastWrongAt: string;
  resolvedAt?: string | null;
  stem: string;
  language?: string;
  isFallback?: boolean;
  revision: "Available" | "Locked" | "Updated" | "Unavailable" | null;
  lastWrongKind: "Quiz" | "Test" | "Revision";
  lastWrongAttemptId: string;
  question: {
    selectMultiple: boolean;
    options: { id: string; text: string }[];
    correctOptionIds: string[];
    explanation?: string | null;
  };
};

/**
 * L8a: a Student's mistakes with their revision states, like direct SQL. Seeded, not derived (the real derivation,
 * release gating and revision rules are integration-tested); the stub still applies the approved classes, the filters,
 * the paging, one revision in progress per class and the grading that resolves or counts a mistake.
 */
export const seedMistakes = (world: string, userId: string, mistakes: SeededMistake[]) =>
  call<void>(
    "POST",
    `/worlds/${encodeURIComponent(world)}/mistakes/${encodeURIComponent(userId)}`,
    { mistakes },
  );

/** L6.1: the passage of time — the test's window closes now (attempts in progress end), so results are released. */
export const closeTestWindow = (world: string, testId: string) =>
  call<void>(
    "POST",
    `/worlds/${encodeURIComponent(world)}/tests/${encodeURIComponent(testId)}/close`,
  );

/** L9a: a bookmark or note target with its state now (seeded, like direct SQL; the real rules are integration-tested). */
export type SeededToolTarget = {
  kind: "Lesson" | "Quiz" | "Test";
  id: string;
  classId: string;
  state: "Available" | "Locked" | "Unavailable";
  title: string;
  language?: string;
  isFallback?: boolean;
  subjectId?: string | null;
  lessonKind?: string;
};

/**
 * L9a: a world's bookmark and note targets and, for a Student (`userId`), their bookmarks, notes and upcoming tests
 * (StudentTestResponse objects). `extraBookmarks` counts as bookmarks every Student of the world already holds (to
 * reach the 1,000 limit).
 */
export const seedStudentTools = (
  world: string,
  spec: {
    targets?: SeededToolTarget[];
    bookmarks?: { kind: SeededToolTarget["kind"]; targetId: string; createdAt?: string }[];
    notes?: { itemId: string; body: string; version?: number; updatedAt?: string }[];
    upcoming?: Record<string, unknown>[];
    extraBookmarks?: number;
  },
  userId?: string,
) =>
  call<void>(
    "POST",
    `/worlds/${encodeURIComponent(world)}/student-tools${userId ? `/${encodeURIComponent(userId)}` : ""}`,
    spec,
  );

/** L9a: the Student's note changed in another window (its version steps on). */
export const changeNoteElsewhere = (world: string, userId: string, itemId: string, body: string) =>
  call<void>(
    "POST",
    `/worlds/${encodeURIComponent(world)}/student-tools-note/${encodeURIComponent(userId)}`,
    { itemId, body },
  );

/** L9a: a target's state now (withdrawn or hidden: Unavailable). */
export const setToolTargetState = (
  world: string,
  kind: SeededToolTarget["kind"],
  id: string,
  state: SeededToolTarget["state"],
) =>
  call<void>("POST", `/worlds/${encodeURIComponent(world)}/student-tools-state`, {
    kind,
    id,
    state,
  });
