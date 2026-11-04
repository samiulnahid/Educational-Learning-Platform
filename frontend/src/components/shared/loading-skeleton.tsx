import { useTranslations } from "next-intl";
import { cn } from "cn";

import { Skeleton } from "@/components/ui/skeleton";

type LoadingSkeletonProps = {
  /**
   * `page`: page header plus a content block (panel route loading).
   * `cards`: a responsive grid of card placeholders.
   * `list`: stacked rows, e.g. for tables.
   */
  variant?: "page" | "cards" | "list";
  /** Number of cards or rows. */
  count?: number;
  /** Screen-reader announcement. Defaults to "Loading content" (localized). */
  label?: string;
  className?: string;
};

/** Placeholder shapes shown while content loads. Announced once to screen readers. */
export function LoadingSkeleton({
  variant = "page",
  count = 3,
  label,
  className,
}: LoadingSkeletonProps) {
  const t = useTranslations("common.states");
  const items = Array.from({ length: count }, (_, index) => index);

  return (
    <div role="status" aria-live="polite" className={cn("space-y-6", className)}>
      <span className="sr-only">{label ?? t("loadingContent")}</span>

      {variant === "page" ? (
        <>
          <div className="space-y-2">
            <Skeleton className="h-8 w-48" />
            <Skeleton className="h-4 w-full max-w-md" />
          </div>
          <Skeleton className="h-64 w-full rounded-xl" />
        </>
      ) : null}

      {variant === "cards" ? (
        <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
          {items.map((item) => (
            <Skeleton key={item} className="h-36 rounded-xl" />
          ))}
        </div>
      ) : null}

      {variant === "list" ? (
        <div className="space-y-3">
          {items.map((item) => (
            <Skeleton key={item} className="h-12 w-full" />
          ))}
        </div>
      ) : null}
    </div>
  );
}
