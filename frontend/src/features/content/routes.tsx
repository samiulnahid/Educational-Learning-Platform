import "server-only";

import type { Metadata } from "next";
import { notFound } from "next/navigation";
import { getTranslations } from "next-intl/server";

import { assertGuid } from "@/features/academic/routes";
import type { AnchorKind } from "@/features/content/api";
import { AnchorContentPage } from "@/features/content/components/anchor-content-page";
import { ContentItemPage } from "@/features/content/components/item-page";
import { anchorKindOfSegment, type ContentAbilities } from "@/features/content/labels";
import { enableStaticLocale } from "@/i18n/server";
import { authenticatedServerApiClient } from "@/lib/api/server";
import {
  hasAnyContentPermission,
  hasContentOrQuizAccess,
  hasPermission,
  PERMISSIONS,
} from "@/lib/auth/permissions";
import { requirePanel } from "@/lib/auth/session.server";
import { getLocalizationSettings } from "@/services/localization";

/**
 * Shared server parts of the admin content routes (C0). Every route needs one of the four content
 * permissions (C0 §6) or, for the quizzes and tests of an anchor, `quiz.manage` (L5) or `exam.manage` (L6.1); without
 * any of them the route renders the localized 404 page and fetches nothing.
 * The other permissions only decide which actions are offered — the API authorizes every request (and the
 * class scope and the read rules: what the caller may not see is answered like a missing item).
 */
async function requireContentAccess(): Promise<ContentAbilities> {
  const user = await requirePanel("admin");
  if (!hasContentOrQuizAccess(user)) notFound();
  return {
    userId: user.id,
    canReadContent: hasAnyContentPermission(user),
    canManageQuizzes: hasPermission(user, PERMISSIONS.quizManage),
    canManageTests: hasPermission(user, PERMISSIONS.examManage),
    canGrade: hasPermission(user, PERMISSIONS.examGrade),
    canAuthor: hasPermission(user, PERMISSIONS.contentAuthor),
    canReview: hasPermission(user, PERMISSIONS.contentReview),
    canWithdraw: hasPermission(user, PERMISSIONS.contentWithdraw),
    canPreview: hasPermission(user, PERMISSIONS.contentPreview),
  };
}

/** The platform default language (required to submit) and the enabled languages, as the API reports them. */
async function contentLanguages() {
  const settings = await getLocalizationSettings(authenticatedServerApiClient, {
    cache: "no-store",
  });
  return {
    defaultLanguage: settings.defaultLanguage,
    languages: settings.languages.map((language) => language.code),
  };
}

export async function contentMetadata(params: Promise<{ locale: string }>): Promise<Metadata> {
  const locale = await enableStaticLocale(params);
  await requireContentAccess();
  const t = await getTranslations({ locale, namespace: "content.page" });
  return { title: t("metaTitle") };
}

export async function renderAnchorContentRoute(
  params: Promise<{ locale: string; kind: string; anchorId: string }>,
) {
  await enableStaticLocale(params);
  const abilities = await requireContentAccess();
  const { kind, anchorId } = await params;
  const anchorKind: AnchorKind | undefined = anchorKindOfSegment(kind);
  if (!anchorKind) notFound();
  return (
    <AnchorContentPage
      anchorKind={anchorKind}
      anchorId={assertGuid(anchorId)}
      abilities={abilities}
      {...await contentLanguages()}
    />
  );
}

export async function renderItemRoute(params: Promise<{ locale: string; itemId: string }>) {
  await enableStaticLocale(params);
  const abilities = await requireContentAccess();
  const { itemId } = await params;
  return (
    <ContentItemPage
      itemId={assertGuid(itemId)}
      abilities={abilities}
      {...await contentLanguages()}
    />
  );
}
