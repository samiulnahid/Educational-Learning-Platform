"use client";

import { type ReactNode, useState } from "react";
import { QueryClientProvider } from "@tanstack/react-query";

import { leaveEndedSession } from "@/lib/auth/session-ended";
import { createQueryClient } from "@/lib/query-client";

/**
 * Composition root for client-side providers, rendered once by the root layout, so that layouts
 * never nest providers themselves. Further providers (for example a theme provider when the
 * dark-mode toggle is introduced) are added here when a step needs them.
 *
 * The query client is created once per browser page (and once per server render), never shared
 * between requests or users. A query or mutation that fails because the session ended sends the
 * user to the login page (panels only).
 */
export function Providers({ children }: { children: ReactNode }) {
  const [queryClient] = useState(() => createQueryClient({ onSessionEnded: leaveEndedSession }));
  return <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>;
}
