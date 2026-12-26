// TEST-ONLY stub of the LearningPlatform API for the signed-in frontend e2e tests (S1.7b).
//
// NEVER a production API. It holds fake users in memory, issues opaque fake tokens and is started only
// by playwright.config.ts (webServer), which builds the frontend against it. It refuses to start
// without LP_STUB_API=test-only, listens on 127.0.0.1 only, and no application code imports it.
//
// It mirrors the contract the frontend relies on (security-zone §5): HttpOnly `lp_at` (Path=/,
// Lax), `lp_rt` (Path=/api/v1/auth, Strict) and `lp_csrf` cookies; Origin checks and caller-bound
// CSRF tokens on state-changing requests; refresh rotation; the generic `auth.invalid_credentials`.
// The /api/v1/system/* endpoints are deliberately absent (the connection is closed), so the e2e
// tests of /dev/health keep covering an unreachable API.
//
// Test control endpoints (/__stub/*) create users, sessions and account tokens (what the API would put
// in an email link) and expose a request log. They reject browser requests (any Origin header), so
// pages under test cannot reach them.
//
// Roles & Permissions (S2.2): the role mappings and injected faults live in per-test "worlds". Every
// user belongs to one world (by default its own), so parallel desktop and mobile tests never see each
// other's mappings or faults. Within a world the stub mirrors the S2.1c contract: SuperAdmin holds
// every permission, AcademicAdmin and Marketing their stored delegable ones, Student none.
//
// Audit log (S2.4): each world also holds audit events, seeded by the tests. The stub mirrors the
// S2.3 contract of GET /api/v1/audit-logs and GET /api/v1/audit-logs/{id}: SuperAdmin only (audit.read
// and the role), newest first (occurredAt DESC, id DESC), exact filters combined with AND, the
// validation rules (400 validation.failed), a filter-bound cursor (400 audit.cursor_invalid) and
// 404 audit.log.not_found. Its cursor is a test fake: base64url JSON, NOT integrity-protected.
//
// SuperAdmin two-factor authentication (S2.5c): the stub mirrors the accepted S2.5b contract. A correct
// SuperAdmin password creates NO session: `202 {step, expiresAt}` and only the HttpOnly `lp_2fa`
// challenge cookie (Path=/api/v1, SameSite=Strict, 5 minutes, absolute). The challenge is single use:
// every step consumes it and either ends the flow (cookie cleared) or issues a replacement with the same
// expiry. TOTP: RFC 6238, SHA-1, 6 digits, 30 s, one step either side, no replay. 10 one-time recovery
// codes. 5 wrong codes lock the account (then login answers the generic `auth.invalid_credentials`).
// Enabling ends every session. The secrets are test fakes in memory and are NEVER real credentials.

import { createServer } from "node:http";
import { createHmac, randomBytes, randomUUID } from "node:crypto";

import { DEFAULT_E2E_PORT, DEFAULT_STUB_API_PORT, resolvePort } from "../../../scripts/ports.mjs";
import { createAcademicStub, createStudentAcademicStub } from "./stub-academic.mjs";
import { createClassAccessStub } from "./stub-class-access.mjs";
import { createContentStub, createStudentContentStub } from "./stub-content.mjs";
import { createQuizStub } from "./stub-quiz.mjs";
import { createTestStub } from "./stub-test.mjs";
import { createProgressStub } from "./stub-progress.mjs";
import { createMistakesStub } from "./stub-mistakes.mjs";
import { createStudentToolsStub } from "./stub-student-tools.mjs";

if (process.env.LP_STUB_API !== "test-only") {
  console.error(
    "stub-api.mjs is a test-only stub: set LP_STUB_API=test-only (playwright.config.ts).",
  );
  process.exit(1);
}

const PORT = resolvePort("STUB_API_PORT", DEFAULT_STUB_API_PORT);
const FRONTEND_ORIGIN =
  process.env.STUB_FRONTEND_ORIGIN ??
  `http://localhost:${resolvePort("E2E_PORT", DEFAULT_E2E_PORT)}`;
const PLATFORM_DEFAULT = "bn";
const ACCESS_SECONDS = 900;
const REFRESH_SECONDS = 14 * 24 * 3600;
const PASSWORD = "Stub-Password-1";

/** @type {Map<string, any>} */ const users = new Map();
/** @type {Map<string, any>} */ const sessions = new Map();
/** @type {Map<string, string>} */ const accessTokens = new Map(); // token → session id
/** @type {Map<string, string>} */ const refreshTokens = new Map(); // token → session id
/** @type {Map<string, {cookie: string, subject: string}>} */ const csrfTokens = new Map();
/** @type {Map<string, {userId: string, purpose: "reset" | "invitation", expiresAt: number, used: boolean}>} */
const accountTokens = new Map();
/** Reset tokens issued by forgot-password, per user (what the API would have emailed). */
/** @type {Map<string, number>} */ const resetEmails = new Map();
/** @type {any[]} */ const log = [];
/** @type {Map<string, {userId: string, purpose: "verify" | "setup", expiresAt: number, used: boolean, pendingSecret: string | null}>} */
const challenges = new Map(); // lp_2fa value → challenge
const CHALLENGE_SECONDS = 300;
const LOCKOUT_FAILURES = 5;

// ---- Roles & Permissions (S2.1c contract, S2.2) -------------------------------------------------
// The fixed role ids and the catalog of the API (Permissions.Catalog, S2.1a): ids, order, groups and
// delegability. Test data mirroring the real catalog; descriptions are not part of the contract.
const ROLES = [
  { id: "00000000-0000-7000-8000-000000000001", name: "SuperAdmin", isEditable: false },
  { id: "00000000-0000-7000-8000-000000000002", name: "AcademicAdmin", isEditable: true },
  { id: "00000000-0000-7000-8000-000000000003", name: "Marketing", isEditable: true },
  { id: "00000000-0000-7000-8000-000000000004", name: "Student", isEditable: false },
];
// The catalog with the per-role delegation policy (OB-59): the roles each permission may be granted to.
const CATALOG = [
  ["users.read", "users", ["AcademicAdmin"]],
  ["users.invite", "users", []],
  ["users.manage-status", "users", ["AcademicAdmin"]],
  ["roles.manage", "roles", []],
  ["sessions.manage", "sessions", []],
  ["audit.read", "audit", []],
  ["marketing.manage", "marketing", ["Marketing"]],
  ["settings.manage", "settings", []],
  ["academic.manage", "academic", ["AcademicAdmin"]],
  ["academic.publish", "academic", ["AcademicAdmin"]],
  ["users.manage-class-access", "users", []], // S4.1b: SuperAdmin only
  ["content.author", "content", ["AcademicAdmin"]], // C0: content permissions to AcademicAdmin only
  ["content.review", "content", ["AcademicAdmin"]],
  ["content.withdraw", "content", ["AcademicAdmin"]],
  ["content.preview", "content", ["AcademicAdmin"]], // C.2: free-preview designation
  ["quiz.manage", "quiz", ["AcademicAdmin"]], // L5: practice quizzes
  ["exam.manage", "exam", ["AcademicAdmin"]], // L6.1: timed tests
  ["exam.grade", "exam", ["AcademicAdmin"]], // L6: manual grading (no endpoint before L6.3)
].map(([code, group, delegableTo], index) => ({
  id: `00000000-0000-7000-8000-000000000${101 + index}`,
  code,
  group,
  isDelegable: delegableTo.length > 0,
  delegableTo,
}));
const DELEGABLE = new Set(CATALOG.filter((entry) => entry.isDelegable).map((entry) => entry.code));

/** Whether the per-role policy lets `roleName` hold `code` (OB-59; the database enforces it in the API). */
const delegableTo = (code, roleName) =>
  CATALOG.some((entry) => entry.code === code && entry.delegableTo.includes(roleName));

/** world -> { mappings: Map(role name -> Set(code)), faults: Fault[] } */
/** @type {Map<string, {mappings: Map<string, Set<string>>, faults: any[]}>} */
const worlds = new Map();

function worldOf(name) {
  let world = worlds.get(name);
  if (!world) {
    world = {
      mappings: new Map([
        ["AcademicAdmin", new Set()],
        ["Marketing", new Set()],
      ]),
      faults: [],
      auditLogs: [],
    };
    worlds.set(name, world);
  }
  return world;
}

/** What a role holds in a world, in catalog order (as `RolePermissions.Resolve`). */
function permissionsOf(roleName, worldName) {
  if (roleName === "SuperAdmin") return CATALOG.map((entry) => entry.code);
  const stored = worldOf(worldName).mappings.get(roleName);
  return stored
    ? CATALOG.filter((e) => e.delegableTo.includes(roleName) && stored.has(e.code)).map(
        (e) => e.code,
      )
    : [];
}

const roleView = (role, worldName) => ({
  ...role,
  permissions: permissionsOf(role.name, worldName),
});

/** The next injected fault of a world that matches this request, consumed when used. */
function takeFault(worldName, method, path) {
  const world = worlds.get(worldName);
  const index = world?.faults.findIndex((f) => f.method === method && f.path === path) ?? -1;
  if (index < 0) return undefined;
  const fault = world.faults[index];
  fault.times -= 1;
  if (fault.times <= 0) world.faults.splice(index, 1);
  return fault;
}

const sleep = (milliseconds) => new Promise((resolve) => setTimeout(resolve, milliseconds));
const PASSWORD_MIN_LENGTH = 10;
const POLICY_MESSAGE = `The password must be at least ${PASSWORD_MIN_LENGTH} characters long.`;

const token = () => randomBytes(24).toString("base64url");
// Shaped like a compact JWS, as the frontend only forwards well-formed access tokens.
const accessToken = () => `stub.${token()}.sig`;

function parseCookies(header = "") {
  const cookies = new Map();
  for (const part of header.split(";")) {
    const index = part.indexOf("=");
    if (index > 0) cookies.set(part.slice(0, index).trim(), part.slice(index + 1).trim());
  }
  return cookies;
}

function cookie(name, value, { path = "/", sameSite = "Lax", maxAge }) {
  return `${name}=${value}; Path=${path}; HttpOnly; SameSite=${sameSite}; Max-Age=${maxAge}`;
}

function send(res, status, body, headers = {}) {
  const payload = body === undefined ? undefined : JSON.stringify(body);
  res.writeHead(status, {
    "Cache-Control": "no-store",
    ...(payload
      ? { "Content-Type": status >= 400 ? "application/problem+json" : "application/json" }
      : {}),
    ...headers,
  });
  res.end(payload);
}

const problem = (res, status, code, headers) =>
  send(res, status, { status, title: code, detail: code, code }, headers);

function readJson(req) {
  return new Promise((resolve) => {
    let data = "";
    req.on("data", (chunk) => (data += chunk));
    req.on("end", () => {
      try {
        resolve(data ? JSON.parse(data) : {});
      } catch {
        resolve(undefined);
      }
    });
  });
}

/** The active session of a valid access cookie, or undefined. */
function sessionFromAccess(cookies) {
  const id = accessTokens.get(cookies.get("lp_at") ?? "");
  const session = id ? sessions.get(id) : undefined;
  return session && !session.revoked && session.accessToken === cookies.get("lp_at")
    ? session
    : undefined;
}

function me(user, session) {
  return {
    id: user.id,
    email: user.email,
    fullName: user.fullName,
    role: user.role,
    permissions: permissionsOf(user.role, user.world),
    preferredLanguage: user.preferredLanguage,
    effectiveLanguage: user.preferredLanguage ?? PLATFORM_DEFAULT,
    session: {
      id: session.id,
      accessTokenExpiresAt: new Date(Date.now() + ACCESS_SECONDS * 1000).toISOString(),
    },
    // S4.3 contract (S4.4, follow-up L2): Students' classes; `null` for every other role.
    studentClassAccess: classAccess.meFields(user),
  };
}

function createUser({
  role = "Student",
  preferredLanguage = null,
  fullName,
  cookiePath = "/",
  invited = false,
  world,
  twoFactor = false,
  challengeSeconds = CHALLENGE_SECONDS,
  status = "Active",
  suspendedUntil = null,
  emailConfirmed,
}) {
  const id = randomUUID();
  const user = {
    id,
    email: `user-${id.slice(0, 8)}@example.test`,
    // An invited account has no password until the invitation is accepted.
    password: invited ? null : PASSWORD,
    invited,
    fullName: fullName ?? `Test ${role}`,
    role,
    preferredLanguage,
    cookiePath,
    // Role mappings and faults are per world; by default every user has its own (isolated) world.
    world: typeof world === "string" && world ? world : `user-${id}`,
    // S2.5c: SuperAdmin two-factor state. `twoFactor: true` creates an enrolled account (test fakes).
    twoFactor:
      twoFactor === true
        ? { enabled: true, secret: newSecret(), recoveryCodes: newRecoveryCodes(), lastStep: -1 }
        : { enabled: false, secret: null, recoveryCodes: [], lastStep: -1 },
    failures: 0,
    lockedOut: false,
    // S4.4: the stored account state (`GET /api/v1/users`); an invited account has no confirmed email.
    status: ["Active", "Suspended", "Blocked", "Disabled"].includes(status) ? status : "Active",
    suspendedUntil: typeof suspendedUntil === "string" ? suspendedUntil : null,
    emailConfirmed: typeof emailConfirmed === "boolean" ? emailConfirmed : !invited,
    deleted: false,
    createdAt: new Date(Date.now() + users.size).toISOString(),
    // A shorter challenge lifetime lets a test see the step expire (default 5 minutes, as the API).
    challengeSeconds: Math.max(
      1,
      Math.min(CHALLENGE_SECONDS, Number(challengeSeconds) || CHALLENGE_SECONDS),
    ),
  };
  users.set(id, user);
  return user;
}

// ---- Two-factor authentication (S2.5b contract, S2.5c) -------------------------------------------
const BASE32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

function base32(bytes) {
  let bits = 0;
  let value = 0;
  let out = "";
  for (const byte of bytes) {
    value = (value << 8) | byte;
    bits += 8;
    while (bits >= 5) {
      out += BASE32[(value >>> (bits - 5)) & 31];
      bits -= 5;
    }
  }
  if (bits > 0) out += BASE32[(value << (5 - bits)) & 31];
  return out;
}

function fromBase32(text) {
  let bits = 0;
  let value = 0;
  const out = [];
  for (const char of text) {
    value = (value << 5) | BASE32.indexOf(char);
    bits += 5;
    if (bits >= 8) {
      out.push((value >>> (bits - 8)) & 255);
      bits -= 8;
    }
  }
  return Buffer.from(out);
}

const newSecret = () => base32(randomBytes(20)); // 160 bits, as the API
const newRecoveryCodes = () =>
  Array.from({ length: 10 }, () => base32(randomBytes(10)).slice(0, 16));
const showRecoveryCode = (code) => code.match(/.{4}/g).join("-");

/** RFC 6238 TOTP (SHA-1, 6 digits) of a time step. */
function totp(secret, step) {
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(step));
  const hmac = createHmac("sha1", fromBase32(secret)).update(counter).digest();
  const offset = hmac[hmac.length - 1] & 15;
  return String((hmac.readUInt32BE(offset) & 0x7fffffff) % 1_000_000).padStart(6, "0");
}

/** The accepted time step of a code (current step ± 1, never one already used), or undefined. */
function matchTotp(secret, code, lastStep) {
  const normalized = String(code).replace(/\s/g, "");
  if (!secret || !/^\d{6}$/.test(normalized)) return undefined;
  const now = Math.floor(Date.now() / 30_000);
  for (const step of [now - 1, now, now + 1]) {
    if (step > lastStep && totp(secret, step) === normalized) return step;
  }
  return undefined;
}

const normalizeRecovery = (code) => String(code).replace(/[\s-]/g, "").toUpperCase();

function challengeCookie(record) {
  return [
    `lp_2fa=${record.value}; Path=/api/v1; HttpOnly; SameSite=Strict; Max-Age=${Math.max(
      1,
      Math.ceil((record.expiresAt - Date.now()) / 1000),
    )}`,
  ];
}

const clearedChallenge = () => ["lp_2fa=; Path=/api/v1; HttpOnly; SameSite=Strict; Max-Age=0"];

/** A new challenge; it supersedes every earlier one of the account (same expiry when rotating). */
function issueChallenge(user, purpose, { expiresAt, pendingSecret = null } = {}) {
  for (const record of challenges.values()) if (record.userId === user.id) record.used = true;
  const value = token();
  const record = {
    value,
    userId: user.id,
    purpose,
    expiresAt: expiresAt ?? Date.now() + user.challengeSeconds * 1000,
    used: false,
    pendingSecret,
  };
  challenges.set(value, record);
  return record;
}

/** The usable challenge of the cookie (unused, unexpired, this purpose, account may continue). */
function peekChallenge(cookies, purpose) {
  const record = challenges.get(cookies.get("lp_2fa") ?? "");
  const user = record && users.get(record.userId);
  const usable =
    record &&
    !record.used &&
    record.purpose === purpose &&
    record.expiresAt - Date.now() >= 1000 &&
    user &&
    !user.lockedOut &&
    user.role === "SuperAdmin" &&
    user.twoFactor.enabled === (purpose === "verify");
  return usable ? record : undefined;
}

const challengeInvalid = (res) =>
  problem(res, 400, "auth.two_factor_challenge_invalid", { "Set-Cookie": clearedChallenge() });

/** A rejected code: counts toward lockout; continues with a replacement challenge unless locked. */
function rejectCode(res, user, record) {
  user.failures += 1;
  if (user.failures >= LOCKOUT_FAILURES) user.lockedOut = true;
  if (user.lockedOut || record.expiresAt - Date.now() < 1000) return challengeInvalid(res);
  const next = issueChallenge(user, record.purpose, {
    expiresAt: record.expiresAt,
    pendingSecret: record.pendingSecret,
  });
  problem(res, 400, "auth.two_factor_invalid", { "Set-Cookie": challengeCookie(next) });
}

const SESSION_MS = REFRESH_SECONDS * 1000;

/** A session as the API stores it: the sign-in's client address and user agent, and its times. */
function createSession(user, { ipAddress = null, userAgent = null } = {}) {
  const now = Date.now();
  const session = {
    id: randomUUID(),
    userId: user.id,
    revoked: false,
    ipAddress,
    userAgent: userAgent ? String(userAgent).slice(0, 512) : null,
    createdAt: now,
    lastSeenAt: now,
    expiresAt: now + SESSION_MS,
  };
  rotate(session);
  sessions.set(session.id, session);
  return session;
}

function clientOf(req) {
  return {
    ipAddress: req.socket.remoteAddress ?? null,
    userAgent: req.headers["user-agent"] ?? null,
  };
}

/** `GET /api/v1/me/sessions` item: never tokens. */
function sessionView(session, currentId) {
  return {
    id: session.id,
    createdAt: new Date(session.createdAt).toISOString(),
    lastSeenAt: new Date(session.lastSeenAt).toISOString(),
    expiresAt: new Date(session.expiresAt).toISOString(),
    ipAddress: session.ipAddress,
    userAgent: session.userAgent,
    isCurrent: session.id === currentId,
  };
}

const activeSessionsOf = (userId) =>
  [...sessions.values()].filter(
    (session) => session.userId === userId && !session.revoked && session.expiresAt > Date.now(),
  );

/** Ends a session and consumes its refresh token, as the API does. */
function revoke(session) {
  session.revoked = true;
  refreshTokens.delete(session.refreshToken);
}

function rotate(session) {
  if (session.accessToken) accessTokens.delete(session.accessToken);
  if (session.refreshToken) refreshTokens.delete(session.refreshToken);
  session.accessToken = accessToken();
  session.refreshToken = token();
  accessTokens.set(session.accessToken, session.id);
  refreshTokens.set(session.refreshToken, session.id);
}

function sessionCookies(session) {
  const user = users.get(session.userId);
  return [
    cookie("lp_at", session.accessToken, { path: user.cookiePath, maxAge: ACCESS_SECONDS }),
    cookie("lp_rt", session.refreshToken, {
      path: "/api/v1/auth",
      sameSite: "Strict",
      maxAge: REFRESH_SECONDS,
    }),
  ];
}

const clearedCookies = () => [
  cookie("lp_at", "", { maxAge: 0 }),
  cookie("lp_rt", "", { path: "/api/v1/auth", sameSite: "Strict", maxAge: 0 }),
];

/** Origin check and caller-bound CSRF token (like the API: anonymous or the current session). */
function verifyStateChange(req, res, cookies) {
  if (req.headers.origin !== FRONTEND_ORIGIN) {
    problem(res, 403, "auth.origin_invalid");
    return false;
  }
  const record = csrfTokens.get(String(req.headers["x-csrf-token"] ?? ""));
  const subject = sessionFromAccess(cookies)?.id ?? "anonymous";
  if (!record || record.cookie !== cookies.get("lp_csrf") || record.subject !== subject) {
    problem(res, 403, "auth.csrf_invalid");
    return false;
  }
  return true;
}

/** The signed-in user holding `roles.manage` (SuperAdmin), or the 401/403 answer of the API. */
function roleManager(res, cookies) {
  const session = sessionFromAccess(cookies);
  if (!session) {
    problem(res, 401, "auth.unauthenticated");
    return undefined;
  }
  const user = users.get(session.userId);
  if (!permissionsOf(user.role, user.world).includes("roles.manage")) {
    problem(res, 403, "auth.forbidden");
    return undefined;
  }
  return user;
}

/**
 * `PUT /api/v1/roles/{id}/permissions` (S2.1c): the complete new set of AcademicAdmin or Marketing.
 * Checks: session, permission, Origin and CSRF, body (400), role (404), target and delegability
 * (422). The answer is the committed set in catalog order; no change is still 200.
 */
async function updateRolePermissions(req, res, cookies, roleId) {
  const user = roleManager(res, cookies);
  if (!user) return;
  if (!verifyStateChange(req, res, cookies)) return;
  const body = await readJson(req);
  const codes = body?.permissions;
  if (
    !Array.isArray(codes) ||
    codes.length > CATALOG.length ||
    codes.some((code) => typeof code !== "string" || !CATALOG.some((e) => e.code === code)) ||
    new Set(codes).size !== codes.length
  ) {
    return problem(res, 400, "validation.failed");
  }
  const role = ROLES.find((candidate) => candidate.id === roleId);
  if (!role) return problem(res, 404, "identity.role.not_found");
  if (role.name === "SuperAdmin") return problem(res, 422, "identity.role.superadmin_protected");
  if (!role.isEditable) return problem(res, 422, "identity.role.not_editable");
  if (codes.some((code) => !DELEGABLE.has(code))) {
    return problem(res, 422, "identity.role.permission_not_delegable");
  }
  if (codes.some((code) => !delegableTo(code, role.name))) {
    return problem(res, 422, "identity.role.permission_not_delegable_to_role");
  }
  worldOf(user.world).mappings.set(role.name, new Set(codes));
  send(res, 200, roleView(role, user.world));
}

/**
 * Applies an injected fault (S2.2). `respond`: that status and body (a problem for 4xx/5xx);
 * `drop`: the connection is closed (a network failure); `invalid`: 200 with a non-JSON body;
 * `delay`: the normal answer after `delayMs`; `commit-drop`: the request is processed, then the
 * connection is closed before the answer (the browser never learns the outcome).
 * Returns true when the request is fully handled.
 */
async function applyFault(fault, req, res, run) {
  if (fault.action === "drop") {
    req.socket.destroy();
    return true;
  }
  if (fault.action === "invalid") {
    res.writeHead(200, { "Content-Type": "text/html", "Cache-Control": "no-store" });
    res.end("<html><body>Not the API</body></html>");
    return true;
  }
  if (fault.action === "respond") {
    const status = fault.status ?? 500;
    if (fault.body !== undefined) send(res, status, fault.body);
    else problem(res, status, fault.code ?? "server.error");
    return true;
  }
  if (fault.action === "delay") {
    await sleep(Math.min(Number(fault.delayMs) || 0, 10_000));
    return false;
  }
  if (fault.action === "commit-drop") {
    const discard = {
      setHeader() {},
      writeHead() {
        return discard;
      },
      end() {
        req.socket.destroy();
      },
    };
    await run(discard);
    return true;
  }
  return false;
}

const FAULT_ACTIONS = ["respond", "drop", "invalid", "delay", "commit-drop"];

// ---- Audit log (S2.3 contract, S2.4) -------------------------------------------------------------
const AUDIT_ACTION = /^[a-z][a-z0-9_]*(\.[a-z0-9_]+)+$/;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const EMPTY_GUID = "00000000-0000-0000-0000-000000000000";
const AUDIT_SUMMARY_FIELDS = [
  "id",
  "occurredAt",
  "action",
  "outcome",
  "actorUserId",
  "actorRole",
  "entityType",
  "entityId",
];
const AUDIT_DETAIL_FIELDS = [
  ...AUDIT_SUMMARY_FIELDS,
  "ipAddress",
  "userAgent",
  "correlationId",
  "changes",
  "metadata",
];
const pick = (row, fields) =>
  Object.fromEntries(fields.map((field) => [field, row[field] ?? null]));

/** The signed-in SuperAdmin (audit.read, and the role checked again as the handlers do), or 401/403. */
function auditReader(res, cookies) {
  const session = sessionFromAccess(cookies);
  if (!session) {
    problem(res, 401, "auth.unauthenticated");
    return undefined;
  }
  const user = users.get(session.userId);
  if (!permissionsOf(user.role, user.world).includes("audit.read") || user.role !== "SuperAdmin") {
    problem(res, 403, "auth.forbidden");
    return undefined;
  }
  return user;
}

/** Query parameters by lower-case name, first value (ASP.NET Core binds case-insensitively). */
function queryOf(url) {
  const query = new Map();
  for (const [key, value] of url.searchParams) {
    if (!query.has(key.toLowerCase())) query.set(key.toLowerCase(), value);
  }
  return query;
}

/** A UTC instant (`Z` or `+00:00`) as milliseconds, or NaN. */
function utcInstant(value) {
  return /(Z|[+-]00:00)$/.test(value) ? Date.parse(value) : Number.NaN;
}

/** The validated filters and page size, or undefined after a 400 validation.failed. */
function auditQuery(res, query) {
  const failed = () => {
    send(res, 400, { status: 400, title: "validation.failed", code: "validation.failed" });
    return undefined;
  };
  const pageSize = query.has("pagesize") ? Number(query.get("pagesize")) : 20;
  if (!Number.isInteger(pageSize) || pageSize < 1 || pageSize > 100) return failed();
  const filters = {
    action: query.get("action"),
    outcome: query.get("outcome"),
    actorUserId: query.get("actoruserid"),
    entityType: query.get("entitytype"),
    entityId: query.get("entityid"),
    from: query.has("from") ? utcInstant(query.get("from")) : undefined,
    to: query.has("to") ? utcInstant(query.get("to")) : undefined,
  };
  if (
    filters.action !== undefined &&
    !(filters.action.length <= 100 && AUDIT_ACTION.test(filters.action))
  )
    return failed();
  if (filters.outcome !== undefined && !["Success", "Failure"].includes(filters.outcome))
    return failed();
  if (
    filters.actorUserId !== undefined &&
    (!GUID.test(filters.actorUserId) || filters.actorUserId === EMPTY_GUID)
  )
    return failed();
  for (const field of ["entityType", "entityId"]) {
    const value = filters[field];
    if (value !== undefined && (value.length === 0 || value.length > 100)) return failed();
  }
  if (filters.entityId !== undefined && filters.entityType === undefined) return failed();
  if (Number.isNaN(filters.from) || Number.isNaN(filters.to)) return failed();
  if (filters.from !== undefined && filters.to !== undefined && filters.from > filters.to)
    return failed();
  const cursor = query.get("cursor");
  if (cursor !== undefined && (cursor.length === 0 || cursor.length > 2048)) return failed();
  return { filters, pageSize, cursor };
}

const fingerprintOf = (filters) =>
  JSON.stringify([
    filters.action,
    filters.outcome,
    filters.actorUserId?.toLowerCase(),
    filters.entityType,
    filters.entityId,
    filters.from,
    filters.to,
  ]);

function readCursor(cursor, fingerprint) {
  try {
    const data = JSON.parse(Buffer.from(cursor, "base64url").toString("utf8"));
    if (data?.stub !== 1 || data.f !== fingerprint || typeof data.t !== "number") return undefined;
    if (typeof data.i !== "string" || Date.now() - data.s > 24 * 3600 * 1000) return undefined;
    return data;
  } catch {
    return undefined;
  }
}

/** `GET /api/v1/audit-logs` (S2.3): newest first, keyset after the cursor, summary fields only. */
function listAuditLogs(req, res, cookies, url) {
  const user = auditReader(res, cookies);
  if (!user) return;
  const parsed = auditQuery(res, queryOf(url));
  if (!parsed) return;
  const { filters, pageSize, cursor } = parsed;
  const fingerprint = fingerprintOf(filters);
  let after;
  if (cursor !== undefined) {
    after = readCursor(cursor, fingerprint);
    if (!after) return problem(res, 400, "audit.cursor_invalid");
  }
  const rows = worldOf(user.world)
    .auditLogs.map((row) => ({
      ...row,
      time: Date.parse(row.occurredAt),
      key: row.id.toLowerCase(),
    }))
    .filter(
      (row) =>
        (filters.action === undefined || row.action === filters.action) &&
        (filters.outcome === undefined || row.outcome === filters.outcome) &&
        (filters.actorUserId === undefined ||
          row.actorUserId?.toLowerCase() === filters.actorUserId.toLowerCase()) &&
        (filters.entityType === undefined || row.entityType === filters.entityType) &&
        (filters.entityId === undefined || row.entityId === filters.entityId) &&
        (filters.from === undefined || row.time >= filters.from) &&
        (filters.to === undefined || row.time <= filters.to) &&
        (!after || row.time < after.t || (row.time === after.t && row.key < after.i)),
    )
    .sort((a, b) => b.time - a.time || (a.key < b.key ? 1 : a.key > b.key ? -1 : 0));
  const items = rows.slice(0, pageSize);
  const last = items[items.length - 1];
  const nextCursor =
    rows.length > pageSize
      ? Buffer.from(
          JSON.stringify({ stub: 1, t: last.time, i: last.key, f: fingerprint, s: Date.now() }),
        ).toString("base64url")
      : null;
  send(res, 200, {
    items: items.map((row) => pick(row, AUDIT_SUMMARY_FIELDS)),
    nextCursor,
    pageSize,
  });
}

/** `GET /api/v1/audit-logs/{id}` (S2.3): every field, or 404 audit.log.not_found. */
function getAuditLog(req, res, cookies, id) {
  const user = auditReader(res, cookies);
  if (!user) return;
  const row = worldOf(user.world).auditLogs.find(
    (candidate) => candidate.id.toLowerCase() === id.toLowerCase(),
  );
  if (!row) return problem(res, 404, "audit.log.not_found");
  send(res, 200, pick(row, AUDIT_DETAIL_FIELDS));
}

const routes = {
  "GET /api/v1/localization": (req, res) =>
    send(res, 200, {
      defaultLanguage: PLATFORM_DEFAULT,
      languages: [
        { code: "bn", englishName: "Bangla", nativeName: "বাংলা" },
        { code: "en", englishName: "English", nativeName: "English" },
      ],
    }),

  "GET /api/v1/auth/csrf": (req, res, cookies) => {
    const csrfCookie = cookies.get("lp_csrf") ?? token();
    const value = token();
    csrfTokens.set(value, {
      cookie: csrfCookie,
      subject: sessionFromAccess(cookies)?.id ?? "anonymous",
    });
    send(
      res,
      200,
      { token: value },
      {
        "Set-Cookie": cookie("lp_csrf", csrfCookie, { sameSite: "Strict", maxAge: 3600 }),
      },
    );
  },

  "POST /api/v1/auth/login": async (req, res, cookies) => {
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    if (!body?.email || !body?.password) return problem(res, 400, "validation.failed");
    const email = String(body.email).trim().toLowerCase();
    const user = [...users.values()].find((u) => u.email === email);
    // Every failure is the same generic answer, as in the API.
    if (
      !user ||
      user.invited ||
      !user.password ||
      user.lockedOut ||
      user.password !== body.password
    )
      return problem(res, 401, "auth.invalid_credentials");
    if (user.role === "SuperAdmin") {
      // S2.5: no session yet, only the challenge of the next step.
      const record = issueChallenge(user, user.twoFactor.enabled ? "verify" : "setup");
      return send(
        res,
        202,
        { step: record.purpose, expiresAt: new Date(record.expiresAt).toISOString() },
        { "Set-Cookie": challengeCookie(record) },
      );
    }
    const session = createSession(user, clientOf(req));
    send(res, 200, me(user, session), { "Set-Cookie": sessionCookies(session) });
  },

  "POST /api/v1/auth/2fa/verify": async (req, res, cookies) => {
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    const code = typeof body?.code === "string" && body.code.trim() ? body.code : null;
    const recovery =
      typeof body?.recoveryCode === "string" && body.recoveryCode.trim() ? body.recoveryCode : null;
    if (
      (code === null) === (recovery === null) ||
      (code && code.length > 16) ||
      (recovery && recovery.length > 40)
    ) {
      return problem(res, 400, "validation.failed");
    }
    const record = peekChallenge(cookies, "verify");
    if (!record) return challengeInvalid(res);
    record.used = true;
    const user = users.get(record.userId);
    const factor = user.twoFactor;
    if (code) {
      const step = matchTotp(factor.secret, code, factor.lastStep);
      if (step === undefined) return rejectCode(res, user, record);
      factor.lastStep = step;
    } else {
      const index = factor.recoveryCodes.indexOf(normalizeRecovery(recovery));
      if (index < 0) return rejectCode(res, user, record);
      factor.recoveryCodes.splice(index, 1); // one time
      for (const session of activeSessionsOf(user.id)) revoke(session); // S2.5-7
    }
    user.failures = 0;
    const session = createSession(user, clientOf(req));
    send(res, 200, me(user, session), {
      "Set-Cookie": [...sessionCookies(session), ...clearedChallenge()],
    });
  },

  "POST /api/v1/me/2fa/setup": (req, res, cookies) => {
    if (!verifyStateChange(req, res, cookies)) return;
    const record = peekChallenge(cookies, "setup");
    if (!record) return challengeInvalid(res);
    record.used = true;
    const user = users.get(record.userId);
    const secret = newSecret(); // replaces an earlier one of this flow
    const next = issueChallenge(user, "setup", {
      expiresAt: record.expiresAt,
      pendingSecret: secret,
    });
    send(
      res,
      200,
      {
        secret,
        otpAuthUri: `otpauth://totp/LearningPlatform:${encodeURIComponent(user.email)}?secret=${secret}&issuer=LearningPlatform&algorithm=SHA1&digits=6&period=30`,
        expiresAt: new Date(next.expiresAt).toISOString(),
      },
      { "Set-Cookie": challengeCookie(next) },
    );
  },

  "POST /api/v1/me/2fa/enable": async (req, res, cookies) => {
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    if (typeof body?.code !== "string" || !body.code.trim() || body.code.length > 16) {
      return problem(res, 400, "validation.failed");
    }
    const record = peekChallenge(cookies, "setup");
    if (!record) return challengeInvalid(res);
    record.used = true;
    const user = users.get(record.userId);
    const step = matchTotp(record.pendingSecret, body.code, -1);
    if (step === undefined) return rejectCode(res, user, record);
    user.twoFactor = {
      enabled: true,
      secret: record.pendingSecret,
      recoveryCodes: newRecoveryCodes(),
      lastStep: step,
    };
    user.failures = 0;
    for (const session of activeSessionsOf(user.id)) revoke(session); // S2.5-9
    send(
      res,
      200,
      { recoveryCodes: user.twoFactor.recoveryCodes.map(showRecoveryCode) },
      { "Set-Cookie": clearedChallenge() },
    );
  },

  "POST /api/v1/me/2fa/recovery-codes": async (req, res, cookies) => {
    const current = sessionFromAccess(cookies);
    if (!current) return problem(res, 401, "auth.unauthenticated");
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    if (
      typeof body?.password !== "string" ||
      !body.password ||
      body.password.length > 512 ||
      typeof body?.code !== "string" ||
      !body.code.trim() ||
      body.code.length > 16
    ) {
      return problem(res, 400, "validation.failed");
    }
    const user = users.get(current.userId);
    if (user.role !== "SuperAdmin") return problem(res, 403, "auth.forbidden");
    if (!user.twoFactor.enabled) return problem(res, 401, "auth.session_invalid");
    const fail = (code) => {
      user.failures += 1;
      if (user.failures >= LOCKOUT_FAILURES) user.lockedOut = true;
      problem(res, 400, code);
    };
    if (user.lockedOut) return problem(res, 400, "auth.password_incorrect");
    if (body.password !== user.password) return fail("auth.password_incorrect");
    const step = matchTotp(user.twoFactor.secret, body.code, user.twoFactor.lastStep);
    if (step === undefined) return fail("auth.two_factor_invalid");
    user.twoFactor.lastStep = step;
    user.failures = 0;
    user.twoFactor.recoveryCodes = newRecoveryCodes(); // every earlier code stops working
    send(res, 200, { recoveryCodes: user.twoFactor.recoveryCodes.map(showRecoveryCode) });
  },

  "POST /api/v1/auth/refresh": (req, res, cookies) => {
    if (!verifyStateChange(req, res, cookies)) return;
    const id = refreshTokens.get(cookies.get("lp_rt") ?? "");
    const session = id ? sessions.get(id) : undefined;
    if (!session || session.revoked) {
      return problem(res, 401, "auth.session_invalid", { "Set-Cookie": clearedCookies() });
    }
    rotate(session);
    session.lastSeenAt = Date.now();
    session.expiresAt = session.lastSeenAt + SESSION_MS;
    send(res, 204, undefined, { "Set-Cookie": sessionCookies(session) });
  },

  "POST /api/v1/auth/logout": (req, res, cookies) => {
    if (!verifyStateChange(req, res, cookies)) return;
    const fromRefresh = refreshTokens.get(cookies.get("lp_rt") ?? "");
    for (const session of [sessionFromAccess(cookies), fromRefresh && sessions.get(fromRefresh)]) {
      if (session) session.revoked = true;
    }
    send(res, 204, undefined, { "Set-Cookie": clearedCookies() });
  },

  // Always 202, whether or not the address belongs to an account (as in the API).
  "POST /api/v1/auth/forgot-password": async (req, res, cookies) => {
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    if (!body?.email) return problem(res, 400, "validation.failed");
    const email = String(body.email).trim().toLowerCase();
    const user = [...users.values()].find((u) => u.email === email);
    if (user && !user.invited && user.password) {
      issueToken(user.id, "reset"); // supersedes earlier reset links
      resetEmails.set(user.id, (resetEmails.get(user.id) ?? 0) + 1);
    }
    send(res, 202);
  },

  "POST /api/v1/auth/reset-password": async (req, res, cookies) => {
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    const record = usableToken(body?.token, "reset");
    if (!record) return problem(res, 400, "auth.token_invalid");
    const policy = passwordPolicy(res, body.newPassword, "newPassword");
    if (!policy) return; // the token stays usable, as in the API
    const user = users.get(record.userId);
    user.password = body.newPassword;
    record.used = true;
    for (const session of sessions.values()) {
      if (session.userId === user.id) session.revoked = true;
    }
    send(res, 204, undefined, { "Set-Cookie": clearedCookies() });
  },

  // No session is created: the user signs in afterwards (as in the API).
  "POST /api/v1/auth/accept-invitation": async (req, res, cookies) => {
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    const record = usableToken(body?.token, "invitation");
    const user = record ? users.get(record.userId) : undefined;
    if (!record || !user?.invited) return problem(res, 400, "auth.token_invalid");
    if (!passwordPolicy(res, body.password, "password")) return;
    user.password = body.password;
    user.invited = false;
    user.emailConfirmed = true;
    record.used = true;
    send(res, 204);
  },

  // Active sessions only, most recently seen first (S1.6a).
  "GET /api/v1/me/sessions": (req, res, cookies) => {
    const current = sessionFromAccess(cookies);
    if (!current) return problem(res, 401, "auth.unauthenticated");
    const list = activeSessionsOf(current.userId)
      .sort((a, b) => b.lastSeenAt - a.lastSeenAt)
      .map((session) => sessionView(session, current.id));
    send(res, 200, list);
  },

  // Every other active session of the caller; the current one stays (S1.6a).
  "POST /api/v1/me/sessions/revoke-others": (req, res, cookies) => {
    const current = sessionFromAccess(cookies);
    if (!current) return problem(res, 401, "auth.unauthenticated");
    if (!verifyStateChange(req, res, cookies)) return;
    const others = activeSessionsOf(current.userId).filter((session) => session.id !== current.id);
    for (const session of others) revoke(session);
    send(res, 200, { revokedSessions: others.length });
  },

  // S1.6c: verify the current password, apply the policy, end EVERY session, issue a replacement.
  "PUT /api/v1/me/password": async (req, res, cookies) => {
    const current = sessionFromAccess(cookies);
    if (!current) return problem(res, 401, "auth.unauthenticated");
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    if (typeof body?.currentPassword !== "string" || !body.currentPassword) {
      return problem(res, 400, "validation.failed");
    }
    const user = users.get(current.userId);
    if (body.currentPassword !== user.password) return problem(res, 400, "auth.password_incorrect");
    if (!passwordPolicy(res, body.newPassword, "newPassword")) return;
    user.password = body.newPassword;
    for (const session of activeSessionsOf(user.id)) revoke(session);
    const replacement = createSession(user, clientOf(req));
    send(res, 204, undefined, { "Set-Cookie": sessionCookies(replacement) });
  },

  "GET /api/v1/me": (req, res, cookies) => {
    const session = sessionFromAccess(cookies);
    if (!session) return problem(res, 401, "auth.unauthenticated");
    send(res, 200, me(users.get(session.userId), session));
  },

  "GET /api/v1/roles": (req, res, cookies) => {
    const user = roleManager(res, cookies);
    if (user)
      send(
        res,
        200,
        ROLES.map((role) => roleView(role, user.world)),
      );
  },

  "GET /api/v1/permissions": (req, res, cookies) => {
    if (roleManager(res, cookies)) send(res, 200, CATALOG);
  },

  "PUT /api/v1/me/language": async (req, res, cookies) => {
    const session = sessionFromAccess(cookies);
    if (!session) return problem(res, 401, "auth.unauthenticated"); // authorization before CSRF
    if (!verifyStateChange(req, res, cookies)) return;
    const body = await readJson(req);
    if (!body || ![null, "bn", "en"].includes(body.language ?? null)) {
      return problem(res, 400, "validation.failed");
    }
    const user = users.get(session.userId);
    user.preferredLanguage = body.language ?? null;
    send(res, 200, {
      preferredLanguage: user.preferredLanguage,
      effectiveLanguage: user.preferredLanguage ?? PLATFORM_DEFAULT,
    });
  },
};

function issueToken(userId, purpose, { expired = false } = {}) {
  for (const record of accountTokens.values()) {
    if (record.userId === userId && record.purpose === purpose) record.used = true; // superseded
  }
  const value = token(); // base64url, like the API's account tokens
  accountTokens.set(value, {
    userId,
    purpose,
    expiresAt: Date.now() + (expired ? -1000 : 3_600_000),
    used: false,
  });
  return value;
}

/** Unknown, other purpose, used, superseded or expired: all the same `auth.token_invalid`. */
function usableToken(value, purpose) {
  const record = typeof value === "string" ? accountTokens.get(value) : undefined;
  return record && record.purpose === purpose && !record.used && record.expiresAt > Date.now()
    ? record
    : undefined;
}

function passwordPolicy(res, password, field) {
  if (typeof password !== "string" || password.length === 0 || password.length > 512) {
    problem(res, 400, "validation.failed");
    return false;
  }
  if (password.length < PASSWORD_MIN_LENGTH) {
    send(res, 400, {
      status: 400,
      title: "validation.failed",
      code: "validation.failed",
      errors: { [field]: [POLICY_MESSAGE] },
    });
    return false;
  }
  return true;
}

/** A user for the tests (control API only): the fake 2FA secret and codes in display form. */
function userView(user) {
  return {
    ...user,
    twoFactor: {
      ...user.twoFactor,
      recoveryCodes: user.twoFactor.recoveryCodes.map(showRecoveryCode),
    },
  };
}

/** Test control API: Node-to-Node only. */
async function control(req, res, url) {
  if (req.headers.origin) return problem(res, 403, "stub.browser_forbidden");
  const [, , resource, id, action] = url.pathname.split("/");
  if (req.method === "GET" && resource === "health") return send(res, 200, { status: "ok" });
  if (req.method === "POST" && resource === "users" && !id) {
    const user = createUser((await readJson(req)) ?? {});
    return send(res, 201, userView(user));
  }
  if (req.method === "GET" && resource === "users" && id && !action) {
    const user = users.get(id);
    return user ? send(res, 200, userView(user)) : problem(res, 404, "stub.not_found");
  }
  if (req.method === "POST" && resource === "sessions" && !id) {
    const body = (await readJson(req)) ?? {};
    const user = users.get(body.userId);
    if (!user) return problem(res, 404, "stub.not_found");
    const session = createSession(user, {
      ipAddress: body.ipAddress ?? "198.51.100.7",
      userAgent: body.userAgent ?? "StubBrowser/1.0 (Test OS)",
    });
    return send(res, 201, {
      sessionId: session.id,
      accessToken: session.accessToken,
      refreshToken: session.refreshToken,
    });
  }
  if (req.method === "GET" && resource === "sessions" && id) {
    const session = sessions.get(id);
    return session
      ? send(res, 200, { revoked: session.revoked })
      : problem(res, 404, "stub.not_found");
  }
  if (req.method === "POST" && resource === "sessions" && id && action === "revoke") {
    const session = sessions.get(id);
    if (session) session.revoked = true;
    return send(res, 204);
  }
  if (req.method === "POST" && resource === "tokens") {
    const body = (await readJson(req)) ?? {};
    if (!users.has(body.userId) || !["reset", "invitation"].includes(body.purpose)) {
      return problem(res, 400, "stub.invalid");
    }
    return send(res, 201, {
      token: issueToken(body.userId, body.purpose, { expired: body.expired === true }),
    });
  }
  if (req.method === "PUT" && resource === "users" && id && action === "state") {
    const user = users.get(id);
    if (!user) return problem(res, 404, "stub.not_found");
    const body = (await readJson(req)) ?? {};
    if (body.status !== undefined) {
      if (!["Active", "Suspended", "Blocked", "Disabled"].includes(body.status)) {
        return problem(res, 400, "stub.invalid");
      }
      user.status = body.status;
    }
    if (body.suspendedUntil !== undefined) user.suspendedUntil = body.suspendedUntil;
    if (typeof body.emailConfirmed === "boolean") user.emailConfirmed = body.emailConfirmed;
    if (typeof body.deleted === "boolean") user.deleted = body.deleted;
    // S4.4 follow-up L1: the details' `lockedOutUntil` (display only; the stub's sign-in lockout is separate).
    if (body.lockedOutUntil !== undefined) user.lockedOutUntil = body.lockedOutUntil;
    return send(res, 204);
  }
  if (req.method === "GET" && resource === "users" && id && action === "reset-emails") {
    return send(res, 200, { count: resetEmails.get(id) ?? 0 });
  }
  if (resource === "worlds" && id) {
    const segments = url.pathname.split("/");
    const [what, roleName] = [segments[4], segments[5]];
    const world = worldOf(decodeURIComponent(id));
    if (req.method === "GET" && what === "roles" && !roleName) {
      return send(
        res,
        200,
        Object.fromEntries([...world.mappings].map(([name, codes]) => [name, [...codes]])),
      );
    }
    if (req.method === "PUT" && what === "roles" && world.mappings.has(roleName)) {
      const codes = (await readJson(req))?.permissions;
      // Test data must be storable in the real database too: only codes the policy allows for the role.
      if (!Array.isArray(codes) || codes.some((code) => !delegableTo(code, roleName))) {
        return problem(res, 400, "stub.invalid");
      }
      world.mappings.set(roleName, new Set(codes));
      return send(res, 204);
    }
    if (req.method === "PUT" && what === "audit-logs" && !roleName) {
      const rows = (await readJson(req))?.rows;
      if (!Array.isArray(rows) || rows.some((row) => typeof row?.id !== "string")) {
        return problem(res, 400, "stub.invalid");
      }
      world.auditLogs = rows;
      return send(res, 204);
    }
    if (what === "class-access" && roleName) {
      const userId = decodeURIComponent(roleName);
      const view =
        req.method === "PUT"
          ? classAccess.setAccess(decodeURIComponent(id), userId, (await readJson(req)) ?? {})
          : req.method === "GET"
            ? classAccess.getAccess(decodeURIComponent(id), userId)
            : undefined;
      return view ? send(res, 200, view) : problem(res, 404, "stub.not_found");
    }
    if (req.method === "POST" && what === "academic-tree" && !roleName) {
      const tree = (await readJson(req)) ?? {};
      if (!Array.isArray(tree.subjects)) return problem(res, 400, "stub.invalid");
      return send(res, 200, studentAcademic.seed(decodeURIComponent(id), tree));
    }
    if (req.method === "POST" && what === "content-items" && !roleName) {
      // C.2: a published content item (optionally a free preview), like direct SQL.
      const spec = (await readJson(req)) ?? {};
      if (!spec.anchorKind || !spec.anchorId || !spec.classId || !Array.isArray(spec.translations))
        return problem(res, 400, "stub.invalid");
      return send(res, 200, { id: content.seed(decodeURIComponent(id), spec) });
    }
    if (req.method === "POST" && what === "quizzes" && !roleName) {
      // L5: a quiz of another administrator, like direct SQL: Published (optionally a free preview) or a Draft.
      const spec = (await readJson(req)) ?? {};
      if (
        !spec.anchorKind ||
        !spec.anchorId ||
        !spec.classId ||
        !Array.isArray(spec.translations) ||
        !Array.isArray(spec.rules) ||
        (spec.status !== undefined && !["Draft", "Published"].includes(spec.status))
      )
        return problem(res, 400, "stub.invalid");
      return send(res, 200, { id: quizzes.seed(decodeURIComponent(id), spec) });
    }
    if (req.method === "POST" && what === "tests" && !roleName) {
      // L6.1: a timed test of another administrator, like direct SQL: Published (questions reserved, versions pinned;
      // optionally a free preview) or a Draft.
      const spec = (await readJson(req)) ?? {};
      if (
        !spec.anchorKind ||
        !spec.anchorId ||
        !spec.classId ||
        !Array.isArray(spec.translations) ||
        !Array.isArray(spec.questionItemIds) ||
        (spec.status !== undefined && !["Draft", "Published"].includes(spec.status))
      )
        return problem(res, 400, "stub.invalid");
      return send(res, 200, { id: tests.seed(decodeURIComponent(id), spec) });
    }
    if (req.method === "POST" && what === "mistakes" && roleName) {
      // L8a: a Student's mistakes with their revision states, like direct SQL (seeded, not derived).
      const spec = (await readJson(req)) ?? {};
      if (!Array.isArray(spec.mistakes)) return problem(res, 400, "stub.invalid");
      mistakes.seed(decodeURIComponent(id), decodeURIComponent(roleName), spec.mistakes);
      return send(res, 204);
    }
    if (req.method === "POST" && what === "progress" && roleName) {
      // L7a: a Student's progress and attempt history, like direct SQL (seeded numbers, not computed).
      const spec = (await readJson(req)) ?? {};
      if (!Array.isArray(spec.classes) || !Array.isArray(spec.attempts))
        return problem(res, 400, "stub.invalid");
      progress.seed(decodeURIComponent(id), decodeURIComponent(roleName), spec);
      return send(res, 204);
    }
    if (req.method === "POST" && what === "student-tools") {
      // L9a: a world's bookmark and note targets with their state now and, for a Student, their bookmarks, notes and
      // upcoming tests (seeded, like direct SQL).
      const spec = (await readJson(req)) ?? {};
      studentTools.seed(
        decodeURIComponent(id),
        roleName ? decodeURIComponent(roleName) : undefined,
        spec,
      );
      return send(res, 204);
    }
    if (req.method === "POST" && what === "student-tools-note" && roleName) {
      // L9a: the note changed in another window (its version steps on).
      const spec = (await readJson(req)) ?? {};
      return studentTools.touchNote(
        decodeURIComponent(id),
        decodeURIComponent(roleName),
        spec.itemId,
        spec.body,
      )
        ? send(res, 204)
        : problem(res, 404, "stub.not_found");
    }
    if (req.method === "POST" && what === "student-tools-state" && !roleName) {
      // L9a: a target's state now (withdrawn, hidden, locked).
      const spec = (await readJson(req)) ?? {};
      return studentTools.setTargetState(decodeURIComponent(id), spec.kind, spec.id, spec.state)
        ? send(res, 204)
        : problem(res, 404, "stub.not_found");
    }
    if (req.method === "POST" && what === "tests" && roleName && segments[6] === "close") {
      // L6.1: the passage of time — the test's window closes now, so its results are released.
      return tests.close(decodeURIComponent(id), decodeURIComponent(roleName))
        ? send(res, 204)
        : problem(res, 404, "stub.not_found");
    }
    if (req.method === "POST" && what === "faults" && !roleName) {
      const fault = (await readJson(req)) ?? {};
      if (!fault.method || !fault.path || !FAULT_ACTIONS.includes(fault.action)) {
        return problem(res, 400, "stub.invalid");
      }
      world.faults.push({ ...fault, times: Math.max(1, Number(fault.times) || 1) });
      return send(res, 204);
    }
    return problem(res, 404, "stub.not_found");
  }
  if (req.method === "GET" && resource === "requests") {
    const userId = url.searchParams.get("userId");
    return send(
      res,
      200,
      log.filter((entry) => entry.userId === userId),
    );
  }
  problem(res, 404, "stub.not_found");
}

const academic = createAcademicStub({
  worldOf,
  users,
  sessionFromAccess,
  verifyStateChange,
  permissionsOf,
  send,
  problem,
  readJson,
});

// C0: content governance (stub-content.mjs).
const content = createContentStub({
  worldOf,
  users,
  sessionFromAccess,
  verifyStateChange,
  permissionsOf,
  send,
  problem,
  readJson,
});

// S4.4: the user list and class-access management (stub-class-access.mjs).
const classAccess = createClassAccessStub({
  worldOf,
  users,
  sessionFromAccess,
  verifyStateChange,
  permissionsOf,
  send,
  problem,
  readJson,
});

// C.1c: Student academic browsing (stub-academic.mjs), scoped by the class-access stub's effective classes.
const studentAcademic = createStudentAcademicStub({
  worldOf,
  users,
  sessionFromAccess,
  approvedClassIdsOf: (user) => classAccess.meFields(user)?.approvedClassIds ?? [],
  send,
  problem,
});

// C.2: Student published-content reads (stub-content.mjs), over the content store, scoped like Student browsing.
const studentContent = createStudentContentStub({
  users,
  sessionFromAccess,
  verifyStateChange,
  approvedClassIdsOf: (user) => classAccess.meFields(user)?.approvedClassIds ?? [],
  anchorClassOf: (...args) => studentAcademic.anchorClassOf(...args),
  itemsOf: (worldName) => content.itemsOf(worldName),
  send,
  problem,
});

// L5: practice quizzes (stub-quiz.mjs), over the content store's published questions, scoped like Student browsing.
// L6.1: a question reserved for tests is never in the practice pool.
const quizzes = createQuizStub({
  worldOf,
  users,
  sessionFromAccess,
  verifyStateChange,
  permissionsOf,
  approvedClassIdsOf: (user) => classAccess.meFields(user)?.approvedClassIds ?? [],
  anchorClassOf: (...args) => studentAcademic.anchorClassOf(...args),
  itemsOf: (worldName) =>
    new Map(
      [...content.itemsOf(worldName)].filter(([itemId]) => !tests.isReserved(worldName, itemId)),
    ),
  send,
  problem,
  readJson,
});

// L6.1: timed tests (stub-test.mjs), over the content store's published questions, scoped like Student browsing.
const tests = createTestStub({
  worldOf,
  users,
  sessionFromAccess,
  verifyStateChange,
  permissionsOf,
  approvedClassIdsOf: (user) => classAccess.meFields(user)?.approvedClassIds ?? [],
  anchorClassOf: (...args) => studentAcademic.anchorClassOf(...args),
  itemsOf: (worldName) => content.itemsOf(worldName),
  send,
  problem,
  readJson,
});

// L7a: Student results and progress (stub-progress.mjs), seeded per Student, scoped by the approved classes.
const progress = createProgressStub({
  worldOf,
  users,
  sessionFromAccess,
  approvedClassIdsOf: (user) => classAccess.meFields(user)?.approvedClassIds ?? [],
  send,
  problem,
});

// L8a: Student mistakes and revision practice (stub-mistakes.mjs), seeded per Student, scoped by the approved classes.
const mistakes = createMistakesStub({
  worldOf,
  users,
  sessionFromAccess,
  approvedClassIdsOf: (user) => classAccess.meFields(user)?.approvedClassIds ?? [],
  send,
  problem,
  readJson,
});

// L9a: Student bookmarks, notes and upcoming tests (stub-student-tools.mjs), seeded per world, scoped by the approved
// classes.
const studentTools = createStudentToolsStub({
  worldOf,
  users,
  sessionFromAccess,
  verifyStateChange,
  approvedClassIdsOf: (user) => classAccess.meFields(user)?.approvedClassIds ?? [],
  send,
  problem,
  readJson,
});

async function handle(req, res) {
  const url = new URL(req.url ?? "/", `http://${req.headers.host ?? "localhost"}`);
  if (url.pathname.startsWith("/__stub/")) return control(req, res, url);

  // CORS for the frontend origin only (credentials included), like the API's policy.
  const origin = req.headers.origin;
  if (origin === FRONTEND_ORIGIN) {
    res.setHeader("Access-Control-Allow-Origin", origin);
    res.setHeader("Access-Control-Allow-Credentials", "true");
    // L3.2a: the resumable (tus) upload reads these, like the API's policy exposes them.
    res.setHeader(
      "Access-Control-Expose-Headers",
      "X-Correlation-Id, api-supported-versions, Location, Upload-Offset, Upload-Length, Tus-Resumable",
    );
    res.setHeader("Vary", "Origin");
  }
  if (req.method === "OPTIONS") {
    if (origin === FRONTEND_ORIGIN) {
      res.setHeader("Access-Control-Allow-Methods", "GET, HEAD, POST, PUT, PATCH, DELETE");
      res.setHeader(
        "Access-Control-Allow-Headers",
        req.headers["access-control-request-headers"] ?? "content-type",
      );
    }
    res.writeHead(204);
    return res.end();
  }

  // The system endpoints are not part of the stub: behave like an unreachable API.
  if (url.pathname.startsWith("/api/v1/system/")) return req.socket.destroy();

  const cookies = parseCookies(req.headers.cookie);
  const session = sessionFromAccess(cookies);
  const refreshSession = sessions.get(refreshTokens.get(cookies.get("lp_rt") ?? "") ?? "");
  // A sign-in in its two-factor step is identified by its challenge (S2.5c), for the log and faults.
  const challengeUser = challenges.get(cookies.get("lp_2fa") ?? "")?.userId;
  const userId = session?.userId ?? refreshSession?.userId ?? challengeUser;
  if (userId) {
    log.push({
      method: req.method,
      path: url.pathname,
      query: url.search,
      // The Next.js server's requests carry no Origin; the browser's cross-origin requests do.
      source: origin ? "browser" : "server",
      cookies: [...cookies.keys()].sort(),
      csrf: Boolean(req.headers["x-csrf-token"]),
      userId,
    });
    if (log.length > 10_000) log.shift();
  }

  // Injected faults (S2.2) apply to the signed-in caller's world only.
  const callerWorld = userId ? users.get(userId)?.world : undefined;
  const fault = callerWorld ? takeFault(callerWorld, req.method, url.pathname) : undefined;
  const roleMatch = /^\/api\/v1\/roles\/([^/]+)\/permissions$/.exec(url.pathname);
  const auditMatch = /^\/api\/v1\/audit-logs(?:\/([^/]+))?$/.exec(url.pathname);
  // L1.3: the academic administration API (stub-academic.mjs).
  const academicPath = url.pathname.startsWith("/api/v1/academic/");
  // S4.4: the user list and class access (stub-class-access.mjs).
  const classAccessPath = classAccess.isPath(url.pathname);
  // C.1c: Student academic browsing.
  const studentAcademicPath = studentAcademic.isPath(url.pathname);
  // C0: content governance.
  const contentPath = content.isPath(url.pathname);
  // C.2: Student content reads.
  const studentContentPath = studentContent.isPath(url.pathname);
  // L5: quizzes (admin and Student).
  const quizPath = quizzes.isPath(url.pathname);
  // L6.1: timed tests (admin and Student).
  const testPath = tests.isPath(url.pathname);
  // L7a: Student results and progress.
  const progressPath = progress.isPath(url.pathname);
  // L8a: Student mistakes and revision practice.
  const mistakesPath = mistakes.isPath(url.pathname);
  // L9a: Student tools (checked first: /me/tests/upcoming is not a test of the tests stub).
  const studentToolsPath = studentTools.isPath(url.pathname);
  const route = studentToolsPath
    ? (target) => studentTools.handle(req, target, cookies, url)
    : mistakesPath
      ? (target) => mistakes.handle(req, target, cookies, url)
      : progressPath
        ? (target) => progress.handle(req, target, cookies, url)
        : testPath
          ? (target) => tests.handle(req, target, cookies, url)
          : quizPath
            ? (target) => quizzes.handle(req, target, cookies, url)
            : contentPath
              ? (target) => content.handle(req, target, cookies, url)
              : studentContentPath
                ? (target) => studentContent.handle(req, target, cookies, url)
                : academicPath
                  ? (target) => academic(req, target, cookies, url)
                  : studentAcademicPath
                    ? (target) => studentAcademic.handle(req, target, cookies, url)
                    : classAccessPath
                      ? (target) => classAccess.handle(req, target, cookies, url)
                      : req.method === "PUT" && roleMatch
                        ? (target) =>
                            updateRolePermissions(
                              req,
                              target,
                              cookies,
                              decodeURIComponent(roleMatch[1]),
                            )
                        : req.method === "GET" && auditMatch
                          ? (target) =>
                              auditMatch[1] === undefined
                                ? listAuditLogs(req, target, cookies, url)
                                : getAuditLog(
                                    req,
                                    target,
                                    cookies,
                                    decodeURIComponent(auditMatch[1]),
                                  )
                          : (target) =>
                              routes[`${req.method} ${url.pathname}`]?.(req, target, cookies);
  if (fault && (await applyFault(fault, req, res, route))) return;
  if (
    (req.method === "PUT" && roleMatch) ||
    (req.method === "GET" && auditMatch) ||
    academicPath ||
    contentPath ||
    quizPath ||
    testPath ||
    progressPath ||
    mistakesPath ||
    studentToolsPath ||
    studentContentPath ||
    studentAcademicPath ||
    classAccessPath
  ) {
    return route(res);
  }

  // DELETE /api/v1/me/sessions/{id} (S1.6a): own active sessions only; anything else is the same
  // 404 auth.session_not_found. Ending the current session signs out (cookies cleared).
  const endMatch = /^\/api\/v1\/me\/sessions\/([0-9a-f-]{36})$/i.exec(url.pathname);
  if (req.method === "DELETE" && endMatch) {
    const current = sessionFromAccess(cookies);
    if (!current) return problem(res, 401, "auth.unauthenticated");
    if (!verifyStateChange(req, res, cookies)) return;
    const target = sessions.get(endMatch[1].toLowerCase());
    if (
      !target ||
      target.userId !== current.userId ||
      target.revoked ||
      target.expiresAt <= Date.now()
    ) {
      return problem(res, 404, "auth.session_not_found");
    }
    revoke(target);
    return send(
      res,
      204,
      undefined,
      target.id === current.id ? { "Set-Cookie": clearedCookies() } : {},
    );
  }

  const handler = routes[`${req.method} ${url.pathname}`];
  if (!handler) return problem(res, 404, "stub.not_found");
  await handler(req, res, cookies);
}

// Loopback only, on both address families: browsers and Node may resolve "localhost" to either.
// The frontend must call it as "localhost" (cookies are per host, and the e2e site is localhost).
createServer(handle).listen(PORT, "127.0.0.1", () => {
  console.log(
    `Test-only stub API on http://localhost:${PORT} (frontend origin ${FRONTEND_ORIGIN})`,
  );
});
createServer(handle)
  .on("error", () => console.log("Stub API: IPv6 loopback unavailable, IPv4 only."))
  .listen(PORT, "::1");
