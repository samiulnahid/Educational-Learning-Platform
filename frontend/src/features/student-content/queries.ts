"use client";

import { keepPreviousData, useQuery } from "@tanstack/react-query";

import type { AnchorKind } from "@/features/content/api";
import { getMyContentItem, listMyContent } from "@/features/student-content/api";
import { apiClient } from "@/lib/api/client";

/**
 * Student content in the browser (C.2). Read-only; a list is loaded only when the Student opens the lessons of an
 * academic item. The shared defaults retry only transient failures, so a `403` or `404` is final.
 */
export const studentContentKeys = {
  all: ["student-content"] as const,
  list: (anchorKind: AnchorKind, anchorId: string, page: number) =>
    ["student-content", "list", anchorKind, anchorId, page] as const,
  item: (itemId: string) => ["student-content", "item", itemId] as const,
};

export function useMyContent(anchorKind: AnchorKind, anchorId: string, page: number) {
  return useQuery({
    queryKey: studentContentKeys.list(anchorKind, anchorId, page),
    queryFn: ({ signal }) => listMyContent(apiClient, anchorKind, anchorId, page, { signal }),
    placeholderData: keepPreviousData,
  });
}

export function useMyContentItem(itemId: string) {
  return useQuery({
    queryKey: studentContentKeys.item(itemId),
    queryFn: ({ signal }) => getMyContentItem(apiClient, itemId, { signal }),
  });
}
