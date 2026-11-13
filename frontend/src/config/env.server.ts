import "server-only";

import { z } from "@/lib/zod";

import { getPublicEnv, parseEnv } from "@/config/env";
import { LOCALES, type Locale } from "@/i18n/locales";

/**
 * Server-only environment variables. The `server-only` import makes the build fail if this module
 * is ever imported into a Client Component, so these values can never reach the browser.
 *
 * `API_INTERNAL_URL` is optional: set it when the Next.js server reaches the API through a private
 * address (for example inside Docker). When unset, Server Components use `NEXT_PUBLIC_API_BASE_URL`,
 * so local development needs a single API URL.
 */
const serverEnvSchema = z.object({
  API_INTERNAL_URL: z.url({ message: "API_INTERNAL_URL must be an absolute URL" }).optional(),
});

export type ServerEnv = {
  /** Base URL that Server Components use for API calls. */
  apiBaseUrl: string;
};

let cachedServerEnv: ServerEnv | undefined;

export function getServerEnv(): ServerEnv {
  if (!cachedServerEnv) {
    const env = parseEnv(serverEnvSchema, {
      API_INTERNAL_URL: process.env.API_INTERNAL_URL || undefined,
    });
    cachedServerEnv = {
      apiBaseUrl: env.API_INTERNAL_URL ?? getPublicEnv().NEXT_PUBLIC_API_BASE_URL,
    };
  }
  return cachedServerEnv;
}

/**
 * Development-only pages (`/dev/*`, e.g. the API connection check). Always on in `next dev`; in a
 * production build only when `ENABLE_DEV_PAGES=true` is set at build time (the e2e run does this).
 */
export function areDevPagesEnabled(): boolean {
  return process.env.NODE_ENV !== "production" || process.env.ENABLE_DEV_PAGES === "true";
}

const localeFallbackSchema = z.object({
  LOCALE_FALLBACK: z.enum(LOCALES, {
    message: `LOCALE_FALLBACK must be set to one of: ${LOCALES.join(", ")}`,
  }),
});

let cachedLocaleFallback: Locale | undefined;

/**
 * Language used when the platform default cannot be read from the API (API down or slow). Keep it
 * equal to the initial platform default. Validated at server start by `src/instrumentation.ts`.
 */
export function getLocaleFallback(): Locale {
  cachedLocaleFallback ??= parseEnv(localeFallbackSchema, {
    LOCALE_FALLBACK: process.env.LOCALE_FALLBACK,
  }).LOCALE_FALLBACK;
  return cachedLocaleFallback;
}
