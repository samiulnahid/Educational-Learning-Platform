"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  type AnchorKind,
  archiveItem,
  createTextNote,
  createVersion,
  getItem,
  listItems,
  requestRevision,
  restoreVersion,
  runVersionOperation,
  saveDraft,
  type TranslationInput,
  type VersionOperation,
  type WithdrawalCategory,
  withdrawVersion,
} from "@/features/content/api";
import { apiClient } from "@/lib/api/client";

/**
 * Content data in the browser (C0). Mutations are never retried automatically. After every write,
 * whatever its outcome, everything content is reloaded, so no view keeps a stale state or token (tokens
 * change with every write; the API refuses stale ones with 409).
 */
export const contentKeys = {
  all: ["content"] as const,
  list: (anchorKind: AnchorKind, anchorId: string, page: number) =>
    ["content", "list", anchorKind, anchorId, page] as const,
  item: (itemId: string) => ["content", "item", itemId] as const,
};

export function useContentItems(anchorKind: AnchorKind, anchorId: string, page: number) {
  return useQuery({
    queryKey: contentKeys.list(anchorKind, anchorId, page),
    queryFn: ({ signal }) => listItems(apiClient, anchorKind, anchorId, page, { signal }),
    placeholderData: keepPreviousData,
  });
}

export function useContentItem(itemId: string) {
  return useQuery({
    queryKey: contentKeys.item(itemId),
    queryFn: ({ signal }) => getItem(apiClient, itemId, { signal }),
  });
}

function useContentMutation<TVariables, TResult>(
  mutationFn: (variables: TVariables) => Promise<TResult>,
  onSuccess?: (result: TResult) => void,
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn,
    onSuccess,
    onSettled: () => queryClient.invalidateQueries({ queryKey: contentKeys.all }),
  });
}

export const useCreateTextNote = () =>
  useContentMutation(
    (variables: { anchorKind: AnchorKind; anchorId: string; translations: TranslationInput[] }) =>
      createTextNote(apiClient, variables),
  );

export const useCreateVersion = () =>
  useContentMutation((variables: { itemId: string; sourceVersionId: string; version: string }) =>
    createVersion(apiClient, variables.itemId, {
      sourceVersionId: variables.sourceVersionId,
      version: variables.version,
    }),
  );

/**
 * A successful save answers with the item as it is now; it is written to the item's cache before the save resolves,
 * so an editor reopened right after a save starts from the saved text and its new token, never from the data loaded
 * before the save (C0 Defect A). Everything content is still reloaded afterwards, as for every write.
 */
export const useSaveDraft = () => {
  const queryClient = useQueryClient();
  return useContentMutation(
    (variables: {
      itemId: string;
      versionId: string;
      version: string;
      translations: TranslationInput[];
    }) =>
      saveDraft(apiClient, variables.itemId, variables.versionId, {
        version: variables.version,
        translations: variables.translations,
      }),
    (detail) => queryClient.setQueryData(contentKeys.item(detail.item.id), detail),
  );
};

export const useVersionOperation = () =>
  useContentMutation(
    (variables: {
      itemId: string;
      versionId: string;
      operation: VersionOperation;
      version: string;
    }) =>
      runVersionOperation(
        apiClient,
        variables.itemId,
        variables.versionId,
        variables.operation,
        variables.version,
      ),
  );

export const useRequestRevision = () =>
  useContentMutation(
    (variables: { itemId: string; versionId: string; version: string; comment: string }) =>
      requestRevision(apiClient, variables.itemId, variables.versionId, {
        version: variables.version,
        comment: variables.comment,
      }),
  );

export const useWithdraw = () =>
  useContentMutation(
    (variables: {
      itemId: string;
      versionId: string;
      version: string;
      category: WithdrawalCategory;
      reason: string;
    }) =>
      withdrawVersion(apiClient, variables.itemId, variables.versionId, {
        version: variables.version,
        category: variables.category,
        reason: variables.reason,
      }),
  );

export const useRestore = () =>
  useContentMutation(
    (variables: { itemId: string; versionId: string; version: string; reason: string }) =>
      restoreVersion(apiClient, variables.itemId, variables.versionId, {
        version: variables.version,
        reason: variables.reason,
      }),
  );

export const useArchiveItem = () =>
  useContentMutation((variables: { itemId: string; version: string }) =>
    archiveItem(apiClient, variables.itemId, variables.version),
  );
