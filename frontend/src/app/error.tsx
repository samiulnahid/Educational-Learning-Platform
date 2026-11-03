"use client";

import { RouteError } from "@/components/shared/route-error";

export default function RootError({ error, retry }: { error: unknown; retry: () => void }) {
  return (
    <main className="page-container flex min-h-dvh items-center justify-center py-12">
      <RouteError error={error} retry={retry} className="w-full max-w-lg" />
    </main>
  );
}
