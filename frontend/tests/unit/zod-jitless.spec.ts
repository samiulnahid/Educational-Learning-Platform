import { readdirSync, readFileSync, statSync } from "node:fs";
import path from "node:path";

import { expect, test } from "@playwright/test";

import { z } from "@/lib/zod";
// Module-level schemas, constructed at import (after @/lib/zod set jitless).
import { parseChallenge, parseSetup } from "@/services/two-factor";

/**
 * S2.7 step 2 and review correction L4: Zod runs without `new Function` in the frontend (the CSP has no
 * 'unsafe-eval'). Zod decides when an object schema is constructed, so `jitless` must be set before any schema exists:
 * every module imports `z` from `@/lib/zod`, which sets it first. Zod's ahead-of-time compiler (`z.compile`,
 * `z.withParser`, `import "zod/compile"`) generates code with `new Function` regardless of `jitless`, so it is
 * forbidden everywhere.
 */

const SRC = path.resolve(__dirname, "../../src");
const ENTRY = "lib/zod.ts";

const ZOD = String.raw`zod(?:\/[^"'\x60]*)?`;
const RULES: [string, RegExp][] = [
  [
    "static import",
    new RegExp(String.raw`\b(?:import|export)\b[^;]*?\bfrom\s*["'\x60]${ZOD}["'\x60]`),
  ],
  ["side-effect import", new RegExp(String.raw`\bimport\s*["'\x60]${ZOD}["'\x60]`)],
  ["dynamic import", new RegExp(String.raw`\bimport\s*\(\s*["'\x60]${ZOD}["'\x60]`)],
  ["require", new RegExp(String.raw`\brequire\s*\(\s*["'\x60]${ZOD}["'\x60]`)],
];
const EVERYWHERE: [string, RegExp][] = [
  ["zod/compile", /["'`]zod\/compile["'`]/],
  ["z.compile / z.withParser", /\bz\s*(?:\?\.|\.)\s*(?:compile|withParser)\b/],
  ["z['compile']", /\bz\s*\[\s*["'`](?:compile|withParser)["'`]\s*\]/],
  ["destructured compile", /\{[^}]*\b(?:compile|withParser)\b[^}]*\}\s*=\s*z\b/],
];

/** What a source file does wrong with Zod (an empty list is fine). */
function zodViolations(source: string, isEntry = false): string[] {
  return [...(isEntry ? [] : RULES), ...EVERYWHERE]
    .filter(([, rule]) => rule.test(source))
    .map(([name]) => name);
}

function sourceFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((name) => {
    const full = path.join(dir, name);
    if (statSync(full).isDirectory()) return sourceFiles(full);
    return /\.(ts|tsx|js|jsx|mjs|cjs)$/.test(name) ? [full] : [];
  });
}

test("no module imports zod directly or uses Zod's compiler; @/lib/zod is the only entry point", () => {
  const problems = sourceFiles(SRC).flatMap((file) => {
    const relative = path.relative(SRC, file).replaceAll("\\", "/");
    return zodViolations(readFileSync(file, "utf8"), relative === ENTRY).map(
      (rule) => `${relative}: ${rule}`,
    );
  });
  expect(problems).toEqual([]);
});

test.describe("the guard itself (regression cases)", () => {
  for (const [source, expected] of [
    ['import { z } from "zod";', ["static import"]],
    ["import { z } from 'zod/v4';", ["static import"]],
    ['import type { ZodType } from "zod";', ["static import"]],
    ['export { z } from "zod";', ["static import"]],
    ['import {\n  z,\n  type ZodType,\n} from "zod/mini";', ["static import"]],
    ['import "zod";', ["side-effect import"]],
    ['const m = await import("zod");', ["dynamic import"]],
    ["const m = await import(`zod/v4/core`);", ["dynamic import"]],
    ['const m = require("zod");', ["require"]],
    ['import "zod/compile";', ["side-effect import", "zod/compile"]],
    ['const c = await import("zod/compile");', ["dynamic import", "zod/compile"]],
    ["const parse = z.compile(schema);", ["z.compile / z.withParser"]],
    ["const parse = z?.compile(schema);", ["z.compile / z.withParser"]],
    ["const s = z.withParser(schema, parser);", ["z.compile / z.withParser"]],
    ['const c = z["compile"];', ["z['compile']"]],
    ["const { compile } = z;", ["destructured compile"]],
  ] as const) {
    test(`flags ${JSON.stringify(source)}`, () => {
      expect(zodViolations(source)).toEqual(expected);
    });
  }

  for (const source of [
    'import { z } from "@/lib/zod";',
    'import { zodResolver } from "@hookform/resolvers/zod";', // the resolver package, not zod itself
    'const zodiac = "zod";',
    "const re = /x/; re.compile('y');", // RegExp#compile is not Zod's
    "const template = compileTemplate(z.object({}));",
  ]) {
    test(`allows ${JSON.stringify(source)}`, () => {
      expect(zodViolations(source)).toEqual([]);
    });
  }

  test("the entry point may import zod, but not its compiler", () => {
    expect(zodViolations('import { z } from "zod";', true)).toEqual([]);
    expect(zodViolations('import "zod/compile";', true)).toEqual(["zod/compile"]);
  });
});

test("constructing and parsing schemas never calls Function (no CSP eval)", () => {
  const RealFunction = globalThis.Function;
  let calls = 0;
  globalThis.Function = new Proxy(RealFunction, {
    apply(target, thisArg, args) {
      calls++;
      return Reflect.apply(target, thisArg, args);
    },
    construct(target, args) {
      calls++;
      return Reflect.construct(target, args);
    },
  });
  try {
    expect(z.config().jitless).toBe(true);
    // Parsing with a module-level schema would compile a parser with `new Function` if it had been constructed
    // before jitless was set; schemas constructed now are checked too.
    const schema = z.object({ a: z.string(), b: z.object({ c: z.number() }) });
    for (let i = 0; i < 5; i++) {
      expect(schema.parse({ a: "x", b: { c: i } })).toEqual({ a: "x", b: { c: i } });
    }
    expect(parseChallenge({ step: "verify", expiresAt: "2026-11-13T10:05:00Z" }).step).toBe(
      "verify",
    );
    expect(() => parseSetup({})).toThrow();
    expect(calls).toBe(0);
  } finally {
    globalThis.Function = RealFunction;
  }
});
