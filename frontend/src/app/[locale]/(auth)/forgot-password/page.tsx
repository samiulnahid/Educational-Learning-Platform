import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { FormField } from "@/components/shared/form-field";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { AuthCard } from "@/features/auth/components/auth-card";
import { AuthUnavailableNotice } from "@/features/auth/components/auth-unavailable-notice";
import { Link } from "@/i18n/link";
import { enableStaticLocale, localeAlternates } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "auth.forgotPassword" });
  return {
    title: t("metaTitle"),
    alternates: localeAlternates(locale, "/forgot-password"),
  };
}

export default async function ForgotPasswordPage({
  params,
}: {
  params: Promise<{ locale: string }>;
}) {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "auth" });
  return (
    <AuthCard
      title={t("forgotPassword.title")}
      description={t("forgotPassword.description")}
      footer={
        <p>
          {t("forgotPassword.remembered")}{" "}
          <Link href="/login" className="font-medium text-primary hover:underline">
            {t("shared.backToLogin")}
          </Link>
        </p>
      }
    >
      <AuthUnavailableNotice />
      <form aria-label={t("forgotPassword.formLabel")} noValidate>
        <fieldset disabled className="grid gap-4">
          <FormField id="email" label={t("fields.email")}>
            {(control) => <Input type="email" autoComplete="email" {...control} />}
          </FormField>
          <Button type="submit" size="lg" className="w-full">
            {t("forgotPassword.submit")}
          </Button>
        </fieldset>
      </form>
    </AuthCard>
  );
}
