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

import { createServer } from "node:http";
import { randomBytes, randomUUID } from "node:crypto";

import { DEFAULT_E2E_PORT, DEFAULT_STUB_API_PORT, resolvePort } from "../../../scripts/ports.mjs";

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
    permissions: [],
    preferredLanguage: user.preferredLanguage,
    effectiveLanguage: user.preferredLanguage ?? PLATFORM_DEFAULT,
    session: {
      id: session.id,
      accessTokenExpiresAt: new Date(Date.now() + ACCESS_SECONDS * 1000).toISOString(),
    },
  };
}

function createUser({
  role = "Student",
  preferredLanguage = null,
  fullName,
  cookiePath = "/",
  invited = false,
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
  };
  users.set(id, user);
  return user;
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
    if (!user || user.invited || !user.password || user.password !== body.password)
      return problem(res, 401, "auth.invalid_credentials");
    const session = createSession(user, clientOf(req));
    send(res, 200, me(user, session), { "Set-Cookie": sessionCookies(session) });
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

/** Test control API: Node-to-Node only. */
async function control(req, res, url) {
  if (req.headers.origin) return problem(res, 403, "stub.browser_forbidden");
  const [, , resource, id, action] = url.pathname.split("/");
  if (req.method === "GET" && resource === "health") return send(res, 200, { status: "ok" });
  if (req.method === "POST" && resource === "users" && !id) {
    const user = createUser((await readJson(req)) ?? {});
    return send(res, 201, user);
  }
  if (req.method === "GET" && resource === "users" && id && !action) {
    const user = users.get(id);
    return user ? send(res, 200, user) : problem(res, 404, "stub.not_found");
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
  if (req.method === "GET" && resource === "users" && id && action === "reset-emails") {
    return send(res, 200, { count: resetEmails.get(id) ?? 0 });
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

async function handle(req, res) {
  const url = new URL(req.url ?? "/", `http://${req.headers.host ?? "localhost"}`);
  if (url.pathname.startsWith("/__stub/")) return control(req, res, url);

  // CORS for the frontend origin only (credentials included), like the API's policy.
  const origin = req.headers.origin;
  if (origin === FRONTEND_ORIGIN) {
    res.setHeader("Access-Control-Allow-Origin", origin);
    res.setHeader("Access-Control-Allow-Credentials", "true");
    res.setHeader("Vary", "Origin");
  }
  if (req.method === "OPTIONS") {
    if (origin === FRONTEND_ORIGIN) {
      res.setHeader("Access-Control-Allow-Methods", "GET, POST, PUT, PATCH, DELETE");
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
  const userId = session?.userId ?? refreshSession?.userId;
  if (userId) {
    log.push({
      method: req.method,
      path: url.pathname,
      // The Next.js server's requests carry no Origin; the browser's cross-origin requests do.
      source: origin ? "browser" : "server",
      cookies: [...cookies.keys()].sort(),
      csrf: Boolean(req.headers["x-csrf-token"]),
      userId,
    });
    if (log.length > 10_000) log.shift();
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
