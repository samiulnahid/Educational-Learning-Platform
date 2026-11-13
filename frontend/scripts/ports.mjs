// Local port defaults for the frontend: the single place where they are defined.
//
// They sit above Windows' dynamic port range on the main development machine, where
// WinNAT/Hyper-V reserves blocks of ports such as 3000 and 3100 (see PROJECT_STATUS.md, note #12).
// Override per machine without editing files: PORT for `npm run dev`, E2E_PORT for `npm run test:e2e`.

export const DEFAULT_DEV_PORT = 15300;
export const DEFAULT_E2E_PORT = 15400;
// Test-only stub API for the signed-in e2e tests (tests/e2e/support/stub-api.mjs). STUB_API_PORT.
export const DEFAULT_STUB_API_PORT = 15480;
// The CSP rollback check (S2.7 step 3): its own build with FRONTEND_CSP_MODE=report-only and its own stub API.
// CSP_ROLLBACK_PORT and CSP_ROLLBACK_STUB_PORT.
export const DEFAULT_CSP_ROLLBACK_PORT = 15410;
export const DEFAULT_CSP_ROLLBACK_STUB_PORT = 15490;

/**
 * Reads a TCP port from an environment variable, falling back to the given default.
 * @param {string} name Environment variable name.
 * @param {number} fallback Port used when the variable is unset or empty.
 * @returns {number}
 */
export function resolvePort(name, fallback) {
  const raw = process.env[name]?.trim();
  if (!raw) return fallback;

  const port = /^\d+$/.test(raw) ? Number(raw) : NaN;
  if (!(port >= 1 && port <= 65535)) {
    throw new Error(`${name} must be a TCP port between 1 and 65535 (got "${raw}").`);
  }
  return port;
}
