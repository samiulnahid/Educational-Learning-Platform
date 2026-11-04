import type { Metadata } from "next";
import type { LucideIcon } from "lucide-react";
import {
  ArrowRightIcon,
  BookOpenTextIcon,
  ChartLineIcon,
  ClipboardCheckIcon,
  FileQuestionIcon,
  LayersIcon,
  LightbulbIcon,
  NotebookPenIcon,
  RefreshCwIcon,
  RepeatIcon,
  TargetIcon,
  TimerIcon,
  TrendingUpIcon,
  VideoIcon,
} from "lucide-react";
import { useTranslations } from "next-intl";

import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { publicAuthLinks } from "@/config/navigation";
import { siteConfig } from "@/config/site";
import { Link } from "@/i18n/link";
import { enableStaticLocale, localeAlternates } from "@/i18n/server";

/*
 * Static marketing copy for the home page (messages/<locale>/public.json). It describes what the
 * platform is designed to offer (Master Instruction Part 2) and deliberately contains no statistics,
 * ratings or testimonials. CMS-managed content replaces it in a later zone.
 */

type Highlight = {
  /** Key below `intro.points`, `benefits.items` or `features.items` in public.json. */
  key: string;
  icon: LucideIcon;
};

const classes = Array.from(
  { length: siteConfig.classRange.to - siteConfig.classRange.from + 1 },
  (_, index) => siteConfig.classRange.from + index,
);

const introductionPoints: Highlight[] = [
  { key: "organisedByClass", icon: LayersIcon },
  { key: "ownPace", icon: TimerIcon },
  { key: "understanding", icon: TargetIcon },
];

const benefits: Highlight[] = [
  { key: "clearConcepts", icon: LightbulbIcon },
  { key: "regularPractice", icon: RepeatIcon },
  { key: "visibleProgress", icon: TrendingUpIcon },
  { key: "smarterRevision", icon: RefreshCwIcon },
];

const features: Highlight[] = [
  { key: "videoLessons", icon: VideoIcon },
  { key: "notes", icon: BookOpenTextIcon },
  { key: "questionBank", icon: FileQuestionIcon },
  { key: "quizzes", icon: ClipboardCheckIcon },
  { key: "results", icon: ChartLineIcon },
  { key: "mistakeRevision", icon: NotebookPenIcon },
];

export async function generateMetadata({
  params,
}: {
  params: Promise<{ locale: string }>;
}): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  return {
    alternates: localeAlternates(locale, "/"),
  };
}

export default async function HomePage({ params }: { params: Promise<{ locale: string }> }) {
  await enableStaticLocale(params);
  return (
    <>
      <HeroSection />
      <IntroductionSection />
      <BenefitsSection />
      <FeaturesSection />
      <CallToActionSection />
    </>
  );
}

function HeroSection() {
  const t = useTranslations("public.hero");
  const tClasses = useTranslations("common.classes");
  const ordinal = (number: number) => tClasses("ordinal", { number });

  return (
    <section aria-labelledby="hero-heading" className="border-b bg-secondary/40">
      <div className="page-container py-16 sm:py-24">
        <div className="mx-auto max-w-3xl text-center">
          <Badge variant="secondary" className="mb-6 h-auto min-h-6 px-3 whitespace-normal">
            {t("badge", {
              from: ordinal(siteConfig.classRange.from),
              to: ordinal(siteConfig.classRange.to),
            })}
          </Badge>
          <h1 id="hero-heading" className="text-4xl font-bold sm:text-5xl lg:text-6xl">
            {t("title")}
          </h1>
          <p className="mx-auto mt-6 max-w-2xl text-lg text-muted-foreground">{t("description")}</p>
          <div className="mt-10 flex flex-col justify-center gap-3 sm:flex-row">
            <Button asChild size="lg">
              <Link href={publicAuthLinks.register.href}>
                {t("getStarted")}
                <ArrowRightIcon data-icon="inline-end" aria-hidden="true" />
              </Link>
            </Button>
            <Button asChild size="lg" variant="outline">
              <Link href="/#features">{t("exploreFeatures")}</Link>
            </Button>
          </div>
          <ul aria-label={t("classesLabel")} className="mt-12 flex flex-wrap justify-center gap-2">
            {classes.map((classNumber) => (
              <li
                key={classNumber}
                className="rounded-full border bg-background px-3 py-1 text-sm font-medium text-muted-foreground"
              >
                {tClasses("label", { ordinal: ordinal(classNumber) })}
              </li>
            ))}
          </ul>
        </div>
      </div>
    </section>
  );
}

function IntroductionSection() {
  const t = useTranslations("public.intro");

  return (
    <section id="about" aria-labelledby="about-heading" className="py-16 sm:py-24">
      <div className="page-container grid gap-12 lg:grid-cols-2 lg:items-center">
        <div>
          <SectionEyebrow>{t("eyebrow")}</SectionEyebrow>
          <h2 id="about-heading" className="text-3xl font-semibold sm:text-4xl">
            {t("title")}
          </h2>
          <p className="mt-4 text-lg text-muted-foreground">
            {t("description", { name: siteConfig.name })}
          </p>
        </div>
        <ul className="grid gap-4">
          {introductionPoints.map((point) => (
            <li key={point.key} className="flex gap-4 rounded-xl border bg-card p-5 shadow-card">
              <IconBadge icon={point.icon} />
              <div>
                <h3 className="font-semibold">{t(`points.${point.key}.title`)}</h3>
                <p className="mt-1 text-sm text-muted-foreground">
                  {t(`points.${point.key}.description`)}
                </p>
              </div>
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}

function BenefitsSection() {
  const t = useTranslations("public.benefits");

  return (
    <section
      id="benefits"
      aria-labelledby="benefits-heading"
      className="border-y bg-muted/40 py-16 sm:py-24"
    >
      <div className="page-container">
        <SectionIntro
          eyebrow={t("eyebrow")}
          headingId="benefits-heading"
          title={t("title")}
          description={t("description")}
        />
        <ul className="mt-12 grid gap-6 sm:grid-cols-2">
          {benefits.map((benefit) => (
            <li key={benefit.key} className="rounded-xl border bg-card p-6 shadow-card">
              <IconBadge icon={benefit.icon} tone="accent" />
              <h3 className="mt-4 text-lg font-semibold">{t(`items.${benefit.key}.title`)}</h3>
              <p className="mt-2 text-muted-foreground">{t(`items.${benefit.key}.description`)}</p>
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}

function FeaturesSection() {
  const t = useTranslations("public.features");

  return (
    <section id="features" aria-labelledby="features-heading" className="py-16 sm:py-24">
      <div className="page-container">
        <SectionIntro
          eyebrow={t("eyebrow")}
          headingId="features-heading"
          title={t("title")}
          description={t("description")}
        />
        <ul className="mt-12 grid gap-6 sm:grid-cols-2 lg:grid-cols-3">
          {features.map((feature) => (
            <li key={feature.key} className="rounded-xl border bg-card p-6 shadow-card">
              <IconBadge icon={feature.icon} />
              <h3 className="mt-4 text-lg font-semibold">{t(`items.${feature.key}.title`)}</h3>
              <p className="mt-2 text-sm text-muted-foreground">
                {t(`items.${feature.key}.description`)}
              </p>
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}

function CallToActionSection() {
  const t = useTranslations("public.cta");
  const tNav = useTranslations("navigation");

  return (
    <section aria-labelledby="cta-heading" className="pb-16 sm:pb-24">
      <div className="page-container">
        <div className="rounded-2xl bg-primary px-6 py-12 text-center text-primary-foreground sm:px-12 sm:py-16">
          <h2 id="cta-heading" className="text-3xl font-semibold sm:text-4xl">
            {t("title")}
          </h2>
          <p className="mx-auto mt-4 max-w-xl text-lg text-primary-foreground/85">
            {t("description")}
          </p>
          <div className="mt-8 flex flex-col justify-center gap-3 sm:flex-row">
            <Button asChild size="lg" variant="secondary">
              <Link href={publicAuthLinks.register.href}>
                {tNav(publicAuthLinks.register.labelKey)}
              </Link>
            </Button>
            <Button
              asChild
              size="lg"
              variant="outline"
              className="border-primary-foreground/40 bg-transparent text-primary-foreground hover:bg-primary-foreground/10 hover:text-primary-foreground"
            >
              <Link href={publicAuthLinks.login.href}>{tNav(publicAuthLinks.login.labelKey)}</Link>
            </Button>
          </div>
        </div>
      </div>
    </section>
  );
}

function SectionEyebrow({ children }: { children: React.ReactNode }) {
  return <p className="mb-3 text-sm font-semibold text-primary">{children}</p>;
}

function SectionIntro({
  eyebrow,
  headingId,
  title,
  description,
}: {
  eyebrow: string;
  headingId: string;
  title: string;
  description: string;
}) {
  return (
    <div className="mx-auto max-w-2xl text-center">
      <SectionEyebrow>{eyebrow}</SectionEyebrow>
      <h2 id={headingId} className="text-3xl font-semibold sm:text-4xl">
        {title}
      </h2>
      <p className="mt-4 text-lg text-muted-foreground">{description}</p>
    </div>
  );
}

function IconBadge({
  icon: Icon,
  tone = "primary",
}: {
  icon: LucideIcon;
  tone?: "primary" | "accent";
}) {
  return (
    <span
      className={
        tone === "accent"
          ? "flex size-10 shrink-0 items-center justify-center rounded-lg bg-accent text-accent-foreground"
          : "flex size-10 shrink-0 items-center justify-center rounded-lg bg-secondary text-primary"
      }
    >
      <Icon className="size-5" aria-hidden="true" />
    </span>
  );
}
