import { z } from "zod";

/**
 * The project's Zod entry point: every frontend module imports `z` from here, never from "zod" directly (guarded by
 * tests/unit/zod-jitless.spec.ts).
 *
 * Zod without JIT compilation (S2.7 step 2). By default Zod 4 probes, when the first object schema is constructed,
 * whether `new Function` is allowed (inside a try/catch) and, if so, compiles object parsers with it. The frontend
 * Content Security Policy has no `'unsafe-eval'`: the probe alone produces a CSP violation report, and where it
 * succeeds (Report-Only) parsing runs generated code. `jitless` skips both the probe and the code generation; results
 * are identical, only Zod's internal strategy differs. It must be set before any schema is constructed (Zod reads it
 * at construction), which importing `z` from this module guarantees: ES modules run their imports first.
 */
z.config({ jitless: true });

export { z };
