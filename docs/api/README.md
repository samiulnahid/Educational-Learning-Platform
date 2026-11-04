# API Reference

Current endpoints of the LearningPlatform API. Conventions (versioning, errors, paging, validation):
[backend-architecture.md §7](../architecture/backend-architecture.md). The machine-readable contract is
the OpenAPI document at `/swagger/v1/swagger.json` (Development), from which the frontend generates
`frontend/src/lib/api/schema.ts` (`npm run api:types`).

Local base URL: `http://localhost:15080`.

## Conventions in short

- Versioned routes: `/api/v{n}/...`. JSON is camelCase, enums are strings, and dates are ISO 8601 UTC.
- Success responses are returned unwrapped; lists use `PagedResponse<T>`.
- Errors are `application/problem+json` (RFC 9457) with `code`, `traceId` and `correlationId`. Validation errors (400, `validation.failed`) also contain an `errors` map keyed by camelCase field name.
- Every response carries `X-Correlation-Id` (sent by the client when safe, otherwise generated).
- CORS: only explicitly configured origins, with credentials (development: `http://localhost:15300`, `http://localhost:15400`).
- Language: send `Accept-Language` (`bn` or `en`; both frontend clients always do). Otherwise the platform default language applies. The language used is returned in `Content-Language`. ProblemDetails `title`/`detail` are localized; `code` never changes with the language. Incoming JSON strings are normalized to Unicode NFC. Details: [localization.md](../architecture/localization.md).

## Endpoints

| Method | Path | Auth | Response | Purpose |
|---|---|---|---|---|
| GET | `/api/v1/system/info` | anonymous | `SystemInfoResponse` | Service name, build version, server time (UTC) |
| GET | `/api/v1/system/health` | anonymous | `HealthReportResponse` | Dependency health for applications. Always 200 when the API answers; read `status` |
| GET | `/api/v1/localization` | anonymous | `LocalizationSettingsResponse` | Platform default language and the enabled languages |
| GET | `/health/live` | anonymous | `HealthReportResponse` (no checks) | Liveness probe (infrastructure) |
| GET | `/health/ready` | anonymous | `HealthReportResponse` | Readiness probe (infrastructure). 200 when all checks are healthy, 503 otherwise |
| GET | `/swagger`, `/swagger/v1/swagger.json` | anonymous | – | Swagger UI and OpenAPI document (Development only) |

### `HealthReportResponse`

```json
{
  "status": "Healthy",
  "totalDurationMs": 3.9,
  "checks": [
    { "name": "postgres", "status": "Healthy", "durationMs": 3.0 },
    { "name": "redis", "status": "Healthy", "durationMs": 2.0 }
  ]
}
```

`status` is one of `Healthy`, `Degraded`, `Unhealthy`. The report is sanitized: it never contains check
descriptions, exception messages, host names, connection strings or configuration values. Those stay
in the server logs.

### `SystemInfoResponse`

```json
{ "name": "LearningPlatform.API", "version": "1.0.0+<commit>", "serverTimeUtc": "2026-11-03T11:07:54.22+00:00" }
```

### `LocalizationSettingsResponse`

```json
{
  "defaultLanguage": "bn",
  "languages": [
    { "code": "bn", "englishName": "Bangla", "nativeName": "বাংলা" },
    { "code": "en", "englishName": "English", "nativeName": "English" }
  ]
}
```

`defaultLanguage` is the platform setting `localization.default_language` (seeded once from
`Localization:DefaultLanguage`; the cached value is refreshed every 60 seconds by default). The
frontend's language routing reads it.

Business-module endpoints are documented here as their modules are built.
