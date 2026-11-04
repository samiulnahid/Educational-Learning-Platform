/**
 * Runs once when the Next.js server starts. Node.js-only checks live in `instrumentation-node.ts`
 * (imported only in the Node.js runtime, so the Edge build never includes Node APIs).
 */
export async function register() {
  if (process.env.NEXT_RUNTIME === "nodejs") {
    await import("./instrumentation-node");
  }
}
