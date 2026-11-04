import Link from "next/link";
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

import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { publicAuthLinks } from "@/config/navigation";
import { siteConfig } from "@/config/site";

/*
 * Static marketing copy for the home page. It describes what the platform is designed to offer
 * (Master Instruction Part 2) and deliberately contains no statistics, ratings or testimonials.
 * CMS-managed content replaces it in a later zone.
 */

type Highlight = {
  icon: LucideIcon;
  title: string;
  description: string;
};

const classes = Array.from(
  { length: siteConfig.classRange.to - siteConfig.classRange.from + 1 },
  (_, index) => siteConfig.classRange.from + index,
);

const introductionPoints: Highlight[] = [
  {
    icon: LayersIcon,
    title: "Organised by class",
    description:
      "Every subject is arranged by chapter and topic, so the next step is always clear.",
  },
  {
    icon: TimerIcon,
    title: "Learn at your own pace",
    description: "Short lessons fit around school, homework and exam preparation.",
  },
  {
    icon: TargetIcon,
    title: "Focused on understanding",
    description: "Lessons, notes and practice work together to build real understanding.",
  },
];

const benefits: Highlight[] = [
  {
    icon: LightbulbIcon,
    title: "Clear concepts",
    description:
      "Topics are explained step by step, with examples that connect ideas to the problems students meet in class.",
  },
  {
    icon: RepeatIcon,
    title: "Regular practice",
    description:
      "Practice questions after each topic turn new knowledge into confidence before tests and exams.",
  },
  {
    icon: TrendingUpIcon,
    title: "Visible progress",
    description: "Students can see what they have completed and which areas still need attention.",
  },
  {
    icon: RefreshCwIcon,
    title: "Smarter revision",
    description:
      "Revision focuses on the questions a student found difficult, so study time is spent where it matters.",
  },
];

const features: Highlight[] = [
  {
    icon: VideoIcon,
    title: "Video lessons",
    description: "Short, focused video lessons for each topic, ready to watch on any device.",
  },
  {
    icon: BookOpenTextIcon,
    title: "Study notes & formula sheets",
    description: "Concise notes, worked examples and formula sheets for quick reference.",
  },
  {
    icon: FileQuestionIcon,
    title: "Question bank",
    description: "Multiple-choice and creative questions organised by chapter and topic.",
  },
  {
    icon: ClipboardCheckIcon,
    title: "Quizzes & tests",
    description: "Practise with quizzes and timed tests that mirror real exam conditions.",
  },
  {
    icon: ChartLineIcon,
    title: "Results & progress",
    description: "Results for every attempt and a clear picture of progress in each subject.",
  },
  {
    icon: NotebookPenIcon,
    title: "Mistake-based revision",
    description: "Mistakes are collected automatically and turned into personal revision sets.",
  },
];

export default function HomePage() {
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
  return (
    <section aria-labelledby="hero-heading" className="border-b bg-secondary/40">
      <div className="page-container py-16 sm:py-24">
        <div className="mx-auto max-w-3xl text-center">
          <Badge variant="secondary" className="mb-6 h-6 px-3">
            For students from Class {siteConfig.classRange.from} to Class {siteConfig.classRange.to}
          </Badge>
          <h1 id="hero-heading" className="text-4xl font-bold sm:text-5xl lg:text-6xl">
            Learn with clarity, one topic at a time
          </h1>
          <p className="mx-auto mt-6 max-w-2xl text-lg text-muted-foreground">
            Video lessons, study notes, practice and revision in one place, organised by class,
            subject, chapter and topic so every student knows what to learn next.
          </p>
          <div className="mt-10 flex flex-col justify-center gap-3 sm:flex-row">
            <Button asChild size="lg">
              <Link href={publicAuthLinks.register.href}>
                Get started
                <ArrowRightIcon data-icon="inline-end" aria-hidden="true" />
              </Link>
            </Button>
            <Button asChild size="lg" variant="outline">
              <Link href="/#features">Explore features</Link>
            </Button>
          </div>
          <ul aria-label="Supported classes" className="mt-12 flex flex-wrap justify-center gap-2">
            {classes.map((classNumber) => (
              <li
                key={classNumber}
                className="rounded-full border bg-background px-3 py-1 text-sm font-medium text-muted-foreground"
              >
                Class {classNumber}
              </li>
            ))}
          </ul>
        </div>
      </div>
    </section>
  );
}

function IntroductionSection() {
  return (
    <section id="about" aria-labelledby="about-heading" className="py-16 sm:py-24">
      <div className="page-container grid gap-12 lg:grid-cols-2 lg:items-center">
        <div>
          <SectionEyebrow>About the platform</SectionEyebrow>
          <h2 id="about-heading" className="text-3xl font-semibold sm:text-4xl">
            A complete learning companion for school
          </h2>
          <p className="mt-4 text-lg text-muted-foreground">
            {siteConfig.name} brings together everything a student needs to understand each subject,
            from the first lesson to the final revision before an exam. Content is organised the way
            school subjects are taught, so learning at home supports learning in the classroom.
          </p>
        </div>
        <ul className="grid gap-4">
          {introductionPoints.map((point) => (
            <li key={point.title} className="flex gap-4 rounded-xl border bg-card p-5 shadow-card">
              <IconBadge icon={point.icon} />
              <div>
                <h3 className="font-semibold">{point.title}</h3>
                <p className="mt-1 text-sm text-muted-foreground">{point.description}</p>
              </div>
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}

function BenefitsSection() {
  return (
    <section
      id="benefits"
      aria-labelledby="benefits-heading"
      className="border-y bg-muted/40 py-16 sm:py-24"
    >
      <div className="page-container">
        <SectionIntro
          eyebrow="Learning benefits"
          headingId="benefits-heading"
          title="Built around how students learn best"
          description="Understanding, practice, progress and revision work together in every subject."
        />
        <ul className="mt-12 grid gap-6 sm:grid-cols-2">
          {benefits.map((benefit) => (
            <li key={benefit.title} className="rounded-xl border bg-card p-6 shadow-card">
              <IconBadge icon={benefit.icon} tone="accent" />
              <h3 className="mt-4 text-lg font-semibold">{benefit.title}</h3>
              <p className="mt-2 text-muted-foreground">{benefit.description}</p>
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}

function FeaturesSection() {
  return (
    <section id="features" aria-labelledby="features-heading" className="py-16 sm:py-24">
      <div className="page-container">
        <SectionIntro
          eyebrow="Features"
          headingId="features-heading"
          title="Everything needed to learn, practise and revise"
          description="Each part of the platform is designed to support students through the whole school year."
        />
        <ul className="mt-12 grid gap-6 sm:grid-cols-2 lg:grid-cols-3">
          {features.map((feature) => (
            <li key={feature.title} className="rounded-xl border bg-card p-6 shadow-card">
              <IconBadge icon={feature.icon} />
              <h3 className="mt-4 text-lg font-semibold">{feature.title}</h3>
              <p className="mt-2 text-sm text-muted-foreground">{feature.description}</p>
            </li>
          ))}
        </ul>
      </div>
    </section>
  );
}

function CallToActionSection() {
  return (
    <section aria-labelledby="cta-heading" className="pb-16 sm:pb-24">
      <div className="page-container">
        <div className="rounded-2xl bg-primary px-6 py-12 text-center text-primary-foreground sm:px-12 sm:py-16">
          <h2 id="cta-heading" className="text-3xl font-semibold sm:text-4xl">
            Ready to start learning?
          </h2>
          <p className="mx-auto mt-4 max-w-xl text-lg text-primary-foreground/85">
            Create an account to follow lessons, practise each topic and keep track of your
            progress.
          </p>
          <div className="mt-8 flex flex-col justify-center gap-3 sm:flex-row">
            <Button asChild size="lg" variant="secondary">
              <Link href={publicAuthLinks.register.href}>{publicAuthLinks.register.title}</Link>
            </Button>
            <Button
              asChild
              size="lg"
              variant="outline"
              className="border-primary-foreground/40 bg-transparent text-primary-foreground hover:bg-primary-foreground/10 hover:text-primary-foreground"
            >
              <Link href={publicAuthLinks.login.href}>{publicAuthLinks.login.title}</Link>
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
