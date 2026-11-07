import { useTranslations } from "next-intl";

import { isLocale, LOCALE_NATIVE_NAMES } from "@/i18n/locales";
import { isRole } from "@/lib/auth/roles";
import type { CurrentUser } from "@/services/auth";

/**
 * Read-only account details (S1.7d) from the server's `GET /me`: name, email, role and interface
 * language. Editing is a separate, deferred decision. Name and email are user data
 * (`translate="no"`); a language name is marked with its own `lang`.
 */
export function AccountSummary({ user }: { user: CurrentUser }) {
  const t = useTranslations("account.summary");
  const tRoles = useTranslations("auth.roles");
  const language = isLocale(user.effectiveLanguage) ? user.effectiveLanguage : undefined;
  const languageName = language ? (
    <span lang={language}>{LOCALE_NATIVE_NAMES[language]}</span>
  ) : null;

  return (
    <dl className="grid gap-x-6 gap-y-3 text-sm sm:grid-cols-2">
      <div className="grid min-w-0 gap-0.5">
        <dt className="text-muted-foreground">{t("name")}</dt>
        <dd translate="no" className="break-words">
          {user.fullName}
        </dd>
      </div>
      <div className="grid min-w-0 gap-0.5">
        <dt className="text-muted-foreground">{t("email")}</dt>
        <dd translate="no" className="break-all">
          {user.email}
        </dd>
      </div>
      <div className="grid gap-0.5">
        <dt className="text-muted-foreground">{t("role")}</dt>
        <dd>{isRole(user.role) ? tRoles(user.role) : null}</dd>
      </div>
      <div className="grid gap-0.5">
        <dt className="text-muted-foreground">{t("language")}</dt>
        <dd>
          {user.preferredLanguage
            ? languageName
            : t.rich("platformDefault", { language: () => languageName })}
        </dd>
      </div>
    </dl>
  );
}
