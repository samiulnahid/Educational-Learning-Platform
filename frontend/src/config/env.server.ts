import "server-only";

import { z } from "zod";

import { parseEnv } from "@/config/env";

/**
 * Server-only environment variables. The `server-only` import makes the build fail if this module
 * is ever imported into a Client Component, so these values can never reach the browser.
 */
const serverEnvSchema = z.object({
  API_INTERNAL_URL: z.url({ message: "API_INTERNAL_URL must be an absolute URL" }),
});

export type ServerEnv = z.infer<typeof serverEnvSchema>;

let cachedServerEnv: ServerEnv | undefined;

export function getServerEnv(): ServerEnv {
  cachedServerEnv ??= parseEnv(serverEnvSchema, {
    API_INTERNAL_URL: process.env.API_INTERNAL_URL,
  });
  return cachedServerEnv;
}
