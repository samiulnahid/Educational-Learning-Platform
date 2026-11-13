"use client";

import { useEffect, useEffectEvent } from "react";
import { flushSync } from "react-dom";

/**
 * Clears sensitive state when the document is hidden by a navigation, and again if it is restored from the browser's
 * back/forward cache (S2.5, review safeguard). `pagehide` commits the cleanup synchronously (`flushSync`), so a page
 * frozen in the cache keeps no secret in its DOM; `pageshow` with `persisted` repeats it in case the page was frozen
 * before React rendered. Client-side navigations unmount the components instead, which drops their state as well.
 * Normal navigation is unaffected: the cleanup only removes state that a new visit would not show anyway.
 */
export function usePageHideCleanup(clear: () => void) {
  const onClear = useEffectEvent(clear);
  useEffect(() => {
    const hide = () => flushSync(() => onClear());
    const show = (event: PageTransitionEvent) => {
      if (event.persisted) onClear();
    };
    window.addEventListener("pagehide", hide);
    window.addEventListener("pageshow", show);
    return () => {
      window.removeEventListener("pagehide", hide);
      window.removeEventListener("pageshow", show);
    };
  }, []);
}
