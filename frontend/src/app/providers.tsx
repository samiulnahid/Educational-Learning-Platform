"use client";

import type { ReactNode } from "react";

/**
 * Composition root for client-side providers, rendered once by the root layout.
 * It is intentionally empty in the foundation step. Providers are added here when a step needs
 * them (for example the TanStack Query client for API integration, or a theme provider when the
 * dark-mode toggle is introduced), so that layouts never nest providers themselves.
 */
export function Providers({ children }: { children: ReactNode }) {
  return children;
}
