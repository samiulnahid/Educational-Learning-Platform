import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { AuthCard } from "@/features/auth/components/auth-card";
import { TokenPasswordForm } from "@/features/auth/components/token-password-form";
import { Link } from "@/i18n/link";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "auth.acceptInvitation" });
  return {
    title: t("metaTitle"),
    robots: { index: false },
  };
}

/*
 * Reached from the invitation email: /{lang}/accept-invitation#token=…. The token is in the URL
 * fragment, which never reaches a server; the form reads it in the browser and removes it at once.
 * Accepting sets the password and creates no session: the user then logs in.
 */
export default async function AcceptInvitationPage({
  params,
}: {
  params: Promise<{ locale: string }>;
}) {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "auth" });
  return (
    <AuthCard
      title={t("acceptInvitation.title")}
      description={t("acceptInvitation.description")}
      footer={
        <p>
          <Link href="/login" className="font-medium text-primary hover:underline">
            {t("shared.backToLogin")}
          </Link>
        </p>
      }
    >
      <TokenPasswordForm flow="acceptInvitation" />
    </AuthCard>
  );
}
