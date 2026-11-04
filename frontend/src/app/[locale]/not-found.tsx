import type { Metadata } from "next";
import { CompassIcon } from "lucide-react";
import { useTranslations } from "next-intl";
import { getTranslations } from "next-intl/server";

import { SiteLogo } from "@/components/layouts/site-logo";
import { Button } from "@/components/ui/button";
import { Link } from "@/i18n/link";

export async function generateMetadata(): Promise<Metadata> {
  const t = await getTranslations("common.notFound");
  return { title: t("metaTitle"), robots: { index: false } };
}

export default function NotFound() {
  const t = useTranslations("common.notFound");
  return (
    <div className="flex min-h-dvh flex-col">
      <header className="page-container flex h-16 items-center">
        <SiteLogo />
      </header>
      <main className="page-container flex flex-1 items-center justify-center py-12">
        <div className="max-w-md text-center">
          <div className="mx-auto mb-6 flex size-14 items-center justify-center rounded-full bg-secondary text-secondary-foreground">
            <CompassIcon className="size-7" aria-hidden="true" />
          </div>
          <p className="text-sm font-semibold text-primary">404</p>
          <h1 className="mt-2 text-3xl font-semibold">{t("title")}</h1>
          <p className="mt-3 text-muted-foreground">{t("description")}</p>
          <div className="mt-8 flex justify-center">
            <Button asChild size="lg">
              <Link href="/">{t("home")}</Link>
            </Button>
          </div>
        </div>
      </main>
    </div>
  );
}
