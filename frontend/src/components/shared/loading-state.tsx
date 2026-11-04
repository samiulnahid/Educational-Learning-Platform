import { LoaderCircleIcon } from "lucide-react";
import { useTranslations } from "next-intl";
import { cn } from "cn";

type LoadingStateProps = {
  /** Announced to screen readers and shown under the spinner. Defaults to "Loading…" (localized). */
  label?: string;
  /** Fill the viewport height (route-level loading) instead of the parent's height. */
  fullScreen?: boolean;
  className?: string;
};

/** A centred spinner for short, indeterminate waits. Prefer LoadingSkeleton for page content. */
export function LoadingState({ label, fullScreen = false, className }: LoadingStateProps) {
  const t = useTranslations("common.states");
  return (
    <div
      role="status"
      aria-live="polite"
      className={cn(
        "flex flex-col items-center justify-center gap-3 py-12 text-muted-foreground",
        fullScreen && "min-h-dvh",
        className,
      )}
    >
      <LoaderCircleIcon className="size-6 animate-spin text-primary" aria-hidden="true" />
      <span className="text-sm">{label ?? t("loading")}</span>
    </div>
  );
}
