import type { ReactNode } from "react";
import { cn } from "cn";

type PageHeaderProps = {
  /** Usually a string; a node lets a title carry its own `lang` (e.g. a subject name in its content language). */
  title: ReactNode;
  description?: ReactNode;
  /** Buttons or links aligned to the end of the header (wraps below the title on small screens). */
  actions?: ReactNode;
  className?: string;
};

/** The title block at the top of every panel page. Renders the page's single `h1`. */
export function PageHeader({ title, description, actions, className }: PageHeaderProps) {
  return (
    <div
      className={cn("flex flex-col gap-4 sm:flex-row sm:items-start sm:justify-between", className)}
    >
      <div className="space-y-1">
        <h1 className="text-2xl font-semibold sm:text-3xl">{title}</h1>
        {description ? (
          <p className="max-w-2xl text-sm text-muted-foreground sm:text-base">{description}</p>
        ) : null}
      </div>
      {actions ? <div className="flex shrink-0 flex-wrap gap-2">{actions}</div> : null}
    </div>
  );
}
