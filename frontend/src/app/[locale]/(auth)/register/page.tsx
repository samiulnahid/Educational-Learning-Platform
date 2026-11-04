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
  const t = await getTranslations({ locale, namespace: "auth.register" });
  return {
    title: t("metaTitle"),
    alternates: localeAlternates(locale, "/register"),
  };
}

/*
 * Field set is provisional: the authentication module defines the real registration contract
 * (including class selection and referral attribution) and updates this form to match.
 */
export default async function RegisterPage({ params }: { params: Promise<{ locale: string }> }) {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "auth" });
  return (
    <AuthCard
      title={t("register.title")}
      description={t("register.description")}
      footer={
        <p>
          {t("register.haveAccount")}{" "}
          <Link href="/login" className="font-medium text-primary hover:underline">
            {t("register.login")}
          </Link>
        </p>
      }
    >
      <AuthUnavailableNotice />
      <form aria-label={t("register.formLabel")} noValidate>
        <fieldset disabled className="grid gap-4">
          <FormField id="fullName" label={t("fields.fullName")}>
            {(control) => <Input autoComplete="name" {...control} />}
          </FormField>
          <FormField id="email" label={t("fields.email")}>
            {(control) => <Input type="email" autoComplete="email" {...control} />}
          </FormField>
          <FormField
            id="password"
            label={t("fields.password")}
            description={t("register.passwordHint")}
          >
            {(control) => <Input type="password" autoComplete="new-password" {...control} />}
          </FormField>
          <Button type="submit" size="lg" className="w-full">
            {t("register.submit")}
          </Button>
        </fieldset>
      </form>
    </AuthCard>
  );
}
