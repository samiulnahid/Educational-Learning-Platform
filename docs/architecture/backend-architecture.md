# Backend Architecture

## 1. Style

- **Clean Architecture**: dependencies point inward toward the Domain.
- **Modular Monolith**: one deployable API (plus a Worker), internally divided into business modules such as Academic, Identity, Subscription and Billing. No microservices.
- **Feature-based organization**: inside each project, code is grouped by module and then by feature or use case, not into global `Services/` or `Repositories/` folders.

## 2. Solution Layout (`backend/`)

```
backend/
├── LearningPlatform.sln
├── global.json                    # SDK pin (10.0.114, rolls forward within 10.0.x)
├── nuget.config                   # nuget.org only
├── Directory.Build.props          # shared: TargetFramework (net10.0), Nullable, ImplicitUsings, TreatWarningsAsErrors
├── Directory.Packages.props       # central package version management
├── .config/dotnet-tools.json      # local tools (dotnet-ef)
├── src/
│   ├── LearningPlatform.Domain/
│   ├── LearningPlatform.Application/
│   ├── LearningPlatform.Contracts/
│   ├── LearningPlatform.Infrastructure/
│   ├── LearningPlatform.API/
│   └── LearningPlatform.Worker/
└── tests/
    ├── LearningPlatform.UnitTests/
    └── LearningPlatform.IntegrationTests/
```

**Exactly 8 projects.** New modules are added as folders inside these projects, never as new projects.

Target framework: **net10.0 (.NET 10 LTS)**. It is set once in `Directory.Build.props`, and every project inherits it. The solution was migrated from net8.0 in step F1.1 (see `PROJECT_STATUS.md`). Future upgrades follow [backend/README.md](../../backend/README.md#upgrading-the-target-framework).

HTTP endpoints use **attribute-routed controllers** that derive from `ApiControllerBase`. Controllers were chosen over minimal APIs for consistent versioning, filters and OpenAPI metadata across many modules.

## 3. The Eight Projects

| # | Project | Type | Responsibility | Must NOT contain |
|---|---|---|---|---|
| 1 | `LearningPlatform.Domain` | Class library | Entities, value objects, enums, domain rules and invariants, domain errors. Pure C#. | EF Core, ASP.NET, any NuGet infrastructure package, DTOs |
| 2 | `LearningPlatform.Application` | Class library | Use cases (commands/queries and their handlers or services), validators (FluentValidation), authorization policies and permission checks, **module-specific persistence interfaces** (repositories and read queries, see §6), other interfaces for infrastructure (`ICacheService`, `IVideoStreamService`, `ICurrentUser`), mapping from entities to response DTOs | HTTP concerns, **EF Core** (`DbContext`, `DbSet`, EF `IQueryable`), Npgsql, Dapper, Redis client code |
| 3 | `LearningPlatform.Contracts` | Class library | Public API request and response DTOs, shared enums exposed to clients, the paging contract, error codes. These are the shapes the frontend generates types from. | Any logic, any reference to Domain entities |
| 4 | `LearningPlatform.Infrastructure` | Class library | EF Core `AppDbContext`, entity configurations, migrations, **implementations of the Application persistence interfaces** (EF Core and Dapper), **ASP.NET Core Identity (isolated here)**, sessions and token generation, Redis cache, Hangfire client, Cloudflare Stream client, email/SMS/payment gateway adapters | Business rules |
| 5 | `LearningPlatform.API` | ASP.NET Core Web API | HTTP endpoints, API versioning, authentication and authorization middleware, Swagger/OpenAPI, global exception handling and ProblemDetails, rate limiting, CORS, health checks, composition root | Business logic, direct `DbContext` queries |
| 6 | `LearningPlatform.Worker` | .NET Worker Service | Hangfire **server**: runs background and recurring jobs (subscription expiry, reminders, video status sync, report generation) | HTTP endpoints for clients |
| 7 | `LearningPlatform.UnitTests` | xUnit | Domain rule tests, validator tests, Application handler tests (using fakes or in-memory doubles) | Real database or network |
| 8 | `LearningPlatform.IntegrationTests` | xUnit | API tests through `WebApplicationFactory`. From F3 onward they run against real PostgreSQL (and Redis) started by Testcontainers (see §3.1). | Mocks of the database |

### 3.1 Integration-test database strategy

Implemented in F3. There are two test hosts in `tests/LearningPlatform.IntegrationTests/Infrastructure/`:

- **`ApiFactory`** (no Docker): PostgreSQL and Redis point at an unreachable port (`127.0.0.1:1`). Used for tests that need no dependencies (API conventions, liveness), and to prove that `/health/ready` returns 503 when both dependencies are down.
- **`ContainersApiFactory`** (Docker required): **Testcontainers** starts throwaway `postgres:18.6-alpine` and `redis:8.10.3-alpine` containers (the same images as `infrastructure/docker/compose.yaml`) once per test class, and overrides `ConnectionStrings:Postgres` and `ConnectionStrings:Redis` with their connection strings. `RedisUnavailableApiFactory` starts PostgreSQL only, to verify that readiness reports Redis separately.
- **Deferred to the first module with tables (S1):** apply migrations before the first test, and reset data between tests (Respawn or per-test transactions, decided then). With no tables, there is nothing to migrate or reset yet.
- `dotnet test` therefore needs a running Docker engine.
- The database is **never mocked** in integration tests. Unit tests use fakes of the Application persistence interfaces instead.
- CI runs both suites. Integration tests need a Docker-capable runner.

## 4. Dependency Rules

```mermaid
flowchart TD
    API[API] --> APP[Application]
    API --> INF[Infrastructure]
    API --> CON[Contracts]
    WRK[Worker] --> APP
    WRK --> INF
    INF --> APP
    INF --> DOM[Domain]
    APP --> DOM
    APP --> CON
    UT[UnitTests] --> APP
    UT --> DOM
    IT[IntegrationTests] --> API
    IT --> INF
    IT --> CON
```

| Project | May reference |
|---|---|
| Domain | _nothing_ (BCL only) |
| Contracts | _nothing_ (BCL only) |
| Application | Domain, Contracts |
| Infrastructure | Application, Domain |
| API | Application, Infrastructure, Contracts |
| Worker | Application, Infrastructure |
| UnitTests | Domain, Application (and Contracts where needed) |
| IntegrationTests | API, Infrastructure, Contracts |

Enforcement: the project references above are the only ones allowed. Architecture tests in `UnitTests/Architecture/LayerDependencyTests.cs` (NetArchTest) fail if:

- Domain depends on any other layer, on EF Core, on ASP.NET Core or on Npgsql;
- Application depends on Infrastructure, API, Worker, ASP.NET Core or Npgsql;
- Contracts depends on anything in the solution.

### 4.1 Relationship to the Master Instruction and the role of Contracts

[Master Instruction §5.1](../MASTER_INSTRUCTION.md) defines the core rules: Domain → nothing; Application → Domain; Infrastructure → Application, Domain; API and Worker → Application, Infrastructure. All of these hold.

The table above **adds** exactly two edges, both pointing to `LearningPlatform.Contracts`:

| Edge | Why |
|---|---|
| API → Contracts | Master Instruction Part 6 requires DTOs for API requests and responses. Contracts *is* that DTO assembly. Controllers accept and return Contracts types, so the published OpenAPI document (and the frontend types generated from it) is defined by Contracts alone. |
| Application → Contracts | Use cases return response DTOs directly and validate request DTOs. This avoids a parallel set of Application models plus a second mapping step. |

These edges are safe because Contracts depends on **nothing** (BCL only, enforced by tests). Adding them creates no cycles and no inward violation, and Domain stays fully independent. The trade-off is that Application is aware of the public API shape. That is acceptable for a single-API modular monolith. Infrastructure and Worker do **not** reference Contracts directly.

## 5. Module Organization Inside Projects

*Business modules and their boundaries (Business Vision Expansion, 2026-11-19, proposed): [business-modules.md](business-modules.md). They live inside the eight existing projects as feature folders and schemas, exactly as below; no new projects.*

Every module uses the **same module name** in every project:

```
Domain/
  Academic/            Class.cs, Subject.cs, Chapter.cs, Topic.cs ...
  Identity/
  Subscriptions/
  Common/              Entity base, AuditableEntity, DomainError ...

Application/
  Academic/
    Classes/
      CreateClass/     CreateClassCommand.cs, CreateClassHandler.cs, CreateClassValidator.cs
      GetClasses/      GetClassesQuery.cs, GetClassesHandler.cs
  Common/              Interfaces, Behaviors, Paging, Result types

Contracts/
  Academic/            ClassResponse.cs, CreateClassRequest.cs ...
  Common/              PagedResponse.cs, ErrorCodes.cs

Infrastructure/
  Persistence/
    AppDbContext.cs
    Configurations/Academic/ClassConfiguration.cs
    Migrations/
  Academic/            Dapper read queries for the Academic module (only where justified)
  Caching/ Video/ Payments/ ...

API/
  Controllers/V1/      (attribute-routed controllers, one folder per API version)
    Academic/          ClassesController.cs
```

Rules:

- **Persistence goes through module-specific interfaces** (see §6, Decision I3). Application never touches EF Core or a `DbContext`. There is **no generic repository** (`IRepository<T>`).
- **MediatR is optional.** The default pattern is plain handler classes registered in DI (one class per use case). We will adopt a mediator only if pipeline behaviors become worth it.
- Modules communicate through Application-level interfaces, never by reaching into another module's internals. Cross-module reads (for example, Learning checking subscription access) go through a defined interface such as `IClassAccessService`.

## 6. Persistence Approach

| Use | Tool (always inside Infrastructure) |
|---|---|
| Writes, CRUD, transactional consistency | EF Core (Npgsql), behind module repository interfaces |
| Standard reads | EF Core projections (`AsNoTracking` + `Select`), behind module read-query interfaces |
| Complex or performance-sensitive reads (dashboards, progress aggregates, reports) | Dapper over the same connection string, behind module read-query interfaces, returning DTOs directly |
| Caching of hot, slowly-changing reads (academic tree, plan catalog) | Redis, with explicit invalidation on writes (durable generation tokens, §6.2) |

There is **one `AppDbContext`**, with one PostgreSQL **schema per module** (see [database-design-principles.md](database-design-principles.md)).

### 6.1 Decision I3: persistence access through module-specific interfaces (approved 2026-11-03)

This implements [Master Instruction](../MASTER_INSTRUCTION.md) Part 6, rule 6 ("Keep database access inside the infrastructure layer") and rule 2 ("Do not create a generic repository for every entity without a real need"). It is **binding for every future database-dependent module.**

Rules:

1. **Application does not depend on EF Core.** It has no reference to the `Microsoft.EntityFrameworkCore` package and no use of `DbContext`, `DbSet<T>`, EF `IQueryable` or Dapper.
2. **Application does not access a `DbContext`**, directly or through an abstraction that exposes `DbSet<T>`.
3. Each module defines **purpose-built persistence interfaces** in Application, shaped by its actual use cases. For example:
   - a **repository** for aggregates the module writes (`IChapterRepository` with `GetByIdAsync`, `ExistsByNameAsync(subjectId, name)`, `Add`);
   - a **read-query interface** for screens and reports (`IChapterReadQueries.GetPagedAsync(...)` returning Contracts DTOs or `PagedResponse<T>`).

   Only the methods a use case really needs are added. There are no "just in case" CRUD methods.
   As built: `IUserReadQueries` (S1.5a, first read-query interface) returns `PagedResponse<UserSummaryResponse>` and `UserDetailResponse`; Infrastructure implements it with no-tracking EF Core projections. Shared paging limits and sort parsing live in `Application/Common/Paging`.
4. **Infrastructure implements them** using `AppDbContext` (EF Core) or Dapper, and registers them in `AddInfrastructure()`.
5. **No generic repositories** (`IRepository<T>`, `IReadRepository<T>`).
6. **Committing changes:** the existing `IAppDbContext` abstraction in Application exposes only `SaveChangesAsync` and acts as the unit of work. It must **never** expose `DbSet<T>` or `IQueryable`. Its current XML comment still says module `DbSet`s will be added there; that comment is obsolete. The first database-dependent module will correct it, and may rename the interface (for example to `IUnitOfWork`), with approval. Operations that need an explicit transaction get a purpose-built abstraction defined at that time.
7. Unit tests use fakes of these interfaces. Integration tests exercise the real Infrastructure implementations against PostgreSQL (§3.1).

Suggested folder layout:

```
Application/<Module>/Abstractions/      I<Entity>Repository.cs, I<Module>ReadQueries.cs
Infrastructure/<Module>/Persistence/    <Entity>Repository.cs, <Module>ReadQueries.cs (EF or Dapper)
Infrastructure/Persistence/Configurations/<Module>/   EF entity configurations
```

Enforcement follow-up (needs approval, test-only): add `"Microsoft.EntityFrameworkCore"` and `"Dapper"` to the forbidden dependencies in `LayerDependencyTests.Application_DoesNotDependOnInfrastructureOrHosts`.

### 6.2 Caching convention (C.1b, approved 2026-11-28)

The first Redis cache (Student academic browsing) sets the convention for later caches:

- **Redis is a cache only.** Every Redis failure (not connected, timeout, error, unreadable or malformed value) is a
  miss, and the request reads the database. A cache never decides access and never holds the only copy of anything.
- **Never cache authorization:** no Student status, email verification, roles, permissions or class access. Cache
  only results that are the same for every caller allowed to see them, and check every hit again against the
  request's own scope. Never cache not-found or out-of-scope answers, and keep every cached value bounded (pages, size
  limit).
- **Invalidation is durable and transactional.** A cache key includes a generation token stored in PostgreSQL
  (`platform.settings`, through the Platform-owned `ICacheGenerationStore`). Each write that can change a cached result
  replaces the token inside its own transaction, so the token and the data commit or roll back together. Readers read
  the token once per request. An entry written under an older token is unreachable, even if Redis was unavailable
  during the write and comes back with its old entries. There is no post-commit Redis invalidation, and the TTL is
  memory cleanup only, never a correctness guarantee.
- **Out-of-band changes:** the API rotates the token at startup (covering migrations and deployments). A manual SQL
  change to cached data needs a manual rotation (`backend/README.md`).
- **Layering:** the rules (key dimensions, cacheable pages, scope re-check) are pure Application code; the Redis input
  and output and the decorator are in Infrastructure; settings are validated options, and caches are off unless an
  environment explicitly enables them.

### 6.3 Database-enforced workflow invariants (C0, 2026-11-28)

Content governance (C0) is the first module whose cross-row rules are held by PostgreSQL itself, not only by the
handlers. The pattern, for later modules with the same needs:

- **Composite keys carry the facts a rule compares.** Example: a review decision copies its version's author through
  the foreign key `(version_id, author_id) → versions (id, author_id)`, so "reviewer ≠ author" is a plain row CHECK
  (`actor_id <> author_id`). Write-once references use a constant "kind" column in the key (`(decision_id, id, kind)
  → decisions (id, version_id, kind)`), so a reference can only name a decision of the same row and the right kind.
- **A pointer that changes together with the rows it points at** (the item's published version) is a `DEFERRABLE
  INITIALLY DEFERRED` composite foreign key to `(item_id, id, state)` with the constant state `'Published'`, plus a
  deferred constraint trigger for the other direction. One change runs ordered statements and is checked at
  `COMMIT`; a failing check fails the commit and the whole transaction rolls back.
- **Row triggers** whitelist the state transitions and, per transition, the columns it may change (`to_jsonb(NEW) -
  allowed` must equal the same for `OLD`), keep immutable columns immutable and refuse deletes. They raise SQLSTATE
  `23514` with a message naming the rule.
- **Writes are explicit SQL in Infrastructure**, run one by one in the `ITransactionRunner` transaction in a fixed order
  (EF change tracking would reorder and batch them). Reads stay EF projections. Lock order is the academic class lock,
  then the item row (`FOR UPDATE`); triggers that read another table take `FOR SHARE` so they decide on committed
  state.
- Application still checks every rule first, so callers get the documented `4xx` codes; a database refusal is a bug
  path (`500`) that leaves nothing changed. The SQL lives next to the migration (`*_Content_Initial.Sql.cs`) and is
  tested with direct SQL against disposable PostgreSQL (`ContentSchemaTests`).

## 7. API Conventions

### 7.1 URLs and verbs

- Base path: `/api/v{version}/...`, starting at `v1`. Versioning uses `Asp.Versioning`, with URL segment versioning.
- Resource names are **plural, kebab-case nouns**: `/api/v1/classes`, `/api/v1/subscription-plans`.
- Nested resources only express true containment, at most two levels deep: `/api/v1/subjects/{subjectId}/chapters`.
- Current-user resources live under `/api/v1/me/...`, for example `/api/v1/me/subscriptions` and `/api/v1/me/progress`.
- Actions that are not CRUD use a verb sub-resource: `POST /api/v1/subscriptions/{id}/cancel`.
- Admin-only operations use the same resource URLs, protected by authorization policies. There is no separate `/admin` API tree unless the response shape truly differs.
- Route parameters are `camelCase` (`{subjectId}`). IDs are GUIDs (UUID v7).

| Operation | Verb | Success status |
|---|---|---|
| List | `GET /resources` | 200 |
| Get one | `GET /resources/{id}` | 200 |
| Create | `POST /resources` | 201 + `Location` header + body |
| Full update | `PUT /resources/{id}` | 200 + body (or 204) |
| Partial/state change | `PATCH /resources/{id}` or `POST /resources/{id}/{action}` | 200 / 204 |
| Delete | `DELETE /resources/{id}` | 204 |

### 7.2 JSON format

- Property names use `camelCase`.
- Enums are serialized as **strings** (`"status": "Active"`).
- Dates and times are ISO 8601 in UTC (`"2026-11-03T08:30:00Z"`). Date-only values use `"2026-11-03"`.
- Money is a decimal `amount` plus an ISO 4217 `currency` (`{ "amount": 1500.00, "currency": "BDT" }`).
- Null properties are omitted only where documented. By default they are serialized as `null`.

### 7.3 Success response format

Single resources are returned **unwrapped**:

```json
{ "id": "0193...", "name": "Class 8", "displayOrder": 4 }
```

Lists are always paginated and use the shared `PagedResponse<T>` contract:

```json
{
  "items": [ { "id": "...", "name": "..." } ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 143,
  "totalPages": 8
}
```

Small, bounded lookup lists (for example, the list of classes 5–12) may return a plain array. This exception is documented per endpoint.

**Cursor pagination exception (approved for S2.3, audit logs only):** `GET /api/v1/audit-logs` returns `{ "items": [...], "nextCursor": "…" | null, "pageSize": 20 }`. The audit log is append-only and grows while it is read, so page numbers would skip or repeat rows, and counting it is expensive: there is no `page`, `totalCount` or `totalPages`. Order is `occurred_at DESC, id DESC`; the cursor is opaque, protected with ASP.NET Core Data Protection (tampering is rejected), bound to the filters it was issued for, and time-limited. Every other list keeps `PagedResponse<T>`.

### 7.4 Pagination, filtering and sorting

| Query parameter | Meaning | Default / limits |
|---|---|---|
| `page` | 1-based page number | 1 |
| `pageSize` | Items per page | 20; max 100 (values above are rejected with 400) |
| `sort` | Comma-separated fields; prefix `-` for descending | e.g. `sort=-createdAt,name` |
| `search` | Free-text search on documented fields | optional |
| Filters | Field names in camelCase | e.g. `?classId=...&status=Active` |

- Sort fields are **whitelisted** per endpoint. An unknown field returns 400.
- Large or append-only feeds (activity, audit logs) may use **cursor pagination** (`cursor`, `limit`, response `nextCursor`), documented per endpoint.

### 7.5 Error format: RFC 9457 ProblemDetails

Every error response is `application/problem+json`:

```json
{
  "type": "https://httpstatuses.io/400",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more fields are invalid.",
  "instance": "/api/v1/classes",
  "code": "validation.failed",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  "correlationId": "8ea7f8f4b53e4e2a8f809f45ec64fc51",
  "errors": {
    "name": ["Name is required."],
    "displayOrder": ["Display order must be between 1 and 100."]
  }
}
```

| Status | When | `code` example |
|---|---|---|
| 400 | Validation failure, malformed input | `validation.failed` |
| 401 | Not authenticated / token expired | `auth.unauthenticated` |
| 403 | Authenticated but not permitted, or no active subscription for that class | `auth.forbidden`, `subscription.required` |
| 404 | Resource not found (or hidden from this user) | `academic.chapter.not_found` |
| 409 | Conflict: duplicate, concurrency, invalid state transition | `subscription.already_active` |
| 422 | Request is valid but violates a business rule | `coupon.expired` |
| 429 | Rate limited | `rate_limit.exceeded` |
| 500 | Unhandled error. A generic message only; never leak stack traces. | `server.error` |

- `traceId` is the W3C trace ID of the request (from `Activity`), used for distributed tracing. `correlationId` is the value of the `X-Correlation-Id` header. The API accepts it from the client when it is safe (at most 64 characters, `[A-Za-z0-9._-]`), otherwise generates it. It is echoed in the response header, added to every log line, and included in every ProblemDetails body. Both fields are added by `ProblemDetailsEnricher`.
- `code` is a stable, dot-separated, lower_snake identifier (`<module>.<entity>.<reason>`). The frontend branches on `code`, never on `title` or `detail`.
- `errors` keys are camelCase property paths matching the request DTO (`items[0].quantity`).
- One global exception handler (`IExceptionHandler`) maps known exceptions and `Result` failures to ProblemDetails, and logs 5xx errors with the correlation ID.

### 7.6 Validation

- **Backend is the authority.** Every request DTO has a FluentValidation validator in the Application layer, executed before the handler runs.
- **How it runs (Step 5):** `API/Common/Validation/FluentValidationActionFilter` is registered globally. For each action argument with a registered `IValidator<T>`, it validates and throws `ValidationException`; `GlobalExceptionHandler` turns that into the standard 400 `validation.failed` response with the `errors` map. Arguments without a validator are skipped. Handlers do **not** call validators for request DTOs again.
- Business-rule validation (for example, "coupon already used", "parent marketer must be Layer 1") lives in the Domain or Application layer and returns 409/422 with a specific `code`.
- The frontend mirrors field-level rules with Zod for instant feedback. Server errors are mapped back to form fields using the `errors` keys.

### 7.7 Authorization

Approved design (2026-11-04), implemented from S1; full specification in [security-zone.md](../modules/security-zone.md).

- **Secure by default:** a fallback policy requires an authenticated, active session for every endpoint. Public endpoints opt out explicitly with `[AllowAnonymous]` / `.AllowAnonymous()`, and each one is listed in [security-zone.md](../modules/security-zone.md) §7 and `docs/api/README.md`.
- **Roles:**
  - The four fixed system roles (`SuperAdmin`, `AcademicAdmin`, `Marketing`, `Student`) are our own `identity.roles` table.
  - Each user has exactly one role (`users.role_id`).
  - Role policies: `SuperAdminOnly`, `Staff`, `MarketingOnly`, `StudentOnly`.
- **Permissions:**
  - `[RequirePermission(...)]` with a code-defined catalog (S1.3, D-2); `identity.role_permissions` follows in SZ-03 (S2).
  - SuperAdmin has every permission.
  - Permissions are never put in the JWT.
- **Resource and scope checks happen in the handler**, using ids from the session, never trusting ids supplied by the client:
  - `IClassAccessService` (class scope);
  - `IMarketingScope` (Layer 1 sees itself and its Layer 2 profiles; Layer 2 sees only itself);
  - ownership for Students.
  - Out-of-scope records return **404** to prevent IDOR probing.
- **Privilege escalation:**
  - Only SuperAdmin changes roles; the SuperAdmin role is assigned only by the bootstrap command.
  - The last active SuperAdmin cannot be suspended, blocked, disabled, deleted or demoted (transactional check).
- **Language** never takes part in authorization.

### 7.8 Authentication, sessions and CSRF (from S1)

- **Identity framework:**
  - **ASP.NET Core Identity, isolated in Infrastructure** (`Infrastructure/Identity/`). `ApplicationUser : IdentityUser<Guid>` never leaves Infrastructure.
  - `AppDbContext` derives from `IdentityUserContext<ApplicationUser, Guid>`, so **Identity's role tables are not used**.
  - Domain and Application use purpose-built interfaces (`IUserAccountService`, `IPasswordSignInService`, `ISessionStore`, `ISessionValidator`, `ISessionRefreshService`; from S1.4 `IAccountTokenStore`, `IAccountEmails`, `IEmailSender`, `IFrontendLinks`) and never reference Identity or token types (architecture tests).
- **What Identity provides:** password hashing and validation (length ≥ 10, no composition rules), lockout (5 failures → 15 min), the security stamp and, in SZ-08, the TOTP authenticator.
- **Our own code provides:**
  - sessions (`identity.sessions`, checked in PostgreSQL on every request, nothing cached: S1.3 decision D-13);
  - the JWT access cookie and refresh tokens (session row locked first, then atomic consumption through one conditional `UPDATE`; reuse detection with a 10 s grace window for the immediate predecessor). As built: [security-zone.md §5.7](../modules/security-zone.md#57-as-implemented-in-s13-authentication-api);
  - hashed, single-use account tokens (`identity.account_tokens`: password reset, email verification, invitation; the user row locked first, then atomic consumption; delivered only by email after the issuing transaction commits, never in API responses). As built: [security-zone.md §5.8](../modules/security-zone.md#58-as-implemented-in-s14cs14e-account-tokens-email-password-reset-invitations).
- **CSRF:** SameSite cookies, plus ASP.NET Core Antiforgery tokens (`GET /api/v1/auth/csrf`, header `X-CSRF-TOKEN`), plus `Origin`/`Referer` validation on every state-changing request.
- **Audit write path:** `IAuditLog` writes in the same transaction as the change, with secrets removed, from S1. `audit.audit_logs` is append-only (a database trigger). The viewer comes in SZ-07.
- **Rate limiting:** ASP.NET Core rate limiter **per instance**, plus database-backed lockout. A distributed limiter is a later decision. Behind a reverse proxy the client IP is taken from `X-Forwarded-For` only from trusted proxies (`ForwardedHeaders:KnownProxies` / `KnownNetworks`).
- **Data Protection keys (D7):**
  - Persisted in PostgreSQL (`platform.data_protection_keys`) and **encrypted at rest with an X.509 certificate** (`ProtectKeysWithCertificate`).
  - Production and Staging use a certificate supplied by the hosting environment. The API refuses to start outside Development if it is missing or invalid.
  - Development uses a local development certificate.
  - Certificate references and passwords live in User Secrets or environment configuration, never in the repository.
  - API and Worker share one fixed application name.
  - Details: [security-zone.md](../modules/security-zone.md) §5.6.
- **Lock order (S1.4–S1.6):** every use case that changes an account locks the user row first (`SELECT … FOR UPDATE`), then sessions, then tokens; the SuperAdmin role row is locked after the user row (status changes, admin session revocation) or alone (bootstrap). Refresh, logout and self-service session revocation lock only session rows (several in id order). Every operation that locks several sessions takes them in PostgreSQL's `uuid` order (`ORDER BY id` in the query, never .NET's `Guid` order, which differs), including sign-in and sign-out with two presented sessions through `ISessionStore.RevokeManyAsync` (S1.8; deterministic tests in `MultiSessionLockOrderTests`). This keeps sign-in, reset, invitations, status changes, session revocation and password changes free of deadlocks (concurrency tests in `PasswordResetTests`, `InvitationTests`, `UserStatusTests`, `MySessionsTests`, `AdminSessionRevokeTests`, `ChangePasswordTests`).
- **`IAppDbContext`** keeps its name (unit of work). Operations that write a user, a profile and an audit event atomically use `ITransactionRunner`, with Identity's store auto-save turned off (`NoAutoSaveUserStore`). `ExecuteAsync` commits on success and rolls back on an exception; `ExecuteWithOutcomeAsync` commits or rolls back by an explicit `TransactionOutcome` (S1.4c), so a use case can undo its work on an expected failure, e.g. a rejected password keeps a reset or invitation link usable.

### 7.9 Localization (implemented in F4)

- Request localization (`bn`, `en`) from `Accept-Language`, defaulting to the platform's default-language setting (`platform.settings`, cached and refreshed in the background). The language used is echoed in `Content-Language`. Western digits.
- **Resources:** F4 has one shared resource, `API/Resources/ErrorMessages.resx` (English, the neutral culture) + `ErrorMessages.bn.resx`, for ProblemDetails `title`/`detail`. From S1, each module adds its own resources under `Resources/<Module>/` (English neutral `.resx` + Bangla `.bn.resx`) for business-rule and validation messages and email templates. As built in S1.4c, the account-email templates are embedded files next to their renderer in Infrastructure (`Email/Templates/{purpose}.{bn|en}.template`: subject, text and HTML). **Error `code`s never change with the language.**
- FluentValidation's built-in messages follow the request culture.
- Text input is normalized to Unicode NFC (global JSON converter).
- `GET /api/v1/localization` (anonymous) exposes the platform default and the enabled languages.
- Content uses translation tables (from L1); see [localization.md](localization.md).

### 7.10 Other cross-cutting concerns

- **Logging:** Serilog with structured JSON output, enriched with `CorrelationId`, `UserId` and `Module`. Never log passwords, tokens or payment secrets.
- **CORS:** `Cors:AllowedOrigins` is an explicit list used with credentials. Startup fails on `*`, wildcards, paths or non-`http(s)` entries. Development allows `http://localhost:15300` (frontend dev) and `http://localhost:15400` (frontend e2e).
- **OpenAPI:** Schemas mirror C# nullability (`SupportNonNullableReferenceTypes` + `NonNullableReferenceTypesAsRequired`) for exact generated frontend types. Swagger UI and `/swagger/{version}/swagger.json` are controlled by `Swagger:Enabled`. It is `true` only in `appsettings.Development.json` (and forced on in integration tests by `ApiFactory`). The base `appsettings.json` and Production set it to `false`, so Production returns 404. No Staging configuration exists yet. If a Staging environment is added, it decides explicitly whether to enable Swagger. There is one document per API version.
- **Health:** `/health/live` (process is up) and `/health/ready` (PostgreSQL and Redis are reachable) for infrastructure probes. `GET /api/v1/system/health` runs the same checks for applications: always 200, typed `HealthReportResponse` (Contracts), documented in Swagger. All three share `HealthEndpoints.ToResponse`, which copies only names, states and durations (no descriptions, exceptions or connection details). The checks are `postgres` (EF Core `AddDbContextCheck`) and `redis` (`Infrastructure/Caching/RedisHealthCheck`, a `PING` over the shared connection), both tagged `ready`, and registered in `AddInfrastructureHealthChecks()`.
- **Redis connection (F3):** `AddInfrastructure()` requires `ConnectionStrings:Redis` (fail fast, like PostgreSQL) and registers one shared `IConnectionMultiplexer` singleton with `AbortOnConnectFail = false`, so a Redis outage never blocks startup and the client reconnects on its own. Redis is a cache only (never a source of truth). A cache abstraction is added in Application (`ICacheService`) only when a module has a measured need.
- **Rate limiting:** ASP.NET Core rate limiter on authentication, OTP, coupon validation and payment endpoints.
- **Idempotency:** payment initiation requires an `Idempotency-Key` header.

## 8. Background Jobs

> **Status:** planned, not implemented. Hangfire was explicitly kept out of F3. It is added when the first background-job requirement is defined. Until then the Worker is a plain host, and no `hangfire` schema exists.

- **The API** enqueues jobs only (as a Hangfire client).
- **The Worker** hosts the Hangfire server and recurring jobs.
- **Email outbox (required before a production email provider, S1.4b decision 10):** use cases write the message to an outbox in the same transaction as the token, and the Worker delivers it with retries. S1.4 sends synchronously after the commit, which is acceptable only with the Development (log-only) sender. Not implemented yet.
- Storage: PostgreSQL (`hangfire` schema).
- Jobs must be **idempotent** and safe to retry.
- The Hangfire dashboard is exposed only to `SuperAdmin`, and only where `Hangfire__DashboardEnabled=true`.

### 8.1 G1 email outbox: approved design directions (owner, 2026-11-30; design only, implementation not approved)

The owner approved these directions for documentation and architecture planning. **Nothing is implemented**: no
outbox table, dispatcher, Hangfire package, `hangfire` schema or `notification` schema (planned, not yet created),
configuration or contract change exists, and implementation needs a separate approval. Current state (verified 2026-11-30): account emails (invitation,
password reset) are sent synchronously after the token's transaction commits (`InvitationDelivery`,
`RequestPasswordResetHandler`); only the Development (log-only) and Disabled senders exist (D6); the Worker is a plain
host with no jobs; Hangfire is not referenced by any project.

| # | Topic | Approved direction |
|---|---|---|
| G1-1 | Sensitive tokens | Only the raw account token is stored, encrypted with a purpose-bound ASP.NET Core Data Protection protector (the existing certificate-protected key ring, `DataProtectionSetup`). Never a raw token or a rendered link in plaintext. Never in logs, exceptions, Hangfire job arguments, dashboards or audit records. The protected payload is purged after successful delivery, terminal failure, cancellation or expiry. *Design note (recommendation, not a separate owner decision): links are rendered at dispatch by the existing `IFrontendLinks` (configured base URL, token in the fragment).* |
| G1-2 | Retention | Sensitive payloads are purged as soon as they are no longer needed. Metadata is minimal and holds no secrets. **The metadata retention period is not decided: pending G4 and the legal retention review (LG-1).** |
| G1-3 | Job host | The fixed stack (CLAUDE.md §3; MASTER_INSTRUCTION "Hangfire for background jobs where appropriate"): Hangfire with PostgreSQL storage, hosted in `LearningPlatform.Worker`. The **outbox's database state machine is the authority** for delivery and retry state; Hangfire's own automatic retries must not overlap it. Hangfire jobs carry no sensitive payload or token. *Design note (recommendation, not a separate owner decision): dispatch jobs run with Hangfire's automatic retries disabled, let the outbox schedule attempts, and carry at most a message id.* |
| G1-4 | Retry policy (initial defaults, configurable) | Exponential backoff with full jitter; at most **8** delivery attempts; base **1 minute**; cap **1 hour**; no attempt is scheduled beyond the token's or message's expiry (with full jitter the delays are random, so a 60-minute password-reset message *can* receive fewer attempts than a 7-day invitation; fewer attempts are not guaranteed). Permanent failures go straight to terminal failure / dead-letter. Configuration or provider-authentication failures pause dispatch and alert instead of consuming attempts. |
| G1-5 | Dead letters | Alert on every dead-lettered account-security message. An **audited SuperAdmin re-drive** is allowed only while the message and its token are still valid. No automatic notice to the user. |
| G1-6 | Worker database privileges | Designed for a **dedicated least-privilege Worker database role**, never application-owner or database-owner privileges. Deployment grants are coordinated with the Deployment Readiness milestone and the backup and disaster-recovery workstream (G3). |
| G1-7 | API response semantics | Move towards queued / accepted semantics instead of claiming an email was delivered; an admin-only delivery status may be considered. Before any contract change, the frontend and API consumers are inspected and the compatibility impact documented. **No contract change yet.** |
| G1-8 | Audit actor | Worker events are designed with a system actor identity and a message / job correlation id. **The final audit schema and implementation depend on OB-60** (open). Existing audit requirements are never bypassed. |

The table records the owner's approved directions. Text marked *Design note* is an implementation recommendation that
follows from them; it is not a separately approved owner decision and can be revisited in the implementation plan.

**Reconciliation with the bullets above (§8):** they stay valid, with these clarifications.
- "Use cases write the message to an outbox in the same transaction as the token" (S1.4b decision 10) is unchanged:
  the business transaction writes the outbox record (with G1-1's protected payload); the Worker delivers it.
- "Jobs must be idempotent and safe to retry" applies; under G1-3 the outbox, not Hangfire, decides retries.
- "The API enqueues jobs only (as a Hangfire client)": whether the API enqueues a dispatch job at all, or the Worker
  only polls the outbox on a recurring job, is still open (below).
- "The Hangfire dashboard is exposed only to SuperAdmin": where it is hosted is still open (below), because the Worker
  is not a web host.

**Still open (owner decisions or design choices before implementation):**
1. **Dispatch trigger:** a recurring Worker job that polls the outbox (no Hangfire client in the API; latency bounded by
   the polling interval; Hangfire's minimum recurring interval for this setup is not verified), or the API enqueueing a
   fire-and-forget job with the message id after commit (lower latency; makes the API a Hangfire client), or both.
2. **Hangfire dashboard:** none in production, hosted by the API behind the SuperAdmin policy, or another host.
3. **Hangfire schema management:** Hangfire's PostgreSQL storage normally creates its own schema at startup, which
   conflicts with G1-6 (no DDL rights for the Worker) and with "migrations in Infrastructure/Persistence/Migrations".
   Options: a privileged deployment step installs the schema and the Worker runs with schema creation disabled, or the
   schema is versioned with the project's migrations.
4. **Data Protection in the Worker:** the Worker needs the certificate and read access to the key ring; whether it may
   also create keys (write access to `platform.data_protection_keys`) or only the API does.
5. **Re-drive design details:** re-drive stays **SuperAdmin-only** (G1-5); no delegable permission is created for it.
   Still open: whether it is an API endpoint only or also has a UI, and its audit event names.
6. **Per-recipient send throttling at dispatch** (values), alongside the endpoint limits (D14) and OB-58.
7. **Monitoring and alerting tools and thresholds:** the existing open decision **OB-55** (operations-governance.md §7).
8. **Packages:** Hangfire packages (core, ASP.NET Core integration if the API is a client or hosts the dashboard, and
   the community-maintained PostgreSQL storage package) need explicit approval; compatibility with .NET 10 is not
   verified.
9. **D6:** the production email provider (needed for production delivery, not for building and testing the outbox
   with the Development, Disabled and test senders).
10. **Metadata retention** (G1-2, G4 / LG-1) and **OB-60** (G1-8), as above.
11. **Worker role grants** (the least-privilege principle G1-6 is approved; the details are not): the exact schemas and
    tables the Worker may use; the DML and read permissions on each (for example the `notification` outbox, the account
    data needed to render a message, the Data Protection key ring and Hangfire's runtime tables); who provisions the
    role; the grants per environment; coordinated with the Deployment Readiness milestone and G3.

## 9. C# Coding Conventions

| Topic | Rule |
|---|---|
| Language | Latest C# for the target framework. `Nullable` enabled and `ImplicitUsings` enabled. Warnings are treated as errors in CI. |
| Namespaces | File-scoped. They match the folder path: `LearningPlatform.Application.Academic.Classes.CreateClass`. |
| Naming | `PascalCase` for types, methods, properties and constants. `camelCase` for locals and parameters. `_camelCase` for private fields. `I` prefix for interfaces. `Async` suffix on async methods. |
| One type per file | Exceptions: a small request record together with its validator, or a private nested type |
| Async | Async all the way. Pass a `CancellationToken` through every I/O call. No `.Result` or `.Wait()`. |
| DTOs | `sealed record` types in Contracts. Requests and responses are immutable. |
| Entities | Private setters. State changes go through methods that enforce invariants (`subscription.Activate(...)`). Collections are exposed as `IReadOnlyCollection<T>`. |
| Errors | Expected failures are returned as a `Result`/`Result<T>` with a typed error. Exceptions are only for exceptional situations. |
| Time | Never `DateTime.Now`. Use the injected `TimeProvider` (registered as `TimeProvider.System`) and UTC `DateTimeOffset`. |
| Mapping | Explicit mapping methods or extension methods. No reflection-based auto-mapper. |
| Queries | Use `AsNoTracking()` for reads, and project to DTOs with `Select` instead of loading full graphs. |
| Comments | Explain *why*, not *what*. XML docs on public Contracts so they flow into OpenAPI. |
| Formatting | `.editorconfig` at the repo root, plus `dotnet format` in CI |
| Tests | Name tests `Method_Scenario_ExpectedResult`. Use the Arrange/Act/Assert structure. |
