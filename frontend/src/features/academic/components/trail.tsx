"use client";

import { useTranslations } from "next-intl";

import {
  Breadcrumb,
  BreadcrumbItem,
  BreadcrumbLink,
  BreadcrumbList,
  BreadcrumbPage,
  BreadcrumbSeparator,
} from "@/components/ui/breadcrumb";
import type { AncestorResponse, ClassSummary, NodeKind } from "@/features/academic/api";
import { classHref, classLabelKey, nodeHref } from "@/features/academic/labels";
import { Link } from "@/i18n/link";

/**
 * Where an item sits: Academic structure › Class › Subject › Chapter › Topic › the item. Built from
 * the API's `ancestors` (subject first) and the class list; the class label is an interface label by
 * grade. Names of items fall back like the item's own name.
 */
export function AcademicTrail({
  schoolClass,
  ancestors = [],
  current,
}: {
  schoolClass?: ClassSummary;
  ancestors?: AncestorResponse[];
  current?: { label: string; kind?: string };
}) {
  const t = useTranslations("academic");
  return (
    <Breadcrumb aria-label={t("trail.label")}>
      <BreadcrumbList>
        <BreadcrumbItem>
          <BreadcrumbLink asChild>
            <Link href="/admin/academic">{t("page.title")}</Link>
          </BreadcrumbLink>
        </BreadcrumbItem>
        {schoolClass ? (
          <>
            <BreadcrumbSeparator />
            <BreadcrumbItem>
              {current ? (
                <BreadcrumbLink asChild>
                  <Link href={classHref(schoolClass.id)}>
                    {t(classLabelKey(schoolClass.grade))}
                  </Link>
                </BreadcrumbLink>
              ) : (
                <BreadcrumbPage>{t(classLabelKey(schoolClass.grade))}</BreadcrumbPage>
              )}
            </BreadcrumbItem>
          </>
        ) : null}
        {ancestors.map((ancestor) => (
          <Ancestor key={ancestor.id} ancestor={ancestor} />
        ))}
        {current ? (
          <>
            <BreadcrumbSeparator />
            <BreadcrumbItem>
              <BreadcrumbPage>{current.label}</BreadcrumbPage>
            </BreadcrumbItem>
          </>
        ) : null}
      </BreadcrumbList>
    </Breadcrumb>
  );
}

function Ancestor({ ancestor }: { ancestor: AncestorResponse }) {
  const t = useTranslations("academic");
  return (
    <>
      <BreadcrumbSeparator />
      <BreadcrumbItem>
        <BreadcrumbLink asChild>
          <Link href={nodeHref(ancestor.kind as NodeKind, ancestor.id)}>
            {ancestor.name ?? t("list.untitled")}
          </Link>
        </BreadcrumbLink>
      </BreadcrumbItem>
    </>
  );
}
