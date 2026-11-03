import type { ReactNode } from "react";
import { CircleAlertIcon, RotateCcwIcon } from "lucide-react";
import { cn } from "cn";

import { Button } from "@/components/ui/button";

type ErrorStateProps = {
  title?: string;
  /** A user-facing message. Never pass stack traces or raw server errors. */
  message?: ReactNode;
  /** Shows a "Try again" button when provided. */
  onRetry?: () => void;
  /** Support reference (API correlation ID or error digest) so users can quote it. */
  reference?: string;
  /** Extra actions, e.g. a link back home. */
  actions?: ReactNode;
  headingLevel?: "h1" | "h2" | "h3";
  className?: string;
};

/** Displays a recoverable error with an optional retry action. */
export function ErrorState({
  title = "Something went wrong",
  message = "We couldn't load this content. Please try again.",
  onRetry,
  reference,
  actions,
  headingLevel: Heading = "h2",
  className,
}: ErrorStateProps) {
  return (
    <div
      role="alert"
      className={cn(
        "flex flex-col items-center justify-center rounded-xl border bg-card px-6 py-12 text-center",
        className,
      )}
    >
      <div className="mb-4 flex size-12 items-center justify-center rounded-full bg-destructive/10 text-destructive">
        <CircleAlertIcon className="size-6" aria-hidden="true" />
      </div>
      <Heading className="text-lg font-semibold">{title}</Heading>
      <p className="mt-2 max-w-md text-sm text-muted-foreground">{message}</p>
      {reference ? (
        <p className="mt-3 text-xs text-muted-foreground">
          Reference: <code className="font-mono">{reference}</code>
        </p>
      ) : null}
      {onRetry || actions ? (
        <div className="mt-6 flex flex-wrap justify-center gap-2">
          {onRetry ? (
            <Button onClick={onRetry}>
              <RotateCcwIcon data-icon="inline-start" aria-hidden="true" />
              Try again
            </Button>
          ) : null}
          {actions}
        </div>
      ) : null}
    </div>
  );
}
