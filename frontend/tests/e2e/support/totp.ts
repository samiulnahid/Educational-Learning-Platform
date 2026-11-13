import { createHmac } from "node:crypto";

/**
 * RFC 6238 TOTP for the e2e tests (SHA-1, 6 digits, 30 s), from the stub's FAKE test secrets only.
 * The stub (like the API) accepts the current time step and one on either side, each step once; so
 * a test that needs several codes takes them with `nextCode`, which never repeats a step.
 */

const BASE32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
const lastUsed = new Map<string, number>();

function fromBase32(text: string) {
  let bits = 0;
  let value = 0;
  const out: number[] = [];
  for (const char of text) {
    value = (value << 5) | BASE32.indexOf(char);
    bits += 5;
    if (bits >= 8) {
      out.push((value >>> (bits - 8)) & 255);
      bits -= 8;
    }
  }
  return Buffer.from(out);
}

export function totpAt(secret: string, step: number) {
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(step));
  const hmac = createHmac("sha1", fromBase32(secret)).update(counter).digest();
  const offset = hmac[hmac.length - 1]! & 15;
  return String((hmac.readUInt32BE(offset) & 0x7fffffff) % 1_000_000).padStart(6, "0");
}

const currentStep = () => Math.floor(Date.now() / 30_000);

/** A code the stub accepts now and that this test process has not used yet (waits if needed). */
export async function nextCode(secret: string) {
  for (;;) {
    const now = currentStep();
    const step = Math.max(now, (lastUsed.get(secret) ?? -Infinity) + 1);
    if (step <= now + 1) {
      lastUsed.set(secret, step);
      return totpAt(secret, step);
    }
    await new Promise((resolve) => setTimeout(resolve, 1_000));
  }
}

/** A well-formed code the stub rejects (none of the accepted steps). */
export function wrongCode(secret: string) {
  const now = currentStep();
  const valid = new Set([now - 1, now, now + 1, now + 2].map((step) => totpAt(secret, step)));
  for (let n = 0; ; n++) {
    const candidate = String(n).padStart(6, "0");
    if (!valid.has(candidate)) return candidate;
  }
}
