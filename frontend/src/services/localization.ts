import type { ApiClient, ApiRequestOptions } from "@/lib/api/client";
import type { components } from "@/lib/api/schema";

/**
 * Localization endpoint (`/api/v1/localization`). Types come from the generated OpenAPI schema.
 */

type Schemas = components["schemas"];

export type LocalizationSettings =
  Schemas["LearningPlatform.Contracts.Platform.LocalizationSettingsResponse"];
export type LanguageOption = Schemas["LearningPlatform.Contracts.Platform.LanguageResponse"];

type CallOptions = Pick<ApiRequestOptions, "signal" | "cache" | "next">;

/** Platform default language and enabled languages (public endpoint). */
export function getLocalizationSettings(
  client: Pick<ApiClient, "get">,
  options?: CallOptions,
): Promise<LocalizationSettings> {
  return client.get<LocalizationSettings>("/api/v1/localization", options);
}
