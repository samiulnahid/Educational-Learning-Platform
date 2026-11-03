import type { Metadata } from "next";
import Link from "next/link";
import { CompassIcon } from "lucide-react";

import { SiteLogo } from "@/components/layouts/site-logo";
import { Button } from "@/components/ui/button";

export const metadata: Metadata = {
  title: "Page not found",
  robots: { index: false },
};

export default function NotFound() {
  return (
    <div className="flex min-h-dvh flex-col">
      <header className="page-container flex h-16 items-center">
        <SiteLogo />
      </header>
      <main className="page-container flex flex-1 items-center justify-center py-12">
        <div className="max-w-md text-center">
          <div className="mx-auto mb-6 flex size-14 items-center justify-center rounded-full bg-secondary text-secondary-foreground">
            <CompassIcon className="size-7" aria-hidden="true" />
          </div>
          <p className="text-sm font-semibold text-primary">404</p>
          <h1 className="mt-2 text-3xl font-semibold">Page not found</h1>
          <p className="mt-3 text-muted-foreground">
            The page you are looking for doesn&apos;t exist or may have moved.
          </p>
          <div className="mt-8 flex justify-center">
            <Button asChild size="lg">
              <Link href="/">Go to homepage</Link>
            </Button>
          </div>
        </div>
      </main>
    </div>
  );
}
