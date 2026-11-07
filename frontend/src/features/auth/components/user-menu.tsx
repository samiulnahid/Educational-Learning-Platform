"use client";

import { useEffect, useState } from "react";
import { useLocale, useTranslations } from "next-intl";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { KeyRoundIcon, LogOutIcon, UserCircleIcon } from "lucide-react";

import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { useCurrentUser } from "@/features/auth/queries";
import { Link } from "@/i18n/link";
import type { Locale } from "@/i18n/locales";
import { apiClient, browserAuth } from "@/lib/api/client";
import { loginUrl } from "@/lib/auth/return-to";
import { isRole } from "@/lib/auth/roles";
import { type CurrentUser, logout } from "@/services/auth";

/**
 * The signed-in user's menu in every panel's top bar (S1.7b): name, email and role, a link to the
 * panel's Security page (S1.7d), and sign-out.
 *
 * Sign-out calls `POST /auth/logout` (the API revokes the session and clears both HttpOnly cookies;
 * the API client drops the CSRF token). Then the query cache is cleared and the browser loads the
 * localized login page. If the request fails, the user is told they are STILL signed in and can
 * retry: the interface never pretends a sign-out happened.
 *
 * Names and emails are user data, marked `translate="no"`.
 */
export function UserMenu({
  initialUser,
  securityHref,
}: {
  initialUser: CurrentUser;
  /** The panel's Security page, e.g. `/student/security`. */
  securityHref: string;
}) {
  const t = useTranslations("auth.userMenu");
  const tNav = useTranslations("navigation.panels");
  const tRoles = useTranslations("auth.roles");
  const locale = useLocale() as Locale;
  const queryClient = useQueryClient();
  const { data: user } = useCurrentUser(initialUser);
  const [failed, setFailed] = useState(false);

  // A panel restored from the back/forward cache (e.g. "Back" after signing out) is reloaded, so it
  // passes the session check again instead of showing the previous user's page from memory.
  useEffect(() => {
    const onPageShow = (event: PageTransitionEvent) => {
      if (event.persisted) window.location.reload();
    };
    window.addEventListener("pageshow", onPageShow);
    return () => window.removeEventListener("pageshow", onPageShow);
  }, []);

  const signOut = useMutation({
    mutationFn: () => logout(apiClient),
    onSuccess: () => {
      queryClient.clear();
      window.location.assign(loginUrl(locale));
    },
    onError: () => {
      // Unknown whether the API ended the session: drop the (caller-bound) token, keep the UI honest.
      browserAuth.csrf.clear();
      setFailed(true);
    },
  });
  const busy = signOut.isPending || signOut.isSuccess;

  return (
    <>
      <DropdownMenu>
        <DropdownMenuTrigger asChild>
          <Button variant="ghost" className="gap-2 px-2" data-testid="user-menu-trigger">
            <UserCircleIcon aria-hidden="true" />
            <span className="sr-only">{t("label")}</span>
            <span translate="no" className="hidden max-w-40 truncate md:inline">
              {user.fullName}
            </span>
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent align="end" className="w-64">
          <DropdownMenuLabel className="grid gap-0.5 font-normal">
            <span className="text-xs text-muted-foreground">{t("signedInAs")}</span>
            <span translate="no" className="truncate font-medium text-foreground">
              {user.fullName}
            </span>
            <span translate="no" className="truncate text-muted-foreground">
              {user.email}
            </span>
            <span className="text-xs text-muted-foreground">
              {isRole(user.role) ? tRoles(user.role) : null}
            </span>
          </DropdownMenuLabel>
          <DropdownMenuSeparator />
          <DropdownMenuItem asChild>
            <Link href={securityHref}>
              <KeyRoundIcon aria-hidden="true" />
              {tNav("security")}
            </Link>
          </DropdownMenuItem>
          <DropdownMenuItem disabled={busy} onSelect={() => signOut.mutate()}>
            <LogOutIcon aria-hidden="true" />
            {busy ? t("signingOut") : t("signOut")}
          </DropdownMenuItem>
        </DropdownMenuContent>
      </DropdownMenu>

      <Dialog open={failed} onOpenChange={setFailed}>
        <DialogContent closeLabel={t("close")}>
          <DialogHeader>
            <DialogTitle>{t("signOutFailedTitle")}</DialogTitle>
            <DialogDescription>{t("signOutFailedDescription")}</DialogDescription>
          </DialogHeader>
          <DialogFooter>
            <Button variant="outline" onClick={() => setFailed(false)}>
              {t("close")}
            </Button>
            <Button
              onClick={() => {
                setFailed(false);
                signOut.mutate();
              }}
            >
              {t("tryAgain")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  );
}
