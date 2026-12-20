import {
  RATE_LIMIT_EXCEEDED,
  SUBSCRIPTION_REQUIRED,
  VIDEO_PLAYBACK_NOT_READY,
  VIDEO_PROVIDER_UNAVAILABLE,
} from "@/features/student-content/api";
import { isApiError } from "@/lib/api/errors";

/** The Student reader of one lesson (C.2). */
export const myContentItemHref = (itemId: string) => `/student/content/${itemId}`;

/** Whether the API answered that the lesson needs a subscription (`403 content.subscription_required`). */
export function isSubscriptionRequired(error: unknown): boolean {
  return isApiError(error) && error.status === 403 && error.code === SUBSCRIPTION_REQUIRED;
}

/** L3.2b-1: the message (under `studentAcademic.content.playErrors`) for a refused playback request. */
export type PlaybackProblem =
  "locked" | "unavailable" | "notReady" | "providerUnavailable" | "tooMany" | "error";

export function playbackProblem(error: unknown): PlaybackProblem {
  if (!isApiError(error)) return "error";
  if (isSubscriptionRequired(error)) return "locked";
  if (error.status === 404) return "unavailable";
  if (error.status === 422 && error.code === VIDEO_PLAYBACK_NOT_READY) return "notReady";
  if (error.status === 503 && error.code === VIDEO_PROVIDER_UNAVAILABLE)
    return "providerUnavailable";
  if (error.status === 429 && error.code === RATE_LIMIT_EXCEEDED) return "tooMany";
  return "error";
}

/**
 * The Cloudflare Stream playback host: `customer-<code>.cloudflarestream.com`, with the customer code the API accepts
 * (1 to 64 lowercase letters and digits). Anchored, so a lookalike such as `cloudflarestream.com.attacker.example` or
 * `customer-a.cloudflarestream.com.evil.test` never matches.
 */
const CLOUDFLARE_STREAM_HOST = /^customer-[a-z0-9]{1,64}\.cloudflarestream\.com$/;

/**
 * Whether a playback address can be opened (defense in depth: the address comes from our API). Only an `https:`
 * address on a Cloudflare Stream playback host, on the default port and without credentials; anything else, a
 * malformed address and the development fake's included, is shown as the placeholder and never linked.
 */
export function isOpenablePlayback(playback: { provider: string; url: string }): boolean {
  if (playback.provider === "Fake") return false;
  let url: URL;
  try {
    // Not URL.canParse: older mobile browsers lack it.
    url = new URL(playback.url);
  } catch {
    return false;
  }
  return (
    url.protocol === "https:" &&
    url.port === "" &&
    url.username === "" &&
    url.password === "" &&
    CLOUDFLARE_STREAM_HOST.test(url.hostname)
  );
}
