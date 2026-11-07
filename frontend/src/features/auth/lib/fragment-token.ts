"use client";

import { useEffect, useRef, useState } from "react";

/**
 * Account tokens (password reset, invitation) from email links (S1.7c, security-zone §5.8).
 *
 * The API puts them in the URL fragment (`/{lang}/reset-password#token=…`), which browsers never send
 * to servers or in `Referer` headers. The page reads the token ONCE after mounting, removes the
 * fragment from the address bar at once (`history.replaceState`), and keeps the token in memory only:
 * never in storage, the DOM, a query string or a log. It travels only in the body of the one POST
 * that uses it. A reload therefore loses it, by design: the user opens the link again.
 */

/** Account tokens are base64url (43 characters); the API rejects anything over 128. */
const TOKEN_PATTERN = /^[A-Za-z0-9_-]{1,128}$/;

/** The `token` of a fragment such as `#token=abc`, if it is a well-formed account token. */
export function readTokenFromHash(hash: string): string | undefined {
  if (!hash.startsWith("#")) return undefined;
  const token = new URLSearchParams(hash.slice(1)).get("token");
  return token !== null && TOKEN_PATTERN.test(token) ? token : undefined;
}

export type FragmentTokenStatus =
  /** Before mounting (server render, prerender): the fragment is not known yet. */
  | "reading"
  /** No usable token in the URL (none, malformed, or the page was reloaded after reading it). */
  | "missing"
  /** A token was read; `tokenRef.current` holds it. */
  | "ready";

export type FragmentToken = {
  status: FragmentTokenStatus;
  /** Incremented when another link is opened in the same tab: the flow starts over for it. */
  generation: number;
};

/** Reads the fragment's token and removes ANY fragment (valid or not) from the address bar. */
function takeFragmentToken(): { hadFragment: boolean; token: string | undefined } {
  const { hash, pathname, search } = window.location;
  const token = readTokenFromHash(hash);
  // The address bar, history and bookmarks keep no token. (replaceState fires no hashchange.)
  if (hash) window.history.replaceState(null, "", `${pathname}${search}`);
  return { hadFragment: hash !== "", token };
}

/**
 * Reads the fragment token and clears the fragment, on page load and whenever another link is opened
 * in the same tab (a fragment-only navigation does not reload the page). The token itself is returned
 * in a ref, so it is never rendered; the status says which state to show.
 */
export function useFragmentToken() {
  const tokenRef = useRef<string | undefined>(undefined);
  const read = useRef(false);
  const [state, setState] = useState<FragmentToken>({ status: "reading", generation: 0 });

  useEffect(() => {
    // Once per page load (React's development double effect would otherwise find the fragment gone).
    if (!read.current) {
      read.current = true;
      tokenRef.current = takeFragmentToken().token;
    }
    setState((current) => ({
      status: tokenRef.current ? "ready" : "missing",
      generation: current.generation,
    }));

    const onHashChange = () => {
      const { hadFragment, token } = takeFragmentToken();
      if (!hadFragment) return;
      tokenRef.current = token;
      setState((current) => ({
        status: token ? "ready" : "missing",
        generation: current.generation + 1,
      }));
    };
    window.addEventListener("hashchange", onHashChange);
    return () => window.removeEventListener("hashchange", onHashChange);
  }, []);

  return { state, tokenRef };
}
