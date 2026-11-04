import { getPublicEnv } from "@/config/env";
import {
  ApiError,
  CLIENT_ERROR_CODES,
  createApiErrorFromFailure,
  createApiErrorFromResponse,
} from "@/lib/api/errors";

/**
 * Fetch-based API client shared by the browser and server entry points.
 *
 * - Browser code uses `apiClient` from this module (public base URL, cookies included).
 * - Server Components use `serverApiClient` from `@/lib/api/server` (internal base URL).
 * - Components never call `fetch` against the API directly.
 *
 * Authentication is not wired yet: from the authentication module onward the API sets HttpOnly
 * cookies, which `credentials: "include"` sends automatically. Tokens are never stored in
 * localStorage or read by JavaScript.
 */

export const CORRELATION_ID_HEADER = "X-Correlation-Id";

export type HttpMethod = "GET" | "POST" | "PUT" | "PATCH" | "DELETE";

export type QueryValue = string | number | boolean | null | undefined;

export type ApiRequestOptions = {
  method?: HttpMethod;
  /** Serialised as JSON. Use `FormData` for multipart uploads. */
  body?: unknown;
  query?: Record<string, QueryValue | readonly QueryValue[]>;
  headers?: HeadersInit;
  signal?: AbortSignal;
  /** Next.js fetch cache options, for Server Component calls. */
  cache?: RequestCache;
  next?: NextFetchRequestConfig;
};

export type ApiClientOptions = {
  /** Resolved lazily so environment validation only runs when the API is actually called. */
  baseUrl: () => string;
  credentials?: RequestCredentials;
  /** Extra headers added to every request (for example forwarded auth headers on the server). */
  defaultHeaders?: () => HeadersInit | Promise<HeadersInit>;
};

export type ApiClient = {
  request<T>(path: string, options?: ApiRequestOptions): Promise<T>;
  get<T>(path: string, options?: Omit<ApiRequestOptions, "method" | "body">): Promise<T>;
  post<T>(
    path: string,
    body?: unknown,
    options?: Omit<ApiRequestOptions, "method" | "body">,
  ): Promise<T>;
  put<T>(
    path: string,
    body?: unknown,
    options?: Omit<ApiRequestOptions, "method" | "body">,
  ): Promise<T>;
  patch<T>(
    path: string,
    body?: unknown,
    options?: Omit<ApiRequestOptions, "method" | "body">,
  ): Promise<T>;
  delete<T>(path: string, options?: Omit<ApiRequestOptions, "method" | "body">): Promise<T>;
};

export function createApiClient(clientOptions: ApiClientOptions): ApiClient {
  async function request<T>(path: string, options: ApiRequestOptions = {}): Promise<T> {
    const { method = "GET", body, query, signal, cache, next } = options;

    const headers = new Headers(await clientOptions.defaultHeaders?.());
    new Headers(options.headers).forEach((value, key) => headers.set(key, value));
    headers.set("Accept", "application/json, application/problem+json");

    const correlationId = headers.get(CORRELATION_ID_HEADER) ?? createCorrelationId();
    headers.set(CORRELATION_ID_HEADER, correlationId);

    let requestBody: BodyInit | undefined;
    if (body instanceof FormData) {
      requestBody = body;
    } else if (body !== undefined) {
      headers.set("Content-Type", "application/json");
      requestBody = JSON.stringify(body);
    }

    let response: Response;
    try {
      response = await fetch(buildUrl(clientOptions.baseUrl(), path, query), {
        method,
        headers,
        body: requestBody,
        signal,
        cache,
        next,
        credentials: clientOptions.credentials,
      });
    } catch (error) {
      throw createApiErrorFromFailure(error, correlationId);
    }

    const responseBody = await readBody(response, correlationId);
    if (!response.ok) {
      throw createApiErrorFromResponse(response, responseBody, correlationId);
    }
    return responseBody as T;
  }

  return {
    request,
    get: (path, options) => request(path, { ...options, method: "GET" }),
    post: (path, body, options) => request(path, { ...options, method: "POST", body }),
    put: (path, body, options) => request(path, { ...options, method: "PUT", body }),
    patch: (path, body, options) => request(path, { ...options, method: "PATCH", body }),
    delete: (path, options) => request(path, { ...options, method: "DELETE" }),
  };
}

/**
 * Client for browser code: public API URL, with cookies sent cross-origin. `Accept-Language` is
 * the language of the page (`<html lang>`), so API messages match the interface.
 */
export const apiClient = createApiClient({
  baseUrl: () => getPublicEnv().NEXT_PUBLIC_API_BASE_URL,
  credentials: "include",
  defaultHeaders: (): HeadersInit => {
    const language = typeof document === "undefined" ? "" : document.documentElement.lang;
    return language ? { "Accept-Language": language } : {};
  },
});

export function buildUrl(
  baseUrl: string,
  path: string,
  query?: ApiRequestOptions["query"],
): string {
  const url = new URL(path.replace(/^\/+/, ""), baseUrl.endsWith("/") ? baseUrl : `${baseUrl}/`);
  for (const [key, raw] of Object.entries(query ?? {})) {
    const values = Array.isArray(raw) ? raw : [raw];
    for (const value of values) {
      if (value !== undefined && value !== null) {
        url.searchParams.append(key, String(value));
      }
    }
  }
  return url.toString();
}

async function readBody(response: Response, correlationId: string): Promise<unknown> {
  if (response.status === 204 || response.status === 205) {
    return undefined;
  }
  const text = await response.text();
  if (text.length === 0) {
    return undefined;
  }
  const contentType = response.headers.get("Content-Type") ?? "";
  if (!contentType.includes("json")) {
    return text;
  }
  try {
    return JSON.parse(text) as unknown;
  } catch (error) {
    throw new ApiError({
      status: response.status,
      code: CLIENT_ERROR_CODES.invalidResponse,
      title: "The server returned an invalid response",
      correlationId,
      cause: error,
    });
  }
}

function createCorrelationId(): string {
  return globalThis.crypto.randomUUID().replaceAll("-", "");
}
