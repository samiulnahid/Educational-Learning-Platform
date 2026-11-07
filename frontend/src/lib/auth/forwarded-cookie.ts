import { ACCESS_TOKEN_COOKIE } from "@/lib/auth/constants";

/** A compact JWS (header.payload.signature, base64url): anything else is never forwarded. */
const ACCESS_TOKEN_PATTERN = /^[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+$/;
const ACCESS_TOKEN_MAX_LENGTH = 4096;

/**
 * The `Cookie` header the Next.js server sends to the API for an authenticated read: the access
 * token only, and only when it is well-formed (so a crafted cookie value can never inject other
 * cookies or headers). `undefined` means: send the request without credentials.
 *
 * Never `lp_rt` (the API scopes it to /api/v1/auth, so the Next.js server does not even receive it),
 * `lp_csrf`, `lp_locale` or any other cookie.
 */
export function accessTokenCookieHeader(accessToken: string | undefined): string | undefined {
  if (accessToken === undefined || accessToken.length > ACCESS_TOKEN_MAX_LENGTH) return undefined;
  return ACCESS_TOKEN_PATTERN.test(accessToken)
    ? `${ACCESS_TOKEN_COOKIE}=${accessToken}`
    : undefined;
}
