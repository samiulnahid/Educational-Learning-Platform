import type { BrowserContext, Page } from "@playwright/test";

import { DEFAULT_STUB_API_PORT, resolvePort } from "../../../scripts/ports.mjs";

/**
 * Helpers for the TEST-ONLY stub API (stub-api.mjs): create users and sessions, read its request log.
 * Every test creates its own users, so parallel tests never share state.
 */

export const STUB_API_URL = `http://localhost:${resolvePort("STUB_API_PORT", DEFAULT_STUB_API_PORT)}`;

export type Role = "SuperAdmin" | "AcademicAdmin" | "Marketing" | "Student";
export type Language = "bn" | "en";

export type StubUser = {
  id: string;
  email: string;
  password: string;
  fullName: string;
  role: Role;
  preferredLanguage: Language | null;
};

export type StubSession = { sessionId: string; accessToken: string; refreshToken: string };

export type LoggedRequest = {
  method: string;
  path: string;
  source: "browser" | "server";
  cookies: string[];
  csrf: boolean;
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
  { language = "bn" }: { language?: Language } = {},
) {
  const user = await createUser({ role, preferredLanguage: language });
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
