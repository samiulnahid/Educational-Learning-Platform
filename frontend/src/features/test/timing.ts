/**
 * Display-only time helpers of a test attempt (L6.1). The server's clock is the only authority: the deadline comes from
 * the API, and the countdown here is corrected by the offset between the server's `serverNow` and the browser's clock
 * when the attempt was read. When it reaches zero the page asks the server again; it never ends an attempt itself.
 */

/** The browser clock's offset from the server's (ms): add it to `Date.now()` to estimate the server's time. */
export function serverOffset(serverNow: string, receivedAt: number): number {
  const server = Date.parse(serverNow);
  return Number.isFinite(server) ? server - receivedAt : 0;
}

/** Milliseconds left until the deadline at the browser time `clientNow` (never negative). */
export function remainingMs(deadlineAt: string, offset: number, clientNow: number): number {
  const deadline = Date.parse(deadlineAt);
  if (!Number.isFinite(deadline)) return 0;
  return Math.max(0, deadline - (clientNow + offset));
}

/** "h:mm:ss" (or "m:ss" under an hour), Western digits, rounded up so 0:00 means the deadline has come. */
export function formatRemaining(ms: number): string {
  const total = Math.ceil(Math.max(0, ms) / 1000);
  const hours = Math.floor(total / 3600);
  const minutes = Math.floor((total % 3600) / 60);
  const seconds = total % 60;
  const two = (value: number) => String(value).padStart(2, "0");
  return hours > 0 ? `${hours}:${two(minutes)}:${two(seconds)}` : `${minutes}:${two(seconds)}`;
}

/** The countdown is shown as urgent in the last five minutes. */
export const URGENT_MS = 5 * 60 * 1000;

export type SaveStatus = "saving" | "saved" | "failed";

/**
 * Saves each key's latest value (an MCQ question's selection; L6.3: a CQ part's text), one request at a time per key, in
 * order: a change made while a save is in flight is sent after it (only the latest), so an older value can never
 * overwrite a newer one. Different keys save independently. `stop()` drops what is queued (the attempt has finished or
 * the page unmounted); `resume()` accepts changes again.
 */
export function createAutosaver<K extends string | number = number, V = string[]>(
  save: (key: K, value: V) => Promise<void>,
  onStatus: (key: K, status: SaveStatus, error?: unknown) => void,
) {
  const inFlight = new Set<K>();
  const pending = new Map<K, V>();
  let stopped = false;

  const run = async (key: K, value: V) => {
    inFlight.add(key);
    onStatus(key, "saving");
    let failure: unknown;
    let failed = false;
    try {
      await save(key, value);
    } catch (error) {
      failed = true;
      failure = error;
    }
    inFlight.delete(key);
    if (stopped) return;
    if (pending.has(key)) {
      const next = pending.get(key) as V;
      pending.delete(key);
      void run(key, next);
      return;
    }
    onStatus(key, failed ? "failed" : "saved", failure);
  };

  return {
    change(key: K, value: V) {
      if (stopped) return;
      // Arrays are copied so a later change of the caller's array never alters a queued value.
      const copy = (Array.isArray(value) ? [...(value as unknown[])] : value) as V;
      if (inFlight.has(key)) {
        pending.set(key, copy);
        onStatus(key, "saving");
        return;
      }
      void run(key, copy);
    },
    /** Whether any save is in flight or queued. */
    busy: () => inFlight.size > 0 || pending.size > 0,
    stop() {
      stopped = true;
      pending.clear();
    },
    /** Accepts changes again (a component mounted again, e.g. React's development double mount). */
    resume() {
      stopped = false;
    },
  };
}
