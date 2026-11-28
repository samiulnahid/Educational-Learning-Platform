# CLAUDE.md: LearningPlatform

Permanent instructions for Claude Code sessions on this repository.

> **[`docs/MASTER_INSTRUCTION.md`](docs/MASTER_INSTRUCTION.md) is the primary project specification.** It wins over this file and every other doc. Never edit it unless the user explicitly asks. If a new instruction conflicts with it, name the conflict and ask for clarification instead of assuming.

## 1. Project

An educational learning platform for students from **Class 5 to Class 12**. It covers video lessons, notes, question banks, quizzes, tests, progress tracking, revision, and class-wise subscriptions. It is a **monorepo**: `frontend/` (Next.js) and `backend/` (ASP.NET Core) are developed together.

The project root folder is **`D:\My Dream\Educational-Learning-Platform`**. It was renamed on 2026-11-03 from `Lreaning Platform` (a typo); see `PROJECT_STATUS.md` → "Folder rename". The project and solution name is `LearningPlatform`. Do not rename anything else.

## 2. Before Any Change (every session, every task)

1. Read the complete **`docs/MASTER_INSTRUCTION.md`**.
2. Read **`PROJECT_STATUS.md`** to understand the current implementation status, next step and open decisions.
3. Read the relevant architecture and module docs: `docs/architecture/*.md`, `docs/modules/*.md`, `backend/README.md`, and API docs under `docs/api/`.
4. Inspect the existing frontend, backend, database and infrastructure before implementing anything. This is an existing project: **never recreate** the solution, projects or folders.
5. Do not start a new roadmap step (F2, F3, S1, …) or any future module without the user's explicit approval.

## 2a. Permanent Development Rules (from Master Instruction §1.2)

- `docs/MASTER_INSTRUCTION.md` is the primary project specification.
- Read the complete Master Instruction before starting any new task.
- Read `PROJECT_STATUS.md` to understand the current implementation status.
- Read relevant architecture and module documentation before making changes.
- Understand the existing frontend, backend, database and infrastructure before implementing anything.
- Follow the specified architecture and technology stack.
- Do not introduce unnecessary dependencies, projects, modules or architectural changes.
- Do not replace working implementations unnecessarily.
- Do not implement future modules before receiving approval.
- Never use fake or hardcoded production data.
- Always maintain frontend and backend compatibility.
- Update documentation and project status after completing approved tasks.

If any new instruction conflicts with the Master Instruction, identify the conflict and ask for clarification instead of making assumptions. Completion reports follow Master Instruction Part 18. Never claim a test or operation succeeded without actually running and verifying it.

## 3. Technology Stack (fixed)

| Layer | Technology |
|---|---|
| Frontend | Next.js (App Router), React, TypeScript (strict), Tailwind CSS, shadcn/ui, TanStack Query, React Hook Form + Zod |
| Backend | ASP.NET Core Web API, C#, Clean Architecture, Modular Monolith |
| Target framework | **net10.0 (.NET 10 LTS)**. It is set once in `backend/Directory.Build.props`, and the SDK is pinned to 10.0.114 in `backend/global.json`. Never set a TargetFramework in individual `.csproj` files. |
| Data | PostgreSQL, EF Core + Npgsql (writes/CRUD), Dapper (selected optimized reads only) |
| Validation | FluentValidation (backend is the authority); Zod mirrors it on the frontend |
| Caching / jobs | Redis; Hangfire (PostgreSQL storage) hosted in `LearningPlatform.Worker` |
| Infra | Docker, Docker Compose; Cloudflare (DNS/CDN/WAF), Cloudflare Stream for video |
| Tests | xUnit, NetArchTest, WebApplicationFactory (+ Testcontainers from F3), Playwright, k6 |
| Identity | ASP.NET Core Identity, **isolated in Infrastructure** (from S1); our own roles/permissions; JWT access cookie + rotating refresh tokens; ASP.NET Core Antiforgery |
| Localization | Bangla (`bn`) and English (`en`): `next-intl` (frontend), ASP.NET Core request localization + `IStringLocalizer` resources (backend); implemented in F4 (reference: `docs/architecture/localization.md`) |

Do not introduce packages beyond what a task needs. All NuGet versions live in `backend/Directory.Packages.props` (central package management), so `.csproj` files reference packages **without versions**.

## 4. Backend Architecture Rules

**Exactly eight projects. Never add, remove or duplicate a project.** New modules are folders inside these projects.

| Project | May reference |
|---|---|
| LearningPlatform.Domain | nothing (BCL only) |
| LearningPlatform.Contracts | nothing (BCL only) |
| LearningPlatform.Application | Domain, Contracts |
| LearningPlatform.Infrastructure | Application, Domain |
| LearningPlatform.API | Application, Infrastructure, Contracts |
| LearningPlatform.Worker | Application, Infrastructure |
| LearningPlatform.UnitTests | Domain, Application, Contracts |
| LearningPlatform.IntegrationTests | API, Infrastructure, Contracts |

These rules are enforced by `tests/LearningPlatform.UnitTests/Architecture/LayerDependencyTests.cs`. They implement Master Instruction §5.1. The only additions are the edges to the dependency-free `Contracts` assembly (API DTOs); the reasons are in `backend-architecture.md` §4.1. Do not change project references without approval.

**Persistence: Decision I3 (approved, binding for every database-dependent module).** Full text: `docs/architecture/backend-architecture.md` §6.1.

- Application **must not depend on EF Core** and must not access a `DbContext`, `DbSet<T>`, EF `IQueryable` or Dapper.
- Each module defines **purpose-built** persistence interfaces in Application (`I<Entity>Repository`, `I<Module>ReadQueries`), with only the methods its use cases need. Infrastructure implements them with EF Core or Dapper.
- **No generic repositories** (`IRepository<T>`).
- `IAppDbContext` is only the unit of work (`SaveChangesAsync`). It must never expose `DbSet<T>`/`IQueryable`. Its obsolete XML comment is corrected in the first database-dependent module.

- **Feature-based organization:** use the same module name in every project, then group by use case, e.g. `Application/Academic/Classes/CreateClass/`. There are no global `Services/` or `Repositories/` folders.
- Plain handler classes registered in DI. MediatR is not adopted.
- Modules talk through Application-level interfaces (e.g. `IClassAccessService`), never through another module's internals.
- One `AppDbContext`, with one PostgreSQL **schema per module** and snake_case naming. Migrations go in `Infrastructure/Persistence/Migrations`.
- Controllers are attribute-routed and derive from `ApiControllerBase`, under `API/Controllers/V1/<Module>/`.

Full details: `docs/architecture/backend-architecture.md`, `docs/architecture/database-design-principles.md`.

## 4a. Security Rules (approved 2026-11-04; full design in `docs/modules/security-zone.md`)

- **The backend is the only security boundary.** Frontend menus, route guards and language never grant access.
- **Identity:**
  - ASP.NET Core Identity stays inside Infrastructure. Domain and Application never reference `Microsoft.AspNetCore.Identity*`; they use purpose-built interfaces.
  - Exactly one identity system and one role/permission system: `AppDbContext` uses `IdentityUserContext`, and Identity's role tables are not used.
- **Roles:**
  - Exactly four fixed roles (SuperAdmin, AcademicAdmin, Marketing, Student) and one role per user (`users.role_id`). No custom roles.
  - Marketing Layer 1/2 is `MarketingProfile.Layer`, never a role.
  - **Per-role delegation (OB-59, 2026-11-19):** each delegable permission names the roles it may go to, and the database enforces it. Academic (and future content) permissions go to AcademicAdmin only; Marketing gets only marketing permissions; never weaken this to a global flag.
- **Account statuses:** `Active`, `Suspended`, `Blocked`, `Disabled`. Lockout is separate. Leaving `Active` revokes sessions immediately.
- **Tokens:** refresh tokens and account tokens (reset, verification, invitation) are stored hashed, expire, are single-use, and are consumed atomically. Tokens never appear in API responses or logs.
- **Cookie authentication** always uses anti-forgery tokens plus `Origin`/`Referer` validation. CORS is not CSRF protection.
- **Secure by default:** every endpoint requires an authenticated session unless it is explicitly listed as anonymous.
- **Scope checks:** use ids from the session, never trust ids from the client, and return 404 outside the caller's scope.
- **The last active SuperAdmin is protected.** The SuperAdmin role is assigned only by the bootstrap command.
- **Audit events** are written in the same transaction as the change, with secrets removed. Audit logs are append-only.
- **Business Vision Expansion (approved 2026-11-19; Master Instruction Part 22; design in `docs/architecture/student-access-and-registration.md`):**
  - Public Student self-registration is allowed. It supersedes D11/S1-E. It creates **Student accounts only**, requires email verification, and uses rate limits and risk-based bot protection. Invitations and Admin-created accounts remain.
  - A **declared** class is never an entitlement. Students get only Admin-**approved** class access, possibly several classes. Marketing never changes a Student's approved class or entitlement.
  - **Premium content needs BOTH** approved class access **and** an active subscription entitlement: two independent checks. Designated public/free content is the exception. **Free preview lessons (owner requirement, 2026-11-25)** are an exception to the entitlement check only: they still need approved class access, an active account and a verified email, and a preview designation never grants other lessons or the course.
  - Minors: data minimization and age-appropriate notices. The guardian-consent policy is behind legal gate LG-1. **Never claim legal compliance.**
  - Registration and recruitment never generate commission; attribution is immutable once locked.
  - Never invent prices, commission percentages, payment providers, refund periods, payout schedules, device limits, RPO/RTO targets or legal claims. Open business choices (OB-1…OB-56, index in `docs/architecture/business-modules.md` §6) go to the owner.
  - The **16 security and business invariants** (Master Instruction §22.12; enforcement and tests in `business-modules.md` §4) apply to every module. Key ones: payment callbacks never grant access before verification; commission comes only from verified eligible sales and is reversed or recovered on refunds; authors never approve their own content; students see only approved, published versions; no duplicate payments, subscriptions, commissions or payouts under retries.
  - Module boundaries: `business-modules.md` §2. Approved milestone plan: `docs/modules/module-roadmap.md` §7 (decision OB-56, Option B, approved 2026-11-25).

## 4b. Localization Rules (Master Instruction Part 21; design in `docs/architecture/localization.md`)

- **Both languages everywhere:** every user-facing text (UI, validation, errors, emails, notifications) exists in Bangla and English, in localization resources. **No hard-coded interface text** in components or handlers.
- **No hard-coded default language:** it is a platform setting. Users can switch, and their preference is stored.
- **Two separate concerns:** interface localization ≠ content localization. Educational content uses translation tables (`<entity>_translations`), never duplicated academic entities.
- **Fallback:** requested language → platform default, and the API reports when it served a fallback. Content is publishable once the platform-default language exists.
- **Language never affects authorization, permissions, class scope or subscription access.**
- **Formatting:** Western digits (0–9) initially, through shared formatting helpers. Unicode NFC input; ICU collation for Bangla sorting.

## 5. API Conventions (summary)

- `/api/v{n}/...` uses URL-segment versioning. Resources are plural kebab-case. Current-user resources live under `/api/v1/me/...`.
- JSON uses camelCase, enums as strings, and UTC ISO 8601 dates. Money is `{ amount, currency }`.
- Single resources are returned unwrapped. Lists use `PagedResponse<T>` (`page`, `pageSize` default 20 and max 100, `sort` whitelisted).
  - **Exception (approved for S2.3):** audit logs use cursor pagination `{ items, nextCursor, pageSize }` (newest first, stable order, integrity-protected cursor, no `totalCount`). Every other list keeps `PagedResponse<T>`.
- Errors are RFC 9457 ProblemDetails with a stable `code` (`<module>.<entity>.<reason>`), plus `traceId` and `correlationId`. Expected failures use `Result`/`Error`, not exceptions.
- Endpoints are secure by default (fallback policy from S1). Public endpoints opt out explicitly.

## 6. C# Conventions

- Use file-scoped namespaces that match folders. Nullable and implicit usings are on. **Warnings are errors.**
- Async all the way, with a `CancellationToken` on every I/O call. Never use `.Result` or `.Wait()`.
- Never use `DateTime.Now`. Inject `TimeProvider` and use UTC `DateTimeOffset`.
- DTOs are `sealed record`s in Contracts. Entities have private setters, and state changes go through methods.
- Map explicitly (no AutoMapper). Reads use `AsNoTracking()` and project with `Select`.
- Name tests `Method_Scenario_ExpectedResult` and structure them as Arrange/Act/Assert.
- Secrets are **never** stored in `appsettings*.json`. Use user-secrets or environment variables (`ConnectionStrings__Postgres`, …).

## 7. Development Workflow

Follow the approved milestone order in `docs/modules/module-roadmap.md` §7 (decision OB-56, Option B, approved 2026-11-25): F4, S1, S2, L1 and S4 (milestone B) are done; **R** (Student registration) and **C** (governed content, in slices, starting with Student academic browsing) are the next workstreams, each only when its dependencies and approval gates are met; **G3** (backup, disaster recovery, monitoring) and **G4** (terms, privacy, legal review) proceed independently where ready, each separately approved; **D** (P1–P5 Subscription) after R, C and G1; **E** (S3 Marketing) later, and before D's go-live if attribution locks at registration (OB-11); **F** (Zone 7 Commission) after D and E are approved; **H** (launch readiness) last. The earlier order (F4 → S1 → S2 → L1 → S4 → S3 → remaining L → P, approved 2026-11-04) is kept as history in roadmap §2. Functional codes SZ-01…SZ-08 and LZ-01… map onto S1–S4 and L1–L9 (roadmap §1.1). Each module is delivered **end-to-end**: DB → entities/configuration → migration → use cases → API → validation/authorization → frontend → integration → loading/empty/error states → Bangla and English text → tests → docs. A module is complete only when its backend and frontend work together.

For each step:

1. Inspect the existing code and docs, and confirm the step's dependencies are done.
2. Give a brief plan and **wait for approval** before architectural changes.
3. Implement. Do not duplicate entities, endpoints or components.
4. Verify from `backend/`: `dotnet restore`, `dotnet build` (0 warnings), `dotnet test`, and start the API (`dotnet run --project src/LearningPlatform.API --launch-profile http`).
5. Update `docs/modules/<module>.md`, `PROJECT_STATUS.md`, and the architecture docs if conventions changed.
6. Report: what was created, files changed, migrations, APIs, frontend pages, tests run, remaining work, and run commands.

## 8. Restrictions

- Do not delete existing files or make destructive database or configuration changes without explicit approval.
- Do not implement Zone 7 (Marketing & Commission) before Zone 3 is complete and approved. Still record the attribution data listed in roadmap §4.
- The repository is under git, with `origin` on GitHub (`samiulnahid/Educational-Learning-Platform`). Commit or push only when the user asks. Never commit `.env`, secrets or build output.
