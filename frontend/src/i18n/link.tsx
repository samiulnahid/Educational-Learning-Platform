import type { ComponentProps } from "react";
import NextLink from "next/link";
import { useLocale } from "next-intl";

import type { Locale } from "@/i18n/locales";
import { localizeHref } from "@/i18n/paths";

type LinkProps = Omit<ComponentProps<typeof NextLink>, "href"> & {
  /** An app path such as "/login", "/#features" or "/student" (never prefixed by the caller). */
  href: string;
};

/**
 * The only Link to use for internal navigation. Adds the current language to public/auth paths
 * (/bn/login) and leaves panel paths unprefixed (/student). Works in Server and Client Components.
 */
export function Link({ href, ...props }: LinkProps) {
  const locale = useLocale() as Locale;
  return <NextLink href={localizeHref(href, locale)} {...props} />;
}
