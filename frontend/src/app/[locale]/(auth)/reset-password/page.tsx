import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { FormField } from "@/components/shared/form-field";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { AuthCard } from "@/features/auth/components/auth-card";
import { AuthUnavailableNotice } from "@/features/auth/components/auth-unavailable-notice";
import { Link } from "@/i18n/link";
import { enableStaticLocale } from "@/i18n/server";

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "auth.resetPassword" });
  return {
    title: t("metaTitle"),
    robots: { index: false },
  };
}

/* Reached from the reset email in the future; the reset token arrives as a URL parameter. */
export default async function ResetPasswordPage({
  params,
}: {
  params: Promise<{ locale: string }>;
}) {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "auth" });
  return (
    <AuthCard
      title={t("resetPassword.title")}
      description={t("resetPassword.description")}
      footer={
        <p>
          <Link href="/login" className="font-medium text-primary hover:underline">
            {t("shared.backToLogin")}
          </Link>
        </p>
      }
    >
      <AuthUnavailableNotice />
      <form aria-label={t("resetPassword.formLabel")} noValidate>
        <fieldset disabled className="grid gap-4">
          <FormField id="password" label={t("fields.newPassword")}>
            {(control) => <Input type="password" autoComplete="new-password" {...control} />}
          </FormField>
          <FormField id="confirmPassword" label={t("fields.confirmPassword")}>
            {(control) => <Input type="password" autoComplete="new-password" {...control} />}
          </FormField>
          <Button type="submit" size="lg" className="w-full">
            {t("resetPassword.submit")}
          </Button>
        </fieldset>
      </form>
    </AuthCard>
  );
}
