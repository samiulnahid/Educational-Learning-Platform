import type { Metadata } from "next";
import { notFound } from "next/navigation";

import { MAIN_CONTENT_ID, SkipLink } from "@/components/layouts/skip-link";
import { areDevPagesEnabled } from "@/config/env.server";

export const metadata: Metadata = {
  title: "Developer tools",
  robots: { index: false, follow: false },
};

/** Developer-only area. Returns 404 unless dev pages are enabled (see `areDevPagesEnabled`). */
export default function DevLayout({ children }: { children: React.ReactNode }) {
  if (!areDevPagesEnabled()) {
    notFound();
  }

  return (
    <>
      <SkipLink />
      <main id={MAIN_CONTENT_ID} tabIndex={-1} className="page-container py-10 outline-none">
        {children}
      </main>
    </>
  );
}
