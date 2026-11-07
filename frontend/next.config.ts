import type { NextConfig } from "next";
import createNextIntlPlugin from "next-intl/plugin";

// Interface localization (Bangla/English): request configuration in src/i18n/request.ts.
const withNextIntl = createNextIntlPlugin("./src/i18n/request.ts");

/**
 * The minimal security headers on every response (S1.8), the same set and values as the API
 * (backend SecurityHeadersMiddleware). The full Content-Security-Policy comes with SZ-08.
 * - `frame-ancestors 'none'` + `X-Frame-Options: DENY`: no site may frame these pages (clickjacking).
 * - `nosniff`: no content-type guessing.
 * - `strict-origin-when-cross-origin`: no path or query leaves for another origin, and requests keep
 *   a real `Origin` header (`no-referrer` would make same-origin POSTs send `Origin: null`, which the
 *   API's Origin check rejects under the one-host topology).
 */
const SECURITY_HEADERS = [
  { key: "Content-Security-Policy", value: "frame-ancestors 'none'" },
  { key: "X-Frame-Options", value: "DENY" },
  { key: "X-Content-Type-Options", value: "nosniff" },
  { key: "Referrer-Policy", value: "strict-origin-when-cross-origin" },
];

const nextConfig: NextConfig = {
  // Defaults from create-next-app 16.4: Cache Components and partial link prefetching.
  cacheComponents: true,
  partialPrefetching: true,
  poweredByHeader: false,
  async headers() {
    return [{ source: "/:path*", headers: SECURITY_HEADERS }];
  },
  turbopack: {
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
};

export default withNextIntl(nextConfig);
