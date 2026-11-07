import { isApiError } from "@/lib/api/errors";
import { AUTH_ERROR_CODES } from "@/lib/auth/constants";

/**
 * Session refresh coordination (security-zone §5.6, frontend-architecture §5).
 *
 * - One refresh at a time per tab: concurrent callers share the refresh that is already running.
 * - One refresh at a time across tabs: the Web Locks API (`navigator.locks`), so tabs do not race
 *   to rotate the same refresh token. Without Web Locks (or if it fails), the in-tab coordination
 *   still applies and the API's `409 auth.refresh_in_progress` covers the cross-tab race.
 * - `409 auth.refresh_in_progress` (another request just rotated the token): wait and retry, a
 *   bounded number of times (`REFRESH_RETRY_DELAYS_MS`).
 * - Never loops: one call makes at most `1 + REFRESH_RETRY_DELAYS_MS.length` refresh requests.
 */

export type RefreshOutcome =
  /** New cookies were set; retry the original request. */
  | "refreshed"
  /** The session cannot be refreshed (`401`): the API cleared the cookies; sign in again. */
  | "session_invalid"
  /** Not refreshed for another reason (network, rate limit, server error, persistent 409). */
  | "failed";

export type RefreshCoordinator = {
  refresh(): Promise<RefreshOutcome>;
};

/** Minimal Web Locks surface, so tests can supply their own. */
export type LockRequester = {
  request<T>(name: string, callback: () => Promise<T>): Promise<T>;
};

export type RefreshCoordinatorOptions = {
  /** Sends one `POST /api/v1/auth/refresh`: resolves on success, rejects with an `ApiError` otherwise. */
  refresh: () => Promise<void>;
  /** Cross-tab lock, resolved per refresh (the browser's `navigator.locks`); `undefined` disables it. */
  locks?: () => LockRequester | undefined;
  wait?: (milliseconds: number) => Promise<void>;
  /** Called after a refresh that changed (or ended) the session, e.g. to drop the CSRF token. */
  onSessionChanged?: () => void;
};

export const REFRESH_LOCK_NAME = "lp-auth-refresh";

/** Waits before each retry after `409 auth.refresh_in_progress`. */
export const REFRESH_RETRY_DELAYS_MS: readonly number[] = [250, 750];

export function createRefreshCoordinator(options: RefreshCoordinatorOptions): RefreshCoordinator {
  const wait = options.wait ?? defaultWait;
  let inFlight: Promise<RefreshOutcome> | undefined;

  async function attempt(): Promise<RefreshOutcome> {
    for (let retry = 0; ; retry++) {
      try {
        await options.refresh();
        return "refreshed";
      } catch (error) {
        if (!isApiError(error)) return "failed";
        const delay = REFRESH_RETRY_DELAYS_MS[retry];
        if (error.code === AUTH_ERROR_CODES.refreshInProgress && delay !== undefined) {
          await wait(delay);
          continue;
        }
        return error.status === 401 ? "session_invalid" : "failed";
      }
    }
  }

  async function run(): Promise<RefreshOutcome> {
    let outcome: RefreshOutcome | undefined;
    let started = false;
    const locks = options.locks?.();
    if (locks) {
      try {
        outcome = await locks.request(REFRESH_LOCK_NAME, () => {
          started = true;
          return attempt();
        });
      } catch {
        // The lock manager itself failed (attempt() never throws). Fall back to in-tab coordination,
        // but never send a second refresh when the first one already ran.
        if (started) outcome = "failed";
      }
    }
    outcome ??= await attempt();
    if (outcome !== "failed") options.onSessionChanged?.();
    return outcome;
  }

  return {
    refresh() {
      inFlight ??= run().finally(() => {
        inFlight = undefined;
      });
      return inFlight;
    },
  };
}

function defaultWait(milliseconds: number): Promise<void> {
  return new Promise((resolve) => setTimeout(resolve, milliseconds));
}
