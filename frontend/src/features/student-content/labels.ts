import { SUBSCRIPTION_REQUIRED } from "@/features/student-content/api";
import { isApiError } from "@/lib/api/errors";

/** The Student reader of one lesson (C.2). */
export const myContentItemHref = (itemId: string) => `/student/content/${itemId}`;

/** Whether the API answered that the lesson needs a subscription (`403 content.subscription_required`). */
export function isSubscriptionRequired(error: unknown): boolean {
  return isApiError(error) && error.status === 403 && error.code === SUBSCRIPTION_REQUIRED;
}
