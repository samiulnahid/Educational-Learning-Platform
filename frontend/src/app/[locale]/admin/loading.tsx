"use client";

// Client Component on purpose: see app/[locale]/loading.tsx.
import { LoadingSkeleton } from "@/components/shared/loading-skeleton";

export default function AdminLoading() {
  return <LoadingSkeleton variant="page" />;
}
