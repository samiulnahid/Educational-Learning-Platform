import { z } from "@/lib/zod";

/**
 * Browser-safe environment variables. Everything here is embedded in the client bundle at build
 * time, so it must never contain a secret. Server-only variables live in `env.server.ts`.
 *
 * `process.env.NEXT_PUBLIC_*` must be referenced literally so Next.js can inline the values.
 * Validation is lazy: pages that never call the API keep working when the API URL is not set,
 * and the first API call fails with a clear message instead.
 */
const publicEnvSchema = z.object({
  NEXT_PUBLIC_API_BASE_URL: z.url({ message: "NEXT_PUBLIC_API_BASE_URL must be an absolute URL" }),
});

const siteUrlSchema = z.url().optional();

export type PublicEnv = z.infer<typeof publicEnvSchema>;

let cachedPublicEnv: PublicEnv | undefined;

export function getPublicEnv(): PublicEnv {
  cachedPublicEnv ??= parseEnv(publicEnvSchema, {
    NEXT_PUBLIC_API_BASE_URL: process.env.NEXT_PUBLIC_API_BASE_URL,
  });
  return cachedPublicEnv;
}

/**
 * The configured API base URL for display (e.g. diagnostics), or `undefined` when it is missing or
 * invalid. Unlike `getPublicEnv()` it never throws; API calls still go through `getPublicEnv()`.
 */
export function getConfiguredApiBaseUrl(): string | undefined {
  const value = publicEnvSchema.shape.NEXT_PUBLIC_API_BASE_URL.safeParse(
    process.env.NEXT_PUBLIC_API_BASE_URL,
  );
  return value.success ? value.data : undefined;
}

/** The public site origin, used as the metadata base for absolute URLs. Optional in development. */
export function getSiteUrl(): URL | undefined {
  const value = siteUrlSchema.safeParse(process.env.NEXT_PUBLIC_SITE_URL || undefined);
  return value.success && value.data ? new URL(value.data) : undefined;
}

export function parseEnv<T extends z.ZodType>(
  schema: T,
  values: Record<string, unknown>,
): z.infer<T> {
  const result = schema.safeParse(values);
  if (!result.success) {
    const problems = result.error.issues.map((issue) => `- ${issue.message}`).join("\n");
    throw new Error(
      `Invalid environment configuration:\n${problems}\n` +
        "Copy the frontend section of the root .env.example into frontend/.env.local.",
    );
  }
  return result.data;
}
