"use client";

import { useRef, useState } from "react";
import { ChevronLeftIcon, ChevronRightIcon, RotateCcwIcon, ScrollTextIcon } from "lucide-react";
import { useTranslations } from "next-intl";

import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";
import { PageHeader } from "@/components/shared/page-header";
import { Button } from "@/components/ui/button";
import {
  AUDIT_DEFAULT_PAGE_SIZE,
  AUDIT_ERROR_CODES,
  AUDIT_PAGE_SIZES,
  type AuditFilters as ApiFilters,
} from "@/features/audit/api";
import { AuditFilters } from "@/features/audit/components/audit-filters";
import { AuditLogDetailSheet } from "@/features/audit/components/audit-log-detail";
import { AuditLogList } from "@/features/audit/components/audit-log-list";
import {
  type AuditPaging,
  currentCursor,
  FIRST_PAGE,
  hasPreviousPage,
  nextPage,
  pageNumber,
  previousPage,
} from "@/features/audit/pagination";
import { useAuditLogPage } from "@/features/audit/queries";
import {
  type AuditFilterValues,
  EMPTY_AUDIT_FILTERS,
  hasAuditFilters,
  toAuditFilters,
} from "@/features/audit/schemas";
import { getUserFacingMessage, isApiError } from "@/lib/api/errors";

const FOCUS = "focus-visible:ring-ring";

/**
 * Admin › Audit log (S2.4, SZ-07). The route has already checked `audit.read` on the server, so this
 * renders only for SuperAdmin; the API checks it again for every request. Read-only: no edit,
 * delete, export or bulk action exists.
 *
 * Events are fetched in the browser, newest first, one page at a time with the API's cursor
 * (decision D3). Changing the filters or the page size starts again at page 1. When a page is
 * changed, focus moves to the results heading and the page's summary is announced. A cursor the API
 * refuses (expired or no longer valid, `audit.cursor_invalid`) offers the first page.
 */
export function AuditLogPage() {
  const t = useTranslations("audit");
  const [formValues, setFormValues] = useState<AuditFilterValues>(EMPTY_AUDIT_FILTERS);
  const [filters, setFilters] = useState<ApiFilters>({});
  const [pageSize, setPageSize] = useState<number>(AUDIT_DEFAULT_PAGE_SIZE);
  const [paging, setPaging] = useState<AuditPaging>(FIRST_PAGE);
  const [openId, setOpenId] = useState<string>();
  const heading = useRef<HTMLHeadingElement>(null);
  const page = useAuditLogPage({ filters, pageSize, cursor: currentCursor(paging) });
  const opener = useRef<HTMLElement | null>(null);

  const restart = (next: { filters?: ApiFilters; pageSize?: number }) => {
    if (next.filters) setFilters(next.filters);
    if (next.pageSize) setPageSize(next.pageSize);
    setPaging(FIRST_PAGE);
  };
  const goTo = (next: AuditPaging) => {
    setPaging(next);
    heading.current?.focus();
  };

  return (
    <div className="grid gap-8">
      <PageHeader title={t("page.title")} description={t("page.description")} />
      <AuditFilters
        applied={formValues}
        onApply={(values) => {
          setFormValues(values);
          restart({ filters: toAuditFilters(values) });
        }}
        onClear={() => {
          setFormValues(EMPTY_AUDIT_FILTERS);
          restart({ filters: {} });
        }}
      />
      <section aria-labelledby="audit-results-heading" className="grid gap-4">
        <div className="flex flex-wrap items-end justify-between gap-3">
          <h2
            id="audit-results-heading"
            ref={heading}
            tabIndex={-1}
            className="scroll-mt-24 text-lg font-semibold outline-none"
          >
            {t("list.heading")}
          </h2>
          <div className="grid gap-1">
            <label htmlFor="audit-page-size" className="text-sm font-medium">
              {t("paging.pageSize")}
            </label>
            <select
              id="audit-page-size"
              value={pageSize}
              onChange={(event) => restart({ pageSize: Number(event.target.value) })}
              className="h-8 rounded-lg border border-input bg-background px-2 text-sm outline-none focus-visible:border-ring focus-visible:ring-3 focus-visible:ring-ring dark:bg-input/30"
            >
              {AUDIT_PAGE_SIZES.map((size) => (
                <option key={size} value={size}>
                  {size}
                </option>
              ))}
            </select>
          </div>
        </div>
        {/*
          One status for the page summary, kept mounted across loading and results (C4): screen
          readers announce changes of an existing live region, not always a newly inserted one.
        */}
        <p role="status" className="text-sm text-muted-foreground" data-testid="audit-summary">
          {page.data && page.data.items.length > 0
            ? t("list.summary", { count: page.data.items.length, page: pageNumber(paging) })
            : null}
        </p>
        <Results
          page={page}
          filters={filters}
          paging={paging}
          onPage={goTo}
          onFirstPage={() => goTo(FIRST_PAGE)}
          onClearFilters={() => {
            setFormValues(EMPTY_AUDIT_FILTERS);
            restart({ filters: {} });
          }}
          onOpen={(id, element) => {
            // The clicked "Details" button itself (C3): Safari and Firefox on macOS do not focus a
            // button on click, so `document.activeElement` would not be it.
            opener.current = element;
            setOpenId(id);
          }}
        />
      </section>
      <AuditLogDetailSheet
        id={openId}
        onClose={() => setOpenId(undefined)}
        returnFocusTo={() => opener.current}
      />
    </div>
  );
}

function Results({
  page,
  filters,
  paging,
  onPage,
  onFirstPage,
  onClearFilters,
  onOpen,
}: {
  /** The current page's query (owned by the page, which also announces its summary). */
  page: ReturnType<typeof useAuditLogPage>;
  filters: ApiFilters;
  paging: AuditPaging;
  onPage: (paging: AuditPaging) => void;
  onFirstPage: () => void;
  onClearFilters: () => void;
  onOpen: (id: string, opener: HTMLElement) => void;
}) {
  const t = useTranslations("audit");
  const tApi = useTranslations("common.apiErrors");
  const filtered = hasAuditFilters(filters);

  if (page.isError) {
    const cursorRefused =
      isApiError(page.error) && page.error.code === AUDIT_ERROR_CODES.cursorInvalid;
    return cursorRefused ? (
      <ErrorState
        headingLevel="h3"
        title={t("states.cursorInvalidTitle")}
        message={t("states.cursorInvalidDescription")}
        actions={
          <Button type="button" onClick={onFirstPage} className={FOCUS}>
            <RotateCcwIcon data-icon="inline-start" aria-hidden="true" />
            {t("states.firstPage")}
          </Button>
        }
      />
    ) : (
      <>
        <ErrorState
          headingLevel="h3"
          title={t("states.loadErrorTitle")}
          message={getUserFacingMessage(page.error, (key) => tApi(key))}
          onRetry={() => void page.refetch()}
        />
        {hasPreviousPage(paging) ? (
          <Pager paging={paging} nextCursor={null} busy={false} onPage={onPage} />
        ) : null}
      </>
    );
  }

  if (page.data === undefined) {
    return <LoadingSkeleton variant="list" count={5} label={t("states.loading")} />;
  }

  const { items, nextCursor } = page.data;
  if (items.length === 0 && !hasPreviousPage(paging)) {
    return filtered ? (
      <EmptyState
        headingLevel="h3"
        icon={ScrollTextIcon}
        title={t("states.emptyFilteredTitle")}
        description={t("states.emptyFilteredDescription")}
        action={
          <Button type="button" variant="outline" onClick={onClearFilters} className={FOCUS}>
            {t("filters.clear")}
          </Button>
        }
      />
    ) : (
      <EmptyState
        headingLevel="h3"
        icon={ScrollTextIcon}
        title={t("states.emptyTitle")}
        description={t("states.emptyDescription")}
      />
    );
  }

  return (
    <div className="grid gap-4" aria-busy={page.isFetching || undefined}>
      <AuditLogList items={items} onOpen={onOpen} />
      <Pager
        paging={paging}
        nextCursor={nextCursor ?? null}
        busy={page.isFetching}
        onPage={onPage}
      />
    </div>
  );
}

function Pager({
  paging,
  nextCursor,
  busy,
  onPage,
}: {
  paging: AuditPaging;
  nextCursor: string | null;
  busy: boolean;
  onPage: (paging: AuditPaging) => void;
}) {
  const t = useTranslations("audit.paging");
  return (
    <nav aria-label={t("label")} className="flex flex-wrap items-center justify-between gap-3">
      <Button
        type="button"
        variant="outline"
        className={FOCUS}
        disabled={busy || !hasPreviousPage(paging)}
        onClick={() => onPage(previousPage(paging))}
      >
        <ChevronLeftIcon data-icon="inline-start" aria-hidden="true" />
        {t("previous")}
      </Button>
      <span className="text-sm text-muted-foreground">
        {t("page", { page: pageNumber(paging) })}
      </span>
      <Button
        type="button"
        variant="outline"
        className={FOCUS}
        disabled={busy || nextCursor === null}
        onClick={() => nextCursor && onPage(nextPage(paging, nextCursor))}
      >
        {t("next")}
        <ChevronRightIcon data-icon="inline-end" aria-hidden="true" />
      </Button>
    </nav>
  );
}
