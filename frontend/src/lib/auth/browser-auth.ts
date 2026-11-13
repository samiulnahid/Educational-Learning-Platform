import type { ApiClient, PolicyRequest, RequestPolicy } from "@/lib/api/client";
import { ApiError, CLIENT_ERROR_CODES, isApiError } from "@/lib/api/errors";
import type { components } from "@/lib/api/schema";
import {
  AUTH_ERROR_CODES,
  AUTH_PATH_PREFIX,
  AUTH_PATHS,
  TWO_FACTOR_PATHS,
  CSRF_HEADER,
  STATE_CHANGING_METHODS,
} from "@/lib/auth/constants";
import { createCsrfTokenStore, type CsrfTokenStore } from "@/lib/auth/csrf";
import {
  createRefreshCoordinator,
  type LockRequester,
  type RefreshCoordinator,
} from "@/lib/auth/refresh";

/**
 * Browser authentication plumbing for the API client (frontend-architecture §5):
 *
 * - State-changing requests carry `X-CSRF-TOKEN` (in-memory token, see `csrf.ts`).
 * - `403 auth.csrf_invalid`: the token is dropped and the request is sent once more with a new one.
 * - `401` from any endpoint outside `/api/v1/auth/`: one coordinated refresh (see `refresh.ts`); if
 *   it succeeded, the request is sent once more. Auth endpoints never trigger a refresh, so a failed
 *   sign-in is never masked and a refresh can never recurse.
 * - The API client sends a request at most twice, whatever the policy answers.
 *
 * The CSRF and refresh calls themselves go through `client`, which must be a client WITHOUT this
 * policy (so they can never recurse).
 */

type CsrfTokenResponse =
  components["schemas"]["LearningPlatform.Contracts.Identity.CsrfTokenResponse"];

export type BrowserAuth = {
  policy: RequestPolicy;
  csrf: CsrfTokenStore;
  /** Coordinated session refresh; the login page uses it for the silent refresh (S1.7b). */
  session: RefreshCoordinator;
};

export type BrowserAuthOptions = {
  /** A client without the auth policy, used only for `GET /auth/csrf` and `POST /auth/refresh`. */
  client: ApiClient;
  locks?: () => LockRequester | undefined;
  wait?: (milliseconds: number) => Promise<void>;
  /** Guards the module-level token against server-side use; tests replace it. */
  isBrowser?: () => boolean;
};

export function createBrowserAuth(options: BrowserAuthOptions): BrowserAuth {
  const isBrowser = options.isBrowser ?? (() => typeof window !== "undefined");

  const csrf = createCsrfTokenStore(async () => {
    // A server render must never fetch or hold a token in module state shared by all requests.
    if (!isBrowser()) throw new Error("The anti-forgery token is only available in the browser.");
    const response = await options.client.get<CsrfTokenResponse>(AUTH_PATHS.csrf, {
      cache: "no-store",
    });
    if (typeof response?.token !== "string" || response.token.length === 0) {
      throw new ApiError({
        status: 200,
        code: CLIENT_ERROR_CODES.invalidResponse,
        title: "The server returned an invalid anti-forgery token response",
      });
    }
    return response.token;
  });

  /** One refresh request; on `auth.csrf_invalid` (the token belonged to another caller) once more. */
  async function postRefresh(): Promise<void> {
    for (let attempt = 0; ; attempt++) {
      try {
        await options.client.post<void>(AUTH_PATHS.refresh, undefined, {
          headers: { [CSRF_HEADER]: await csrf.get() },
        });
        return;
      } catch (error) {
        if (attempt === 0 && isCsrfInvalid(error)) {
          csrf.clear();
          continue;
        }
        throw error;
      }
    }
  }

  const session = createRefreshCoordinator({
    refresh: postRefresh,
    locks: options.locks,
    wait: options.wait,
    // The caller changed (anonymous → signed in, or the session ended): the token is bound to it.
    onSessionChanged: () => csrf.clear(),
  });

  const policy: RequestPolicy = {
    async headers(request) {
      if (!STATE_CHANGING_METHODS.has(request.method)) return undefined;
      return { [CSRF_HEADER]: await csrf.get() };
    },
    succeeded(request) {
      if (changesCaller(request)) csrf.clear();
    },
    async shouldRetry(error, request) {
      if (isCsrfInvalid(error) && STATE_CHANGING_METHODS.has(request.method)) {
        csrf.clear();
        return true;
      }
      if (error.status === 401 && !request.path.startsWith(AUTH_PATH_PREFIX)) {
        return (await session.refresh()) === "refreshed";
      }
      return false;
    },
  };

  return { policy, csrf, session };
}

function isCsrfInvalid(error: unknown): boolean {
  return isApiError(error) && error.status === 403 && error.code === AUTH_ERROR_CODES.csrfInvalid;
}

/** Successful requests after which the caller may differ, so the user-bound CSRF token is dropped. */
function changesCaller({ method, path }: PolicyRequest): boolean {
  if (method === "POST") {
    return (
      path === AUTH_PATHS.login ||
      path === AUTH_PATHS.logout ||
      path === AUTH_PATHS.refresh ||
      path === AUTH_PATHS.resetPassword ||
      path === AUTH_PATHS.acceptInvitation ||
      // S2.5: completing the second factor signs the caller in; enabling it ends every session.
      path === AUTH_PATHS.twoFactorVerify ||
      path === TWO_FACTOR_PATHS.enable
    );
  }
  if (method === "PUT") return path === "/api/v1/me/password";
  // Ending the current session signs the caller out (the API cannot tell us which one it was).
  if (method === "DELETE") return path.startsWith("/api/v1/me/sessions/");
  return false;
}
