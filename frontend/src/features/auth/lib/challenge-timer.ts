"use client";

import { useEffect, useState } from "react";

import type { TwoFactorChallenge } from "@/services/two-factor";

/**
 * The local countdown of a two-factor step (S2.5, review M2). The API is the authority: it ends a challenge 5 minutes
 * after the correct password (absolute, `auth.two_factor_challenge_invalid` afterwards). The browser only shortens the
 * wait for an obviously ended step, and must never end a valid one early, so it never compares the API's `expiresAt`
 * with the device's wall clock (a clock several minutes fast would end every step at once). Instead the countdown
 * starts when the `202` answer is received and runs on the monotonic `performance.now()`, capped at the policy
 * lifetime. The API issued the challenge before answering, so this local deadline is never earlier than the real one.
 * Without a monotonic clock, or with the countdown already exhausted, nothing ends locally: the API decides.
 */

/** The S2.5-3 challenge lifetime (the backend's `TwoFactorPolicy.ChallengeLifetime`); the local cap, never longer. */
export const CHALLENGE_LIFETIME_MS = 5 * 60_000;

/**
 * A challenge as the login form holds it: the API's answer plus when it was received (`monotonicNow()`, or `null`).
 * `expiresAt` is kept as received; it is not used for the local countdown (it is the API's wall-clock time).
 */
export type ReceivedChallenge = TwoFactorChallenge & { receivedAt: number | null };

/** Milliseconds on the monotonic clock, or `null` where none is available. */
export function monotonicNow(): number | null {
  return typeof performance !== "undefined" && typeof performance.now === "function"
    ? performance.now()
    : null;
}

/**
 * What is left of the local countdown, or `null` when it cannot be established reliably (no receipt time, no
 * monotonic clock, or a clock that went backwards). A non-positive value means the countdown is exhausted.
 */
export function localTimeLeft(receivedAt: number | null, now: number | null): number | null {
  if (receivedAt === null || now === null) return null;
  if (!Number.isFinite(receivedAt) || !Number.isFinite(now) || now < receivedAt) return null;
  return CHALLENGE_LIFETIME_MS - (now - receivedAt);
}

/**
 * `true` once the local countdown of a step received at `receivedAt` (a `monotonicNow()` value) has run out. A
 * countdown that is unavailable or already exhausted when the step is shown never ends the step locally.
 */
export function useChallengeExpiry(receivedAt: number | null): boolean {
  const [expired, setExpired] = useState(false);
  useEffect(() => {
    const left = localTimeLeft(receivedAt, monotonicNow());
    if (left === null || left <= 0) return;
    // Timers may fire late (background tabs, sleep), never early: a late local end only defers to the API.
    const timer = window.setTimeout(() => setExpired(true), left);
    return () => window.clearTimeout(timer);
  }, [receivedAt]);
  return expired;
}
