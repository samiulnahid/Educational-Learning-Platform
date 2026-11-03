// `npm run dev`: starts `next dev` on PORT, or on DEFAULT_DEV_PORT when PORT is unset.
// Extra arguments are passed through (`npm run dev -- --webpack`).
// An explicit `-p/--port` argument still wins over PORT, as in the Next.js CLI.

import { spawn } from "node:child_process";
import { createRequire } from "node:module";
import { DEFAULT_DEV_PORT, resolvePort } from "./ports.mjs";

const require = createRequire(import.meta.url);
const nextBin = require.resolve("next/dist/bin/next");

let port;
try {
  port = resolvePort("PORT", DEFAULT_DEV_PORT);
} catch (error) {
  console.error(error instanceof Error ? error.message : error);
  process.exit(1);
}

const child = spawn(process.execPath, [nextBin, "dev", ...process.argv.slice(2)], {
  stdio: "inherit",
  env: { ...process.env, PORT: String(port) },
});

for (const signal of ["SIGINT", "SIGTERM"]) {
  process.on(signal, () => child.kill(signal));
}

child.on("exit", (code, signal) => {
  process.exit(code ?? (signal ? 1 : 0));
});
