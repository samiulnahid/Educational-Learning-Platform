/**
 * Error model for calls to the LearningPlatform API.
 *
 * The API returns RFC 9457 ProblemDetails (`application/problem+json`) with the extra fields
 * `code`, `traceId`, `correlationId` and, for validation failures, `errors`
 * (see docs/architecture/backend-architecture.md §7.5). UI code branches on `code`, never on
 * `title` or `detail`.
 */

/** Codes produced by the frontend itself, when no API response was received or it was unusable. */
export const CLIENT_ERROR_CODES = {
  network: "client.network_error",
  timeout: "client.timeout",
  aborted: "client.aborted",
  invalidResponse: "client.invalid_response",
  unknown: "client.unknown_error",
} as const;

export type ProblemDetails = {
  type?: string;
  title?: string;
  status?: number;
  detail?: string;
  instance?: string;
  code?: string;
  traceId?: string;
  correlationId?: string;
  errors?: Record<string, string[]>;
};

export type ApiErrorInit = {
  status: number;
  code: string;
  title: string;
  detail?: string;
  fieldErrors?: Record<string, string[]>;
  traceId?: string;
  correlationId?: string;
  cause?: unknown;
};

export class ApiError extends Error {
  /** HTTP status, or 0 when no response was received (network failure, timeout, abort). */
  readonly status: number;
  /** Stable error code, e.g. `validation.failed` or `client.network_error`. */
  readonly code: string;
  readonly title: string;
  readonly detail?: string;
  /** Field errors keyed by camelCase property path, for mapping onto form fields. */
  readonly fieldErrors: Record<string, string[]>;
  readonly traceId?: string;
  /** Matches the API's log lines; safe to show to users as a support reference. */
  readonly correlationId?: string;

  constructor(init: ApiErrorInit) {
    super(init.detail ?? init.title, { cause: init.cause });
    this.name = "ApiError";
    this.status = init.status;
    this.code = init.code;
    this.title = init.title;
    this.detail = init.detail;
    this.fieldErrors = init.fieldErrors ?? {};
    this.traceId = init.traceId;
    this.correlationId = init.correlationId;
  }

  get isNetworkError(): boolean {
    return this.status === 0;
  }

  get isValidationError(): boolean {
    return Object.keys(this.fieldErrors).length > 0;
  }
}

export function isApiError(value: unknown): value is ApiError {
  return value instanceof ApiError;
}

export function isProblemDetails(value: unknown): value is ProblemDetails {
  return typeof value === "object" && value !== null && ("title" in value || "status" in value);
}

/** Builds an ApiError from a non-2xx response whose body has already been read. */
export function createApiErrorFromResponse(
  response: Response,
  body: unknown,
  requestCorrelationId?: string,
): ApiError {
  const problem = isProblemDetails(body) ? body : undefined;
  return new ApiError({
    status: response.status,
    code: problem?.code ?? `http.${response.status}`,
    title: problem?.title ?? (response.statusText || "Request failed"),
    detail: problem?.detail,
    fieldErrors: problem?.errors,
    traceId: problem?.traceId,
    correlationId:
      problem?.correlationId ?? response.headers.get("X-Correlation-Id") ?? requestCorrelationId,
  });
}

/** Wraps a fetch failure (no HTTP response) in an ApiError. */
export function createApiErrorFromFailure(error: unknown, correlationId?: string): ApiError {
  const name = error instanceof Error ? error.name : undefined;
  if (name === "TimeoutError") {
    return new ApiError({
      status: 0,
      code: CLIENT_ERROR_CODES.timeout,
      title: "The request timed out",
      correlationId,
      cause: error,
    });
  }
  if (name === "AbortError") {
    return new ApiError({
      status: 0,
      code: CLIENT_ERROR_CODES.aborted,
      title: "The request was cancelled",
      correlationId,
      cause: error,
    });
  }
  return new ApiError({
    status: 0,
    code: CLIENT_ERROR_CODES.network,
    title: "The server could not be reached",
    correlationId,
    cause: error,
  });
}

/** Message keys in the `common.apiErrors` catalog (the client codes with "." replaced by "_"). */
export type ApiErrorMessageKey =
  | "client_network_error"
  | "client_timeout"
  | "client_aborted"
  | "client_invalid_response"
  | "server_error"
  | "fallback";

const CLIENT_CODE_KEYS: Record<string, ApiErrorMessageKey> = {
  [CLIENT_ERROR_CODES.network]: "client_network_error",
  [CLIENT_ERROR_CODES.timeout]: "client_timeout",
  [CLIENT_ERROR_CODES.aborted]: "client_aborted",
  [CLIENT_ERROR_CODES.invalidResponse]: "client_invalid_response",
};

/**
 * A message that is safe to show to users, in the interface language. Never includes stack traces
 * or server internals. `translate` is `useTranslations("common.apiErrors")` (or `getTranslations`).
 * - Errors produced by the client (network, timeout…) and server errors (5xx): our own messages.
 * - Other API errors: the API's `detail`/`title`, which the API localizes from `Accept-Language`.
 */
export function getUserFacingMessage(
  error: unknown,
  translate: (key: ApiErrorMessageKey) => string,
): string {
  if (isApiError(error)) {
    const clientKey = CLIENT_CODE_KEYS[error.code];
    if (clientKey) return translate(clientKey);
    if (error.isNetworkError) return translate("client_network_error");
    if (error.status >= 500) return translate("server_error");
    return error.detail ?? error.title;
  }
  return translate("fallback");
}
