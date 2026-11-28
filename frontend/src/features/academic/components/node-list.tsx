"use client";

import { useId, useState } from "react";
import { ArrowDownIcon, ArrowUpIcon, ListOrderedIcon, NetworkIcon } from "lucide-react";
import { useTranslations } from "next-intl";
import { keepPreviousData, useQuery } from "@tanstack/react-query";

import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { Alert, AlertDescription } from "@/components/ui/alert";
import { Button } from "@/components/ui/button";
import {
  ACADEMIC_PAGE_SIZE,
  CHILD_KIND,
  CONTENT_LANGUAGES,
  type ContentLanguage,
  listChildren,
  type ListFilters,
  listSubjects,
  NODE_STATUSES,
  type NodeKind,
  type NodeStatus,
  type NodeSummary,
  REORDER_PAGE_SIZE,
  SUBJECT_GROUPS,
  type SubjectGroup,
} from "@/features/academic/api";
import {
  CompletenessBadges,
  StatusBadge,
  VisibilityBadge,
} from "@/features/academic/components/badges";
import {
  CreateNodeDialog,
  type CreateTarget,
} from "@/features/academic/components/create-node-dialog";
import { academicErrorMessage, nodeHref } from "@/features/academic/labels";
import { academicKeys, useReorder } from "@/features/academic/queries";
import { Link } from "@/i18n/link";
import { apiClient } from "@/lib/api/client";
import { getUserFacingMessage } from "@/lib/api/errors";

/** Shares the look of `Input` (as the audit filters). */
const SELECT_CLASS =
  "h-8 w-full min-w-0 rounded-lg border border-input bg-background px-2 py-1 text-base outline-none focus-visible:border-ring focus-visible:ring-3 focus-visible:ring-ring md:text-sm dark:bg-input/30";

/** Whose children are listed: a class's subjects, or an item's children. */
export type ListParent =
  | { type: "class"; classId: string; editionId: string; supportsGroups: boolean }
  | { type: "node"; kind: NodeKind; id: string; status: NodeStatus };

const childKindOf = (parent: ListParent): NodeKind =>
  parent.type === "class" ? "Subject" : (CHILD_KIND[parent.kind] as NodeKind);

function useList(parent: ListParent, filters: ListFilters) {
  return useQuery({
    queryKey:
      parent.type === "class"
        ? academicKeys.subjects(parent.classId, filters)
        : academicKeys.children(parent.kind, parent.id, filters),
    queryFn: ({ signal }) =>
      parent.type === "class"
        ? listSubjects(apiClient, parent.classId, filters, { signal })
        : listChildren(apiClient, parent.kind, parent.id, filters, { signal }),
    placeholderData: keepPreviousData,
  });
}

/**
 * The children of a parent in display order (L1.3): a class's subjects, a subject's chapters, a
 * chapter's topics or a topic's subtopics. Filters (status, group for Classes 9–12, missing
 * language) start again at page 1. "Change order" lists every item (up to 100) and saves the whole
 * order at once with each item's version; it is not offered under an Archived parent (Rule B). New
 * items are created at the end of the list; the API refuses them below an Archived ancestor (Rule A).
 */
export function NodeList({ parent, heading }: { parent: ListParent; heading: string }) {
  const t = useTranslations("academic");
  const tKinds = useTranslations("academic.kindsPlural");
  const tApi = useTranslations("common.apiErrors");
  const childKind = childKindOf(parent);
  const [filters, setFilters] = useState<ListFilters>({ page: 1, pageSize: ACADEMIC_PAGE_SIZE });
  const [reordering, setReordering] = useState(false);
  const [notice, setNotice] = useState<string>();
  const list = useList(parent, filters);
  const headingId = useId();
  const parentArchived = parent.type === "node" && parent.status === "Archived";

  const setFilter = (next: Partial<ListFilters>) =>
    setFilters((current) => ({ ...current, ...next, page: 1 }));
  const target: CreateTarget =
    parent.type === "class"
      ? {
          kind: "Subject",
          classId: parent.classId,
          editionId: parent.editionId,
          supportsGroups: parent.supportsGroups,
        }
      : {
          kind: childKind as Exclude<NodeKind, "Subject">,
          parentKind: parent.kind,
          parentId: parent.id,
        };

  return (
    <section aria-labelledby={headingId} className="grid gap-4">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <h2 id={headingId} className="text-lg font-semibold">
          {heading}
        </h2>
        {!reordering ? (
          <div className="flex flex-wrap gap-2">
            {!parentArchived ? (
              <>
                <CreateNodeDialog
                  target={target}
                  onCreated={(name) => setNotice(t("create.created", { name }))}
                />
                {(list.data?.totalCount ?? 0) > 1 ? (
                  <Button
                    type="button"
                    variant="outline"
                    onClick={() => setReordering(true)}
                    className="focus-visible:ring-ring"
                  >
                    <ListOrderedIcon data-icon="inline-start" aria-hidden="true" />
                    {t("reorder.start")}
                  </Button>
                ) : null}
              </>
            ) : null}
          </div>
        ) : null}
      </div>
      {parentArchived ? (
        <Alert variant="info">
          <AlertDescription>{t("list.parentArchived")}</AlertDescription>
        </Alert>
      ) : null}
      {notice ? (
        <Alert variant="success" role="status">
          <AlertDescription>{notice}</AlertDescription>
        </Alert>
      ) : null}
      {reordering ? (
        <ReorderPanel
          parent={parent}
          onDone={(saved) => {
            setReordering(false);
            setNotice(saved ? t("reorder.saved") : undefined);
          }}
        />
      ) : (
        <>
          <div
            className="grid gap-3 rounded-xl border bg-card p-4 sm:grid-cols-3"
            role="group"
            aria-label={t("list.filters")}
          >
            <FilterSelect
              label={t("list.status")}
              value={filters.status ?? ""}
              onChange={(value) =>
                setFilter({ status: (value || undefined) as NodeStatus | undefined })
              }
              options={[
                { value: "", label: t("list.statusAll") },
                ...NODE_STATUSES.map((status) => ({ value: status, label: t(`status.${status}`) })),
              ]}
            />
            {parent.type === "class" && parent.supportsGroups ? (
              <FilterSelect
                label={t("list.group")}
                value={filters.group ?? ""}
                onChange={(value) =>
                  setFilter({ group: (value || undefined) as SubjectGroup | undefined })
                }
                options={[
                  { value: "", label: t("list.groupAll") },
                  ...SUBJECT_GROUPS.map((group) => ({ value: group, label: t(`groups.${group}`) })),
                ]}
              />
            ) : null}
            <FilterSelect
              label={t("list.missingLanguage")}
              value={filters.missingLanguage ?? ""}
              onChange={(value) =>
                setFilter({ missingLanguage: (value || undefined) as ContentLanguage | undefined })
              }
              options={[
                { value: "", label: t("list.missingLanguageAll") },
                ...CONTENT_LANGUAGES.map((language) => ({
                  value: language,
                  label: t("list.missingLanguageOption", { language: t(`languages.${language}`) }),
                })),
              ]}
            />
          </div>
          {list.isError && !list.data ? (
            <ErrorState
              headingLevel="h3"
              title={t("states.loadErrorTitle")}
              message={academicErrorMessage(list.error, t, (key) => tApi(key))}
              onRetry={() => void list.refetch()}
            />
          ) : !list.data ? (
            <LoadingSkeleton variant="list" label={t("states.loading")} />
          ) : list.data.items.length === 0 ? (
            <EmptyState
              headingLevel="h3"
              icon={NetworkIcon}
              title={
                filters.status || filters.group || filters.missingLanguage
                  ? t("states.emptyFiltered")
                  : t("states.empty", { kinds: tKinds(childKind) })
              }
            />
          ) : (
            <>
              {list.isError ? (
                <Alert variant="warning" role="alert">
                  <AlertDescription>
                    {getUserFacingMessage(list.error, (key) => tApi(key))}
                  </AlertDescription>
                </Alert>
              ) : null}
              <ul aria-label={heading} className="grid gap-3" aria-busy={list.isFetching}>
                {list.data.items.map((item) => (
                  <li key={item.id}>
                    <NodeRow item={item} />
                  </li>
                ))}
              </ul>
              <Paging
                page={list.data.page}
                pages={list.data.totalPages}
                total={list.data.totalCount}
                onPage={(page) => setFilters((current) => ({ ...current, page }))}
              />
            </>
          )}
        </>
      )}
    </section>
  );
}

function FilterSelect({
  label,
  value,
  onChange,
  options,
}: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  options: { value: string; label: string }[];
}) {
  const id = useId();
  return (
    <div className="grid gap-2">
      <label htmlFor={id} className="text-sm font-medium">
        {label}
      </label>
      <select
        id={id}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        className={SELECT_CLASS}
      >
        {options.map((option) => (
          <option key={option.value} value={option.value}>
            {option.label}
          </option>
        ))}
      </select>
    </div>
  );
}

/** One item: position, name (link), code and groups (subjects), status, visibility, completeness, children. */
function NodeRow({ item }: { item: NodeSummary }) {
  const t = useTranslations("academic");
  const kind = item.kind as NodeKind;
  const child = CHILD_KIND[kind];
  const name = item.name ?? t("list.untitled");
  return (
    <article className="grid gap-2 rounded-xl border bg-card p-4" data-testid="academic-node-row">
      <div className="flex flex-wrap items-baseline gap-x-3 gap-y-1">
        <span className="text-sm text-muted-foreground">
          {t("list.position", { position: item.displayOrder })}
        </span>
        <h3 className="text-base font-semibold">
          <Link
            href={nodeHref(kind, item.id)}
            lang={item.nameLanguage ?? undefined}
            className="underline-offset-4 hover:underline focus-visible:rounded-sm focus-visible:ring-3 focus-visible:ring-ring focus-visible:outline-none"
          >
            {name}
          </Link>
        </h3>
        {item.code ? (
          <code translate="no" lang="en" className="font-mono text-sm">
            {item.code}
          </code>
        ) : null}
        {item.isNameFallback && item.nameLanguage ? (
          <span className="text-xs text-muted-foreground">
            {t("list.shownIn", { language: t(`languages.${item.nameLanguage}`) })}
          </span>
        ) : null}
      </div>
      <div className="flex flex-wrap gap-2">
        <StatusBadge status={item.status} />
        <VisibilityBadge visibility={item.visibility} />
        <CompletenessBadges node={item} />
      </div>
      {kind === "Subject" ? (
        <p className="text-sm text-muted-foreground">
          {item.groups.length > 0
            ? t("list.groups", {
                groups: item.groups.map((group) => t(`groups.${group}`)).join(", "),
              })
            : t("list.commonToAllGroups")}
        </p>
      ) : null}
      {child ? (
        <p className="text-sm text-muted-foreground">
          {t("list.childCount", { count: item.childCount, kind: t(`kindsPlural.${child}`) })}
        </p>
      ) : null}
    </article>
  );
}

/** Previous/next paging of an academic list (also used by Student browsing). */
export function Paging({
  page,
  pages,
  total,
  onPage,
}: {
  page: number;
  pages: number;
  total: number;
  onPage: (page: number) => void;
}) {
  const t = useTranslations("academic.list");
  if (pages <= 1)
    return <p className="text-sm text-muted-foreground">{t("total", { count: total })}</p>;
  return (
    <nav aria-label={t("pagination")} className="flex flex-wrap items-center gap-3">
      <Button
        type="button"
        variant="outline"
        size="sm"
        disabled={page <= 1}
        onClick={() => onPage(page - 1)}
        className="focus-visible:ring-ring"
      >
        {t("previous")}
      </Button>
      <span className="text-sm" aria-live="polite">
        {t("pageOf", { page, pages, count: total })}
      </span>
      <Button
        type="button"
        variant="outline"
        size="sm"
        disabled={page >= pages}
        onClick={() => onPage(page + 1)}
        className="focus-visible:ring-ring"
      >
        {t("next")}
      </Button>
    </nav>
  );
}

/**
 * Changes the order of all children (up to 100) with buttons and a position choice (no drag and
 * drop): keyboard and screen-reader friendly. Saves the complete order with every item's version; a
 * change made elsewhere meanwhile is refused (409) and the list is reloaded.
 */
function ReorderPanel({
  parent,
  onDone,
}: {
  parent: ListParent;
  onDone: (saved: boolean) => void;
}) {
  const t = useTranslations("academic");
  const tApi = useTranslations("common.apiErrors");
  const all = useList(parent, { page: 1, pageSize: REORDER_PAGE_SIZE });
  const reorder = useReorder();
  const [order, setOrder] = useState<NodeSummary[]>();
  const [failure, setFailure] = useState<string>();
  const [announcement, setAnnouncement] = useState("");
  const items = order ?? all.data?.items;

  if (all.isError && !all.data) {
    return (
      <ErrorState
        headingLevel="h3"
        title={t("states.loadErrorTitle")}
        message={getUserFacingMessage(all.error, (key) => tApi(key))}
        onRetry={() => void all.refetch()}
      />
    );
  }
  if (!items) return <LoadingSkeleton variant="list" label={t("states.loading")} />;

  const move = (from: number, to: number) => {
    if (to < 0 || to >= items.length || from === to) return;
    const next = [...items];
    const [moved] = next.splice(from, 1);
    next.splice(to, 0, moved!);
    setOrder(next);
    setAnnouncement(
      t("reorder.moved", {
        name: moved!.name ?? t("list.untitled"),
        position: to + 1,
        count: next.length,
      }),
    );
  };

  const save = async () => {
    setFailure(undefined);
    const payload = items.map((item) => ({ id: item.id, version: item.version }));
    try {
      if (parent.type === "class") {
        await reorder.mutateAsync({
          level: "subjects",
          classId: parent.classId,
          editionId: parent.editionId,
          items: payload,
        });
      } else {
        await reorder.mutateAsync({
          level: "children",
          parentKind: parent.kind,
          parentId: parent.id,
          items: payload,
        });
      }
      onDone(true);
    } catch (error) {
      setOrder(undefined);
      setFailure(academicErrorMessage(error, t, (key) => tApi(key)));
    }
  };

  return (
    <div className="grid gap-3 rounded-xl border bg-card p-4">
      <p className="text-sm text-muted-foreground">{t("reorder.description")}</p>
      <p className="sr-only" aria-live="assertive">
        {announcement}
      </p>
      <ol aria-label={t("reorder.listLabel")} className="grid gap-2">
        {items.map((item, index) => {
          const name = item.name ?? t("list.untitled");
          return (
            <li
              key={item.id}
              className="flex flex-wrap items-center gap-2 rounded-lg border p-2"
              data-testid="academic-reorder-item"
            >
              <span className="w-8 text-sm text-muted-foreground">{index + 1}</span>
              <span className="min-w-0 flex-1 font-medium" lang={item.nameLanguage ?? undefined}>
                {name}
              </span>
              <Button
                type="button"
                variant="outline"
                size="icon-sm"
                aria-label={t("reorder.moveUp", { name })}
                disabled={index === 0}
                onClick={() => move(index, index - 1)}
              >
                <ArrowUpIcon aria-hidden="true" />
              </Button>
              <Button
                type="button"
                variant="outline"
                size="icon-sm"
                aria-label={t("reorder.moveDown", { name })}
                disabled={index === items.length - 1}
                onClick={() => move(index, index + 1)}
              >
                <ArrowDownIcon aria-hidden="true" />
              </Button>
              <select
                aria-label={t("reorder.position", { name })}
                value={index + 1}
                onChange={(event) => move(index, Number(event.target.value) - 1)}
                className={`${SELECT_CLASS} w-20`}
              >
                {items.map((_, position) => (
                  <option key={position} value={position + 1}>
                    {position + 1}
                  </option>
                ))}
              </select>
            </li>
          );
        })}
      </ol>
      {failure ? (
        <Alert variant="destructive" role="alert">
          <AlertDescription>{failure}</AlertDescription>
        </Alert>
      ) : null}
      <div className="flex flex-wrap gap-2">
        <Button
          type="button"
          disabled={reorder.isPending || !order}
          onClick={() => void save()}
          className="focus-visible:ring-ring"
        >
          {t("reorder.save")}
        </Button>
        <Button
          type="button"
          variant="outline"
          onClick={() => onDone(false)}
          className="focus-visible:ring-ring"
        >
          {t("actions.cancel")}
        </Button>
      </div>
    </div>
  );
}
