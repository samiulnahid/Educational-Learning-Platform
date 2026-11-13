import type { NextConfig } from "next";
import { PHASE_DEVELOPMENT_SERVER } from "next/constants";
import createNextIntlPlugin from "next-intl/plugin";

import {
  CSP_MODE_VARIABLE,
  cspDeliveryFrom,
  cspModeForPhase,
  DEVELOPMENT_SERVER_PHASE,
  securityHeaders,
} from "./src/config/security-headers";

// Interface localization (Bangla/English): request configuration in src/i18n/request.ts.
const withNextIntl = createNextIntlPlugin("./src/i18n/request.ts");

if (DEVELOPMENT_SERVER_PHASE !== PHASE_DEVELOPMENT_SERVER) {
  throw new Error(
    "security-headers.ts: DEVELOPMENT_SERVER_PHASE no longer matches next/constants.",
  );
}

/**
 * The Next.js configuration, per build phase. The phase decides the CSP mode (S2.7 review correction L2): only the
 * development server (`next dev`) gets `'unsafe-eval'`; `next build` and `next start` never do, whatever `NODE_ENV`
 * says.
 *
 * The frontend's security headers (S1.8, S2.7): see `src/config/security-headers.ts`. They are NOT the API's set: the
 * API (backend `SecurityHeadersMiddleware`) answers JSON with its own strict policy. S2.7 step 2 adds the frontend
 * Content Security Policy; step 3 ENFORCES it in builds as the single `Content-Security-Policy` header, while the
 * development server stays Report-Only. `connect-src` allows the origin of `NEXT_PUBLIC_API_BASE_URL` (the value this
 * build uses); a configured but invalid value stops the build.
 *
 * Rollback (S2.7 step 3, D-B): `FRONTEND_CSP_MODE=report-only` at build time restores the accepted step 2 headers
 * (full policy as Report-Only, only `frame-ancestors 'none'` enforced). Unset or `enforce` enforces; any other value
 * stops the build. The variable is read here only (server-side, at build time) and never reaches the browser; the
 * headers are compiled into the build, so changing it needs a rebuild and redeploy.
 */
export default function nextConfig(phase: string): NextConfig {
  const securityHeaderList = securityHeaders({
    apiBaseUrl: process.env.NEXT_PUBLIC_API_BASE_URL,
    mode: cspModeForPhase(phase),
    delivery: cspDeliveryFrom(process.env[CSP_MODE_VARIABLE]),
  });

  return withNextIntl({
    // Defaults from create-next-app 16.4: Cache Components and partial link prefetching.
    cacheComponents: true,
    partialPrefetching: true,
    poweredByHeader: false,
    async headers() {
      return [{ source: "/:path*", headers: securityHeaderList }];
    },
    turbopack: {
      rules: {
        "*.css": {
          loaders: ["@tailwindcss/turbopack"],
          as: "*.css",
        },
      },
    },
  });
}
