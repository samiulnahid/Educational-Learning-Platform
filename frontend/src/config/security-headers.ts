/**
 * The frontend's security headers (S1.8; Content Security Policy from S2.7, security-zone §5.12 and
 * frontend-architecture §5.8). Plain TypeScript without path aliases or Next.js imports: `next.config.ts` loads it.
 *
 * The frontend set differs from the API's (backend `SecurityHeadersMiddleware`): the API answers JSON only and sends
 * `default-src 'none'`; the frontend serves HTML pages and needs scripts, styles, fonts and the API connection.
 *
 * Owner decisions (2026-11-13): D1 option B, static rendering kept, so no nonce: `script-src 'self' 'unsafe-inline'`
 * (Next.js inlines its bootstrap and RSC payload scripts in the prerendered HTML); D2 `style-src 'unsafe-inline'`; D3
 * violations are found by browser tests, there is no report endpoint (no `report-uri` / `report-to`). Review
 * corrections (2026-11-13): no `upgrade-insecure-requests` for now (HTTPS at the edge and HSTS instead; reassessed in
 * S2.8); `base-uri 'none'`; a configured but invalid API URL fails the build; `'unsafe-eval'` only for the Next.js
 * development server (decided by the build phase in `next.config.ts`, never by `NODE_ENV`).
 *
 * S2.7 step 3 (owner decisions D-A to D-D, 2026-11-13): production builds ENFORCE the full policy as the single
 * `Content-Security-Policy` header (it includes `frame-ancestors 'none'`); there is no Report-Only header. The
 * development server stays Report-Only (D-C). The build-time, server-only rollback switch `FRONTEND_CSP_MODE`
 * (`enforce`, default; `report-only`) restores the accepted step 2 headers exactly (full policy as Report-Only, only
 * `frame-ancestors 'none'` enforced); any other value fails the build (D-B). Headers are compiled into the build, so a
 * mode change needs a rebuild and redeploy.
 */

export type CspMode = "production" | "development";

/** How the full policy is delivered: enforced (default) or, as the rollback, Report-Only (S2.7 step 3, D-B). */
export type CspDelivery = "enforce" | "report-only";

/** The name of the build-time, server-only rollback switch (never `NEXT_PUBLIC_`: it never reaches the browser). */
export const CSP_MODE_VARIABLE = "FRONTEND_CSP_MODE";

/** The enforced policy in Report-Only delivery (S1.8, step 2 and the rollback): no framing. */
export const FRAME_ANCESTORS_POLICY = "frame-ancestors 'none'";

/** A `FRONTEND_CSP_MODE` value that is neither `enforce` nor `report-only`: the build stops. */
export class InvalidCspModeError extends Error {
  constructor() {
    // The value itself is not echoed: a safe diagnostic names only the variable and the allowed values.
    super(
      `${CSP_MODE_VARIABLE} must be unset, "enforce" or "report-only" (case-sensitive, no spaces).`,
    );
    this.name = "InvalidCspModeError";
  }
}

/**
 * The delivery chosen by `FRONTEND_CSP_MODE`: unset or empty is `enforce` (the production default); `enforce` and
 * `report-only` exactly; anything else throws {@link InvalidCspModeError}.
 */
export function cspDeliveryFrom(value: string | undefined | null): CspDelivery {
  if (value === undefined || value === null || value === "") return "enforce";
  if (value === "enforce" || value === "report-only") return value;
  throw new InvalidCspModeError();
}

/** A configured `NEXT_PUBLIC_API_BASE_URL` that cannot safely become a CSP source: the build stops. */
export class InvalidApiBaseUrlError extends Error {
  constructor(reason: string) {
    super(
      `NEXT_PUBLIC_API_BASE_URL is not a valid API base URL for the Content Security Policy (${reason}). ` +
        "Use an absolute http(s) URL such as https://learn.example.com, or leave it unset.",
    );
    this.name = "InvalidApiBaseUrlError";
  }
}

/** DNS hostnames (after IDNA: letters, digits, hyphens, dots), or a bracketed IPv6 address. */
const HOSTNAME =
  /^(?=.{1,253}$)[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?(?:\.[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?)*$/;
const IPV6 = /^\[[0-9a-f:.]+\]$/;
/** Characters that could change the meaning of a CSP header, anywhere in the raw value. */
const CSP_UNSAFE = /[\s;,'"*\\<>`^{}|\u0000-\u001f\u007f]/;

/**
 * The origin (scheme, host, optional port) of the browser-facing API base URL (`NEXT_PUBLIC_API_BASE_URL`).
 * Unset (`undefined`, `null` or `""`): `null`, and `connect-src` is `'self'` only (pages that do not call the API
 * still work; API calls fail with a clear message, `config/env.ts`). Set but not a plain absolute http(s) URL with a
 * DNS hostname or bracketed IPv6 address and an optional port: {@link InvalidApiBaseUrlError}, so the build fails
 * instead of shipping a policy that blocks the API or contains injected syntax.
 */
export function apiOriginOf(apiBaseUrl: string | undefined | null): string | null {
  if (apiBaseUrl === undefined || apiBaseUrl === null || apiBaseUrl === "") return null;
  if (CSP_UNSAFE.test(apiBaseUrl))
    throw new InvalidApiBaseUrlError("characters not allowed in a CSP source");
  let url: URL;
  try {
    url = new URL(apiBaseUrl);
  } catch {
    throw new InvalidApiBaseUrlError("not an absolute URL");
  }
  if (url.protocol !== "https:" && url.protocol !== "http:") {
    throw new InvalidApiBaseUrlError("the scheme must be http or https");
  }
  if (url.username || url.password) throw new InvalidApiBaseUrlError("credentials are not allowed");
  if (url.search || url.hash)
    throw new InvalidApiBaseUrlError("a query or fragment is not allowed");
  if (!HOSTNAME.test(url.hostname) && !IPV6.test(url.hostname)) {
    throw new InvalidApiBaseUrlError("the host is not a valid hostname or IPv6 address");
  }
  if (url.port !== "" && !/^\d{1,5}$/.test(url.port))
    throw new InvalidApiBaseUrlError("invalid port");
  return url.origin;
}

export type CspOptions = {
  /** `NEXT_PUBLIC_API_BASE_URL` (only its origin is used). */
  apiBaseUrl: string | undefined | null;
  /** `development` (the Next.js development server only) adds `'unsafe-eval'` for React and the dev tooling. */
  mode: CspMode;
  /** Report-Only leaves out `frame-ancestors`, which browsers ignore there (it stays in the enforced header). */
  reportOnly: boolean;
};

/** The frontend Content Security Policy (S2.7, the approved plan and review corrections), as one header value. */
export function buildContentSecurityPolicy({ apiBaseUrl, mode, reportOnly }: CspOptions): string {
  const apiOrigin = apiOriginOf(apiBaseUrl);
  const directives: [string, ...string[]][] = [
    ["default-src", "'self'"],
    [
      "script-src",
      "'self'",
      "'unsafe-inline'",
      ...(mode === "development" ? ["'unsafe-eval'"] : []),
    ],
    ["style-src", "'self'", "'unsafe-inline'"],
    ["img-src", "'self'"],
    ["font-src", "'self'"],
    // 'self' also covers the same-origin WebSocket of the development server.
    ["connect-src", "'self'", ...(apiOrigin ? [apiOrigin] : [])],
    ["object-src", "'none'"],
    ["base-uri", "'none'"],
    ["form-action", "'self'"],
    ...(reportOnly ? [] : [["frame-ancestors", "'none'"] as [string, ...string[]]]),
    ["manifest-src", "'self'"],
    ["worker-src", "'none'"],
  ];
  return directives.map((parts) => parts.join(" ")).join("; ");
}

export type SecurityHeader = { key: string; value: string };

/**
 * Every security header the frontend sends, for `next.config.ts` `headers()` (all paths). Each appears once; nothing
 * else (the proxy, the layouts) sets them. Throws {@link InvalidApiBaseUrlError} for a configured but invalid API URL.
 *
 * - `enforce` (production default): one `Content-Security-Policy` with the full policy, `frame-ancestors 'none'`
 *   included; no Report-Only header.
 * - `report-only` (the rollback), and always on the development server (D-C): the accepted step 2 headers, the full
 *   policy as `Content-Security-Policy-Report-Only` and only `frame-ancestors 'none'` enforced.
 */
export function securityHeaders({
  apiBaseUrl,
  mode,
  delivery = "enforce",
}: Pick<CspOptions, "apiBaseUrl" | "mode"> & { delivery?: CspDelivery }): SecurityHeader[] {
  const enforce = delivery === "enforce" && mode === "production";
  const csp: SecurityHeader[] = enforce
    ? [
        {
          key: "Content-Security-Policy",
          value: buildContentSecurityPolicy({ apiBaseUrl, mode, reportOnly: false }),
        },
      ]
    : [
        // Enforced (S1.8): no site may frame these pages (clickjacking).
        { key: "Content-Security-Policy", value: FRAME_ANCESTORS_POLICY },
        {
          key: "Content-Security-Policy-Report-Only",
          value: buildContentSecurityPolicy({ apiBaseUrl, mode, reportOnly: true }),
        },
      ];
  return [
    ...csp,
    { key: "X-Frame-Options", value: "DENY" },
    // No content-type guessing.
    { key: "X-Content-Type-Options", value: "nosniff" },
    // No path or query leaves for another origin, and requests keep a real `Origin` header (`no-referrer` would make
    // same-origin POSTs send `Origin: null`, which the API's Origin check rejects under the one-host topology).
    { key: "Referrer-Policy", value: "strict-origin-when-cross-origin" },
  ];
}

/** The Next.js build phase that is the development server (`next dev`); kept in sync with `next/constants`. */
export const DEVELOPMENT_SERVER_PHASE = "phase-development-server";

/** The CSP mode for a Next.js config phase: development only for the development server, whatever `NODE_ENV` says. */
export function cspModeForPhase(phase: string): CspMode {
  return phase === DEVELOPMENT_SERVER_PHASE ? "development" : "production";
}
