/**
 * In-memory anti-forgery token (security-zone §5.2, decision D-8).
 *
 * - Fetched from `GET /api/v1/auth/csrf` on first need; concurrent callers share one fetch.
 * - Held in a closure variable only: never in localStorage, sessionStorage, cookies set by JavaScript,
 *   URLs or logs. A page reload simply fetches a new one.
 * - The token is bound to the caller (anonymous or a signed-in user), so it is cleared whenever the
 *   caller may have changed: after sign-in, sign-out, refresh, password change or reset, ending the
 *   current session, and after an `auth.csrf_invalid` response.
 */

export type CsrfTokenStore = {
  /** The current token, fetching one when there is none. */
  get(): Promise<string>;
  /** Forgets the token; the next `get()` fetches a new one. A fetch already running is discarded. */
  clear(): void;
};

export function createCsrfTokenStore(fetchToken: () => Promise<string>): CsrfTokenStore {
  let token: string | undefined;
  let pending: Promise<string> | undefined;
  // Incremented by clear(): a fetch started before a clear() must not store its (stale) token.
  let generation = 0;

  return {
    get() {
      if (token !== undefined) return Promise.resolve(token);
      if (pending === undefined) {
        const startedIn = generation;
        const fetching = fetchToken()
          .then((value) => {
            if (startedIn === generation) token = value;
            return value;
          })
          .finally(() => {
            if (pending === fetching) pending = undefined;
          });
        pending = fetching;
      }
      return pending;
    },
    clear() {
      generation += 1;
      token = undefined;
      pending = undefined;
    },
  };
}
