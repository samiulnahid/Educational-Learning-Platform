import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";
import { MailIcon } from "lucide-react";

import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import { AuthCard } from "@/features/auth/components/auth-card";
import { Link } from "@/i18n/link";
import { enableStaticLocale, localeAlternates } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "auth.register" });
  return {
    title: t("metaTitle"),
    alternates: localeAlternates(locale, "/register"),
  };
}

/**
 * Accounts are created by invitation only (security-zone S1-E): there is no public sign-up. This
 * page explains that; it is linked from the login page, not from the site navigation.
 */
export default async function RegisterPage({ params }: { params: Promise<{ locale: string }> }) {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "auth.register" });
  return (
    <AuthCard title={t("title")} description={t("description")}>
      <Alert variant="info">
        <MailIcon aria-hidden="true" />
        <AlertDescription>{t("invitationHelp")}</AlertDescription>
      </Alert>
      <div className="grid gap-3 text-center text-sm text-muted-foreground">
        <p>{t("haveAccount")}</p>
        <Button asChild size="lg" className="w-full">
          <Link href="/login">{t("login")}</Link>
        </Button>
      </div>
    </AuthCard>
  );
}
