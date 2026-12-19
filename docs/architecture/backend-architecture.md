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
| 4 | `LearningPlatform.Infrastructure` | Class library | EF Core `AppDbContext`, entity configurations, migrations, **implementations of the Application persistence interfaces** (EF Core and Dapper), **ASP.NET Core Identity (isolated here)**, sessions and token generation, Redis cache, the Worker's Hangfire composition (`Infrastructure.Hosting` only; the API registers no Hangfire service, G1 S4b-1), Cloudflare Stream client, email/SMS/payment gateway adapters | Business rules |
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
- **Lock order (S1.4–S1.6):** every use case that changes an account locks the user row first (`SELECT … FOR UPDATE`), then sessions, then tokens; the SuperAdmin role lock is taken after the user row (status changes, admin session revocation) or alone (bootstrap); since M1 it is a transaction-scoped advisory lock, not a row lock on `identity.roles` (§8.1.15). Refresh, logout and self-service session revocation lock only session rows (several in id order). Every operation that locks several sessions takes them in PostgreSQL's `uuid` order (`ORDER BY id` in the query, never .NET's `Guid` order, which differs), including sign-in and sign-out with two presented sessions through `ISessionStore.RevokeManyAsync` (S1.8; deterministic tests in `MultiSessionLockOrderTests`). This keeps sign-in, reset, invitations, status changes, session revocation and password changes free of deadlocks (concurrency tests in `PasswordResetTests`, `InvitationTests`, `UserStatusTests`, `MySessionsTests`, `AdminSessionRevokeTests`, `ChangePasswordTests`).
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

> **Status (2026-12-04):** Hangfire was kept out of F3. G1 S4b-1 (§8.1.13) adds it for the first background-job requirement, the outbox dispatch. That slice is implemented and verified; it is committed as `1d5c341` on `feature/g1-s4b-hangfire-integration` (pushed and retained) and fast-forward merged into `main`; after the documentation commit `5e855bd`, `main` was pushed (`b248987..5e855bd`, normal fast-forward); the later documentation commit `b89cb65` (parent `5e855bd`) was then pushed as a fast-forward (`5e855bd..b89cb65`); N1 was then merged via PR #3 (merge commit `65fe8dc`), so local `main` and `origin/main` are both at `65fe8dc` and in sync. The `hangfire` schema is installed by a reviewed script (`database/scripts/hangfire/`), run only in disposable test databases so far.

- **The API** is **not** a Hangfire client (G1-12, superseded the earlier "enqueues jobs only"): it registers no Hangfire service (code and DI isolation, tested). **Database isolation is not yet established:** it requires the deployed API to connect as `lp_api` (no `USAGE` on `hangfire`) or a similar identity; today it connects as `lp_app`, a superuser in the Compose database (Deployment Readiness / G1-6 prerequisite; §8.1.13).
- **The Worker** hosts the Hangfire server and the recurring jobs (currently one: the outbox dispatch, every minute).
- **Email outbox (required before a production email provider, S1.4b decision 10):** use cases write the message to an outbox in the same transaction as the token, and the Worker delivers it with retries. S1.4 sends synchronously after the commit, which is acceptable only with the Development (log-only) sender. Only the outbox's persistence and payload protection exist (G1 Email Outbox slice S1, §8.1.8: committed as `8b56c76`; its migration is not applied to any persistent database); delivery is not implemented and no flow uses the outbox yet.
- Storage: PostgreSQL (`hangfire` schema).
- Jobs must be **idempotent** and safe to retry.
- **No Hangfire dashboard** (G1-13 and G1 S4b-1: no `Hangfire.AspNetCore`, no dashboard in any environment for now). The earlier plan (SuperAdmin only, behind `Hangfire__DashboardEnabled`) is superseded; a Development-only dashboard would need its own approval.

### 8.1 G1 Email Outbox milestone: design (owner-approved directions, 2026-11-30), slice S1 (implemented 2026-12-01, committed as `8b56c76`), slice S2 (implemented and verified 2026-12-03, committed as `802838d` and pushed) and slice S3 (implemented and verified 2026-12-03, committed as `0f8eba4` and pushed) and slice S4a (Worker host hardening, implemented and verified 2026-12-03, committed as `abc4c97`, fast-forward merged into `main` at `ddaabe3` (feature branch pushed and kept), `main` pushed to `origin/main` on 2026-12-04 (GitHub `main` verified at `364c744` after the push); slice S4b-1 (Hangfire scheduling, implemented and verified 2026-12-04 on `feature/g1-s4b-hangfire-integration`, committed as `1d5c341` (feature branch pushed and kept), fast-forward merged into `main`, `main` pushed (local `main` and `origin/main` now both at `65fe8dc` (after the N1 merge, PR #3) and in sync); §8.1.13); S4b-2 and S5–S7 not authorized)

**Naming.** "G1" here is the roadmap milestone **G1 Email Outbox** ([module-roadmap.md](../modules/module-roadmap.md)
§7). It is unrelated to the **S2.8 deployment decisions** G1, G3, G4 and G6 in PROJECT_STATUS (single host, Cloudflare
proxy trust, HSTS, configuration checklist). In this section, "backup/DR milestone" means roadmap G3 and
"terms/privacy milestone" means roadmap G4.

**Status.** The owner approved the directions below for documentation and design; every implementation slice needs
its own approval. **Slice S1** (outbox persistence and payload protection) was approved and implemented on 2026-12-01,
with the review corrections M1, M2 and Option B (§8.1.8), committed as `8b56c76` and pushed to `origin/main`. Its
migration (`20261201013733_Notification_Initial`) has been applied only to disposable test containers, **not** to the
local Development database or any other persistent database. **Slice S2** (the dispatcher core, §8.1.10) was
authorized, implemented and verified on 2026-12-03; it is committed as `802838dd1842e1ffb444e61d53d0d368d483d02f` and
pushed to `origin/main` (local `main` and `origin/main` synchronized), and its migration
(`20261203104514_Notification_Dispatch`) has likewise been applied only to disposable test containers, **not** to the
local Development database. **Slice S3** (backoff, configuration and metrics, §8.1.11) was authorized and
implemented on 2026-12-03 and verified; it is committed as `0f8eba4b4b2026f2669591fdbfd18f3a176a03bc` and pushed to
`origin/main` (local `main` and `origin/main` synchronized); it has no migration. **Slice S4a** (Worker host
hardening, §8.1.12) was authorized and implemented on 2026-12-03 on `feature/g1-s4-worker-host`, is verified, and is
committed on that branch as `abc4c97220513da9a4120d5fa9fff8addd1e4d13`; the branch (with the status-documentation commit `ddaabe3`) was pushed
and fast-forward merged into local `main` at `ddaabe3`; on 2026-12-04 `main` was **pushed** to `origin/main` with a normal
fast-forward push (`f28d488..364c744`, the four approved commits: `abc4c97`, `ddaabe3`, `f0947cf`, `364c744`), and GitHub
`main` was verified at `364c74439505ce05979dc9e864dfc3a392e01edb`. The feature branch stays at `ddaabe3` locally and remotely. **Slice S4b-1** (Hangfire scheduling, §8.1.13) was
authorized and implemented on 2026-12-04 in a separate worktree on `feature/g1-s4b-hangfire-integration` (from `main`
at `b248987`); it is verified, committed as `1d5c341f4d31f826e772ecba44cae78c089d18d1` (feature branch pushed and
retained) and fast-forward merged into `main`; after the documentation commit `5e855bd`, `main` was pushed
(`b248987..5e855bd`, normal fast-forward); the later documentation commit `b89cb65` (parent `5e855bd`) was then pushed as a fast-forward (`5e855bd..b89cb65`); N1 was then merged via PR #3 (merge commit `65fe8dc`), so local `main` and `origin/main` are both at `65fe8dc` and in sync. `main` therefore includes the Hangfire
scheduling of the dispatcher (§8.1.13). **Historical, the S4a-only state before S4b-1** (`main` up to `b248987`): nothing scheduled the dispatcher (no Hangfire package, `hangfire` schema or Worker job), no contract
changed, the only new configuration was the optional `Notification:Dispatch` section (§8.1.11), and no email flow used
the outbox. Current state of the flows (verified 2026-11-30,
unchanged by S1 and S2): account emails (invitation, password reset) are sent
synchronously after the token's transaction commits (`InvitationDelivery`, `RequestPasswordResetHandler`); only the
Development (log-only) and Disabled senders exist (D6); the Worker is a plain host with no jobs and no health endpoint;
Hangfire is not referenced by any project; `InvitationResponse.EmailSent` means the email was **delivered**.

#### 8.1.1 Approved directions

| # | Topic | Approved direction |
|---|---|---|
| G1-1 | Payload | Only the raw account token is stored, encrypted with the versioned, purpose-bound Data Protection protector of G1-9. Never a raw token or a rendered link in plaintext. The token, the encrypted payload, recipient secrets and message content never appear in logs, exceptions, audit events, Hangfire job arguments, dashboards or any other exposed surface. Where operationally necessary, a recipient appears only as a masked identifier through the existing `EmailMask` (as today); a raw email address or a raw token never leaks. The payload is purged as defined in §8.1.2. |
| G1-2 | Retention | Metadata is minimal and holds no secrets. **The metadata retention period is not decided: it depends on the terms/privacy milestone (roadmap G4) and LG-1.** |
| G1-3 | Job host | The fixed stack (CLAUDE.md §3; MASTER_INSTRUCTION "Hangfire for background jobs where appropriate"): Hangfire with PostgreSQL storage, hosted in `LearningPlatform.Worker`. The outbox's database state machine is the authority for delivery and retry state; Hangfire's own automatic retries must not overlap it. Hangfire jobs carry no sensitive data. |
| G1-4 | Retry policy (initial defaults, configurable) | Exponential backoff with full jitter; at most **8** delivery attempts; base **1 minute**; cap **1 hour**; no attempt is scheduled beyond the token's or message's expiry (with full jitter the delays are random, so a 60-minute password-reset message *can* receive fewer attempts than a 7-day invitation; fewer attempts are not guaranteed). Permanent failures stop automatic processing at once (§8.1.2). Configuration or provider-authentication failures pause dispatch and alert instead of consuming attempts. |
| G1-5 | Dead letters and re-drive | Alert on every dead-lettered account-security message; no automatic notice to the user. Re-drive is **SuperAdmin-only** (no delegable permission is created for it), through an **API endpoint first** (a UI may be considered later), with a **metadata-only** listing that never exposes a payload or token. It is allowed only while the token is valid and the payload is still available, as a conditional, idempotent state change, audited in the same transaction as that change, with rate limiting and abuse protection. |
| G1-6 | Worker database identity | A dedicated Worker identity with **no DDL** and only the minimum access to: the outbox, account-token validation (G1-10), the recipient lookup (G1-10), Data Protection key reads (G1-9), audit (once OB-60 settles it) and Hangfire's runtime objects. No access to academic, content or other business data. The exact grants, provisioning and per-environment setup belong to the Deployment Readiness milestone and the backup/DR milestone; any grant lists written before then are proposals, not final grants. |
| G1-7 | API response semantics | `InvitationResponse.EmailSent` currently means **delivered** and must **not** silently change to "queued" when the flows move to the outbox. Moving the flows (slice S5) and any change of response semantics need a separate owner approval first; **no response-contract change is authorized now**. The direction remains queued / accepted semantics, after the consumers are inspected (verified 2026-11-30: the frontend has only the generated type in `frontend/src/lib/api/schema.ts` and no UI that reads it). |
| G1-8 | Audit actor | Worker events are designed with a system actor identity and a message / job correlation id. **The final audit schema and implementation depend on OB-60** (open). Existing audit requirements are never bypassed. |
| G1-9 | Data Protection | Only the **API** creates Data Protection keys. The Worker calls `DisableAutomaticKeyGeneration()` and has **read-only** access to `platform.data_protection_keys`. Both hosts use the same application name (`LearningPlatform`, `DataProtectionSetup`) and a securely provisioned certificate set. Account-token payloads use a versioned, purpose-bound protector whose protection lifetime does not exceed the token's expiry. The Worker **fails closed** if it cannot read or use the intended key ring or certificate, and its readiness check verifies key-ring access. A decryption failure exposes no sensitive detail and **never purges the payload** (L1 decision D1, 2026-12-03; replaces the earlier "not retried … makes re-drive impossible … purged" wording): the encrypted payload is kept until its own `expires_at`, after which the normal `Expired` lifecycle purges it, so an eligible message can be re-driven once the cause is corrected. Failures are classified without detail as `KeyRingUnavailable`, `KeyUnavailable` or `Invalid` (§8.1.9). |
| G1-10 | Dispatch-time validity and recipient lookup | Before sending, the Worker decrypts the token and, only through Identity-owned Application interfaces (the token format through `IAccountTokenFormat`; the record lookup through an Identity interface designed in S2), has Identity hash it with its existing mechanism and verify that the matching account-token record still exists and is valid for the intended purpose: not expired, not consumed, not superseded or revoked, and the account still eligible. Otherwise the message is cancelled and purged: a stale link is never sent. Recipient details are **looked up at dispatch** (the minimum needed), not stored as a PII snapshot in the outbox: less personal data at rest and current details, in exchange for minimal read access to identity data (G1-6), granted to exactly what the implementation needs. No column-level design is implied here. |
| G1-11 | Delivery guarantee | Delivery is **at least once, not exactly once**. Claims, leases, `FOR UPDATE SKIP LOCKED` and idempotent state changes stop two workers from processing the same active claim, but cannot guarantee exactly-once delivery across the provider / database boundary. Example: the provider accepts an email, then the Worker stops before recording `Sent`; after the lease expires the message is retried and the recipient may get it twice. A message is never marked `Sent` before the provider has confirmed acceptance; provider calls run outside database transactions; a provider's idempotency support is used if the selected provider (D6) has it, but is not assumed. Duplicate delivery is an accepted residual risk and design limitation. |
| G1-12 | Dispatch trigger | A **recurring Worker job** polls the outbox, initially about once a minute. The API is **not** a Hangfire client initially and has no Hangfire storage access. An API wake-up may be considered later only if measured latency requires it, with a separate design approval. Overlapping runs must be safe through database claims and leases. The scheduling granularity the selected Hangfire version actually supports is verified before implementation. |
| G1-13 | Hangfire dashboard | **No dashboard in production** initially. Development only, local only, explicitly enabled by configuration; no production dashboard hosted in the API. Job arguments and dashboard-visible data hold no secrets, tokens or message payloads. |
| G1-14 | Hangfire schema (**decided and implemented 2026-12-04, G1 S4b-1, §8.1.13**) | A **privileged deployment / migrator identity** installs or upgrades the Hangfire PostgreSQL schema with a reviewed, version-pinned script. The Worker's runtime identity has no DDL rights and runtime schema creation is disabled. The exact package option and script path are verified against the selected package version before use. Integration tests provision the schema explicitly. |
| G1-15 | Recipient throttling | Superseded messages are cancelled before dispatch. Configurable per-recipient throttling **delays** eligible messages instead of silently dropping them; a configurable global send rate protects provider quotas. Coordinated with the existing per-address limits (D14) and OB-58. The cap values and production tuning are open. |
| G1-16 | Monitoring and Worker health | Metric hooks: pending messages; age of the oldest due message; active and expired leases; attempts by error class; dead letters by message kind; dispatch-paused state; Data Protection decryption failures; payload purge backlog. Alerts: dead-lettered account-security messages; dispatch paused by a provider or configuration failure; an oldest due message that is too old. Worker **liveness and readiness signals are required**. Monitoring tools, ownership and thresholds are **OB-55**. |
| G1-17 | Security-message priority | As in [business-modules.md](business-modules.md) §2.7, security and account messages take priority over other notifications. Priority never bypasses recipient throttling, expiry, token validity, authorization, retry limits or account isolation. No priority values or scheduling algorithm are decided yet. |
| G1-18 | Packages (**approved 2026-12-04**: Hangfire.Core 1.8.25, Hangfire.NetCore 1.8.25, Hangfire.PostgreSql 1.20.13, Newtonsoft.Json 13.0.4; LGPLv3 accepted conditionally for hosted SaaS; 1.21.1 rejected; §8.1.13 and `dependency-licences.md`. The text below is the original candidate wording) | `Hangfire.Core`, `Hangfire.NetCore` (the generic-host server for the non-web Worker) and `Hangfire.PostgreSql`. `Hangfire.AspNetCore` is not needed under this design (the API neither hosts a dashboard nor acts as a Hangfire client). **Prerequisites before package approval:** exact versions, licence review, Npgsql dependency compatibility, .NET 10 validation, and a maintenance and security review. **No package installation is authorized.** |

#### 8.1.2 Message lifecycle (approved semantics; slice S1 adopted these six names as the stored statuses, §8.1.8)

- **Pending:** waiting for its next attempt.
- **Claimed:** held by one dispatcher under a lease; when the lease expires it can be claimed again (G1-11).
- **Sent:** the provider confirmed acceptance; the payload is purged.
- **DeadLettered:** **automatic processing has stopped** (retries exhausted or a permanent failure). The encrypted
  payload is kept for a possible re-drive (G1-5). Since slice S2 (§8.1.10) it is kept until the message's own
  `expires_at`, when the expiry sweep moves the message to `Expired` and purges it; a later token does not purge an
  older dead letter (the S1 enqueue leaves `DeadLettered` messages alone, owner decision 2026-12-03), and re-drive (S6)
  will check the token's validity itself (G1-5).
- **Cancelled:** the token was superseded, consumed or revoked, the account is no longer eligible, or the message was
  cancelled; the payload is purged.
- **Expired:** the token or message expired; the payload is purged.

**Purge rule:** the encrypted payload is purged on `Sent`, `Cancelled` and `Expired`, and whenever re-drive is
permanently impossible because the underlying token is no longer valid (G1-10). **A decryption failure is never a
reason to purge (L1 decision D1, 2026-12-03):** whatever its classification (`Invalid`, `KeyUnavailable`,
`KeyRingUnavailable`, §8.1.9), the encrypted payload is kept until its own `expires_at`, and only the `Expired`
lifecycle then purges it. This replaces the earlier wording that purged "an invalid or undecryptable payload (G1-9)":
a missing certificate or key-ring fault looks the same as a bad payload at the moment of failure, and purging would
destroy messages that become deliverable once the configuration is corrected. **Reconciliation:** the wording first
recorded on 2026-11-30 ("purged after … terminal failure") is replaced. The end of automated processing (`DeadLettered`)
is not by itself a reason to purge; only the loss of any possible re-drive is.

#### 8.1.3 Reconciliation with §8

- S1.4b decision 10 ("use cases write the message to an outbox in the same transaction as the token") is unchanged.
- "Jobs must be idempotent and safe to retry" applies; the outbox, not Hangfire, decides retries (G1-3).
- "The API enqueues jobs only (as a Hangfire client)" is **superseded for G1**: the API is not a Hangfire client
  initially (G1-12).
- "The Hangfire dashboard is exposed only to SuperAdmin" is narrowed by G1-13: no dashboard in production initially.

#### 8.1.4 Design notes (recommendations, not separately approved owner decisions)

- Links are rendered at dispatch by the existing `IFrontendLinks` (configured base URL, token in the fragment).
- The dispatch job runs with Hangfire's automatic retries disabled and carries at most a message id.
- A time-limited protector (`ITimeLimitedDataProtector`) is one way to enforce G1-9's lifetime limit.
- An integration test runs the dispatcher under a restricted test database role, to show the access of G1-6 is enough.
- Proposed slices, each separately approved: **S1** outbox persistence and payload protection; **S2** dispatcher core
  (claim, lease, validity check, send, purge) with the existing senders, plus (owner decisions M-1, M-2 and B,
  2026-12-03) the dead letter of an `Invalid` payload, the dead letter at the fixed maximum of 8 attempts, a fixed
  retry delay and the expiry sweep (§8.1.10); **S3** exponential backoff with full jitter, the two configurable
  retry delays within G1-4 and in-process metrics (implemented 2026-12-03, §8.1.11; alerts and monitoring stay with
  OB-55); **S4** Hangfire in the Worker (split on 2026-12-03: **S4a** Worker host hardening, owner-authorized and implemented, §8.1.12; **S4b** scheduling: **S4b-1** Hangfire packages, schema installer, roles and the recurring dispatch job, owner-authorized and implemented 2026-12-04, §8.1.13); **S5** moving the invitation and reset flows (needs the G1-7
  approval); **S6** re-drive; **S7** production items (§8.1.6).

#### 8.1.5 Still open (owner decisions)

1. **Re-drive details:** the exact audit event names, a per-message re-drive limit, and the endpoint (and any later
   UI) contract beyond "API first".
2. **Throttling values:** the per-recipient caps, the global send rate and their production tuning (G1-15).
3. **Flow migration and `EmailSent` semantics** (G1-7), before slice S5.
4. ~~**Package approval** (G1-18)~~: approved 2026-12-04 (§8.1.13).
5. **Exact Worker grants** (G1-6), with the Deployment Readiness milestone and the backup/DR milestone. A tested
   proposal exists (G1-6a, §8.1.14: PROPOSED / NOT APPROVED FOR DEPLOYMENT); the final grants are still open.
6. **Priority values and scheduling** for security messages (G1-17).
7. **Implementation authorization**, slice by slice.

#### 8.1.6 Production-only dependencies

- **D6:** the production email provider. The core can be built and tested with the Development, Disabled and test
  (capturing) senders.
- **Metadata retention period:** the terms/privacy milestone (roadmap G4) and LG-1.
- **OB-55:** monitoring tools, ownership and thresholds.
- **OB-60:** the Worker's audit actor and correlation, needed before the Worker writes audit events.
- **Deployment Readiness milestone and backup/DR milestone:** production role provisioning and grants, certificate
  distribution, the Hangfire schema deployment, and per-environment configuration.

#### 8.1.7 Tests (when implemented)

**Owner-required (approved 2026-11-30, G1-11):**
- **Crash after provider acceptance, before `Sent` is recorded, and lease recovery:** the lease expires and the
  message is retried; the possible duplicate is the documented residual risk.

**Recommended (design recommendations, not owner-approved requirements):**
- Enqueue in the business transaction; a rollback leaves no outbox row.
- No raw token at rest, in logs, in exceptions, in audit events or in job arguments; recipients appear only masked.
- The protector's purpose isolation and lifetime; the Worker creates no keys and fails closed without a usable key
  ring or certificate.
- Dispatch-time validity: a superseded, consumed or expired token, or an ineligible account, leads to `Cancelled`,
  a purged payload and no send.
- Two dispatchers never process the same active claim.
- Retry limits and the expiry bound; `DeadLettered` keeps the payload only while re-drive is possible, then purges it.
- Re-drive: SuperAdmin only (403 for every other role, 404 for unknown ids), refused when expired or purged,
  idempotent, audited in the same transaction, rate-limited.
- The restricted Worker role is enough; no real email is ever sent in tests.

#### 8.1.8 Slice S1: outbox persistence and payload protection (implemented 2026-12-01; committed as `8b56c76`)

**Scope and state.** Approved as slice S1 only, with these decisions: all six statuses of §8.1.2; the 68-byte
envelope (option A) with the recipient UUID in RFC 9562 big-endian order; a 1–512 byte payload limit (above 256 bytes
is an early warning); a Pending-only unique index plus the recipient row lock inside enqueue; a full
`recipient_user_id` index; a due index on `(next_attempt_at, id)`; a required `status_changed_at`; the three
scheduling and lease columns; a cross-schema foreign key with `RESTRICT`; only the `PasswordReset` and `Invitation`
kinds; tests on disposable Testcontainers only. **Not done and not authorized:** applying the migration to the local
Development database or any persistent database, S2 and later slices, moving the invitation and reset flows (S5),
any contract, frontend, Worker, Data Protection configuration or package change. The code and tests are committed as
`8b56c76` (`feat(notification): implement G1 outbox S1`).

**Domain** (`Domain/Notification`): `OutboxMessageKind` (`PasswordReset`, `Invitation`); `OutboxMessageStatus`
(`Pending`, `Claimed`, `Sent`, `DeadLettered`, `Cancelled`, `Expired`); `OutboxMessage` (UUID v7 id;
`OutboxMessage.ForAccountToken` creates a `Pending` message due at once, with no attempts and no lease, and refuses an
unknown kind, an empty recipient, a payload outside 1–512 bytes or an expiry not after its creation). There is no
`Cancel()` method: cancelling is one SQL statement in the repository.

**Table `notification.outbox_messages`** (migration `20261201013733_Notification_Initial`): `id`, `kind`,
`recipient_user_id`, `protected_payload` (`bytea`, nullable), `status`, `created_at`, `expires_at`,
`status_changed_at`, `next_attempt_at`, `attempts`, `lease_until` (nullable) and `xmin` as the row version. No column
has a default. The database enforces the rules whatever writes the rows:

| Rule | Constraint or index |
|---|---|
| Kind and status are one of the approved values | `ck_outbox_messages_kind`, `ck_outbox_messages_status` |
| `expires_at > created_at`; `status_changed_at >= created_at`; `next_attempt_at >= created_at`; `attempts >= 0` | `ck_outbox_messages_expiry`, `ck_outbox_messages_status_changed_at`, `ck_outbox_messages_next_attempt_at`, `ck_outbox_messages_attempts` |
| Payload NULL or 1–512 bytes | `ck_outbox_messages_payload_length` |
| Payload present for `Pending` and `Claimed`; purged (NULL) for `Sent`, `Cancelled` and `Expired`; either for `DeadLettered` (kept only while re-drive is possible, §8.1.2) | `ck_outbox_messages_payload_by_status` |
| A lease exactly when `Claimed` | `ck_outbox_messages_lease` |
| At most one `Pending` message per recipient and kind | `ux_outbox_messages_pending_per_recipient_kind` (unique, `WHERE status = 'Pending'`) |
| Recipient lookups; due messages | `ix_outbox_messages_recipient_user_id`; `ix_outbox_messages_due (next_attempt_at, id) WHERE status = 'Pending'` |
| The recipient is an account and cannot be deleted while referenced | `fk_outbox_messages_users_recipient_user_id` → `identity.users (id)`, `ON DELETE RESTRICT` |

`Down` drops the table and then the schema (`RESTRICT`). It destroys every queued message, so once a flow enqueues
(slice S5) a production rollback must not use it.

**Enqueue** (`Application/Notification`): `INotificationOutbox.EnqueueAccountTokenEmailAsync(AccountTokenEmail)`
(`NotificationOutbox`) runs in the caller's transaction and, in this order:
1. locks the recipient's account row through Identity's `IAccountRowLock` (the lock order of the account-token flows:
   the user row first); a missing or soft-deleted account is refused before the token is protected;
2. reads the time from `TimeProvider` **only after the lock is held** (review M1), so a request that waited never uses
   a time from before a message committed while it waited;
3. protects the token (`IAccountTokenPayloadProtector`);
4. cancels the recipient's earlier `Pending` message of the same kind and purges its payload (supersession), with
   `status_changed_at = GREATEST(@at, created_at)` (review M1), so a message stamped by a clock that runs ahead can
   never break `ck_outbox_messages_status_changed_at`;
5. inserts the new `Pending` message.

Every repository method and the row lock check for the transaction **before any SQL** and refuse outside
`ITransactionRunner`; all SQL is parameterised. If the transaction rolls back, all of it does: an earlier valid email
is never lost without its replacement.

**Payload envelope** (`Infrastructure/Notification/DataProtectionAccountTokenPayloadProtector`): ASP.NET Core Data
Protection with the purpose `LearningPlatform.Notification.AccountTokenPayload.v1` and the message kind as a
sub-purpose, so a payload of one kind never opens as another. The plaintext is a fixed 68-byte envelope, version 1:
`[0]` version `0x01`; `[1..8]` the expiry as UTC ticks, big-endian; `[9..24]` the recipient id in RFC 9562 big-endian
order; `[25..67]` the 43-character token. Measured protected size: 164 bytes. Opening fails closed: anything that does
not decrypt or parse exactly, or names another recipient, is `Invalid`; a payload past its expiry is `Expired`; no
exception text, bytes or token are exposed. Plaintext buffers are cleared after use (the token string itself cannot
be). `AccountTokenEmail` and `TokenPayloadResult.Valid` redact the token from `ToString()`.

**Module boundaries** (review M2 and Option B). Notification uses Identity only through Identity-owned Application
interfaces:
- `IAccountRowLock.LockExistingAccountAsync` (`Application/Identity/Accounts`), implemented by
  `Infrastructure/Identity/Users/AccountRowLock` (`SELECT … FROM identity.users WHERE id = … AND is_deleted = false
  FOR UPDATE`). Notification never queries `identity.users` itself.
- `IAccountTokenFormat.IsWellFormed` (`Application/Identity/AccountTokens`), implemented by
  `Infrastructure/Identity/AccountTokens/AccountTokenFormat` with Identity's existing check (`OpaqueToken.HashOf`).
  Its semantics are unchanged; it fails closed for `null` and malformed values, clears the computed hash in a
  `finally` block and is registered as a stateless singleton. `OpaqueToken` stays `internal` to Identity's
  Infrastructure.

The dependency direction is `Infrastructure.Notification` → Identity's Application interfaces ←
`Infrastructure.Identity`; Identity references nothing in Notification. The recipient foreign key in the EF
configuration (`Persistence/Configurations/Notification`, `HasOne<ApplicationUser>()`) is shared persistence mapping,
like the other cross-schema foreign keys, not a feature-module dependency.

**G1-10 clarification (2026-12-01).** G1-10 first read "the Worker … hashes it with the existing mechanism
(`OpaqueToken.HashOf`)". It now states the approved boundary: Identity's Infrastructure alone owns and calls
`OpaqueToken.HashOf`; Notification and the Worker validate the token format through `IAccountTokenFormat` and reach
the account-token record check through an Identity-owned Application interface, which is part of the S2 design. The
token-format and validity semantics are unchanged; nothing else in G1-10 changed.

**Tests.** Unit: the entity's rules; the enqueue order (lock, time, protect, cancel, insert) and the time read after
the lock; token redaction; three architecture tests (`NotificationModuleBoundaryTests`: Notification's Application
layer uses exactly one Identity type, `IAccountRowLock`; the repository has no lock of its own; no Notification source
file names the `identity` schema in SQL). Integration (disposable Testcontainers): enqueue, rollback, no SQL at all
outside a transaction, unknown recipient, supersession and purge; concurrency serialized by the row lock; the M1
lock-wait test (a raw connection holds the row lock, the enqueue waits with the clock frozen at T0, and a newer
`Pending` message stamped T1 is committed meanwhile; the enqueue succeeds, uses T1, and cancels and purges that
message); the M1 clock-skew test (a message stamped by a clock 10 minutes ahead is cancelled with
`status_changed_at = created_at`); the envelope layout and a known UUID vector, purpose and kind isolation, tampering,
crafted and mixed-endian envelopes, expiry and `Protect` refusals; every schema constraint, index and the `RESTRICT`
foreign key; migration rollback, re-apply and the idempotent script; no token, payload or address in the logs;
`IAccountTokenFormat` (valid, `null` and malformed values, and its DI registration); and
`NotificationInfrastructureBoundaryTests`, which scans every type in `Infrastructure.Notification` (including
compiler-generated ones) for any use of an `Infrastructure.Identity` type in base types, interfaces, fields,
properties, method and constructor signatures and IL operands, with a positive control. Each M1 test, and the boundary
scan, was shown to fail when its fix was temporarily undone.

**Verification (2026-12-01; separate runs, not one combined run):** `dotnet build -warnaserror` 0 warnings, 0 errors;
unit suite 870/870; focused integration suite (Notification, schema, migration safety, token format, boundary) 53/53;
integration regression suite (Worker composition, account email, password reset and its limits, invitations and
their limits, log exposure, email configuration, account token store, Identity core services) 173/173; in the final
read-only audit, the model-drift, boundary and token-format tests 19/19. Final run before the commit (same day,
separate runs): build 0 warnings, 0 errors; unit 870/870; focused integration including the model-drift tests
56/56; integration regression 173/173.

**Open findings (none Critical, High or Medium):**
- **L1 (S2 prerequisite): resolved 2026-12-03, see §8.1.9** (implementation and independent security review
  complete; no L1 work remains open). The original
  finding: `Unprotect` turned only `CryptographicException` into `Invalid` and let other exceptions propagate. The
  review found the larger risk to be the opposite one: a key-ring or certificate fault was reported as `Invalid`, which
  the old G1-9 wording would have purged.
- **L2 (S2 prerequisite): resolved 2026-12-03 (G1 finding L2).** The original finding: `AccountTokenEmail` and
  `TokenPayloadResult.Valid` redacted the token from `ToString()`, but their compiler-generated equality and hash
  codes included it. Now `AccountTokenEmail` is a `sealed class` (same four read-only properties, names, types and
  constructor order; the same redacted `ToString()` text) with default reference equality and identity hashing; no
  record members (`with`, deconstruction, value equality) remain. `TokenPayloadResult.Valid` stays a sealed record
  (its hierarchy requires it) with an explicit `Equals(Valid?)` by reference and `GetHashCode()` from
  `RuntimeHelpers.GetHashCode`; the compiler-generated `Equals(object)`, `Equals(TokenPayloadResult?)`, `==` and `!=`
  route to it, so every path agrees, and the token is never read, compared or hashed by equality. The failure
  singletons are unchanged. Tests: `TokenBearingTypeTests` (9 unit tests: redacted `ToString()`, reference equality on
  every path, identity hash codes, no value-based deduplication, the type shape, property and pattern access).
  Verification: build 0 warnings, 0 errors; unit 880/880; Notification and log-exposure integration 33/33.
- **Low follow-up observation (recorded 2026-12-03, not part of finding L2, not authorized):** `IssuedAccountToken`
  (Identity, the raw token value) and `EmailMessage` (Common, bodies that contain the token link) are records whose
  compiler-generated equality and hash codes include secret material; both already redact it in `ToString()`. Same class
  of issue as L2, pre-dating G1; it needs its own decision.
- **Low, boundary-scan coverage:** the scan does not inspect custom attributes, local variable types, generic
  constraints, events, generic method type arguments that appear in neither the parameters nor the return type, or
  `calli` signatures. It covers the realistic forms, including the original breach, but it does not prove the absence
  of every possible dependency form.
- **Informational:** the token string cannot be cleared from memory; the clearing of the format check's hash is
  verified by reading the code, since it cannot be observed from outside; the payload protector is registered as
  scoped although it is stateless; a failing test may print a throwaway test token; the integration tests' command
  counter could fail falsely (never pass falsely) if Data Protection reads its key ring inside the measured window.

#### 8.1.9 L1: classifying payload decryption failures (implemented and reviewed 2026-12-03)

**Status:** implementation and independent security review complete; commit and push status: see the Git history and the
owner's authorization. Independent security review: PASS WITH FINDINGS (no Critical, High or Medium); its Low findings
were corrected the same day, and the final independent security review found no Critical, High or Medium findings
either; its two Low documentation findings were corrected. No L1 implementation or review work remains open.

**Approved decisions (owner, 2026-12-03):** D1 never purge on a decryption failure (keep the payload until
`expires_at`; re-drive stays possible once the cause is corrected); D2 two detail-free outcomes `KeyRingUnavailable`
and `KeyUnavailable` beside `Valid`, `Expired` and `Invalid`; D3 classification inside the payload protector through the
public key-management API, with Option A (the documented payload header) and its safeguards; D4 fail-safe defaults: no
attempt is consumed for an unavailable outcome, no circuit-breaker threshold is invented.

**Contract (`TokenPayloadResult`, Application):** `Valid(Token)`, `Expired`, `Invalid`, `KeyRingUnavailable`,
`KeyUnavailable`. The four failure outcomes are member-less singletons: no key id, token, ciphertext, certificate or
exception detail.

**Classification (`DataProtectionAccountTokenPayloadProtector`, Infrastructure), only after `Unprotect` fails:**

1. `IKeyManager.GetAllKeys()` throws, or the ring is empty: `KeyRingUnavailable`.
2. The payload is not longer than the 20-byte header, its first 4 bytes are not the documented version magic
   `09 F0 C9 F0`, or its key id matches no key or more than one key: `KeyUnavailable`. An unmatched key id is never
   treated as evidence of tampering.
3. The matched key is revoked, or its `Descriptor` or `CreateEncryptor()` fails (for example its certificate is not
   configured): `KeyUnavailable`.
4. Otherwise the key is usable: one retry. A non-cryptographic failure of the retry is `KeyRingUnavailable`. If the
   retry fails cryptographically, a probe protects and unprotects a fixed non-secret value under the purpose
   `LearningPlatform.Notification.AccountTokenPayload.KeyRingProbe.v1`: a failing probe (for example no usable default
   key on a host without key generation) is `KeyRingUnavailable`; a probe payload whose key id cannot be read and
   matched in the ring is `KeyUnavailable`; only a working probe makes the failure `Invalid` (tampered ciphertext,
   another purpose or kind).

Unknown kind, empty recipient or empty payload stay `Invalid` (argument checks, not decryption failures), and an
envelope that decrypts but does not parse (version, length, recipient, token, expiry ticks) stays `Invalid`. No
exception message is parsed, no private framework type is used, nothing is logged (so no key-id fingerprint is needed
yet), and the protector never changes or deletes a payload.

**Compatibility assumption (tested, not guaranteed).** Microsoft documents the header ("A 32-bit magic header that
identifies the version of the data protection system", `09 F0 C9 F0`, then "the next 128 bits, or 16 bytes is the key
identifier") but not the byte order of the key identifier and not a permanent stability guarantee. Reading the 16 bytes
in .NET's `Guid` layout (`new Guid(ReadOnlySpan<byte>)`) matches `IKey.KeyId` on .NET 10.0.14; this is a **framework
compatibility assumption pinned by a test**, not a contract. The version-pinning test
(`AccountTokenPayloadClassificationTests.KeyIdMapping_OnARealPayloadOfThisRuntime_…`) checks real payloads of two keys,
asserts runtime and Data Protection major version 10, and checks that the protector's own reading of the header reaches
`Invalid` only for the identified key and `KeyUnavailable` once that key is revoked. On a framework upgrade the test
must be re-run and re-confirmed; if the mapping changes, every affected failure becomes `KeyUnavailable` (never
`Invalid`, never a purge), and the run-time probe check refuses `Invalid` as well.

**Known limitation:** a payload protected under another application name or purpose by a misconfigured host is
`Invalid` (its key is identified and usable, the ring works). The application name is fixed in `DataProtectionSetup`
and the purpose in code, so this needs a code change; it is non-destructive under D1.

**Tests (2026-12-03):** `AccountTokenPayloadClassificationTests` (14, own disposable container and temporary
certificates): the version-pinning test; Key-A/Key-B with a missing and with a wrong historical certificate (and a host
without key generation), with recovery and re-drive once the certificate returns; mixed old-key and new-key messages;
deleted and revoked keys; a payload from another key ring; an empty ring and an expired-only key without key generation
(`KeyRingUnavailable`; the same payload opens where keys can be generated); a key-store outage (table taken offline in
the container) and recovery on the same host; tampered ciphertext, another purpose, kind or recipient (`Invalid`); a
malformed or unsupported header, an unknown or empty key id, a bare or truncated header and random bytes
(`KeyUnavailable`); every outcome leaves the payload bytes unchanged; outcomes carry no key id, token or certificate
detail. The S1 test that expected `Invalid` for random bytes now expects `KeyUnavailable` (safeguard: no tampering is
inferred without an identified key); a unit test checks the outcomes are distinct, detail-free singletons.
Added after the independent L1 review (PASS WITH FINDINGS, no Critical, High or Medium): a long-lived Worker-like host
that loaded its key ring before another host created a new key opens a payload under that new key as `Valid` (on
.NET 10.0.14 Data Protection refreshes its cached ring for an unknown key; this test guards that behaviour, because
without it such a payload would be classified `Invalid`); and, through a test-only decorator of the real
`IDataProtectionProvider` (no production change), a first decryption failure that the single retry recovers is `Valid`
after exactly two attempts, and an unexpected non-cryptographic exception never escapes and is `KeyRingUnavailable`,
never `Invalid`. Review correction Low-1: the encryptor returned by `IKey.CreateEncryptor()` is owned and cached by the
key, so the protector no longer disposes it.

**Future requirements (recorded only; each needs its own approval).** The S2 requirement below is implemented by slice
S2 (§8.1.10): no attempt is consumed and no payload purged for `KeyRingUnavailable`, `KeyUnavailable` or an unknown
outcome; `Invalid` dead-letters with the payload kept. S2 reuses nothing across messages except stopping the cycle on
`KeyRingUnavailable` (the reuse below is permitted, not required, and was not needed at the expected volume).

- **S2 (dispatcher):** `KeyRingUnavailable` and `KeyUnavailable` consume **no** delivery attempt and never purge;
  `KeyRingUnavailable` releases the message for a later cycle; `KeyUnavailable` holds that message (others keep
  flowing) until the key becomes usable or the message reaches `expires_at`; `Invalid` stops automatic processing for
  the message (DeadLettered with the payload kept until `expires_at`); batches are processed per message, so one
  unusable key never fails a batch. **Reuse within a cycle:** where safe, repeated key-classification work (the key
  ring read, a key's usability, the key-ring probe) is reused for the messages of the **same** dispatcher cycle only, so
  a mass failure (for example one missing certificate behind many messages) does not repeat it per message. Nothing is
  cached across cycles, failures included: every cycle classifies afresh, so key-ring recovery, key rotation and a
  newly configured certificate are detected in a later cycle. Reuse never changes the outcome's handling:
  `KeyUnavailable` and `KeyRingUnavailable` stay non-destructive (no attempt consumed, no purge). **Unknown outcomes:**
  `TokenPayloadResult` is a closed set today, but the compiler cannot force a caller to handle every case, so S2 must
  treat any unknown, unrecognised or future outcome as non-destructive: it never purges or overwrites the payload,
  never treats the outcome as `Invalid`, and never consumes a delivery attempt for it as if it were an ordinary invalid
  token; the message is kept (as for `KeyUnavailable`) until it is understood or reaches `expires_at`.
- **S4 (Worker health and monitoring, G1-16):** a Worker readiness probe of the key ring once per dispatch cycle
  (dedicated purpose, never per payload); dispatch pauses only while that probe fails; alerts on `Invalid` payloads
  and on newly encountered unusable keys, without sensitive detail (if deduplication needs a key identifier, a
  non-reversible fingerprint with documented purpose and retention, never the raw key id); circuit-breaker and alert
  thresholds are set by the owner (OB-55), not invented.

#### 8.1.10 Slice S2: dispatcher core (implemented and verified 2026-12-03; committed as `802838d` and pushed)

**Status and scope.** Authorized by the owner on 2026-12-03 after the read-only design brief, the correctness
assessment and the final freeze validation; implemented the same day in two passes (schema, enqueue, repositories and
Identity check; then the dispatcher), and verified. **Committed** on `main` as
`802838dd1842e1ffb444e61d53d0d368d483d02f` and **pushed** to `origin/main`; local `main` and `origin/main` are
synchronized. The migration `20261203104514_Notification_Dispatch` has been applied only to disposable Testcontainers
databases and has **not** been applied to the local Development database. **Not in S2 and
not authorized:** scheduling (Hangfire, a Worker job, S4), moving the invitation and reset flows (S5), re-drive (S6),
production items (S7), backoff with jitter, configurable limits, metrics and alerts (S3), any audit event (OB-60), any
API, contract, frontend, Worker, configuration or package change.

**Owner decisions (2026-12-03).**

| # | Decision |
|---|---|
| M-1 | S2 owns the permanent-failure transition `Invalid` → `DeadLettered`; the payload is kept until `expires_at` (D1). |
| M-2 | S2 owns expiry: no claim past `expires_at`; an expired claim closes as `Expired`; a per-cycle sweep expires and purges `Pending`, `DeadLettered`, and `Claimed` messages whose lease has run out. A live lease is never swept. |
| M-3 | Fencing by a new `claim_id uuid`, present exactly while `Claimed` (check constraint). Every change to a claimed message matches `status = 'Claimed' AND claim_id = @claim`; zero rows means the worker stops. |
| M-4 | The attempt is counted at the claim and given back by every outcome decided before the provider call. |
| A | Active-message invariant: the unique index covers `Pending` **and** `Claimed` (`ux_outbox_messages_active_per_recipient_kind`, replacing S1's Pending-only index); the enqueue cancels and purges both, clearing the lease and claim id. `DeadLettered` is outside the index and untouched by the enqueue. |
| B | At the approved maximum of 8 attempts (G1-4), S2 dead-letters: a provider failure on the 8th attempt directly; a crash during the 8th attempt after its lease runs out; any `Pending` at 8 or more as a safety net. No ninth provider call. |
| R-1 | Leases use the database clock only: `lease_until = clock_timestamp() + 5 min`, expiry of a lease is `lease_until < clock_timestamp()`. The time left before sending is measured on the Worker's monotonic clock (`TimeProvider.GetTimestamp`) from just before the claim statement. `expires_at`, `next_attempt_at`, `created_at` and `status_changed_at` keep the application `TimeProvider`. |
| Timing | Lease 5 min; provider timeout 60 s; at least 2 min of lease left before calling the provider; result write 30 s on its own token (never linked to shutdown); retry delay after a provider failure 1 min (superseded by S3's full-jitter backoff, §8.1.11); hold after `KeyUnavailable` or an unknown outcome 5 min; `KeyRingUnavailable` releases with `next_attempt_at` unchanged and ends the cycle; at most 10 messages per cycle, sequentially. |
| Boundary | The Notification module boundary test is widened deliberately to `IAccountTokenDispatchCheck` (Application) and `AccountTokenPurpose` (Domain). |

**Schema (migration `Notification_Dispatch`).** Adds `claim_id uuid NULL`; replaces `ck_outbox_messages_lease` with
`(status = 'Claimed') = (lease_until IS NOT NULL) AND (status = 'Claimed') = (claim_id IS NOT NULL)`; creates
`ux_outbox_messages_active_per_recipient_kind` (`WHERE status IN ('Pending', 'Claimed')`) **before** dropping the S1
Pending-only index; adds `ix_outbox_messages_lease` (`lease_until WHERE status = 'Claimed'`) and
`ix_outbox_messages_expiry` (`expires_at WHERE status IN ('Pending', 'Claimed', 'DeadLettered')`). S1 never claims, so
no existing row can violate the new rules (if one did, the whole migration would roll back). **Down** first releases
any `Claimed` message to `Pending` (payload and attempts kept; it cannot collide, because the stricter index is still
in place), then restores the Pending-only index before dropping the new one, drops the new indexes and the column, and
restores the S1 lease rule; no row is lost and re-applying Up always works. As for S1, a production rollback after
slice S5 needs its own reviewed plan.

**Code.**
- Domain: `OutboxMessage.ClaimId`; lifecycle comments.
- Application: `IOutboxMessageRepository.CancelActiveAsync` (renamed from `CancelPendingAsync`; Pending and Claimed);
  `IOutboxDispatchRepository` (sweep, attempt limit, claim, and the fenced `MarkSent`, `Close` (Cancelled or Expired),
  `DeadLetter`, `Release`); `OutboxClaim`, `ClaimedOutboxMessage` (redacted `ToString()`, reference equality);
  `Identity/AccountTokens/IAccountTokenDispatchCheck`; `Notification/Dispatch/DispatchDueMessagesHandler`,
  `OutboxDispatchSettings` (the approved values as code defaults, validated: provider timeout + result write ≤ minimum
  before sending ≤ lease), `OutboxDispatchCycleResult` (counts only) and `OutboxDispatchStop`.
- Infrastructure: `Notification/OutboxDispatchRepository` (explicit parameterised SQL, each method refuses to run
  outside `ITransactionRunner`); `Identity/AccountTokens/AccountTokenDispatchCheck`; the EF configuration, migration and
  model snapshot; DI registrations. Nothing schedules the handler: tests call it.

**Identity's dispatch check** (`IAccountTokenDispatchCheck.FindRecipientAsync`): read-only, no lock, no transaction,
nothing consumed. The token must exist with exactly this owner and purpose (SHA-256 via Identity's `OpaqueToken`),
unconsumed (so not superseded) and unexpired (application clock); the account must not be deleted and must still pass
`PasswordResetEligibility` (reset) or `InvitationEligibility.CheckPending` (invitation), the rules that issued the
token. It returns the current address, name and preferred language (G1-10), or `null` with no reason. Any other
purpose is `null`. The hash is cleared before returning.

**One cycle (`DispatchDueMessagesHandler.DispatchAsync`).**
1. `IEmailSender.CanDeliver` false: nothing happens (`DeliveryDisabled`).
2. The expiry sweep, then the attempt-limit statement (each its own short transaction, at most 100 rows, `FOR UPDATE
   SKIP LOCKED`, the whole condition repeated in the outer `UPDATE`).
3. Up to 10 times: record the monotonic time; claim one message in its own transaction (first a `Claimed` message whose
   lease ran out, keeping it `Claimed` under a new claim id; else the earliest due `Pending`; never past `expires_at`,
   never at 8 attempts; `SKIP LOCKED`); then process it as below. No transaction is open between the claim and the
   outcome write; nothing is cached between messages or cycles.

**Decision table** (every write fenced by the claim id; "given back" means `attempts − 1`).

| Event | Result | Attempt | Payload | Cycle |
|---|---|---|---|---|
| Payload `Expired`, or `expires_at` reached just before sending | `Expired` | given back | purged | continues |
| Payload `Invalid` | `DeadLettered` | given back | kept until expiry | continues |
| `KeyUnavailable` or any unknown outcome | `Pending`, due in 5 min | given back | kept | continues |
| `KeyRingUnavailable` | `Pending`, due time unchanged | given back | kept | ends |
| Token not current or account not eligible | `Cancelled` | given back | purged | continues |
| Any exception before the provider call (R-2), or shutdown before it | `Pending`, due time unchanged | given back | kept | ends |
| Less than 2 min of lease left | `Pending`, due time unchanged | given back | kept | ends |
| Provider accepted | `Sent` | kept | purged | continues |
| `EmailDeliveryUnavailableException` (nothing submitted, by contract) | `Pending`, due time unchanged | given back | kept | ends |
| Provider failure or 60 s timeout, below 8 attempts | `Pending`, due in 1 min | kept | kept | continues |
| Provider failure or timeout on the 8th attempt | `DeadLettered` | kept | kept until expiry | continues |
| Crash after the claim (no outcome written) | still `Claimed`; after the lease, taken over (or dead-lettered at 8) | kept | kept | — |
| Outcome write changed no row (fenced) | nothing | — | — | continues |
| Outcome write failed (database) | nothing; the lease recovers it | kept | kept | ends |
| Newer token's email enqueued (any time) | the older `Pending` or `Claimed` becomes `Cancelled` | unchanged | purged | — |
| Sweep: past `expires_at`, `Pending`, `DeadLettered` or `Claimed` with an expired lease | `Expired` | unchanged | purged | — |

**Provider call, timeout and cancellation.** The send runs outside any transaction with a cancellation source linked
to the cycle's token. The dispatcher waits with `Task.WaitAsync(60 s, TimeProvider)` and does **not** stop waiting on
shutdown, so a send the provider accepted is still recorded. On timeout it cancels the provider's token and treats the
send as failed (the provider may have accepted). A continuation on the send task, capturing only the cancellation
source, disposes that source on every terminal state and observes the exception without logging it; it never touches
the database, retries or logs. Every outcome write uses its own `CancellationTokenSource(30 s, TimeProvider)`, never
linked to the shutdown token; if it fails, lease recovery is the fallback. The email send path (`Infrastructure/Email`)
uses no `AppDbContext`, `DbContext`, `ITransactionRunner` or Npgsql type (architecture test), so an abandoned send cannot
share the dispatcher's context. The timing budget: 60 s provider + 30 s result write + 30 s margin = the 2-minute
minimum, so whenever the provider is called the result is written while the lease is still valid.

**Concurrency (PostgreSQL READ COMMITTED).** Lock order: the enqueue takes the user row, then outbox rows; the
dispatcher and the sweep take outbox rows only (no cycle). No lock is held during the provider call. Sweep and claim
select disjoint rows (`expires_at ≤ now` vs `> now`). An enqueue racing a release, a takeover or the sweep waits on the
row lock and re-checks: the newest token's message always survives, and a stale worker's every later write changes
nothing (`Cancelled` is final and every claim has a fresh id). There is no retrying execution strategy.

**Tests.**
- Unit `DispatchDueMessagesTests` (23): the decision table with fakes, including the per-cycle limit (sequential),
  kind-to-purpose mapping, the abandoned send (token cancelled at the timeout, source disposed and exception observed
  by the continuation, no later write), the result token not linked to shutdown, fenced and failed writes, the
  settings and their validation, and the redacted claimed message.
- Unit `NotificationModuleBoundaryTests` widened (sub-namespaces included; exactly `IAccountRowLock` and
  `IAccountTokenDispatchCheck` from Identity's Application layer and `AccountTokenPurpose` from its Domain);
  `NotificationOutboxTests` follow the rename.
- Integration `OutboxDispatcherTests` (21, own container): end to end for both kinds (token never consumed); the lease
  from the database clock with the application clock ten minutes ahead; delivery disabled; **provider accepts then the
  worker crashes** (the `Sent` statement fails): `Claimed` with one attempt and the payload, no takeover while the lease
  is live, then after the lease runs out (made to run out in the database) a second email and `Sent` with two
  attempts; **a stale worker after takeover**: all five of its fenced writes change nothing; fencing with a wrong claim
  id; eight provider failures dead-letter without a ninth send; a crash during the 8th attempt is dead-lettered after
  the lease without another send; the attempt-limit statement never touches a live lease; the sweep (Pending,
  DeadLettered, expired lease; never a live lease); never claimed past expiry; a superseded token and an ineligible
  account are cancelled; an unidentifiable key holds for exactly 5 minutes, keeps the payload byte for byte, and is
  still superseded by a newer enqueue; a tampered payload is dead-lettered and later swept; a provider that never
  answers (abandoned at the timeout, its late failure changes nothing); shutdown right after acceptance still records
  `Sent`; too little lease left; a database failure in Identity's check; no token, address or payload in any log.
- Integration `OutboxDispatcherConcurrencyTests` (8, own container; real parallel connections, barriers held with
  `TaskCompletionSource`, lock waits observed in `pg_stat_activity`, no sleeps): enqueue against release in both orders;
  the F-1 regression (both claims fail, the newest message is kept); takeover against enqueue; sweep against enqueue;
  sweep against a live completion (skipped without waiting); a locked row is skipped by the claim; two parallel
  claimers never claim the same message.
- Integration `AccountTokenDispatchCheckTests` (15 cases: 7 facts and two theories with 5 and 3 cases): current tokens of both kinds, read-only (the token stays usable),
  superseded, consumed, expired, another purpose or user, malformed, unsupported purpose, and every ineligible account
  state.
- Integration `NotificationSchemaTests` (extended): the claim id rule, the active index for every Pending/Claimed
  combination, dead letters never blocking, the index definitions, and the migration's rollback (rows kept, a `Claimed`
  row released) and re-apply. `NotificationOutboxTests`: the enqueue cancels a `Claimed` message (lease and claim id
  cleared) but not a `DeadLettered` one or another kind, and supersedes a held or exhausted `Pending` message.
  `NotificationInfrastructureBoundaryTests`: the new repository uses no Identity Infrastructure type; the email send
  path never uses the database.
- Not testable directly: an unknown `TokenPayloadResult` (its constructor is private, so no other outcome can exist
  today); the code handles it in the same branch as `KeyUnavailable`. The `KeyRingUnavailable` branch is covered by unit
  tests; the protector's own key-ring tests are in §8.1.9.

**Verification (2026-12-03):** separate runs, never added together: `dotnet build -warnaserror` (whole solution) 0 warnings, 0 errors; unit 903/903; full integration suite, final run after the migration-inventory tests in `MigrationSafetyTests` were updated for the S2 migration (with new checks for `claim_id` and the active index): **1275 passed, 0 failed, 0 skipped** (duration 6 m 47 s), from `backend/` with `TESTCONTAINERS_RYUK_DISABLED=true dotnet test tests/LearningPlatform.IntegrationTests --no-build -nologo`; the result is taken from the test run's summary line (the process exit code of `dotnet test` was not captured separately). Integration tests ran only on disposable Testcontainers (`TESTCONTAINERS_RYUK_DISABLED=true` for the test process only); the Development database, the project's Docker containers and volumes, secrets and `.next` were not touched.

**Implementation notes.** The sweep and attempt-limit batch size (100 rows per cycle) is an implementation constant,
not a business value. A cycle also ends after "too little lease left" and after a failed outcome write (both point to
a slow or failing environment). The S2 migration's `Down` releases `Claimed` messages so that nothing is stranded (an
improvement over the assessment's R-9 note, inside the approved scope). The design-time migration was generated
through a throwaway host outside the repository (same Npgsql and naming options, an unreachable connection string), so
no secret, certificate or database was used.

**Known limitations and residual risks.** Delivery stays at least once: a crash after the provider accepted, or a send
abandoned at the timeout that still reaches the provider, can deliver twice, up to the attempt limit (G1-11). A
failed give-back on the 8th attempt dead-letters a message after only 7 provider calls (conservative). A defect inside
`IAccountEmails` (for example a missing template) looks like a provider failure and dead-letters after 8 attempts. A
token consumed between Identity's check and the send produces an email with a dead link (safe). The raw token string
cannot be cleared from memory. Expiry and retry timing use the application clock, so host clock skew shifts them by
the skew (never lease safety).

**Requirements for later slices (recorded; each needs its own approval).**
- **S3:** exponential backoff with full jitter and the cap (G1-4), configurable limits and delays, metric hooks and
  alerts (OB-55), throttling (G1-15, OB-58), priority if assigned (G1-17). *Implemented 2026-12-03 as narrowed by the
  owner (§8.1.11): backoff, the two retry delays and in-process metrics. Alerts and monitoring stay with OB-55;
  throttling (G1-15, OB-58) and priority (G1-17) were not part of S3 and remain open.*
- **S4:** the recurring job; the host's shutdown timeout must be at least 2 minutes (the 60 s provider wait plus the
  30 s result write), otherwise a shutdown during a send is the crash case; a Worker readiness check that compares the
  application clock with PostgreSQL's and reports (without blocking) a skew above a bound the owner sets;
  `DisableAutomaticKeyGeneration` and the key-ring readiness probe (§8.1.9); database-backed gauges such as the
  backlog and the oldest due message (D-S3-4, §8.1.11). *S4a (§8.1.12) implemented the shutdown timeout (150 s),
  `DisableAutomaticKeyGeneration`, the key-ring readiness check, the clock-skew measurement (no threshold: still an
  owner decision) and the backlog gauges; the recurring job (S4b) and a transport for the readiness signals remain.*
- **S5:** the enqueue must run in the same transaction as `IAccountTokenStore.IssueAsync`, so cancelling the older
  message coincides with the older token being superseded; `EmailSent` semantics (G1-7).
- **S7:** the provider supports an idempotency key and the dispatcher passes the outbox message id; the production
  sender never uses `AppDbContext` or `ITransactionRunner` (the architecture test enforces it); it throws
  `EmailDeliveryUnavailableException` only when nothing was submitted; provider configuration and authentication
  failures are classified and pause dispatch without consuming attempts (D-S3-5, **mandatory before production**).

#### 8.1.11 Slice S3: backoff, configuration and metrics (implemented and verified 2026-12-03; committed as `0f8eba4` and pushed)

**Status and scope.** Authorized by the owner on 2026-12-03 ("Implement G1 S3 — Backoff, Configuration and Metrics")
after the read-only design brief and the owner's decisions and corrections; implemented and verified the same day;
**committed** on `main` as `0f8eba4b4b2026f2669591fdbfd18f3a176a03bc` and **pushed** to `origin/main`. No migration, no schema change, no package, no contract, API, frontend or Worker change. Every S2
guarantee is unchanged: claim fencing (`claim_id`), leases on the database clock, the monotonic send budget, the
provider timeout and result-write timeout, the attempt give-back, the 5-minute hold after `KeyUnavailable` or an
unknown outcome, Data Protection classification (§8.1.9), the expiry sweep and the Identity check. **Not in S3:**
database-backed gauges and scheduling (S4), the flows (S5), re-drive (S6), production provider items (S7), alerts and
monitoring (OB-55), throttling (G1-15, OB-58), priority (G1-17).

**Owner decisions (2026-12-03).**

| # | Decision |
|---|---|
| D-S3-1 | A cycle never claims a message it already claimed in that cycle (the ids are excluded in the claim query); the next cycle may. |
| D-S3-2 | A retry whose backoff would end at or after `expires_at` is **parked**: it stays `Pending` with `next_attempt_at = expires_at`, so it is never claimed again (a claim needs `expires_at > now`), and the existing sweep expires it and purges the payload. A parked message is not a re-drive candidate (S6 re-drives only `DeadLettered`). |
| D-S3-3 | Only `Notification:Dispatch:RetryBaseDelaySeconds` (default 60, allowed 60–3600) and `Notification:Dispatch:RetryMaxDelaySeconds` (default 3600, allowed base–3600) are configurable, within G1-4 (1 minute to 1 hour). |
| D-S3-3a | The attempt limit stays **fixed at 8** (`OutboxDispatchSettings.MaxAttempts`); it is not configurable. |
| D-S3-4 | Metrics are in-process counters and histograms only. Database-backed gauges (backlog, oldest due message) go to S4; exporters, alerts and thresholds to OB-55. |
| D-S3-5 | Classifying provider configuration and authentication failures, and pausing without consuming attempts, belong to S7 with D6 and are **mandatory before production**. Until then such a failure counts as an ordinary provider failure. |

**Backoff (full jitter).** After a provider failure or timeout on attempt *n* (1–7; the 8th dead-letters as in S2):
ceiling = min(max, base × 2^(n−1)), computed in ticks with an overflow guard (the exponent is capped at 62 and the
shift is replaced by the maximum when it would exceed it); delay = ⌊u × ceiling⌋ with u from `IOutboxRetryJitter`,
clamped into [0, 1) (NaN counts as 0), so the delay is always in [0, ceiling). `next_attempt_at` = application
now + delay, or `expires_at` when that is not earlier (parking, D-S3-2). With the defaults the ceilings are 1, 2, 4,
8, 16, 32 and 60 minutes. The production jitter is `Random.Shared` (not security-sensitive: it only spreads load). The
pure function is `OutboxRetryBackoff` (Application); the handler is the only caller.

**Configuration.** `NotificationDispatchOptions` (Infrastructure) binds `Notification:Dispatch` with
`ErrorOnUnknownConfiguration`, validates both limits and is registered with `ValidateOnStart`, so an unknown key, a
value that is not a whole number, or a value outside the limits stops the API and the Worker at startup (both call
`AddInfrastructure`). A missing section gives the defaults, so no `appsettings*.json` change was needed. The
resulting `OutboxDispatchSettings` (a singleton, validated again by its own `Validate()`) is `Default` with the two
delays replaced. No secret belongs in the section.

**Metrics.** Meter `LearningPlatform.Notification.Outbox` through `IMeterFactory` (`AddMetrics()`; the assemblies were
already referenced transitively, no package added), no exporter. Instruments: `learning_platform.outbox.dispatch.cycles`
(tag `stop`), `.sweep.expired`, `.attempt_limit.dead_lettered`, `.messages.claimed` (`kind`, `claim` = due/takeover),
`.payload.unprotect_failures` (`failure`), `.provider.attempts` and `.provider.duration` in seconds (`kind`,
`result` = accepted/failed/timed_out/not_submitted), `.retry.delay` in seconds (`kind`) and `.messages.outcomes`
(`kind`, `outcome`: sent, retry_scheduled, retry_parked, held, released, cancelled, expired, dead_lettered_invalid,
dead_lettered_attempts, fenced, write_failed). Every tag value is a fixed string mapped from an enum: no id, address,
token, payload, exception text or other high-cardinality value. **Isolation:** the handler calls the metrics only
through one helper that swallows every exception, never inside a transaction callback and never between the lease
check and the provider call; a throwing metrics implementation cannot change any dispatch outcome. `ProviderCalled` is
recorded only after the provider outcome's write (sent, retry, parked, released or dead-lettered) has completed, so no
metric callback runs between the provider's answer and that write (pre-commit review F1). The isolation covers
exceptions only, **not latency**: the calls are synchronous (a `MeterListener` callback runs on the recording thread)
and have no timeout, so a slow or blocking listener delays the dispatch cycle, including its reaction to cancellation
and shutdown. If such a delay elsewhere (for example after a claim) lets a lease run out before a later write, the
claim-id fencing rejects that stale write and lease recovery takes over; the effect is the documented at-least-once
case (a possible extra attempt or duplicate), never a lost or double-owned message.

**Tests.**
- Unit: `OutboxRetryBackoffTests` (ceilings, the cap, overflow at huge attempt numbers and large bases, clamping of
  out-of-range and NaN jitter, seeded distribution, invalid arguments); `DispatchDueMessagesTests` (delay = jitter ×
  ceiling, parking at the expiry, per-cycle exclusion, the G1-4 settings limits, fixed metric values, and a throwing
  metrics implementation across 17 dispatch scenarios with identical outcomes, and a blocking `ProviderCalled`
  callback that finds the outcome write already done for a sent message, a retry and a dead letter).
- Integration (disposable Testcontainers): the eight-failure test now checks every exact `next_attempt_at` of the
  backoff (fixed jitter 0.5) and that the message is not due one second earlier, then the dead letter without a ninth
  send; a retry parked at the expiry, never claimed, then expired and purged by the sweep; a message due again at once
  is claimed once per cycle. `OutboxDispatchConfigurationTests`: defaults for a missing section, accepted boundary
  values, rejected values (59, 0, −1, 3601, a maximum below the base, `abc`, `60.5`, `1h`) and unknown keys
  (`MaxAttempts`, `Foo`) through the startup validator, a failing API host start, and a `MeterListener` check that
  every tag key and value is from the fixed sets.

**Rollback.** Revert the S3 commit; no schema or data change to undo. Messages already scheduled with a jittered
`next_attempt_at` stay valid under S2's fixed delay; a parked message is expired by the S2 sweep.

**Residual risks.** Provider configuration or authentication failures still consume attempts and can dead-letter
messages until S7 (D-S3-5, mandatory before production). Retry timing uses the application clock (as in S2). Without
S4 nothing runs the dispatcher, and without OB-55 nothing exports or alerts on the metrics. Metric calls are not
latency-isolated: a blocking listener (none is registered today; listeners and exporters arrive with OB-55) delays the
cycle and its shutdown handling, and a delay that outlasts a lease ends in fencing and lease recovery as above.

#### 8.1.12 Slice S4a: Worker host hardening (implemented and verified 2026-12-03; committed as `abc4c97`, fast-forward merged into `main` at `ddaabe3`, `main` pushed 2026-12-04 (GitHub `main` verified at `364c744`); S4 not complete)

**Status and scope.** Authorized by the owner on 2026-12-03 ("G1 S4a — Worker Host Hardening Implementation
Authorization") on branch `feature/g1-s4-worker-host` (from `f28d488`); implemented and verified the same day;
committed as `abc4c97` and fast-forward merged into `main` at `ddaabe3`; `main` pushed on 2026-12-04 (GitHub `main` verified at `364c744`). During implementation the owner approved one addition: a `Microsoft.Extensions.Hosting` package reference
in Infrastructure (already pinned centrally at 10.0.14 for the Worker; `Directory.Packages.props` unchanged), so the
whole Worker composition, including `HostOptions`, can live in one Infrastructure extension that tests build for real.
No migration, schema change, new package version, API change, frontend change or configuration key. **S4 is not
complete:** scheduling (S4b) and an external health-reporting transport are still open (below).

**Implemented and tested.**
- **One Worker composition** (`Infrastructure/Hosting/WorkerHost.AddLearningPlatformWorker(IHostApplicationBuilder)`):
  `Program.cs` calls it and adds only Serilog and the three system-actor registrations. The integration tests build
  the real host with it (`Host.CreateApplicationBuilder` with the Worker project's own `appsettings*.json` as content
  root), substituting equivalent system actors and their own logging; IntegrationTests still reference only API,
  Infrastructure and Contracts.
- **Provider validation in every environment:** `ValidateOnBuild` and `ValidateScopes` (the default builder validates
  only in Development). A singleton capturing a scoped service stops the build in Development and Production.
- **Shutdown timeout exactly 150 s** (`WorkerHost.ShutdownTimeout`), registered after the host defaults, so a
  configured `shutdownTimeoutSeconds` cannot shorten it. It exceeds the dispatcher's 60 s provider wait plus 30 s result
  write (§8.1.10).
- **Data Protection without key generation in the Worker (G1-9):** `DisableAutomaticKeyGeneration()` on top of the
  shared registration (same application name `LearningPlatform`, certificates, key store and purposes). The API's
  registration is unchanged and still generates keys (tested on the real API host). With an empty key ring the Worker
  creates no key: `Protect` fails and the key-ring readiness check is Unhealthy; once an API-like host (the API's own
  Data Protection registration) has created a key, the **same** Worker host passes without a restart (no failure is
  cached), and the Worker still adds no key. **An expired-only key ring also fails closed** (tested 2026-12-03 with one
  key whose activation and expiry are both in the past): on .NET 10, with automatic generation disabled, Data Protection
  has no valid default key and uses no expired key as a fallback for protecting, so `Protect` fails, the key-ring check
  is Unhealthy with its fixed description, and the Worker creates no replacement key. Only revoked keys, or keys whose
  certificate is not configured, fail by the same rule (no valid default key) but are not separately tested in S4a.
- **Readiness checks** (tag `ready`; `WorkerReadinessChecks`): `postgres` (`SELECT clock_timestamp()` on the raw
  connection), `redis` (the existing `RedisHealthCheck`, unchanged for the API, wrapped so its exception is dropped) and
  `data_protection_key_ring` (protect and unprotect a fixed non-secret value under the approved probe purpose
  `LearningPlatform.Notification.AccountTokenPayload.KeyRingProbe.v1`, §8.1.9). Every result has a fixed description
  and **no exception**, so neither a report nor the health-check log carries a connection string, server message or
  other exception detail. They fail closed. Nothing runs them yet: no transport exposes them (owner decision).
- **Clock skew (measurement only):** two measurements of the same quantity (application clock minus PostgreSQL's
  `clock_timestamp()`), with different precision. No threshold, no readiness effect, no configuration key; with the
  application clock one hour ahead, readiness stays Healthy and reports about 3600 s.
  - The PostgreSQL readiness check reports `clock_skew_seconds` as data. Its application timestamps are taken around
    the one query (after the connection is open), so its uncertainty is about half of that query's round trip.
  - The gauge `learning_platform.outbox.database_clock_skew` takes its first application timestamp before the backlog
    transaction begins and its second after it commits, so its uncertainty is about half of the begin, query and commit
    round trips together (plus any execution-strategy retry): coarser than the readiness check's.
  - `learning_platform.outbox.oldest_due.age` is the application clock (before the read) minus the stored
    `next_attempt_at`, so it inherits the clock-skew error between the application and the clock that set that time.
- **Database-backed gauges (D-S3-4):** once per cycle, after the sweep and the attempt limit and before any claim, one
  read-only aggregate statement (`IOutboxDispatchRepository.ReadBacklogAsync`, in its own transaction) returns the
  unexpired Pending counts (due / scheduled, parked retries included), the oldest due time and `clock_timestamp()`. The
  dispatcher publishes them through `IOutboxDispatchMetrics.BacklogObserved`; the meter keeps one immutable snapshot and
  its observable gauges `learning_platform.outbox.backlog` (tag `state` = `due` | `scheduled`),
  `learning_platform.outbox.oldest_due.age` (s, never negative) and `learning_platform.outbox.database_clock_skew` (s)
  read only that snapshot: reading a gauge never queries the database (five reads, zero commands). Before the first read
  and after a failed read they report nothing; a failed read is counted (`learning_platform.outbox.backlog.read_failures`)
  and never changes the cycle (exception isolation as in §8.1.11; not latency isolation). A cancellation during the
  read (shutdown) is not a failure: it is not counted, the last snapshot is kept, and the cycle stops as `Cancelled`
  before any claim, as before. Not read when delivery is disabled.
- **The snapshot can be stale (observability only).** It is replaced only by a successful backlog read and cleared only
  by a failed one. If a cycle fails before the read (for example in the expiry sweep or the attempt limit), returns
  early, or cycles stop running altogether (no scheduler yet, a stalled or stopped Worker), the gauges keep reporting the
  last snapshot, which can make a stalled backlog look current. The snapshot is never read by the dispatcher and never
  controls claims, leases, fencing, retries, the expiry sweep or the payload purge. A snapshot-age signal is not added
  in S4a; it may be considered with S4b or OB-55.
- **One DI scope per cycle:** `OutboxDispatchCycleRunner.RunOnceAsync` (Worker only) creates and disposes a scope per
  cycle; two cycles use two `AppDbContext` instances and the first is disposed. Nothing schedules it yet.
- **Startup validation of the S3 settings** in the real Worker host: an invalid `Notification:Dispatch` value or an
  unknown key stops `StartAsync` in Development and Production.
- The stale "jobs from step F3" comment in `Program.cs` is removed.

**Availability dependency (documented, accepted by design).** Only the API creates keys. Until the API has created a
usable current key (a fresh deployment, or the API down past the default key's expiry), the Worker cannot protect the
key-ring probe and its readiness is Unhealthy (both cases tested). With an empty ring, dispatch stops at the first
claimed message as `KeyRingUnavailable` (released unchanged, attempt given back, payload kept, §8.1.10). With only
expired keys, payloads protected under them are expected to still open (Data Protection decrypts with expired keys),
so dispatch may continue while readiness reports Unhealthy; that dispatch path is not tested in S4a. No key, payload or attempt is lost; the expiry sweep
keeps running (it needs no key). The dispatcher is not additionally gated on the readiness probe: gating would also
stop the expiry sweep and its payload purge, while the per-message handling already stops dispatch safely.

**Tests.**
- Unit `DispatchDueMessagesTests` (+7): the backlog is read once per cycle after the batches and before any claim,
  inside a transaction; the published values (counts, oldest-due age, skew); the age is never negative; a failed read is
  counted and changes nothing else; no read when delivery is disabled. The existing isolation theory now also covers a
  throwing `BacklogObserved`. Review correction L2 (+1): a cancellation during the backlog read is not counted, records
  no backlog metric, and stops the cycle as `Cancelled` before any claim or send.
- Integration `WorkerHostCompositionTests` (no database): fixed settings in Development and Production (150 s, key
  generation off, the S3 defaults, the runner, exactly the three `ready` checks); a configured shutdown timeout cannot
  shorten it; provider validation in both environments; invalid S3 settings stop startup in both environments;
  unreachable dependencies give Unhealthy with fixed descriptions, no exception, no data, and no exception or connection
  detail in the health-check log.
- Integration `WorkerHostContainerTests` (own PostgreSQL and Redis containers): the API host still generates keys;
  the empty key ring scenario above; review correction L1 (+1): an expired-only key ring fails readiness and the
  Worker creates no replacement key; readiness Healthy with the skew reported and no threshold; a cycle through the
  runner publishes `due = 2`, `scheduled = 1` (an expired Pending message swept, a Sent one ignored), the oldest-due age
  and the skew, gauge reads issue no command, each cycle has its own scope; no address, id, connection string or
  certificate password in any log of the host.

**Verification (2026-12-03; separate runs, never added together).** `dotnet build -warnaserror` 0 warnings, 0 errors;
unit 977/977; the 17 Worker host integration tests 17/17; full integration suite **1315 passed, 0 failed, 0 skipped**
(8 m 1 s, `dotnet test` exit code 0), on disposable Testcontainers only. **After the review corrections L1–L4 (2026-12-03):** `dotnet build -warnaserror` 0 warnings, 0 errors, exit 0; unit suite **978 passed, 0 failed, 0 skipped**, exit 0 (Notification unit tests 118/118); the Worker host integration tests **18 passed, 0 failed** (the 17 earlier plus the expired-only key-ring test), exit 0; focused integration tests (`--filter` Notification, WorkerComposition, DataProtection) **159 passed, 0 failed**, exit 0. The full integration suite was **not** rerun after the corrections; its 1315/1315 result predates them.

**Still open (owner decisions).** The clock-skew threshold (and whether it should ever affect readiness); the external
health-reporting transport (no HTTP listener or heartbeat file was added, so **G1-16's liveness and readiness signals
are not yet exposed**).

**Formerly blocked, now addressed by S4b-1 (§8.1.13).** S4b scheduling needed the Hangfire packages (G1-18) and the
Hangfire schema install (G1-14). Both were decided on 2026-12-04. Overlap between cycles stays safe through the
outbox's database claims and leases (tested with two Worker hosts in §8.1.13).

**Deployment Readiness requirements.** The Worker database identity and grants (G1-6), including read-only access to
`platform.data_protection_keys`; a container stop grace period of at least 150 s matching `ShutdownTimeout`; the
transport for the readiness signals.

**Residual risks.** Framework logs outside the readiness checks (Data Protection's key-ring loading, EF Core inside
Data Protection's key store) may still log exceptions, for example a server address or database name when PostgreSQL
is unreachable; the tests show no connection string, password, address, id or token in any captured log. The skew
measurements are approximate (readiness: about half one query's round trip; gauge: about half the begin, query and
commit round trips together). The gauge snapshot can be stale (above). Metric calls remain synchronous (§8.1.11).

#### 8.1.13 Slice S4b-1: Hangfire scheduling (implemented and verified 2026-12-04 in the worktree on `feature/g1-s4b-hangfire-integration`; committed as `1d5c341`, feature branch pushed, fast-forward merged into `main`; `main` pushed, local `main` and `origin/main` now both at `65fe8dc` (after the N1 merge, PR #3) and in sync)

**Authorization.** "Explicit Owner Authorization — G1 S4b-1 Implementation" (2026-12-04), with owner decisions
D-1 … D-12. The work is in a separate worktree created from `main` at `b248987`. Commit, push and merge each need
separate approval. Not authorized and not done: any Development-database write, installer run or grant (D-11), any
real deployment, Docker Compose changes, secrets, OB-3, OB-17, S5–S7, a dashboard, an API Hangfire client, other jobs.

**Decisions (owner, 2026-12-04).**

| Topic | Decision |
|---|---|
| Packaging | Option A: Hangfire.Core 1.8.25, Hangfire.NetCore 1.8.25 and Hangfire.PostgreSql 1.20.13 are normal references of Infrastructure; Newtonsoft.Json 13.0.4 lifts Hangfire.Core's floor (GHSA-5crp-9r3c-p9vr). The API therefore ships the assemblies but uses none of them. Option C rejected. No Hangfire.AspNetCore. |
| Licences | LGPLv3 accepted conditionally for hosted SaaS (D-12): root `THIRD-PARTY-NOTICES.md`, `dependency-licences.md`; any binary distribution needs a separate review. |
| Schema (G1-14) | Upstream embedded scripts v3…v23, verbatim except BOM/CRLF normalization, with provenance and hashes (D-1), in `database/scripts/hangfire/install-hangfire-schema-v23.sql`, run with psql as `lp_migrator` (D-2). The Worker runs with `PrepareSchemaIfNecessary = false`. |
| Identities | `lp_schema_owner` (NOLOGIN, owns `hangfire`), `lp_migrator` (`SET` membership only, `INHERIT FALSE`), `lp_api` (no access to `hangfire`), `lp_worker` (`USAGE` plus table DML, `SELECT` only on the version table `schema`, and sequence `USAGE`; no DDL). Reviewed script `database/scripts/roles/provision-g1-s4b-roles.sql` (superuser only; refuses any state outside the role model), run only in Testcontainers (D-3). Outbox grants for tests are in a file labelled NON-FINAL; the final G1-6 grants stay with Deployment Readiness (D-4). Since G1-6a (§8.1.14) the tests use the PROPOSED least-privilege script instead; the NON-FINAL file is superseded. |
| Server | `WorkerCount = 1` (D-5); `ShutdownTimeout = 120 s`, inside the existing 150 s host limit. Replica count is a deployment decision. |
| Job | Recurring `notification-outbox-dispatch`, `Cron.Minutely()`, UTC, queue `default`, no arguments beyond the cancellation token. `[AutomaticRetry(Attempts = 0)]`: the outbox decides retries (G1-3). No `DisableConcurrentExecution`: overlap is safe through the outbox's claims. **OB-61 (2026-12-10):** a second recurring job, `content-asset-object-cleanup`, `Cron.Hourly()`, UTC, `Attempts = 0`, safe under overlap through its own database claims (§8.1.16). |
| Failures | Hangfire job state stores only a fixed, sanitized exception (`OutboxDispatchCycleFailedException`, or `WorkerJobFailedException` for anything else that fails a job); logs carry exception types only, Hangfire's own logs included (D-6; remediation L5 below). Failed jobs are never purged automatically (D-7); alerting is OB-55. |
| Startup | Two gates: the startup gate refuses to start unless the schema is exactly version 23 with 12 tables, 58 columns and 29 indexes; the readiness check `hangfire_schema` reports the same. A refusal or an unreachable database exits with code 1 (D-8). Hosted services start one after the other in registration order, pinned in `WorkerHost` (remediation I2). |
| Leases | Default 30-minute invisibility timeout, with abandoned-job recovery proved by test (D-9). |
| Metric | `learning_platform.outbox.dispatch.last_success.age` (s): no tags, updated only after a successful cycle, read without any database query (D-10). |

**Code.** `Infrastructure/Hosting/WorkerHangfire.cs` (composition, startup gate, recurring registration, job, job
activator with one DI scope per job), `HangfireSchema.cs` (catalog fingerprint), `WorkerReadinessChecks.cs` (fourth
check), `WorkerHost.cs` (calls `AddWorkerHangfire`), `Notification/OutboxDispatchMetrics.cs` (gauge),
`Worker/Program.cs` (exit code 1 on refusal; `preserveStaticLogger: true`, see the findings). No migration, no API
endpoint, no contract or frontend change.

**Installer behaviour.** Session advisory lock `pg_try_advisory_lock(1819306086, 23)` (two-int4 key space; the
application's only advisory lock uses the single-bigint space), identity and ownership checks, pre-check (empty →
install; exact version 23 → verified no-op; anything else → refuse), one transaction for v3…v23 plus the post-check.
Details and recovery: `database/scripts/hangfire/README.md`.

**Stop conditions (all checked; none failed).**

| # | Condition | Outcome |
|---|---|---|
| 1 | Transaction boundaries, non-transactional statements, psql commands in the embedded SQL | None found; enforced by the provenance test |
| 2 | Shutdown API | `ShutdownTimeout`, `StopTimeout` and `LastChanceTimeout` are separate options in 1.8.25; `ShutdownTimeout = 120 s` is set. Measured: a cooperative job finishes and the host stops in 5–30 s; a job that ignores cancellation sees its token cancelled within 5 s and the host stops within 115–150 s, with the job left `Processing` for lease recovery |
| 3 | Failed-job retention under `lp_worker` | Failed jobs have no expiry (`expireat` null); the expiration manager deleted an expired Succeeded job and kept the Failed one |
| 4 | Every storage permission | Enqueue, server heartbeat and timeout cleanup, fetch/requeue/remove, distributed-lock contention, hash/set/list/counter, monitoring API, expiry and counter aggregation all ran as `lp_worker` with only the reviewed grants; no extra privilege |
| 5 | Advisory-lock key collision | No collision with the application's single-key locks (tested) |
| 6 | Installer failure and recovery | Injected failure in v23 rolled back to an empty schema; a retry succeeded; 6 concurrent installers produced one install |
| 7–9 | No weakening, no raw sensitive details, no untested claims | Observed; see the residual items below |

**Verification (2026-12-04, disposable Testcontainers only).**

- `dotnet build -warnaserror`: 0 warnings, 0 errors.
- Unit suite: 978/978.
- Installer tests: 21/21 in a focused run.
- Worker Hangfire tests: the focused runs during implementation **had failures that were then fixed**: 13/16, then
  2/3 of the re-run failures, then 1/1. All 16 passed **together** only in the final full integration-suite run.
- Boundary and S4a Worker host tests: 22/22.
- Full integration suite: **1357 passed, 0 failed, 0 skipped** (11 m 27 s, `dotnet test` exit 0, Ryuk enabled).
- `dotnet publish -c Release -warnaserror` of the API and the Worker: exit 0; both contain the five assemblies.
- `dotnet list package --vulnerable --include-transitive`: no vulnerable package in the 8 projects.

The verification after the review remediation is below.

**Findings.**

- **Pre-existing, fixed in scope:** the Worker's fatal startup log was lost. `host.Run()` disposed the Serilog logger
  that had replaced the static logger, so `Log.Fatal` wrote nothing. `AddSerilog(..., preserveStaticLogger: true)`
  fixes it; the real Worker executable is tested to print the refusal and exit 1.
- **Pre-existing, not changed:** EF Core logs its own command exceptions (§8.1.12 residual risks).
- Hangfire keeps process-wide static state (`JobStorage.Current`, `LogProvider`, `JobActivator.Current`); the Hangfire
  integration tests run in one non-parallel collection.
- The abandoned-job test simulates a crash at the storage level (an old `fetchedat`), not a killed process.
- NuGet audit warnings NU1901–NU1904 are non-fatal by the existing build configuration.

**Pre-commit review remediation (2026-12-04).** An independent read-only review returned PASS WITH FINDINGS (no
Critical or High). The owner authorized a remediation pass on the same branch, before the commit; it is included in commit `1d5c341`.

| Finding | Status | What changed |
|---|---|---|
| M1 API database isolation overstated | Resolved (documentation) | Code and DI isolation are implemented and tested. **Database isolation is not established:** it requires the deployed API to connect as `lp_api` (no `USAGE` on `hangfire`, tested) or a similar identity. Today the API and the Worker connect as `lp_app`, which the Compose PostgreSQL image makes a superuser. This is a Deployment Readiness / G1-6 prerequisite. No connection string or secret was changed. |
| M2 Deployment order not executable | Resolved (documentation) | The installer README and `infrastructure/README.md` mark step 4 (API and Worker under the role model) as **blocked** until the G1-6 application-schema grants and the ownership and migration responsibilities are defined and reviewed. No application-schema privilege was invented. |
| M3 Licence condition open | Resolved (documentation) | `dependency-licences.md`: completing the full dependency licence inventory is an **open condition** of the G1-18 acceptance and a **production deployment gate**; the current record is labelled partial (five packages). |
| L1 Test evidence wording | Resolved | See "Verification" below. |
| L2 Installer header | Resolved | The header lists all three normalizations (BOM removed, CRLF to LF, final LF). New installer SHA-256 `93b47ea41e752e36e349397342d8f7cbc343b0f2cd9bf2b979af994f48014a52` (test constant and README updated). The provenance test still finds every upstream script verbatim (after the normalizations), in order. |
| L3 Worker could write the version table | Resolved | The installer revokes `INSERT, UPDATE, DELETE` on `hangfire."schema"` from `lp_worker` inside its transaction, and the role script's re-run grants `SELECT` only there. Proven under `lp_worker`: the full Worker cycle, every storage operation (expiry and aggregation included) and the startup gate and readiness work, the version row is unchanged, and `UPDATE`, `DELETE` and `INSERT` on it fail with 42501. Hangfire did not need more. |
| L4 Role script re-run gaps | Resolved | The role script now requires a superuser and refuses, changing nothing, any state outside the role model: privileged attributes, any membership involving an `lp_*` role except "`lp_migrator` in `lp_schema_owner`, ADMIN FALSE, INHERIT FALSE, SET TRUE, once" (predefined roles, ADMIN or INHERIT options, other members and duplicate grants included), another owner of the schema or its relations, any other privilege on the schema or its relations (PUBLIC included), and any other default privilege of an `lp_*` role or in the schema. It then applies the model and verifies it again. It revokes nothing automatically. The two per-schema `REVOKE … FROM PUBLIC` default-privilege statements were **removed**: per-schema default privileges can only add to the global defaults, and tables and sequences have no PUBLIC default, so they were no-ops. The installer applies the same privilege model in its pre-check and post-check. |
| L5 Logging boundary | Resolved for Hangfire; **residual gaps reported** | (1) Hangfire logs through `SanitizingHangfireLogProvider`: messages and levels unchanged, the exception replaced by a summary (types, inner types, SQLSTATE, Npgsql's transient flag). (2) Every job runs through `SanitizingJobPerformer`, so a Failed state or a retry reason never holds a raw exception, whatever failed the job (body, activation and DI, filters). A state-election filter was tried first and **rejected**: Hangfire also stores the replaced ("traversed") Failed state, with the raw exception. Hangfire.NetCore uses a DI performer only when the job factory and state changer are registered too, so all three are registered with Hangfire's own defaults. (3) The storage's description is fixed (`WorkerPostgreSqlStorage`): the package's description names the host and the database, and Hangfire logs it at server start. (4) The Worker does not emit EF Core's error events (`ConnectionError`, `CommandError`, `TransactionError`, `SaveChangesFailed`, `QueryIterationFailed`), which carry the raw exception and name the database and server. The failing caller logs the summary instead. The API is unchanged. |
| L6 Stale Worker executable | Resolved | A build-only project reference (`ReferenceOutputAssembly="false"`, no assembly reference, nothing copied) builds the Worker with the integration tests. The executable test also checks that the Infrastructure and Application assemblies next to the Worker have the same module version ids as the ones the tests run, and that no Worker source is newer than the Worker assembly. A test shows that the check rejects a newer source. |
| L7 TEMPORARY prerequisite | Resolved (documentation) | Installer README "Prerequisites". No grant added. |
| I1 Storage trust boundary | Resolved (documentation) | Installer README "Security boundary: Hangfire storage executes code". |
| I2 Start order | Resolved | `HostOptions.ServicesStartConcurrently` and `ServicesStopConcurrently` are pinned to `false` in `WorkerHost`, overriding configuration (tested). A regression test holds a lock on the version table so the gate blocks, then shows that no Hangfire server row, no recurring job and no Hangfire log appear until the gate completes, and that the gate's "verified" entry precedes the first Hangfire log entry. |
| I4 Exit behaviour | Documented | See "Worker bootstrap logging and exit codes" below. Unchanged. |

**Found during the remediation (new).**

- **N1. The Worker's localization refresh writes `platform.settings`.** `LocalizationSettingsStore.RefreshAsync` seeds
  the default-language setting, an INSERT. Under `lp_worker` with the NON-FINAL test grants (`SELECT` only), it fails
  with 42501 and the Worker keeps its configured default language. The final G1-6 grants must decide: either the Worker
  does not seed (a code change) or it gets that INSERT. Not changed here: no grant was invented. **Fixed later by a code
  change on `feature/g1-n1-worker-localization-readonly` (2026-12-04; committed as `1126686`; merged into `main` via PR #3, merge commit `65fe8dc`; not deployed): see "N1 fix"
  below.**
- **N2. Residual raw-exception logging outside Hangfire, pre-existing.**
  - `LocalizationSettingsStore` logs its exception at Warning with the full exception. During an outage that includes
    the Npgsql message, which names the server address and port. *(Sanitized for the Worker by the N1 fix, merged
    into `main` via PR #3 (merge commit `65fe8dc`); not deployed.)*
  - Data Protection's key-ring loading logs its own exceptions (§8.1.12).
  - `Program.cs` logs an unexpected startup exception in full (below).

  The outage test keeps the localization refresh outside the outage window and says why (since the N1 fix it no
  longer does, see "N1 fix"). A Worker-wide boundary (for
  example sanitizing exceptions in the Serilog pipeline) is a logging-architecture change. It needs its own decision
  and was not made here.
- **N3. A pre-existing flaky test, fixed.** `OverlappingCycles_InTwoWorkerHosts` could fail when a minutely recurring
  occurrence fired at a minute boundary and claimed the first message. The test now starts well inside a minute,
  removes the recurring job once both servers run, enqueues its two cycles explicitly and asserts that only those two
  jobs exist. What it proves is unchanged.

**Worker bootstrap logging and exit codes (I4).**

- **Logging.** `Program.cs` first creates a console-only bootstrap logger as Serilog's static `Log.Logger`. The host's
  Serilog logger (from configuration) handles everything while the host runs. With `preserveStaticLogger: true` the
  static bootstrap logger is kept, so the final fatal entry is written even after a failed start has disposed the
  host's logger. That entry reaches only the bootstrap console logger, never the configured sinks.
- **Normal stop:** exit code 0.
- **Refused start** (`WorkerStartupRefusedException`: schema missing or mismatched, PostgreSQL unreachable, recurring
  job not registrable): one fatal line with the fixed message; exit code 1.
- **Any other exception** (except `HostAbortedException`, used by EF Core tooling): logged with the full exception, as
  before S4b-1 (a pre-existing raw-exception path, N2); exit code 1. Before S4b-1 it was re-thrown, giving the
  runtime's unhandled-exception exit code.
- **Background service crash at runtime:** with .NET's default `BackgroundServiceExceptionBehavior.StopHost`, the host
  stops and `Run` returns, so the exit code is 0. This is pre-existing and not changed.

**Verification after the remediation (2026-12-04, disposable Testcontainers only; separate runs).**

- `dotnet build -warnaserror`: 0 warnings, 0 errors. Unit tests: 978/978.
- Installer and role provisioning tests: 50/50.
- Worker Hangfire, Worker host and boundary tests: 23/24 in the first run. The failure was in the outage test's own
  assertion: it expected every sanitized Hangfire entry to name `NpgsqlException`, but Hangfire.PostgreSql's lock
  manager also reported the outage as `PostgreSqlDistributedLockException`, with types only. The assertion now
  requires every such entry to end in a type-only summary. After the change the outage test passed 3 of 3 runs.
- Full integration suite: **1392 passed, 0 failed, 0 skipped** (13 m 48 s, exit 0). It includes every test above.
- API and Worker Release publish (`-warnaserror`): exit 0.
- `dotnet list package --vulnerable --include-transitive`: no vulnerable package in any of the 8 projects.
- Installer SHA-256 recomputed: `93b47ea41e752e36e349397342d8f7cbc343b0f2cd9bf2b979af994f48014a52`, equal to the test
  constant and the README; the provenance test passed in both runs above. `git diff --check`: clean.

**N1 fix (2026-12-04; implemented and verified on `feature/g1-n1-worker-localization-readonly`, created from `main` at
`b89cb65`; committed as `1126686`; merged into `main` via PR #3 (merge commit `65fe8dc`); not deployed).**

- **Change.** `LocalizationConfiguration` has two options, both `true` by default: `SeedsDefaultLanguage` and
  `LogsExceptionDetails`. The Worker's own composition (`AddLearningPlatformWorker`, through
  `UseReadOnlyLocalizationRefresh`) turns both off; no environment or host detection is involved.
- **Worker:** the refresh only reads. Its localization-specific permissions are `USAGE` on schema `platform`, `SELECT`
  on `platform.settings` and `SELECT` on `platform.languages`: no INSERT, UPDATE or DELETE. These are not the complete
  Worker grant set; the final G1-6 grants remain part of M2. A failed refresh keeps the previous settings and logs only the
  exception summary (`WorkerExceptionSummary`: types, SQLSTATE, Npgsql's transient flag), with no exception attached.
  Until the API has seeded the setting, the Worker uses its configured default and logs a warning.
- **API:** unchanged. It still seeds the default-language setting and logs failures with the full exception.
- **Grants.** N1's grant question is resolved by the code: the Worker needs no write on `platform`. The final G1-6
  grants remain part of M2 / Deployment Readiness.
- **Tests** (disposable Testcontainers, Worker as `lp_worker` under the NON-FINAL test grants):
  - with only those localization permissions, the Worker reads the stored default, with the row unchanged;
  - with the setting missing, the Worker uses its configured default and does not create the row;
  - a refused read (42501) and an unreachable database each log only the summary;
  - the composition keeps the configured language and interval;
  - the API still seeds a missing setting.

  The outage test now refreshes every 2 s and waits for the localization failure during the outage. With the Worker's
  composition call disabled, the five behaviour tests fail.
- **Verification** (separate runs):
  - `dotnet build -warnaserror`: 0 warnings, 0 errors;
  - localization tests (new and existing): 11/11;
  - outage test: 3 of 3 runs;
  - unit tests: 978/978;
  - full integration suite: **1399 passed, 0 failed, 0 skipped** (12 m 55 s, exit 0; the 1392 above plus 7 new);
  - final verification before merge, on the PR head `698db68` (local runs, not GitHub CI; PR #3 had no GitHub
    checks): `dotnet build -warnaserror` 0 warnings, 0 errors; full integration suite **1399 passed, 0 failed,
    0 skipped** (13 m 6 s, exit 0); disposable Testcontainers only.
- **N2 stays partly open.** Data Protection's framework logs and the unexpected-startup path (`Program.cs:47`) still
  need review and remediation.

**Remaining (not authorized here).** Running the role script and installer on the Development database (D-11) or any
real environment. Deploying the API and the Worker under the role model is **blocked** on the final G1-6 grants, the
API's database identity (M1) and the ownership and migration responsibilities (M2). Also open: the full dependency
licence inventory (open G1-18 condition, production gate, M3); the Worker-wide logging boundary outside Hangfire (N2: Data Protection's framework logs and
`Program.cs:47`; the localization path is covered by the N1 fix); alerting on Failed jobs and on the last-success age (OB-55); the readiness
transport (§8.1.12); S5–S7. **Git state:** S4b-1 is committed as `1d5c341`; its feature branch
`feature/g1-s4b-hangfire-integration` is pushed and retained; it is fast-forward merged into `main`; after the documentation commit
`5e855bd`, `main` was pushed (`b248987..5e855bd`, normal fast-forward); the later documentation commit `b89cb65`
(`docs: sync G1 S4b-1 post-push status`, parent `5e855bd`) was then pushed as a fast-forward (`5e855bd..b89cb65`); N1 was
then merged via PR #3 (merge commit `65fe8dc1af8de036beeec77fa8e045d268df45a6`), so local `main` and `origin/main` are both at `65fe8dc` and in sync.

#### 8.1.14 G1-6a: the Worker's least-privilege database grants (PROPOSED / NOT APPROVED FOR DEPLOYMENT; implemented and verified 2026-12-04 in the worktree on `feature/g1-6-worker-grants`, from `main` at `97b7830`; committed as `f9ecdff` and pushed to `origin/feature/g1-6-worker-grants`; merged into `main` by PR #5 at `760f309`)

**Status.** The owner authorized G1-6a on 2026-12-04: design and test the Worker's minimum application-schema grants.
The result is a **proposal**. `database/scripts/roles/grant-g1-6-worker.PROPOSED.sql` is labelled
"PROPOSED / NOT APPROVED FOR DEPLOYMENT". It ran only in disposable Testcontainers databases, never on the Development
database (D-11) or any real environment. Passing tests do not make it final: the final grants, ownership and migration
responsibilities stay with M2 / Deployment Readiness. No package, configuration, Compose file or secret was changed.

**Source control (2026-12-04).** Committed on `feature/g1-6-worker-grants` as
`f9ecdff39042ba99d71eff7729a83af097542f41` (`feat(security): enforce least-privilege worker database access`, parent
`97b7830`), followed by the status documentation commit `af8c02a56df67472e5caef1aed1c9a4fea4001f3` (parent `f9ecdff`),
each with the owner's authorization. Both are pushed to `origin/feature/g1-6-worker-grants` (the remote branch was last verified at `af8c02a` before this documentation update). PR #5
(base `main`, head `feature/g1-6-worker-grants`) was open for review as of 2026-12-05 and was later merged into `main` at `760f309`; not deployed. The Worker grant script remains PROPOSED / NOT APPROVED FOR
DEPLOYMENT. The migration
`Identity_HasPassword` is not applied to the Development database. The `lp_api` grants (M1), a production migration
runner and the remaining deployment decisions are still open.

**Security hardening (owner-approved 2026-12-04, after the G1-6a security follow-up).** Three changes, nothing else:

1. **The Worker no longer has any access to `password_hash`.** Migration `20261204150903_Identity_HasPassword` adds
   `identity.users.has_password boolean NOT NULL GENERATED ALWAYS AS (password_hash IS NOT NULL AND password_hash <> '')
   STORED`, mapped as the EF Core shadow property `HasPassword` (`ApplicationUserConfiguration`;
   `ValueGeneratedOnAddOrUpdate`, never written by the application). `AccountTokenDispatchCheck` reads it through
   `EF.Property<bool>(user, "HasPassword")`; the reset and invitation eligibility rules are unchanged. The proposed
   script grants `SELECT (has_password)` instead of `SELECT (password_hash)`.
   - Why a column and not an expression: PostgreSQL requires column `SELECT` for any column a statement references,
     even only in a boolean expression or a `WHERE` clause (measured: 42501 in all three forms without the grant).
   - Rejected alternatives: an owner-rights view (it works only through the owner's privileges), a `SECURITY DEFINER`
     function, and dropping the `HasPassword` rule (today `has_password` and `email_confirmed` happen to coincide, but
     nothing enforces it, and Student self-registration would break it).
   - The migration rewrites `identity.users` under an exclusive lock while it runs (a stored generated column).
   - **API impact (M1, recorded, not designed here):** EF Core reads `has_password` back after every insert or update
     of a user (`RETURNING`), so the API's future database identity needs `SELECT (has_password)` on `identity.users`
     in addition to whatever M1 grants it. The complete `lp_api` grant set is not designed or approved.
2. **The roles script header** (`provision-g1-s4b-roles.sql`) now names the proposed script instead of the NON-FINAL
   file (comment only).
3. **The migration identity is tested.** The three Worker test fixtures (`WorkerHangfireApiFactory`,
   `WorkerLocalizationApiFactory`, `WorkerGrantsApiFactory` and its template database) now run every EF Core migration
   as `lp_migrator` with `SET ROLE lp_schema_owner` (Npgsql `Options=-c role=lp_schema_owner`) and the Hangfire
   installer as `lp_migrator`, then the proposed script, with **no** ownership transfer. The only extra setup is a
   test-only file (`test-only-schema-owner-database-privileges.sql`) giving `lp_schema_owner` `CREATE` on the database
   and on schema `public` (the history table). `ContainersApiFactory` gained a `MigrateDatabaseAsync` hook (default: the
   superuser, unchanged for every other test). The draft test-only ownership-transfer script this replaced was removed
   in the PR #5 review follow-up (2026-12-05, below).

**Ownership and migration model (proposed; for design and the disposable tests).**

- The NOLOGIN role `lp_schema_owner` owns every application schema and object (as it already owns `hangfire`).
- `lp_api` and `lp_worker` own nothing and have no DDL. `lp_worker` has no membership in any role.
- Schema changes (EF Core migrations) and the Hangfire install are made by a separate, privileged one-shot deployment
  identity (`lp_migrator`, `SET ROLE lp_schema_owner`, `INHERIT FALSE`), never by the API or the Worker at runtime.
- No default privileges for `lp_worker` outside `hangfire`: a new application table is never readable by the Worker
  until it is granted explicitly.
- In the Worker tests, the migrations and the Hangfire installer run exactly this way (`lp_migrator`, `SET ROLE
  lp_schema_owner`); `lp_schema_owner` needs `CREATE` on the database and on schema `public` for it. The schema owner
  then owns every application and Hangfire object and the migrations history (tested). A real deployment's migration
  runner, credentials and per-environment setup are **not** built (M2; no Development database installer).
- Hangfire needs no distinct owner and no extra grant (evidence: the S4b-1 storage, maintenance, schema-gate and
  real-cycle tests pass unchanged with the new fixtures). Its privileges stay exactly as provisioned by
  `provision-g1-s4b-roles.sql`; the proposed script verifies it does not change them.

**Proposed grant inventory** (in addition to the unchanged Hangfire privileges). All grants are column-level; nothing
is grantable. There is no INSERT, DELETE, TRUNCATE, REFERENCES, TRIGGER or CREATE anywhere.

| Object | Privilege | Used by (Worker code) |
|---|---|---|
| database (current) | `CONNECT` (explicit, so the Worker still connects if PUBLIC's default is revoked later) | every connection |
| schemas `platform`, `identity`, `notification` | `USAGE` | every statement below |
| `platform.data_protection_keys` | `SELECT (id, friendly_name, xml)` | Data Protection key-ring load. **Measured:** the framework's EF Core repository runs `SELECT d.id, d.friendly_name, d.xml FROM platform.data_protection_keys`; with `xml` alone the key ring is unusable (42501, `KeyRingUnavailable`). |
| `platform.languages` | `SELECT (code, english_name, native_name, is_enabled, sort_order)` | localization refresh (enabled languages, ordered) |
| `platform.settings` | `SELECT (key, value)` | localization refresh (stored default language) |
| `identity.account_tokens` | `SELECT (token_hash, purpose, user_id, consumed_at, expires_at)` | dispatch-time token check (`AccountTokenDispatchCheck`, one count) |
| `identity.users` | `SELECT (id, is_deleted, email, full_name, preferred_language_code, role_id, status, suspended_until, email_confirmed, has_password)` | recipient lookup and eligibility (`AccountTokenDispatchCheck`); `has_password` is generated from `password_hash`, which is **not** granted |
| `notification.outbox_messages` | `SELECT (id, status, kind, recipient_user_id, protected_payload, created_at, expires_at, next_attempt_at, lease_until, claim_id, attempts)` | `OutboxDispatchRepository`: every column a statement reads in `WHERE`, `RETURNING`, `SET` expressions and the backlog aggregate |
| `notification.outbox_messages` | `UPDATE (status, protected_payload, next_attempt_at, lease_until, claim_id, attempts, status_changed_at)` | the sweep, attempt limit, claim (`FOR UPDATE SKIP LOCKED`), sent, close, dead-letter and both release statements. `status_changed_at` is write-only. Never written: `id`, `kind`, `recipient_user_id`, `created_at`, `expires_at`. |

Worker database operations outside Hangfire, all covered: the localization refresh (two reads); the key-ring load; the
token check (one count) and the recipient lookup (one projection); the outbox backlog read, expiry sweep, attempt
limit, claim (takeover and Pending), mark sent, close, dead-letter and release (with and without a retry time); the
PostgreSQL readiness check (`SELECT clock_timestamp()`, no table) and the Hangfire schema check (`pg_catalog` and
`hangfire."schema"`, unchanged). The permission-catalog check and the cache-generation rotation are API-only and never
run in the Worker. The Worker writes no audit records today.

**The script fails closed.** It runs in one transaction, as a superuser, on PostgreSQL 16 or later. Before changing
anything it refuses (with "nothing was changed" and each finding listed) when:

- `lp_worker` has a privileged attribute or any membership, or owns anything;
- a granted schema or table is missing or not owned by `lp_schema_owner`, or a granted column is missing;
- `lp_worker` already has any privilege outside `hangfire` beyond the proposal (table-level grants, so the superseded
  NON-FINAL grants are refused), a grant option, a function privilege or a default privilege;
- PUBLIC has a privilege on an application schema (other than `USAGE` on `public`), table or column, or `CREATE` on
  schema `public` or the database;
- any `SECURITY DEFINER` function exists outside `pg_catalog` and `information_schema` (since OB-61 part 5: any
  other than the approved definer functions: the eleven object tracking functions, since L3.1
  `content.record_video_status` (the API's; the Worker never gets EXECUTE on it), and since L3.2a B2 the Worker's two
  video status check functions `content.claim_video_status_checks(integer)` and
  `content.record_video_status_check(...)` (content-governance.md §15.11). Each must be owned by `lp_schema_owner`,
  hardened and not executable by PUBLIC; §8.1.16).

After granting it re-runs the checks and verifies every proposed privilege. A second run changes nothing.

**Tests** (`WorkerGrantsTests`, new; disposable Testcontainers; the Worker connects as `lp_worker`, never a superuser):

- **Inventory:** the exact column privileges; no table-level privilege outside `hangfire` for `lp_worker` or PUBLIC;
  `USAGE` only on `hangfire`, `identity`, `notification`, `platform`; `CONNECT` only on the database; no `CREATE`
  anywhere; no attribute, membership, ownership, function or default privilege.
- **Migration identity:** every migration of the build is recorded in the history table, applied as `lp_migrator`
  acting as `lp_schema_owner`; the NOLOGIN schema owner owns all seven schemas (with `hangfire`), every relation,
  function and type in them and the history table; `lp_migrator`, `lp_api` and `lp_worker` own nothing;
  `lp_migrator`'s membership is `SET` only (no `INHERIT`, no `ADMIN`); no `SECURITY DEFINER` function exists. For 11 DDL
  statements (create schema, create table in four schemas, alter, drop column, drop table, create index, alter a Hangfire
  table) and `SET ROLE lp_schema_owner`, `lp_api` and `lp_worker` are refused (42501); `lp_migrator` is refused every
  DDL statement on its own and may only `SET ROLE`.
- **`has_password`:** `lp_worker` reads it but has no privilege on `password_hash` (six read forms refused: the column,
  a boolean over it, a `WHERE` filter, a `FILTER` aggregate, `SELECT *`, a whole-row reference). The flag is correct for
  an account created with a password, an invited account, after accepting the invitation (EF Core reads the new value
  back into the tracked entity), after a reset and after a password change (the hash changes, the flag stays true), for
  `NULL` and `''`, and for every account in the database. Nobody can write it (428C9, superuser included). As
  `lp_worker`, the dispatch check keeps the eligibility rules: reset only with a password and a confirmed email,
  invitation only while pending (a password alone ends it).
- **Positive:** every Worker operation above succeeds; each outbox statement changes exactly the rows it should
  (including a fenced write after a takeover); a real dispatch cycle sends and purges the payload; all four readiness
  checks are healthy.
- **Necessity (46 cases):** each proposed privilege (43 column privileges and the 3 schema `USAGE`s) is revoked in
  turn; at least one Worker operation is then refused with 42501. No proposed privilege is unused.
- **Fail closed:**
  - without `SELECT (has_password)` a cycle sends nothing, consumes no token and releases the message unchanged (stop
    `Failure`);
  - without `UPDATE (status_changed_at)` the cycle is refused (42501) before changing any column;
  - without `SELECT (xml)` on the keys the key-ring readiness check is unhealthy and the cycle stops as
    `KeyRingUnavailable` (nothing sent, attempt given back, payload kept).
- **Negative (58 statements, each 42501, each inside a rolled-back transaction):**
  - DDL: create schema, table, function or index; alter or drop a table; create a role;
  - roles and server: `SET ROLE` to `lp_schema_owner`, `lp_api` or `lp_migrator`; `pg_read_file`; `COPY ... TO PROGRAM`;
  - the outbox: INSERT, DELETE, TRUNCATE, `LOCK`; changing `id`, `kind`, `recipient_user_id`, `expires_at` or
    `created_at`; reading `status_changed_at` or whole rows;
  - identity: reading `password_hash` (directly, in a filter or in an expression), `security_stamp`, `phone_number`,
    `normalized_email` or whole user rows; reading token `id` and
    `created_at`; any write to users or tokens;
  - platform: any write to settings, languages or keys; reading `settings.updated_by`;
  - Hangfire beyond S4b-1: changing the version table, `TRUNCATE`, `ALTER`, `CREATE INDEX`, `DROP`;
  - the migrations history.

  Every other relation (all of `academic`, `content`, `audit` and the API-only `identity` tables) is unreadable, with no
  column or table privilege. A `GRANT` issued by `lp_worker` gives nothing.
- **Script refusals (19 unsafe starting states plus 3 facts):**
  - the 19 starting states: table-level grant, extra column, `SELECT (password_hash)`, grant option, `USAGE` on `academic`, `CREATE` on a schema,
    PUBLIC table or column privilege, PUBLIC `CREATE` on `public`, `CREATE` on the database, a default privilege, a
    function privilege, a `SECURITY DEFINER` function, an object owned by `lp_worker`, a table or schema of another
    owner, a missing column, `pg_read_all_data` membership, `CREATEDB`;
  - the superseded NON-FINAL grants are refused;
  - a non-superuser is refused;
  - on the model state the script grants exactly the inventory, leaves the Hangfire privileges unchanged, and a second
    run changes nothing.

  Each refusal leaves `lp_worker`'s privileges unchanged.
- **Known limitation, recorded as a test:** PUBLIC's database default still lets `lp_worker` create temporary tables.
- **Changed existing tests:**
  - `WorkerHangfireApiFactory` and `WorkerLocalizationApiFactory` now migrate as `lp_migrator` and apply the PROPOSED
    grants instead of the NON-FINAL file;
  - the N1 privilege test now checks each column exactly (only the readable columns; no table-wide SELECT, INSERT,
    UPDATE, DELETE, TRUNCATE, REFERENCES or TRIGGER), which is stricter than before;
  - the N1 refused-read test revokes and restores exactly the proposed column grant.

**Verification** (separate runs, disposable Testcontainers only):

- `dotnet build -warnaserror`: 0 warnings, 0 errors.
- `WorkerGrantsTests`: 134/134 (after fixing test-side defects and the measured key-ring columns).
- Targeted Worker, Hangfire, installer, role and Worker-host suites: 230/230.
- Unit tests: **978 passed, 0 failed, 0 skipped**.
- Full integration suite: **1533 passed, 0 failed, 0 skipped** (13 m, exit 0; the previous 1399 plus the 134 new).

**Verification after the security hardening (2026-12-04; separate runs, disposable Testcontainers only):**

- `dotnet build -warnaserror`: 0 warnings, 0 errors.
- Focused suites (filter `Notification|WorkerHost|AccountToken|Invitation|PasswordReset|ChangePassword|Bootstrap`):
  **529 passed, 0 failed, 0 skipped**.
- `WorkerGrantsTests`: 153 (134 + 19: the DDL theory's 11 cases, four new `has_password` facts, three forbidden
  `password_hash` reads, one unsafe starting state; the old ownership fact replaced by the migration-identity fact).
- `MigrationSafetyTests` inventory updated for the new migration (13 history rows; `has_password` generated and
  `NOT NULL` after a rollback and re-apply and from the idempotent script).
- Unit tests: **978 passed, 0 failed, 0 skipped**.
- Full integration suite: **1552 passed, 0 failed, 0 skipped** (21 m 47 s, exit 0).

**PR #5 security-review follow-up (owner-approved 2026-12-05; implemented and verified; later committed as `60f0bc0` and merged with PR #5).** Three low
findings of the PR #5 review, nothing else:

- **L1, deployment order.** `database/scripts/hangfire/README.md` and `infrastructure/README.md` now list the order the
  tests execute (`HangfireTestSupport.MigrateAsSchemaOwnerAndInstallAsync`, then `ApplyProposedWorkerGrantsAsync`): the
  roles script; `CREATE` on the database and on schema `public` for `lp_schema_owner` (test-only file, no reviewed
  deployment script); the EF Core migrations as `lp_migrator` with `SET ROLE lp_schema_owner`; the Hangfire installer;
  the proposed grant script; then the API and the Worker (still blocked). The earlier list put the migrations before
  the roles script that creates `lp_migrator`. No step is approved for the Development database or any real environment.
- **L3, `search_path`.** The proposed script runs `SET LOCAL search_path = pg_catalog;` right after `BEGIN`: every
  unqualified function, operator and type then resolves from `pg_catalog` (every relation it reads is schema-qualified or
  a CTE), and the setting ends with the transaction. New test
  `TheProposedScript_IgnoresAHostileSessionSearchPath_AndStillGrantsExactlyTheInventory`: a hostile schema ahead of
  `pg_catalog` (the database's default `search_path`) shadows `current_setting(text)` and `current_database()`; a copy of
  the script without the line is redirected and fails; the real script completes and grants exactly the inventory. The
  grant set, refusals, transaction behaviour and ownership checks are unchanged.
- **L2, removed draft.** `test-only-adopt-application-ownership.sql` and its helper `HangfireScripts.TestOnlyAdoptOwnership`
  are removed (no callers; added in `f9ecdff`, never used by a committed fixture; kept in git history). They are not
  replaced: adopting the objects of a database migrated by another identity would need a separately reviewed, guarded
  deployment procedure (M2).
- **Verification:** `WorkerGrantsTests` **154 passed**, 0 failed (153 + 1); the Notification, WorkerHost, MigrationSafety and
  Hangfire suites **388 passed**, 0 failed, 0 skipped; `dotnet build -warnaserror` 0 warnings, 0 errors. **The full
  integration suite and the unit tests were not rerun after these changes**; the 1552/1552 result verifies the earlier
  state only. Disposable Testcontainers only; no
  Development or Production database change; the grant script remains PROPOSED / NOT APPROVED FOR DEPLOYMENT; no
  deployment authorization is implied.

**Remaining uncertainties and limits (not resolved; owner and M2 decisions):**

1. ~~`identity.users.password_hash` is readable by the Worker~~: resolved by `has_password` (above).
2. **PUBLIC defaults (proposed policy, NOT applied to any database or cluster).** Per application database:
   - revoke `CONNECT` and `TEMPORARY` from PUBLIC;
   - grant `CONNECT` explicitly to the approved login roles (`lp_migrator`, `lp_api`, `lp_worker`);
   - grant `CREATE` and `TEMPORARY` only to the NOLOGIN `lp_schema_owner`, where required (reached only through
     `lp_migrator`'s `SET ROLE`);
   - runtime roles keep no `TEMPORARY` and no DDL.

   A disposable experiment (G1-6a follow-up, outside the repository) applied exactly this: the migrations, the Hangfire
   installer, the proposed script, the Hangfire runtime as `lp_worker` (enqueue, fetch, locks, writes, expiry,
   aggregation) and the key-ring load all worked; `lp_api`, `lp_worker` and `lp_migrator` lost `TEMPORARY`. The tests
   in this repository still run with PostgreSQL's defaults (a test records that `lp_worker` can create temporary tables).
   **Open questions:** whether the migrations themselves need `TEMPORARY` (the installer does); the `CREATE` on schema
   `public` that the EF Core history table needs (or moving the history table to its own schema, a code change);
   whether the `postgres` maintenance database needs its own connection policy (PUBLIC can still connect to it; shown
   in the experiment); whether PUBLIC `EXECUTE` on functions should be restricted further (no `SECURITY DEFINER`
   function exists, and schema `USAGE` already blocks direct calls).
3. **No row-level restriction.** The Worker can read every account's listed columns, every token's hash columns and
   every `platform.settings` key.
4. **Hangfire grants** are unchanged (DML on every Hangfire table except the version table). G1-6a did not evaluate
   narrowing them per table.
5. **The migration identity** is tested in disposable databases (above); a real deployment's migration runner,
   credentials and environment setup are not built (M2).
6. **Superuser required.** The script, like the S4b-1 role script, must run as a superuser. Managed PostgreSQL services
   without a superuser were not considered.
7. **Audit (OB-60):** when the Worker writes audit records, it will need further grants.
8. **The API (M1)** still connects as a superuser in Compose. Its proposed least-privilege grants (M1b, including
   `SELECT (has_password)` on `identity.users`) are in §8.1.15.
9. The NON-FINAL file is kept, marked superseded, and is used only to prove that the proposed script refuses it. The
   draft test-only ownership-transfer script was removed (PR #5 follow-up, 2026-12-05); a future ownership transfer
   needs a separately reviewed, guarded deployment procedure. The proposed script's two "section 8.1.12" references
   were corrected to 8.1.14 (2026-12-04).
10. Per database: privileges are checked in the database the script runs in. Roles are cluster-wide.

#### 8.1.15 M1: the API's least-privilege database grants (PROPOSED / NOT APPROVED FOR DEPLOYMENT; M1b implemented and verified 2026-12-05 in the worktree on `feature/m1-api-grants`, from `main` at `760f309`; committed as `59a9d9b` and `41754ab`, merged into `main` by PR #6 at `a030594`)

The API runtime's database identity, `lp_api`, gets an explicit, column-level privilege set in
`database/scripts/roles/grant-m1-api.PROPOSED.sql`. The script follows the G1-6a conventions (§8.1.14): it runs as a
superuser in one transaction with `search_path` pinned to `pg_catalog`. It refuses any unexpected starting state and
changes nothing when it does. It verifies the result afterwards and is idempotent. It never revokes anything and never
changes PUBLIC defaults. **It is not approved for any real environment and contains no deployment procedure.** Nothing
was applied to the Development or Production database. Compose still connects as `lp_app`.

**Scope.** Only the API host's runtime. Migrations stay with `lp_migrator` (`SET ROLE lp_schema_owner`), and the
Worker keeps its own script.

**OB-61 part 5 (2026-12-10).** `lp_api` also gets EXECUTE (never grantable) on `content.reserve_asset_object`,
`content.quarantine_asset_object`, `content.retire_unwritten_asset_object` and `content.complete_asset_object_release`,
and no privilege on `content.asset_objects`. The script's former "no `SECURITY DEFINER` function" refusal is now an
exact allowlist of the eleven object tracking functions (owner `lp_schema_owner`, hardened `search_path`, no PUBLIC EXECUTE); see §8.1.16.

The SuperAdmin bootstrap and the two-factor reset command-line tools are excluded from the `lp_api` contract (D6), but
**only by operating procedure; the database does not enforce it:**
- **Same executable, same connection:** both tools run inside the API executable (`Program.cs`, the
  `bootstrap-superadmin` and two-factor reset command modes) and use the API's configured
  `ConnectionStrings:Postgres`. In a container whose API connection is `lp_api`, they connect as `lp_api`.
- **The grants are sufficient:** `lp_api` has every privilege the SuperAdmin bootstrap uses (INSERT on
  `identity.users` including `role_id`, the role advisory lock, audit INSERT), so the bootstrap succeeds.
  `SuperAdminBootstrapConcurrencyTests.Command_ParallelRuns_CreateExactlyOneSuperAdmin` runs it in-process through
  the API host and creates exactly one SuperAdmin; it passed in the `lp_api` suite mode.
- **The script does not prevent operator-tool execution.** Running the tools only under a separate identity is a
  procedure, not a database restriction.
- **Database-enforced separation is not implemented by M1b.** It needs a separately designed, narrowly scoped operator
  identity and a guard on `identity.users.role_id` (limit 3), and remains an owner decision.

**Rules.**
- Every grant is justified by a real API statement, never by an entity mapping alone.
- SELECT covers every column a statement reads: WHERE, RETURNING, `ON CONFLICT` targets and conditions, SET expressions,
  `EXCLUDED` references, and every column of an entity EF Core loads whole.
- INSERT and UPDATE are granted only on the columns the API writes.
- The only table-level privilege is DELETE, on eleven tables (ten in M1b; `content.version_assets` added by OB-61 part 1).
- Nothing else is granted: no TRUNCATE, REFERENCES, TRIGGER or CREATE, no sequence privilege, ownership, grant option,
  default privilege or role membership.
- There is no access to `hangfire`, `public.__ef_migrations_history`, `identity.user_claims` or `identity.user_logins`.

**Inventory and justification** (exact column lists: the script and `ApiGrantsTests.ExpectedGroups`, which states the
inventory independently):

| Table | Privileges | Code path |
|---|---|---|
| `platform.data_protection_keys` | SELECT `id, friendly_name, xml`; INSERT `friendly_name, xml` | ASP.NET Core Data Protection's EF Core key repository (loads whole keys; inserts without the IDENTITY id) |
| `platform.languages` | SELECT all 5 | Localization: the enabled languages |
| `platform.settings` | SELECT `key, value, updated_at`; INSERT `key, value, updated_at, updated_by`; UPDATE `value, updated_at, updated_by` | The default-language seed (`ON CONFLICT DO NOTHING`); `CacheGenerationStore` read and rotation (`ON CONFLICT (key) DO UPDATE SET value = EXCLUDED.value, updated_at = EXCLUDED.updated_at`: PostgreSQL requires SELECT on target columns read through `EXCLUDED`, hence `updated_at`, found by the `lp_api` suite run) |
| `identity.users` | SELECT 32 columns (incl. `has_password`); INSERT all but `has_password`; UPDATE all but `id`, `has_password` | ASP.NET Core Identity's user store loads and rewrites the whole row (`Context.Update`); `has_password` is read back (generated) |
| `identity.roles` | SELECT `id, name` | Role lookup by id/name. No UPDATE: the role lock is advisory (D2) |
| `identity.permissions`, `permission_role_eligibility` | SELECT all | Permission catalogue, OB-59 eligibility checks |
| `identity.role_permissions` | SELECT `role_id, permission_id, is_delegable`; INSERT `role_id, permission_id`; DELETE | S2.1 role mapping replace; `is_delegable` is generated and read back |
| `identity.sessions` | SELECT/INSERT all 11; UPDATE `expires_at, last_seen_at, revoked_at, revoked_reason` | Session creation, sliding expiry, revocation |
| `identity.refresh_tokens` | SELECT/INSERT all; UPDATE `consumed_at, replaced_by_id` | Rotation with atomic consumption |
| `identity.account_tokens` | SELECT `token_hash, purpose, user_id, consumed_at, expires_at`; INSERT all 7; UPDATE `consumed_at` | Reset, verification and invitation tokens: issue, look up by hash, consume |
| `identity.two_factor_challenges` | SELECT all but `created_at`; INSERT all 9; UPDATE `consumed_at` | Two-factor sign-in and enrolment challenges |
| `identity.recovery_codes` | SELECT `user_id, code_hash, consumed_at`; INSERT all 5; UPDATE `consumed_at`; DELETE | Recovery code generation (replace) and consumption |
| `identity.user_tokens` | SELECT/INSERT all 4; UPDATE `value`; DELETE | Identity's authenticator key (enrolment, reset) |
| `identity.user_class_access` | SELECT/INSERT all 5; DELETE | Staff class scope (S2.2) |
| `identity.student_class_access` | SELECT all 8; INSERT all but `role_id` (generated); UPDATE `approved_at, approved_by, revoked_at, revoked_by, status` | Student class approval and revocation (S4) |
| `identity.student_profiles` | SELECT all 9; UPDATE `primary_class_id, updated_at, updated_by` | Primary class maintenance (S4). No INSERT and no `declared_class_id` write (D5; registration R adds them) |
| `audit.audit_logs` | SELECT and INSERT all 13 | Audit writes in the same transaction; audit log reads (S2.3). No UPDATE, DELETE or TRUNCATE (D9) |
| `academic.classes` | SELECT `id, grade` | Class lookup. No UPDATE: the class lock is advisory (D2) |
| `academic.curriculum_editions` | SELECT all 14 | Edition lookup (read-only) |
| `academic.subjects`, `chapters`, `topics`, `subtopics` | SELECT all + `xmin`; INSERT all but `xmin`; UPDATE lifecycle, order and audit columns, plus `code` on subjects | L1 hierarchy writes; `xmin` is EF Core's concurrency token; `UpdateSubjectHandler` renames a subject's code (found by the `lp_api` suite run). Parent, class and edition columns are never updated |
| the four academic translation tables | SELECT all + `xmin`; INSERT all but `xmin`; UPDATE `name, description, updated_at, updated_by`; DELETE | L1 translations |
| `academic.subject_groups` | SELECT/INSERT both columns; DELETE | Subject groups (Classes 9–12) |
| `content.items` | SELECT all 15 + `xmin`; INSERT 11 columns; UPDATE `status, archived_by, archived_at, published_version_id` | Content items. UPDATE is also what the `FOR UPDATE` item lock and the version trigger's `FOR SHARE` need |
| `content.versions` | SELECT all 24 + `xmin`; INSERT 7 columns; UPDATE 15 workflow columns | Version workflow (submit, review, publish, withdraw, archive) |
| `content.version_decisions` | SELECT/INSERT all 7 | Review decisions (append-only) |
| `content.text_note_translations` | SELECT all 6; INSERT `version_id, language_code, title, body, created_at`; UPDATE `title, body, updated_at`; DELETE | Draft text replace (`ON CONFLICT … DO UPDATE … WHERE`) |
| `notification.outbox_messages` | SELECT `recipient_user_id, kind, status, created_at`; INSERT 12 columns; UPDATE `status, protected_payload, lease_until, claim_id, status_changed_at` | Queue and cancel only (`OutboxMessageRepository`); payloads and the Worker's schedule columns are never readable |

The 10 table-level DELETE grants: the four academic translation tables, `academic.subject_groups`,
`content.text_note_translations`, `identity.user_class_access`, `identity.role_permissions`, `identity.recovery_codes`,
`identity.user_tokens`. The schema USAGE grants are on `platform`, `identity`, `audit`, `academic`, `content` and
`notification`, plus database CONNECT.

**Decisions as implemented.**
- **D1 (`xmin`):** a column-level `SELECT (xmin)` works: reads, concurrency-checked updates and `RETURNING xmin`
  succeed, and they fail with 42501 without it. **No table-level fallback was needed.** Other system columns (`ctid`,
  `xmax`) stay refused.
- **D2 (row locks → advisory locks):** a row lock needs UPDATE on the locked table, so the four lock sites on
  `identity.roles` and `academic.classes` became transaction-scoped advisory locks (`Infrastructure/Persistence/AdvisoryLocks.cs`).
  - The paths: `UserAccountService.LockAndCheckSuperAdminExistsAsync` (bootstrap),
    `LockAndCountOtherActiveSuperAdminsAsync` (last-SuperAdmin guard), `RolePermissionRepository.LockRoleAsync`, and
    `AcademicNodeRepository.LockClassAsync` (all L1 and content callers; `AcademicAnchors` delegates to it).
  - The key is `pg_advisory_xact_lock(hashtextextended('<scope>:<uuid>', 0))`. The scope is a constant (`identity.roles`
    or `academic.classes`) and the id is a parameter. This is the same form and keyspace as the existing
    `identity.users.email:` lock, and each scope is a distinct prefix.
  - The lock is taken only inside an open transaction (otherwise `InvalidOperationException`). The lock order is
    unchanged: user row, then role; class, then item row.
  - Roles and classes are never deleted, so the existence check after the lock stays valid.
  - One behaviour differs: the former `FOR UPDATE` on a role row also conflicted with foreign-key KEY SHARE locks.
    Neither guarantee depended on it, because new SuperAdmins come only from the bootstrap, which takes the lock. The
    class lock already ignored KEY SHARE, as `FOR NO KEY UPDATE`.
- **D3:** `platform.settings` UPDATE is accepted. Column grants cannot restrict which keys are written.
- **D4:** Identity needs the secret-bearing columns (password hash, security stamp, token hashes, the protected TOTP
  secret, recovery code hashes) because it issues, verifies and rewrites them. Nothing logs them.
- **D5:** no INSERT on `identity.student_profiles`, no UPDATE of `declared_class_id`.
- **D6:** the operator tools are out of the `lp_api` contract by procedure only (see Scope above): `lp_api`'s grants
  are sufficient for the SuperAdmin bootstrap to succeed.
- **D7:** PUBLIC defaults are unchanged. The content triggers are SECURITY INVOKER: they read the academic tables, lock
  items and versions `FOR SHARE`, and read whole item rows, all with `lp_api`'s rights. They call
  `content.anchor_class_id` through PUBLIC's EXECUTE. The script refuses a database where `lp_api` cannot execute it.
  PUBLIC's database `TEMPORARY` default still lets `lp_api` create temporary tables (tested, recorded).
- **D9:** the audit log is append-only for `lp_api`. UPDATE and DELETE are refused (no privilege, plus the trigger) and
  TRUNCATE is refused with 42501, with no new trigger or migration.

**Tests.**
- **`Security/ApiGrantsTests`** (own containers; the API host connects as `lp_api`):
  - the exact inventory against an independent list, on every schema and system column, through the catalogues and
    `has_*_privilege`;
  - the eleven DELETE grants are each necessary, and every other table refuses DELETE;
  - sequences: none granted, and the IDENTITY insert needs none;
  - `xmin` works and is necessary; the subject-code rename needs UPDATE on `code`;
  - `ON CONFLICT`: each conflict-key, `EXCLUDED`, WHERE and SET column is necessary, and an unused column is not;
  - generated-column read-back (`has_password`, `is_delegable`) is necessary;
  - `user_claims` and `user_logins` are unreachable;
  - the audit log is append-only;
  - 72 forbidden statements are refused with 42501: writes (including parent, class, edition and translation-key
    columns), deletes and TRUNCATE, row locks on roles and classes,
    payload reads, Hangfire, the migration history, DDL and GRANT, and `SET ROLE` to the owner, migrator, Worker or
    superuser;
  - content triggers under `lp_api`, each revoked privilege showing what they need (including PUBLIC EXECUTE on
    `anchor_class_id`), with a wrong anchor still refused (23514);
  - outbox queue and cancel, verbatim, each column necessary;
  - the running host is `current_user = lp_api` and a real sign-in works;
  - the script: 27 unsafe starting states each refused with nothing changed, refusal of a non-superuser, idempotence,
    coexistence with the Worker script in either order, and a hostile `search_path`.
- **`Security/AdvisoryLockTests`** (production code paths resolved from the `lp_api` host):
  - all three SuperAdmin role paths wait for the same key, written out independently in `TestAdvisoryLocks`;
  - the repository's class lock and the content anchors' class lock share one key per class, while another class
    proceeds;
  - other roles, and the same uuid in the other scope, never block;
  - the lock is held until the transaction ends and released by a rollback as by a commit (`pg_locks` empty);
  - the lock cannot be taken outside a transaction;
  - `lp_api` cannot take the former row locks (42501).
- **The existing concurrency tests** (`AcademicConcurrencyTests`, `ContentApiTests`, `RolePermissionManagementTests`) now
  hold the advisory lock, so a different key derivation would make them fail. The key-share theory keeps
  `FOR UPDATE` / `FOR NO KEY UPDATE` as the historical control and adds the advisory case.
- **The whole integration suite with the API as `lp_api`:** set `LP_TESTS_API_DATABASE_ROLE=lp_api`. Every
  `ContainersApiFactory` then migrates as the schema owner, applies the proposed script and connects the host as
  `lp_api`. Results and the classification of the remaining failures are below.

**Verification results (2026-12-05; commands from `backend/`).**
- `dotnet build -warnaserror`: 0 warnings, 0 errors.
- `dotnet test tests/LearningPlatform.UnitTests`: 978 passed, 0 failed.
- `dotnet test tests/LearningPlatform.IntegrationTests` (normal mode, the API as the container superuser): 1709 passed,
  0 failed. This run predates the last change; the tests added afterwards (seven forbidden statements, the subject-code
  test) and the script change were then verified in the focused run below.
- Focused, with `LP_TESTS_API_DATABASE_ROLE=lp_api` (`ApiGrantsTests`, `AdvisoryLockTests`, `AcademicSubjectsApiTests`):
  193 passed, 0 failed.
- The whole integration suite with `LP_TESTS_API_DATABASE_ROLE=lp_api`: 1657 passed, 60 failed of 1717.
  - **Two genuine gaps were found this way and fixed:** SELECT on `platform.settings.updated_at` (the `EXCLUDED` read)
    and UPDATE on `academic.subjects.code` (the subject rename).
  - **The 60 remaining failures are all non-API work done through the host's connection** and fail with 42501 by
    design. No API request returns 500. They are:
    - the Worker's dispatcher (`OutboxDispatcherTests` 22, `OutboxDispatcherConcurrencyTests` 8, one of them a timeout
      after the denied claim);
    - migrations up and down (`__ef_migrations_history`: `SessionStampMigrationTests` 5, `RolePermissionSchemaTests` 2,
      `TwoFactorSchemaTests`, `MigrationSafetyTests`, and one each in `AcademicSchemaTests` and
      `StudentDeclaredClassTests`);
    - direct student-profile inserts by test helpers or direct SQL (D5: `StudentDeclaredClassTests` 7,
      `ClassAccessSchemaTests` 8, `IdentitySchemaTests` 1);
    - the delete-and-re-add of one translation key in one unit of work (`AcademicSchemaTests` 2);
    - a test that deletes a setting directly (`LocalizationWithDatabaseTests` 1).

**Limits.**
1. **Not approved for deployment.** There is no deployment procedure, no credential handling and no connection-string
   change. Compose and every environment are unchanged.
2. Column grants cannot restrict rows (D3, and generally): `lp_api` can update any row in a column it may update. Row
   rules stay in code, constraints and triggers.
3. **Residual risk: `lp_api` can write security-relevant rows that column grants cannot isolate.** Column-level
   grants decide which columns `lp_api` may write, never which rows or values; they provide no row-level or
   business-rule isolation. A code defect or SQL injection running with `lp_api`'s privileges could make any of the
   writes below, within whatever the database's constraints still allow.
   - **User role and status (`identity.users`).**
     - **Why:** ASP.NET Core Identity's user store rewrites the complete user row on every save (`Context.Update`),
       so `lp_api` needs UPDATE on every writable column.
     - **Impact:** promote any account to SuperAdmin (`role_id`), or reactivate a Blocked, Suspended or Disabled
       account (`status`).
     - **Database:** no constraint or trigger prevents these writes.
     - **Application safeguards:** only the bootstrap command assigns the SuperAdmin role (and it is excluded from
       `lp_api` by procedure only; see Scope); account-status changes go through the API's authorization and the
       last-active-SuperAdmin guard.
   - **Student class access (`identity.student_class_access`, INSERT and UPDATE of `status`, `approved_*`,
     `revoked_*`).**
     - **Impact:** approve, or revoke, any Student's access to any class: approved class access is one of the two
       checks for premium content.
     - **Database:** rows can only belong to Student accounts (the generated `role_id` plus a composite foreign key to
       `users (id, role_id)`), classes must be canonical, `status` must be Approved or Revoked, and the revocation
       data must be consistent with it. Which Student and which class are not restricted.
     - **Application safeguards:** the class-access endpoints' permission and scope checks and their audit events.
   - **Staff class scope (`identity.user_class_access`, INSERT and DELETE).**
     - **Impact:** add or remove any class for any AcademicAdmin or Marketing account, widening or narrowing what it
       can manage.
     - **Database:** only AcademicAdmin and Marketing rows (`ck_user_class_access_role_id`), and the stated role must
       be the account's actual role (composite foreign key). Which account and which class are not restricted.
     - **Application safeguards:** the permission and scope checks of the class-access endpoints, and their audit.
   - **Role permission mappings (`identity.role_permissions`, INSERT and DELETE).**
     - **Impact:** grant or remove any permission the policy allows for AcademicAdmin or Marketing.
     - **Database:** only AcademicAdmin and Marketing rows, only delegable permissions, and only the role and
       permission pairs in `permission_role_eligibility` (OB-59), all enforced by constraints and foreign keys. Within
       those pairs, nothing restricts which mappings exist.
     - **Application safeguards:** SuperAdmin-only role management, its validation, and its audit.
   - **Not a regression:** the API connects as a superuser today.
   - **Not implemented in M1b:** any database-level guard beyond the existing constraints (for example a trigger
     restricting role or status changes, or a separately privileged path for entitlement writes) needs a separate
     owner decision.
4. A new table or column is unreachable until it is granted explicitly. Every future migration that the API uses needs
   a matching, reviewed change to the script and to `ApiGrantsTests.ExpectedGroups`.
5. PUBLIC's defaults remain (D7).
6. The operator tools need their own identity before database-enforced separation exists (D6); today their exclusion
   from `lp_api` is procedural only (see Scope).
7. The `lp_api`-mode suite also exercises tests that do non-API work through the host's connection: migrations, the
   Worker's dispatcher, direct student-profile inserts, a delete-and-re-add of one translation key in one unit of work
   (EF Core turns it into an UPDATE of `created_at`/`created_by`, which no API handler does: delete-translation
   endpoints remove one language per request), and a test that deletes a setting. These fail with 42501 by design and
   are listed in the results above. No grant was added for them.

**L4/L5 addition (2026-12-14, proposed with the milestone, not deployed):** the script grants USAGE on the new
`assessment` schema; column-level SELECT/INSERT/UPDATE on `content.question_details`, `question_options`,
`question_option_translations`, `question_explanations` and the five `assessment` tables (only the columns the handlers
write; attempt answers and grades are UPDATE-able only through `selected_option_ids`, `is_correct`, `status`,
`submitted_at`, `correct_count`); and DELETE only on the Draft-replaced child tables (`question_options`,
`question_option_translations`, `question_explanations`, `quiz_translations`, `quiz_rules`), so 16 DELETE grants in all.
`question_details`, `quizzes`, `quiz_attempts` and `attempt_questions` stay DELETE-less (pinned by `ApiGrantsTests`), and
triggers refuse DELETE/TRUNCATE on the assessment tables and every non-Draft question row anyway.

#### 8.1.16 OB-61 part 5: content object tracking and the hourly cleanup (implemented and verified 2026-12-10; merged into `main` by PR #7 at `7366b6e`; not deployed; grants PROPOSED / NOT APPROVED FOR DEPLOYMENT)

**Problem.** A stored object and its `content.version_assets` row are written by two systems. A failed, cancelled,
ambiguous (§ PROJECT_STATUS "OB-61 part 4") or uncommitted operation can leave a private object that no row
references. It is never served, but it is never removed either.

**Database (migration `20261209192503_Content_AssetObjects`, SQL in `…_Content_AssetObjects.Sql.cs`).**
`content.asset_objects` (one row per storage key, outside the EF model; Decision I3 holds because Application sees only
purpose-built interfaces) has the states `Pending` → `Attached` → `Released` → `Deleting` → `Deleted` → `Purging`, plus
`Quarantined`. Existing files are backfilled as `Attached`. The migration first takes `LOCK TABLE
content.version_assets IN SHARE ROW EXCLUSIVE MODE` (review fix M2), held until its transaction commits, so no asset row
can be written between the backfill and the triggers.
- A guard trigger refuses key changes, every change of a `Quarantined` row (permanent; never deleted automatically),
  any transition outside the state machine, and any DELETE except of a `Purging` row.
- **Reservation** (`reserve_asset_object`, its own committed statement, BEFORE the object is written): `Pending`, expiry
  = database clock + the operation's remaining time (more than 0, at most 4 h).
- **Attach** (AFTER INSERT trigger on `version_assets`): `Pending` → `Attached` only while `expires_at >
  clock_timestamp()`; otherwise SQLSTATE `LPA01`, so the transaction rolls back (`ContentAssetReservationExpiredException`, 503).
  **Release** (AFTER DELETE trigger): `Attached` → `Released`, otherwise `LPA02`. Both run in the caller's transaction.
- **Cleanup claim** (`claim_asset_objects`, 1–10 rows, `FOR UPDATE OF o SKIP LOCKED`, fresh claim id, 15-minute
  lease): expired reservations (30 minutes after `expires_at`), releases older than 10 minutes, ended leases, and
  tombstones past `purge_after`. Each row must have no asset row. Completions are fenced by the claim id. After the
  first delete a tombstone (`Deleted`, `purge_after` = +24 h) stays. The second delete then removes the row.
  `quarantine_inconsistent_asset_objects` quarantines a `Pending` or `Released` key that has an asset row.
- **Retire before the write** (review fix M1, owner decision 2026-12-10; `retire_unwritten_asset_object`):
  `Pending` → `Deleted` (a tombstone, `purge_after` = +24 h) only for a `Pending` key without an asset row, so a
  claimed, attached or quarantined row is never touched. The storage-write boundary is the call of
  `IFileStore.WriteAsync` (`ContentUploadWrite`): the API retires the reservation only when the upload is refused
  before that call, while the leading 12 bytes are read (empty body, wrong signature, a failed, timed-out or
  cancelled read). From the call on it never retires, whatever happens (an oversized body, a later read failure, a
  storage failure or cancellation); the normal expiry and two-pass cleanup apply.
- **Security:** all eleven functions (reserve, attach, release, quarantine, retire unwritten, complete release,
  consistency check, claim, complete delete, complete purge, record failure) are `SECURITY DEFINER`, owned by `lp_schema_owner`, with `SET
  search_path = pg_catalog, pg_temp`, schema-qualified references and `REVOKE ALL … FROM PUBLIC`. Neither `lp_api` nor
  `lp_worker` has any privilege on the table. `lp_api` may EXECUTE reserve, quarantine, retire unwritten and complete release; `lp_worker`
  the other five callable functions, plus `USAGE` on `content`. Error codes recorded by the Worker are fixed
  (`^[a-z0-9_.-]{1,64}$`), never messages.

**Operation deadlines (owner decision 2026-12-10; `ContentOperationBudget`, checked at start-up).** Each stage has its
own enforced limit; the deadline is their sum plus slack, and the reservation lifetime is the time left.

| Operation | Deadline | Stages |
|---|---|---|
| Upload | 45 min | check 60 s, reservation 15 s, body 30 min (`DeadlineReadStream` abandons a stalled read), R2 PUT 360 s, read-back 60 s, attach 120 s: 40 min 15 s |
| Version copy (≤ 20 files, sequential) | 3 h 30 min | check 60 s; per file reservation 15 s, source 150 s, PUT 360 s, read-back 60 s; commit 120 s: 198 min |

`R2FileStore` pins `RetryMode.Standard` (3 attempts × 100 s + 2 × 20 s backoff = 340 s ≤ 360 s, a test checks the
arithmetic) and throws `FileStoreConflictException` (a `FileStoreUnavailableException`) for different content; the
handlers then quarantine the key. A refused or known-uncommitted operation deletes its objects inline (10 s each). When
a commit's outcome is unknown, nothing is deleted inline: the object is either attached or cleaned up later.

**Worker (`AssetObjectCleanupJob` → `CleanUpAssetObjectsHandler`; `AssetObjectCleanupSettings`, validated).** The job
is hourly with no automatic retry, and its failures are sanitized like the outbox job's (`WorkerJobFailedException`).
A run makes a consistency check (10 s), then at most one batch of at most 10 rows. The batch starts only if the 180 s run
deadline still covers a worst-case batch: claim 10 s + 10 × (delete 10 s + completion 5 s) = 160 s, so a run takes at
most 170 s, ≤ lease / 5 and ≤ invisibility timeout / 5. A failed or timed-out delete records `timeout`,
`storage_unavailable`, `io` or `access_denied`, and the row recovers through its lease. Any database error ends the run
(fail closed). Logs carry counts only. Throughput: at most 10 rows an hour (240 a day); every orphan takes two passes,
so about 120 orphans a day are fully removed. There is no bucket listing, `WorkerCount` stays 1, and the outbox job is
unchanged.

**Deployment order (M2).** The migration is not compatible with API instances that do not reserve keys: after it, their
uploads are refused (`LPA01`), and while it runs it blocks every write to `content.version_assets`. Therefore: (1) stop
every old API instance; (2) apply the migration; (3) deploy and start the API version that reserves keys. This is
not a zero-downtime change. Not done yet: the migration has not been applied to any persistent database; it first
needs the migration runner (M2), a verified backup and deployment procedure, and owner approval of both grant scripts.

**Not verified / open.**
- **A1:** R2 stores an aborted upload within 30 minutes or never. This is Cloudflare behaviour and cannot be verified
  offline; the 24-hour second delete covers late writes inside that window.
- **A6:** a Cloudflare proxy's origin timeout may cut long copies; a separate production-readiness decision.
- **Docker verification (2026-12-10):** the full backend integration suite (database lifecycle, roles, flows, Worker
  composition) passed in disposable Testcontainers databases: 1877 passed, 0 failed, 6 skipped (1883); the skips are
  the live R2 smoke tests L1–L6 (`LP_R2_LIVE` not set). Four stale test expectations were corrected first (migration
  history 14 → 15, `content` tables 5 → 6, boolean text `t` → `true`, and the Worker's intended `USAGE` on
  `content`, still without table access).
- **Not covered end to end:** the M1 retirement through the API and the M2 lock against a concurrent writer have no
  Docker test; they rest on unit tests, the migration SQL test, and a throwaway local PostgreSQL 18 cluster (which
  also exercised the SQL, the trigger races and both grant scripts). Real R2 compatibility is unverified (the live
  smoke test is pending), and the migration has not been applied to any real database.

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
