import { Suspense } from "react";
import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { LoadingState } from "@/components/shared/loading-state";
import { AuthCard } from "@/features/auth/components/auth-card";
import { LoginForm } from "@/features/auth/components/login-form";
import { Link } from "@/i18n/link";
import { enableStaticLocale, localeAlternates } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "auth.login" });
  return {
    title: t("metaTitle"),
    alternates: localeAlternates(locale, "/login"),
  };
}

/**
 * The page shell is static (prerendered per language). The form reads `returnTo`/`resume` from the
 * URL in the browser (`useSearchParams`), which Cache Components requires inside a Suspense boundary.
 */
export default async function LoginPage({ params }: { params: Promise<{ locale: string }> }) {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "auth" });
  return (
    <AuthCard
      title={t("login.title")}
      description={t("login.description")}
      footer={
        <p>
          {t("login.invitationOnly")}{" "}
          <Link href="/register" className="font-medium text-primary hover:underline">
            {t("login.learnMore")}
          </Link>
        </p>
      }
    >
      <Suspense fallback={<LoadingState />}>
        <LoginForm />
      </Suspense>
    </AuthCard>
  );
}
