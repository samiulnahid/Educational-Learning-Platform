import type { ComponentProps } from "react";
import { GraduationCapIcon } from "lucide-react";
import { cn } from "cn";

import { siteConfig } from "@/config/site";
import { Link } from "@/i18n/link";

type SiteLogoProps = Omit<ComponentProps<typeof Link>, "href" | "children"> & {
  href?: string;
  /** Optional suffix, e.g. the panel name ("Admin"). */
  label?: string;
};

/** Brand mark + name. Extra link props (e.g. `onClick` from a drawer's close trigger) are forwarded. */
export function SiteLogo({ href = "/", label, className, ...props }: SiteLogoProps) {
  return (
    <Link
      href={href}
      className={cn("flex items-center gap-2.5 font-heading font-semibold", className)}
      {...props}
    >
      <span className="flex size-8 shrink-0 items-center justify-center rounded-lg bg-primary text-primary-foreground">
        <GraduationCapIcon className="size-5" aria-hidden="true" />
      </span>
      <span className="flex min-w-0 flex-col leading-tight">
        <span className="truncate">{siteConfig.shortName}</span>
        {label ? (
          <span className="truncate font-sans text-xs font-medium text-muted-foreground">
            {label}
          </span>
        ) : null}
      </span>
    </Link>
  );
}
