"use client";

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";

import {
  changeLifecycle,
  createChild,
  createSubject,
  type ContentLanguage,
  type CreateSubjectInput,
  deleteNode,
  getNode,
  type LifecycleOperation,
  listChildren,
  listClasses,
  listEditions,
  type ListFilters,
  listSubjects,
  type NodeDetail,
  type NodeKind,
  removeTranslation,
  reorderChildren,
  type ReorderItem,
  reorderSubjects,
  saveTranslation,
  type SubjectGroup,
  type TranslationInput,
  updateSubject,
} from "@/features/academic/api";
import { apiClient } from "@/lib/api/client";

/**
 * Academic structure data in the browser (L1.3). Sign-in and sign-out clear the whole query cache.
 * Mutations are never retried automatically (query-client defaults). After every write, whatever
 * its outcome, everything academic is reloaded, so no view keeps a stale status, order or version
 * (versions change with every write; the API refuses stale ones with 409).
 */
export const academicKeys = {
  all: ["academic"] as const,
  editions: () => ["academic", "editions"] as const,
  classes: () => ["academic", "classes"] as const,
  subjects: (classId: string, filters: ListFilters) =>
    ["academic", "subjects", classId, filters] as const,
  children: (kind: NodeKind, parentId: string, filters: ListFilters) =>
    ["academic", "children", kind, parentId, filters] as const,
  node: (kind: NodeKind, id: string) => ["academic", "node", kind, id] as const,
};

export function useEditions() {
  return useQuery({
    queryKey: academicKeys.editions(),
    queryFn: ({ signal }) => listEditions(apiClient, { signal }),
  });
}

export function useClasses() {
  return useQuery({
    queryKey: academicKeys.classes(),
    queryFn: ({ signal }) => listClasses(apiClient, { signal }),
  });
}

export function useSubjects(classId: string, filters: ListFilters) {
  return useQuery({
    queryKey: academicKeys.subjects(classId, filters),
    queryFn: ({ signal }) => listSubjects(apiClient, classId, filters, { signal }),
    placeholderData: keepPreviousData,
  });
}

export function useChildren(
  parentKind: NodeKind,
  parentId: string,
  filters: ListFilters,
  enabled = true,
) {
  return useQuery({
    queryKey: academicKeys.children(parentKind, parentId, filters),
    queryFn: ({ signal }) => listChildren(apiClient, parentKind, parentId, filters, { signal }),
    placeholderData: keepPreviousData,
    enabled,
  });
}

export function useNode(kind: NodeKind, id: string) {
  return useQuery({
    queryKey: academicKeys.node(kind, id),
    queryFn: ({ signal }) => getNode(apiClient, kind, id, { signal }),
  });
}

/** Reloads everything academic after a write (also after a failed one: the server state decides). */
function useAcademicMutation<TVariables, TResult>(
  mutationFn: (variables: TVariables) => Promise<TResult>,
) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn,
    onSettled: () => queryClient.invalidateQueries({ queryKey: academicKeys.all }),
  });
}

export const useCreateSubject = () =>
  useAcademicMutation((variables: { classId: string; input: CreateSubjectInput }) =>
    createSubject(apiClient, variables.classId, variables.input),
  );

export const useCreateChild = () =>
  useAcademicMutation(
    (variables: { parentKind: NodeKind; parentId: string; translations: TranslationInput[] }) =>
      createChild(apiClient, variables.parentKind, variables.parentId, variables.translations),
  );

export const useUpdateSubject = () =>
  useAcademicMutation(
    (variables: { id: string; code: string; groups: SubjectGroup[]; version: string }) =>
      updateSubject(apiClient, variables.id, variables),
  );

export const useSaveTranslation = () =>
  useAcademicMutation(
    (variables: {
      kind: NodeKind;
      id: string;
      language: ContentLanguage;
      name: string;
      description: string | null;
      version: string | null;
    }): Promise<NodeDetail> =>
      saveTranslation(apiClient, variables.kind, variables.id, variables.language, variables),
  );

export const useRemoveTranslation = () =>
  useAcademicMutation(
    (variables: { kind: NodeKind; id: string; language: ContentLanguage; version: string }) =>
      removeTranslation(
        apiClient,
        variables.kind,
        variables.id,
        variables.language,
        variables.version,
      ),
  );

export const useLifecycle = () =>
  useAcademicMutation(
    (variables: { kind: NodeKind; id: string; operation: LifecycleOperation; version: string }) =>
      changeLifecycle(
        apiClient,
        variables.kind,
        variables.id,
        variables.operation,
        variables.version,
      ),
  );

export const useDeleteNode = () =>
  useAcademicMutation((variables: { kind: NodeKind; id: string; version: string }) =>
    deleteNode(apiClient, variables.kind, variables.id, variables.version),
  );

export const useReorder = () =>
  useAcademicMutation(
    (
      variables:
        | { level: "subjects"; classId: string; editionId: string; items: ReorderItem[] }
        | { level: "children"; parentKind: NodeKind; parentId: string; items: ReorderItem[] },
    ) =>
      variables.level === "subjects"
        ? reorderSubjects(apiClient, variables.classId, variables.editionId, variables.items)
        : reorderChildren(apiClient, variables.parentKind, variables.parentId, variables.items),
  );
