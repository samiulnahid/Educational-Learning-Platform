import Link from "next/link";
import { ArrowLeftIcon } from "lucide-react";

import { SiteLogo } from "@/components/layouts/site-logo";
import { MAIN_CONTENT_ID, SkipLink } from "@/components/layouts/skip-link";

export default function AuthLayout({ children }: { children: React.ReactNode }) {
  return (
    <div className="flex min-h-dvh flex-col bg-secondary/40">
      <SkipLink />
      <header className="page-container flex h-16 items-center justify-between">
        <SiteLogo />
        <Link
          href="/"
          className="inline-flex items-center gap-1.5 text-sm font-medium text-muted-foreground hover:text-foreground"
        >
          <ArrowLeftIcon className="size-4" aria-hidden="true" />
          Back to website
        </Link>
      </header>
      <main
        id={MAIN_CONTENT_ID}
        tabIndex={-1}
        className="flex flex-1 items-start justify-center px-4 py-8 outline-none sm:items-center sm:py-12"
      >
        <div className="w-full max-w-md">{children}</div>
      </main>
    </div>
  );
}
