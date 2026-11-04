# LearningPlatform Backend

ASP.NET Core Web API and Worker for the LearningPlatform: Clean Architecture, modular monolith.
Architecture and conventions: [docs/architecture/backend-architecture.md](../docs/architecture/backend-architecture.md).

## Requirements

| Tool | Version | Notes |
|---|---|---|
| .NET SDK | 10.0.1xx | Pinned in `global.json` (`10.0.114`, `rollForward: latestFeature`, so any later 10.0.x SDK also works). Check with `dotnet --version` from `backend/`. |
| Docker | Docker Desktop / Compose v2 | Runs PostgreSQL 18 and Redis 8 locally ([infrastructure/README.md](../infrastructure/README.md)). Also required by `dotnet test`: the integration tests start throwaway containers with Testcontainers. |

Target framework: **net10.0 (.NET 10 LTS)**. It is set once in `Directory.Build.props`, and all eight projects inherit it (no `.csproj` sets its own). See "Upgrading the target framework" below.

Package versions are managed centrally in `Directory.Packages.props`. To add or upgrade a package, change its version there; `.csproj` files reference packages **without** a version.

## Solution Layout

```
backend/
├── LearningPlatform.sln
├── global.json                  # SDK pin
├── nuget.config                 # nuget.org only (ignores machine-wide feeds)
├── Directory.Build.props        # TFM, nullable, implicit usings, warnings-as-errors
├── Directory.Packages.props     # central NuGet versions
├── .config/dotnet-tools.json    # local tools (dotnet-ef)
├── src/
│   ├── LearningPlatform.Domain/          Common/ (Entity, AuditableEntity, SequentialGuid), Platform/ (Language, PlatformSetting)
│   ├── LearningPlatform.Contracts/       Common/ (PagedResponse, PagingDefaults, ErrorCodes), System/, Platform/
│   ├── LearningPlatform.Application/     Common/ (Abstractions, Results, Localization), Platform/Localization, DependencyInjection.cs
│   ├── LearningPlatform.Infrastructure/  Persistence/ (AppDbContext, Interceptors, Configurations, Migrations), Platform/Localization (settings store), Caching/ (Redis health check)
│   ├── LearningPlatform.API/             Common/ (error handling, OpenAPI, health, CORS, localization, JSON, middleware), Controllers/V1, Resources/ (ErrorMessages)
│   └── LearningPlatform.Worker/          Background-job host (Hangfire from F3)
└── tests/
    ├── LearningPlatform.UnitTests/         Architecture rules, Domain, Application, Contracts
    └── LearningPlatform.IntegrationTests/  In-memory API host via WebApplicationFactory (+ Testcontainers)
```

Project references (enforced by `tests/LearningPlatform.UnitTests/Architecture`):

| Project | References |
|---|---|
| Domain | – |
| Contracts | – |
| Application | Domain, Contracts |
| Infrastructure | Application, Domain |
| API | Application, Infrastructure, Contracts |
| Worker | Application, Infrastructure |
| UnitTests | Domain, Application, Contracts |
| IntegrationTests | API, Infrastructure, Contracts |

These follow [Master Instruction §5.1](../docs/MASTER_INSTRUCTION.md). The only additions are the edges to `Contracts`, the dependency-free assembly of public API DTOs. See [backend-architecture.md §4.1](../docs/architecture/backend-architecture.md#41-relationship-to-the-master-instruction-and-the-role-of-contracts) for the reasons.

## Configuration

Connection strings and secrets are **never** stored in `appsettings*.json`. Provide them through either:

**User secrets (recommended for local development).** Start the Docker services first ([infrastructure/README.md](../infrastructure/README.md)); the values match the root `.env` (`POSTGRES_PASSWORD`, `REDIS_PASSWORD`). Docker PostgreSQL listens on host port **5433**:

```bash
cd backend
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5433;Database=learning_platform;Username=lp_app;Password=<POSTGRES_PASSWORD>" --project src/LearningPlatform.API
dotnet user-secrets set "ConnectionStrings:Redis" "localhost:6379,password=<REDIS_PASSWORD>" --project src/LearningPlatform.API
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5433;Database=learning_platform;Username=lp_app;Password=<POSTGRES_PASSWORD>" --project src/LearningPlatform.Worker
dotnet user-secrets set "ConnectionStrings:Redis" "localhost:6379,password=<REDIS_PASSWORD>" --project src/LearningPlatform.Worker
```

**Environment variables (containers, CI, production):**

```bash
ConnectionStrings__Postgres="Host=...;Port=5432;Database=...;Username=...;Password=..."
ConnectionStrings__Redis="host:6379,password=...,ssl=true"   # StackExchange.Redis format
ASPNETCORE_ENVIRONMENT=Production      # API
DOTNET_ENVIRONMENT=Production          # Worker
Cors__AllowedOrigins__0=https://www.example.com
```

The API and the Worker **refuse to start** without `ConnectionStrings:Postgres` or `ConnectionStrings:Redis`. The VS Code debug configurations and `npm run api` (repository root) read the same user-secrets.

Redis: `AddInfrastructure()` registers **one shared `IConnectionMultiplexer`** (singleton, created on first use, `AbortOnConnectFail = false`). If Redis is down, the app still starts, reports Redis as unhealthy and reconnects automatically. There is no cache abstraction yet; modules add one when they have a measured need (L1 academic tree first).

| Setting | Development | Production |
|---|---|---|
| Swagger UI (`Swagger:Enabled`) | on | off |
| Log format | readable console | compact JSON (one event per line) |
| Log level | Debug | Information (Microsoft: Warning) |
| CORS origins | `http://localhost:15300` (frontend dev), `http://localhost:15400` (frontend e2e) | from `Cors__AllowedOrigins__N` |
| HSTS | off | on |
| `Localization:DefaultLanguage` | `bn` (`appsettings.json`) | `Localization__DefaultLanguage`. Required (`bn` or `en`); seeds the platform default-language setting once and is the fallback while the database cannot be read |
| `Localization:RefreshIntervalSeconds` | 60 | How often the cached language settings are re-read |

## Build, Test, Run

All commands are run from `backend/`.

```bash
# Restore and build (warnings are treated as errors)
dotnet restore
dotnet build

# Run all tests (Docker must be running: the container tests use Testcontainers)
dotnet test

# Run only unit tests / integration tests
dotnet test tests/LearningPlatform.UnitTests
dotnet test tests/LearningPlatform.IntegrationTests

# Run the API (http://localhost:15080, Swagger at /swagger). Profile "https" adds https://localhost:15443.
dotnet run --project src/LearningPlatform.API --launch-profile http

# Run the Worker
dotnet run --project src/LearningPlatform.Worker
```

### Endpoints available now

| Endpoint | Purpose |
|---|---|
| `GET /health/live` | Process is up. Always 200 while running. |
| `GET /health/ready` | Dependencies are reachable: `postgres` (EF Core `CanConnect`) and `redis` (`PING`). 200 when both are healthy, otherwise 503 with each check's status. |
| `GET /api/v1/system/info` | Versioned API smoke endpoint: name, build version, server time |
| `GET /api/v1/system/health` | Same dependency checks as `/health/ready`, as a typed `HealthReportResponse` for applications (documented in Swagger). Always 200 when the API answers; `status` is `Healthy`, `Degraded` or `Unhealthy`. Sanitized: names, states and durations only. |
| `GET /api/v1/localization` | Platform default language and the enabled languages (`bn`, `en`). Anonymous; read by the frontend's language routing |
| `GET /swagger` | Swagger UI (Development only) |

All three JSON health responses share the `HealthReportResponse` shape (`HealthEndpoints.ToResponse`). Check descriptions, exception messages and connection details are never returned; they stay in the logs.

Full endpoint reference: [docs/api/README.md](../docs/api/README.md).

Quick check:

```bash
curl http://localhost:15080/health/live
curl http://localhost:15080/api/v1/system/health
```

## Cross-cutting Behavior

- **Errors:** every error is RFC 9457 `application/problem+json` with `code`, `traceId` and `correlationId`. Unhandled exceptions go through `GlobalExceptionHandler`. FluentValidation `ValidationException` becomes a 400 with an `errors` map keyed by camelCase field name. Expected failures are returned as `Result`/`Error` and mapped by `ApiControllerBase.Problem(Error)`.
- **Request validation:** `FluentValidationActionFilter` is registered globally. Before an action runs, it validates every argument that has a registered `IValidator<T>` (validators live in Application and are registered by `AddApplication()`). Arguments without a validator are skipped. A failure produces the standard 400 `validation.failed` response above. Use cases do not re-validate request DTOs. Malformed JSON and binding errors also return `validation.failed` (ASP.NET Core model validation).
- **CORS:** only the explicit origins in `Cors:AllowedOrigins`, with credentials. The API refuses to start if an entry is `*`, contains a wildcard, has a path, or isn't an `http(s)` origin. Empty entries are ignored; no origins means no CORS.
- **OpenAPI:** schemas mirror C# nullability (`SupportNonNullableReferenceTypes`, `NonNullableReferenceTypesAsRequired`), so the generated frontend types are exact. After changing a contract, regenerate them: `npm run api:types` (repository root, API running).
- **Versioning:** URL segment (`/api/v1/...`), with `api-supported-versions` reported in response headers. There is one Swagger document per version.
- **Logging:** Serilog, configured from the `Serilog` section of appsettings. Each request is logged once, with its `CorrelationId`.
- **Localization:** the request language is `Accept-Language` (`bn` or `en`), otherwise the platform default language, and it is echoed in `Content-Language`. ProblemDetails `title`/`detail` come from `API/Resources/ErrorMessages.resx` (English) and `ErrorMessages.bn.resx`; error `code`s never change with the language. Incoming JSON strings are normalized to Unicode NFC. Business modules add their own resources from S1. Details: [localization.md §4](../docs/architecture/localization.md#4-backend-aspnet-core).
- **Correlation:** the `X-Correlation-Id` header is accepted (when safe) or generated, then echoed on the response and added to every log line.
- **Persistence:** a single `AppDbContext` (Npgsql, snake_case naming), used only inside Infrastructure. Application talks to the database only through module-specific repository and read-query interfaces implemented in Infrastructure ([Decision I3](../docs/architecture/backend-architecture.md#61-decision-i3-persistence-access-through-module-specific-interfaces-approved-2026-11-03)). `AuditableEntityInterceptor` fills `created_*`/`updated_*`. The migrations history table is `public.__ef_migrations_history`.

## EF Core Migrations

| Migration | Phase | Creates |
|---|---|---|
| `20261104040248_Platform_AddLanguagesAndSettings` | F4.2 | Schema `platform`: `languages` (seeded with `bn`, `en`) and `settings` |

The API **never applies migrations automatically**. Apply them to the local Docker database from the repository root:

```bash
npm run db:migrate
```

The `dotnet ef` tools build the API host, so they need both connection strings (user-secrets or environment variables), just like `dotnet run`. Generated migration files are marked as generated code in `.editorconfig`. The default-language row of `platform.settings` is not part of the migration: the API inserts it once from `Localization:DefaultLanguage` when it is missing.

Adding a migration for a module:

```bash
dotnet tool restore
dotnet ef migrations add <Module>_<Intent> --project src/LearningPlatform.Infrastructure --startup-project src/LearningPlatform.API --output-dir Persistence/Migrations
dotnet ef database update --project src/LearningPlatform.Infrastructure --startup-project src/LearningPlatform.API
# Production: generate a reviewed idempotent script instead of updating directly
dotnet ef migrations script --idempotent --project src/LearningPlatform.Infrastructure --startup-project src/LearningPlatform.API -o migrate.sql
```

## Upgrading the Target Framework

The solution was migrated from net8.0 to **net10.0** in step F1.1. The exact changes are recorded in `PROJECT_STATUS.md`. A future upgrade (for example, to the next LTS) follows the same steps:

1. Install the new SDK and check it with `dotnet --list-sdks`.
2. `global.json`: set `"version"` to the installed SDK.
3. `Directory.Build.props`: set `<TargetFramework>`.
4. `Directory.Packages.props`: move the Microsoft.*, EF Core, Npgsql, EFCore.NamingConventions, Asp.Versioning, Swashbuckle and Serilog packages to their matching stable lines.
5. `.config/dotnet-tools.json`: set `dotnet-ef` to the EF Core version, then run `dotnet tool restore`.
6. Run `dotnet restore`, `dotnet build` (it must report 0 warnings), `dotnet test`, and start the API and the Worker.

Lessons from the .NET 10 migration:

- Swashbuckle 10 uses Microsoft.OpenApi 2.x, where the OpenAPI model types moved from `Microsoft.OpenApi.Models` to `Microsoft.OpenApi`.
- The Asp.Versioning 10 analyzer (AV0016) rejects `AssumeDefaultVersionWhenUnspecified = true` when it has no effect, as with URL-segment versioning. Because warnings are errors, this breaks the build.
- `SequentialGuid.NewGuid()` is still used. `Guid.CreateVersion7()` is now available, and switching to it is an optional follow-up.
