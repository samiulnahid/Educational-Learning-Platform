"use client";

import { LoadingState } from "@/components/shared/loading-state";

// A Client Component on purpose: loading.tsx receives no params, so a server render could not know
// the locale (setRequestLocale) and would fall back to reading the request, which breaks static
// prerendering. On the client, LoadingState reads its label from NextIntlClientProvider.
export default function Loading() {
  return <LoadingState fullScreen />;
}
