import { getLocaleFallback } from "@/config/env.server";

/**
 * Startup validation (Node.js runtime only). Fails fast on invalid server configuration: the process
 * exits with an error instead of staying up without serving, so a misconfigured deployment stops at
 * startup rather than failing on requests.
 */
try {
  getLocaleFallback();
} catch (error) {
  console.error(error instanceof Error ? error.message : error);
  process.exit(1);
}
