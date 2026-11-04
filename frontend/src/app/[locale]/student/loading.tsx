"use client";

// Client Component on purpose: see app/[locale]/loading.tsx.
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";

export default function StudentLoading() {
  return <LoadingSkeleton variant="page" />;
}
