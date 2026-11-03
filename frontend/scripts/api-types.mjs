// `npm run api:types`: regenerates src/lib/api/schema.ts from the running API's OpenAPI document.
//
// Source URL, in order: OPENAPI_URL, then `${NEXT_PUBLIC_API_BASE_URL}/swagger/v1/swagger.json`
// (read from the shell or frontend/.env.local). The API must run in Development (Swagger enabled).
// The output is deterministic for a given API contract, so the generated file is committed and a
// diff after regeneration means the backend contract changed.

import { writeFile } from "node:fs/promises";
import { fileURLToPath } from "node:url";
import nextEnv from "@next/env";
import openapiTS, { astToString } from "openapi-typescript";

const frontendDir = fileURLToPath(new URL("..", import.meta.url));
const outputFile = fileURLToPath(new URL("../src/lib/api/schema.ts", import.meta.url));

nextEnv.loadEnvConfig(frontendDir, true, { info: () => {}, error: console.error });

const apiBaseUrl = process.env.NEXT_PUBLIC_API_BASE_URL;
const source =
  process.env.OPENAPI_URL ||
  (apiBaseUrl ? new URL("swagger/v1/swagger.json", withTrailingSlash(apiBaseUrl)).href : undefined);

if (!source) {
  console.error("Set NEXT_PUBLIC_API_BASE_URL (frontend/.env.local) or OPENAPI_URL.");
  process.exit(1);
}

try {
  const ast = await openapiTS(new URL(source));
  const header =
    "// GENERATED FILE: do not edit by hand. Regenerate with `npm run api:types` (frontend/).\n" +
    "// Source: the API's OpenAPI document (/swagger/v1/swagger.json).\n\n";
  await writeFile(outputFile, header + astToString(ast), "utf8");
  console.log(`API types written to src/lib/api/schema.ts (from ${source})`);
} catch (error) {
  console.error(`Could not generate API types from ${source}. Is the API running in Development?`);
  console.error(error instanceof Error ? error.message : error);
  process.exit(1);
}

function withTrailingSlash(url) {
  return url.endsWith("/") ? url : `${url}/`;
}
