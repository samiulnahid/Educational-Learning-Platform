/**
 * Cursor paging of the audit list (S2.4; the approved cursor exception, decision D3). The API only
 * offers "the page after this cursor", so the page keeps the cursors it has followed: going back
 * re-reads the previous cursor. Changing the filters or the page size starts again at page 1.
 */
export type AuditPaging = {
  /** The cursor of every page visited so far; `undefined` for page 1. The last one is the current page. */
  readonly cursors: readonly (string | undefined)[];
};

export const FIRST_PAGE: AuditPaging = { cursors: [undefined] };

export function currentCursor(paging: AuditPaging): string | undefined {
  return paging.cursors[paging.cursors.length - 1];
}

/** 1 for the first page. */
export function pageNumber(paging: AuditPaging): number {
  return paging.cursors.length;
}

export function nextPage(paging: AuditPaging, nextCursor: string): AuditPaging {
  return { cursors: [...paging.cursors, nextCursor] };
}

export function previousPage(paging: AuditPaging): AuditPaging {
  return paging.cursors.length > 1 ? { cursors: paging.cursors.slice(0, -1) } : paging;
}

export const hasPreviousPage = (paging: AuditPaging) => paging.cursors.length > 1;
