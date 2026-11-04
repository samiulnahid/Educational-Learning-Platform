import type { Metadata } from "next";
import { getTranslations } from "next-intl/server";

import { FormField } from "@/components/shared/form-field";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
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
  const t = await getTranslations({ locale, namespace: "auth.login" });
  return {
    title: t("metaTitle"),
    alternates: localeAlternates(locale, "/login"),
  };
}

export default async function LoginPage({ params }: { params: Promise<{ locale: string }> }) {
  const locale = await enableStaticLocale(params);
  const t = await getTranslations({ locale, namespace: "auth" });
  return (
    <AuthCard
      title={t("login.title")}
      description={t("login.description")}
      footer={
        <p>
          {t("login.newHere")}{" "}
          <Link href="/register" className="font-medium text-primary hover:underline">
            {t("login.createAccount")}
          </Link>
        </p>
      }
    >
      <AuthUnavailableNotice />
      <form aria-label={t("login.formLabel")} noValidate>
        <fieldset disabled className="grid gap-4">
          <FormField id="email" label={t("fields.email")}>
            {(control) => <Input type="email" autoComplete="email" {...control} />}
          </FormField>
          <FormField id="password" label={t("fields.password")}>
            {(control) => <Input type="password" autoComplete="current-password" {...control} />}
          </FormField>
          <div className="flex items-center justify-between gap-4">
            <div className="flex items-center gap-2">
              <Checkbox id="remember" />
              <Label htmlFor="remember">{t("login.rememberMe")}</Label>
            </div>
            <Link
              href="/forgot-password"
              className="text-sm font-medium text-primary hover:underline"
            >
              {t("login.forgotPassword")}
            </Link>
          </div>
          <Button type="submit" size="lg" className="w-full">
            {t("login.submit")}
          </Button>
        </fieldset>
      </form>
    </AuthCard>
  );
}
