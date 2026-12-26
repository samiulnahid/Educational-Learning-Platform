import type { BrowserContext, Page } from "@playwright/test";

import bnAcademic from "../../../messages/bn/academic.json";
import bnAccount from "../../../messages/bn/account.json";
import bnAudit from "../../../messages/bn/audit.json";
import bnAuth from "../../../messages/bn/auth.json";
import bnClassAccess from "../../../messages/bn/classAccess.json";
import bnCommon from "../../../messages/bn/common.json";
import bnContent from "../../../messages/bn/content.json";
import bnDev from "../../../messages/bn/dev.json";
import bnNavigation from "../../../messages/bn/navigation.json";
import bnPanels from "../../../messages/bn/panels.json";
import bnPublic from "../../../messages/bn/public.json";
import bnQuiz from "../../../messages/bn/quiz.json";
import bnRoles from "../../../messages/bn/roles.json";
import bnStudentAcademic from "../../../messages/bn/studentAcademic.json";
import bnStudentProgress from "../../../messages/bn/studentProgress.json";
import bnStudentMistakes from "../../../messages/bn/studentMistakes.json";
import bnStudentTools from "../../../messages/bn/studentTools.json";
import bnTest from "../../../messages/bn/test.json";
import enAcademic from "../../../messages/en/academic.json";
import enAccount from "../../../messages/en/account.json";
import enAudit from "../../../messages/en/audit.json";
import enAuth from "../../../messages/en/auth.json";
import enClassAccess from "../../../messages/en/classAccess.json";
import enCommon from "../../../messages/en/common.json";
import enContent from "../../../messages/en/content.json";
import enDev from "../../../messages/en/dev.json";
import enNavigation from "../../../messages/en/navigation.json";
import enPanels from "../../../messages/en/panels.json";
import enPublic from "../../../messages/en/public.json";
import enQuiz from "../../../messages/en/quiz.json";
import enRoles from "../../../messages/en/roles.json";
import enStudentAcademic from "../../../messages/en/studentAcademic.json";
import enStudentProgress from "../../../messages/en/studentProgress.json";
import enStudentMistakes from "../../../messages/en/studentMistakes.json";
import enStudentTools from "../../../messages/en/studentTools.json";
import enTest from "../../../messages/en/test.json";

/** Shared helpers for the e2e specs that run in both languages. */

export const LOCALES = ["bn", "en"] as const;
export type Locale = (typeof LOCALES)[number];

/** The message catalogs, so tests expect exactly the texts the app renders. */
export const catalogs = {
  bn: {
    academic: bnAcademic,
    content: bnContent,
    account: bnAccount,
    audit: bnAudit,
    auth: bnAuth,
    classAccess: bnClassAccess,
    common: bnCommon,
    dev: bnDev,
    navigation: bnNavigation,
    panels: bnPanels,
    public: bnPublic,
    quiz: bnQuiz,
    roles: bnRoles,
    studentAcademic: bnStudentAcademic,
    studentProgress: bnStudentProgress,
    studentMistakes: bnStudentMistakes,
    studentTools: bnStudentTools,
    test: bnTest,
  },
  en: {
    academic: enAcademic,
    content: enContent,
    account: enAccount,
    audit: enAudit,
    auth: enAuth,
    classAccess: enClassAccess,
    common: enCommon,
    dev: enDev,
    navigation: enNavigation,
    panels: enPanels,
    public: enPublic,
    quiz: enQuiz,
    roles: enRoles,
    studentAcademic: enStudentAcademic,
    studentProgress: enStudentProgress,
    studentMistakes: enStudentMistakes,
    studentTools: enStudentTools,
    test: enTest,
  },
};

/** Fills `{name}` placeholders of a catalog message (simple arguments only, no ICU syntax). */
export function format(message: string, values: Record<string, string>): string {
  return message.replace(/\{(\w+)\}/g, (match, name: string) => values[name] ?? match);
}

/** Panels have unprefixed URLs; their language comes from the `lp_locale` cookie. */
export async function useLocale(
  context: BrowserContext,
  baseURL: string | undefined,
  locale: Locale,
) {
  await context.addCookies([
    { name: "lp_locale", value: locale, url: baseURL ?? "http://localhost" },
  ]);
}

/**
 * Collects console errors and uncaught exceptions; tests expect the list to stay empty.
 * `allowFailedResources`: ignore "Failed to load resource" (404 pages, an unreachable API).
 */
export function trackBrowserErrors(
  page: Page,
  { allowFailedResources = false }: { allowFailedResources?: boolean } = {},
): string[] {
  const errors: string[] = [];
  page.on("console", (message) => {
    if (message.type() !== "error") return;
    if (allowFailedResources && message.text().startsWith("Failed to load resource")) return;
    errors.push(message.text());
  });
  page.on("pageerror", (error) => errors.push(error.message));
  return errors;
}

export const isMobile = (page: Page) => (page.viewportSize()?.width ?? 1280) < 768;
