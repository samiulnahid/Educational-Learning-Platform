"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import type { AnchorKind } from "@/features/content/api";
import {
  getMyContentItem,
  listMyContent,
  myContentFilePath,
  requestMyVideoPlayback,
} from "@/features/student-content/api";
import { apiClient, apiUrl } from "@/lib/api/client";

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

/**
 * L2.1: downloads a file of a lesson. First the lesson is read again (this also renews an expired session and confirms
 * the Student may still open it and the file still belongs to its published version), then the browser follows the
 * file's URL itself and saves the attachment. Resolves to `false` when the file is gone.
 */
export function useDownloadMyContentFile() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (variables: { itemId: string; fileId: string }) => {
      const lesson = await getMyContentItem(apiClient, variables.itemId);
      queryClient.setQueryData(studentContentKeys.item(variables.itemId), lesson);
      const present = lesson.files.some((file) => file.id === variables.fileId);
      if (present) {
        window.location.assign(apiUrl(myContentFilePath(variables.itemId, variables.fileId)));
      }
      return present;
    },
  });
}

/**
 * L3.2b-1: asks for a short-lived address to watch a video lesson. The answer stays in this mutation's memory only (it
 * is a credential): never in the query cache, storage or a log. Not retried: every request counts toward the limits.
 */
export function usePlayMyVideo() {
  return useMutation({
    mutationFn: (itemId: string) => requestMyVideoPlayback(apiClient, itemId),
    retry: false,
  });
}
