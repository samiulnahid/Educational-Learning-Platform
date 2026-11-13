import { useTranslations } from "next-intl";

import { PageHeader } from "@/components/shared/page-header";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { AccountSummary } from "@/features/account/components/account-summary";
import { ChangePasswordForm } from "@/features/account/components/change-password-form";
import { RecoveryCodesForm } from "@/features/account/components/recovery-codes-form";
import { SessionsList } from "@/features/account/components/sessions-list";
import type { CurrentUser } from "@/services/auth";

/**
 * Profile › Security (S1.7d), shared by `/student/security`, `/admin/security` and
 * `/marketing/security`. The server renders the account summary (the caller's own `GET /me`); the
 * session list (with IP addresses and user agents) is fetched in the browser only. SuperAdmin also gets the recovery
 * codes card (S2.5-8); showing it is presentation only, the API authorizes the request.
 */
export function SecurityPage({ user }: { user: CurrentUser }) {
  const t = useTranslations("account");
  return (
    <div className="grid gap-8">
      <PageHeader title={t("security.title")} description={t("security.description")} />

      <Card>
        <CardHeader>
          <CardTitle>
            <h2>{t("summary.title")}</h2>
          </CardTitle>
        </CardHeader>
        <CardContent>
          <AccountSummary user={user} />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle>
            <h2>{t("sessions.title")}</h2>
          </CardTitle>
          <CardDescription>{t("sessions.description")}</CardDescription>
        </CardHeader>
        <CardContent>
          <SessionsList />
        </CardContent>
      </Card>

      <Card>
        <CardHeader>
          <CardTitle>
            <h2>{t("password.title")}</h2>
          </CardTitle>
          <CardDescription>{t("password.description")}</CardDescription>
        </CardHeader>
        <CardContent>
          <ChangePasswordForm />
        </CardContent>
      </Card>

      {user.role === "SuperAdmin" ? (
        <Card>
          <CardHeader>
            <CardTitle>
              <h2>{t("recoveryCodes.title")}</h2>
            </CardTitle>
            <CardDescription>{t("recoveryCodes.description")}</CardDescription>
          </CardHeader>
          <CardContent>
            <RecoveryCodesForm />
          </CardContent>
        </Card>
      ) : null}
    </div>
  );
}
