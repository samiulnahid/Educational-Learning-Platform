"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  type AnchorKind,
  archiveItem,
  setPreview,
  createCqQuestion,
  createQuestion,
  createTextNote,
  createVideo,
  previewVideo,
  refreshVideo,
  removeVideo,
  reserveVideoUpload,
  saveVideoDraft,
  uploadVideoFile,
  type CqQuestionInput,
  saveCqQuestionDraft,
  getQuestionDuplicates,
  type QuestionInput,
  saveQuestionDraft,
  assetDownloadPath,
  createVersion,
  deleteAsset,
  getItem,
  getLessonOrder,
  getVersion,
  type LessonKind,
  listItems,
  reorderLessons,
  requestRevision,
  restoreVersion,
  runVersionOperation,
  saveDraft,
  type TranslationInput,
  uploadAsset,
  type VersionOperation,
  type WithdrawalCategory,
  withdrawVersion,
} from "@/features/content/api";
import {
  apiClient,
  apiUploader,
  apiUploadSession,
  apiUrl,
  type UploadProgress,
} from "@/lib/api/client";
import { createVideoUploader } from "@/features/content/video-upload";

/**
 * Content data in the browser (C0). Mutations are never retried automatically. After every write,
 * whatever its outcome, everything content is reloaded, so no view keeps a stale state or token (tokens
 * change with every write; the API refuses stale ones with 409).
 */
export const contentKeys = {
  all: ["content"] as const,
  list: (anchorKind: AnchorKind, anchorId: string, page: number, kind?: LessonKind) =>
    ["content", "list", anchorKind, anchorId, page, kind ?? null] as const,
  lessons: (anchorKind: AnchorKind, anchorId: string) =>
    ["content", "lessons", anchorKind, anchorId] as const,
  item: (itemId: string) => ["content", "item", itemId] as const,
  // Under the item's key, so every reload of the item (after each write) reloads its version texts too.
  version: (itemId: string, versionId: string) =>
    ["content", "item", itemId, "version", versionId] as const,
  duplicates: (itemId: string) => ["content", "item", itemId, "duplicates"] as const,
};

export function useContentItems(
  anchorKind: AnchorKind,
  anchorId: string,
  page: number,
  kind?: LessonKind,
) {
  return useQuery({
    queryKey: contentKeys.list(anchorKind, anchorId, page, kind),
    queryFn: ({ signal }) =>
      listItems(apiClient, anchorKind, anchorId, page, {
        signal,
        ...(kind ? { contentType: "TextNote" as const, kind } : {}),
      }),
    placeholderData: keepPreviousData,
  });
}

export function useContentItem(itemId: string) {
  return useQuery({
    queryKey: contentKeys.item(itemId),
    queryFn: ({ signal }) => getItem(apiClient, itemId, { signal }),
  });
}

/**
 * One version's full text, read on demand (only when `enabled`): the item response carries the text of the open and
 * the Published version only.
 */
export function useContentVersion(itemId: string, versionId: string, enabled: boolean) {
  return useQuery({
    queryKey: contentKeys.version(itemId, versionId),
    queryFn: ({ signal }) => getVersion(apiClient, itemId, versionId, { signal }),
    enabled,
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
    (variables: {
      anchorKind: AnchorKind;
      anchorId: string;
      translations: TranslationInput[];
      kind?: LessonKind;
    }) => createTextNote(apiClient, variables),
  );

export const useCreateQuestion = () =>
  useContentMutation((variables: QuestionInput & { anchorKind: AnchorKind; anchorId: string }) =>
    createQuestion(apiClient, variables),
  );

/** As useSaveDraft: the saved item goes into the cache before the save resolves (C0 Defect A). */
export const useSaveQuestionDraft = () => {
  const queryClient = useQueryClient();
  return useContentMutation(
    (variables: QuestionInput & { itemId: string; versionId: string; version: string }) =>
      saveQuestionDraft(apiClient, variables.itemId, variables.versionId, variables),
    (detail) => queryClient.setQueryData(contentKeys.item(detail.item.id), detail),
  );
};

export const useCreateCqQuestion = () =>
  useContentMutation((variables: CqQuestionInput & { anchorKind: AnchorKind; anchorId: string }) =>
    createCqQuestion(apiClient, variables),
  );

/** As useSaveQuestionDraft, for a CQ (L6.2). */
export const useSaveCqQuestionDraft = () => {
  const queryClient = useQueryClient();
  return useContentMutation(
    (variables: CqQuestionInput & { itemId: string; versionId: string; version: string }) =>
      saveCqQuestionDraft(apiClient, variables.itemId, variables.versionId, variables),
    (detail) => queryClient.setQueryData(contentKeys.item(detail.item.id), detail),
  );
};

/** OB-41 duplicate warning of one question (reloaded with the item after every write). */
export function useQuestionDuplicates(itemId: string, enabled: boolean) {
  return useQuery({
    queryKey: contentKeys.duplicates(itemId),
    queryFn: ({ signal }) => getQuestionDuplicates(apiClient, itemId, { signal }),
    enabled,
  });
}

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
      kind?: LessonKind;
    }) =>
      saveDraft(apiClient, variables.itemId, variables.versionId, {
        version: variables.version,
        translations: variables.translations,
        kind: variables.kind,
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

export const useSetPreview = () =>
  useContentMutation((variables: { itemId: string; preview: boolean; version: string }) =>
    setPreview(apiClient, variables.itemId, {
      preview: variables.preview,
      version: variables.version,
    }),
  );

// ---------------------------------------------------------------- lesson order (L2.1)

/** The lessons of an anchor in Student order, with the order's token (reloaded after every content write). */
export function useLessonOrder(anchorKind: AnchorKind, anchorId: string, enabled = true) {
  return useQuery({
    queryKey: contentKeys.lessons(anchorKind, anchorId),
    queryFn: ({ signal }) => getLessonOrder(apiClient, anchorKind, anchorId, { signal }),
    enabled,
  });
}

/** A successful reorder answers with the new order and token, which go into the cache before it resolves. */
export const useReorderLessons = () => {
  const queryClient = useQueryClient();
  return useContentMutation(
    (variables: {
      anchorKind: AnchorKind;
      anchorId: string;
      itemIds: readonly string[];
      version: string;
    }) =>
      reorderLessons(apiClient, variables.anchorKind, variables.anchorId, {
        itemIds: variables.itemIds,
        version: variables.version,
      }),
    (order) =>
      queryClient.setQueryData(contentKeys.lessons(order.anchorKind, order.anchorId), order),
  );
};

// ---------------------------------------------------------------- files of a version (OB-61)

/**
 * A file change does not change any token or list, so only the item is reloaded afterwards (whatever the outcome:
 * a refused upload may mean the version changed elsewhere).
 */
function useItemMutation<TVariables extends { itemId: string }, TResult>(
  mutationFn: (variables: TVariables) => Promise<TResult>,
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn,
    onSettled: (_result, _error, variables) =>
      queryClient.invalidateQueries({ queryKey: contentKeys.item(variables.itemId) }),
  });
}

export const useUploadAsset = () =>
  useItemMutation(
    (variables: {
      itemId: string;
      versionId: string;
      file: File;
      onProgress?: (progress: UploadProgress) => void;
      signal?: AbortSignal;
    }) =>
      uploadAsset(apiUploader, variables.itemId, variables.versionId, variables.file, {
        onProgress: variables.onProgress,
        signal: variables.signal,
      }),
  );

export const useDeleteAsset = () =>
  useItemMutation((variables: { itemId: string; versionId: string; assetId: string }) =>
    deleteAsset(apiClient, variables.itemId, variables.versionId, variables.assetId),
  );

/**
 * Downloads a file: first the item is read again (metadata only; this also renews an expired session and confirms the
 * caller may still see the version and the file is still there), then the browser follows the file's URL itself and
 * saves the attachment, so the bytes never pass through page memory. Resolves to `false` when the file is gone.
 */
export function useDownloadAsset() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (variables: { itemId: string; versionId: string; assetId: string }) => {
      const detail = await getItem(apiClient, variables.itemId);
      queryClient.setQueryData(contentKeys.item(variables.itemId), detail);
      const present = detail.versions.some(
        (version) =>
          version.id === variables.versionId &&
          version.assets.some((asset) => asset.id === variables.assetId),
      );
      if (present) {
        window.location.assign(
          apiUrl(assetDownloadPath(variables.itemId, variables.versionId, variables.assetId)),
        );
      }
      return present;
    },
  });
}

// ---------------------------------------------------------------- video lessons (L3.1)

export const useCreateVideo = () =>
  useContentMutation(
    (variables: { anchorKind: AnchorKind; anchorId: string; translations: TranslationInput[] }) =>
      createVideo(apiClient, variables),
  );

/** As useSaveDraft: the saved item goes into the cache before the save resolves (C0 Defect A). */
export const useSaveVideoDraft = () => {
  const queryClient = useQueryClient();
  return useContentMutation(
    (variables: {
      itemId: string;
      versionId: string;
      version: string;
      translations: TranslationInput[];
    }) => saveVideoDraft(apiClient, variables.itemId, variables.versionId, variables),
    (detail) => queryClient.setQueryData(contentKeys.item(detail.item.id), detail),
  );
};

/** L3.2a: resumable (tus) video uploads from this browser tab. */
const videoUploader = createVideoUploader({ session: apiUploadSession });

/**
 * Reserves an upload address for the file's exact size and sends the file to it (resumable), reporting progress. The
 * item is reloaded afterwards whatever the outcome (the reservation changed the Draft's token and video, even when
 * the upload then failed).
 */
export const useUploadVideo = () =>
  useItemMutation(
    async (variables: {
      itemId: string;
      versionId: string;
      version: string;
      file: File;
      onReserved?: () => void;
      onProgress?: (progress: UploadProgress) => void;
      signal?: AbortSignal;
    }) => {
      const reserved = await reserveVideoUpload(
        apiClient,
        variables.itemId,
        variables.versionId,
        variables.version,
        variables.file.size,
      );
      variables.onReserved?.();
      await uploadVideoFile(videoUploader, reserved.uploadUrl, variables.file, {
        onProgress: variables.onProgress,
        signal: variables.signal,
      });
      return reserved.video;
    },
  );

export const useRefreshVideo = () =>
  useItemMutation((variables: { itemId: string; versionId: string }) =>
    refreshVideo(apiClient, variables.itemId, variables.versionId),
  );

export const useRemoveVideo = () =>
  useItemMutation((variables: { itemId: string; versionId: string }) =>
    removeVideo(apiClient, variables.itemId, variables.versionId),
  );

/** A preview changes nothing: nothing is reloaded. */
export const usePreviewVideo = () =>
  useMutation({
    mutationFn: (variables: { itemId: string; versionId: string }) =>
      previewVideo(apiClient, variables.itemId, variables.versionId),
  });
