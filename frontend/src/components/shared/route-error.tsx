"use client";

import { useEffect } from "react";
import Link from "next/link";

import { ErrorState } from "@/components/shared/error-state";
import { Button } from "@/components/ui/button";
import { getUserFacingMessage } from "@/lib/api/errors";

type RouteErrorProps = {
  /** The value thrown inside the route segment (Next.js passes `unknown`). */
  error: unknown;
  retry: () => void;
  homeHref?: string;
  homeLabel?: string;
  className?: string;
};

/**
 * Body of the `error.tsx` route boundaries. Shows a friendly message and, for server errors, the
 * Next.js digest as a support reference. Error details stay in the console and server logs.
 */
export function RouteError({
  error,
  retry,
  homeHref = "/",
  homeLabel = "Go to homepage",
  className,
}: RouteErrorProps) {
  useEffect(() => {
    console.error(error);
  }, [error]);

  const digest =
    error instanceof Error && "digest" in error && typeof error.digest === "string"
      ? error.digest
      : undefined;

  return (
    <ErrorState
      headingLevel="h1"
      className={className}
      message={getUserFacingMessage(error)}
      reference={digest}
      onRetry={retry}
      actions={
        <Button asChild variant="outline">
          <Link href={homeHref}>{homeLabel}</Link>
        </Button>
      }
    />
  );
}
