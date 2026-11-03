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

## 5. API Conventions (summary)

- `/api/v{n}/...` uses URL-segment versioning. Resources are plural kebab-case. Current-user resources live under `/api/v1/me/...`.
- JSON uses camelCase, enums as strings, and UTC ISO 8601 dates. Money is `{ amount, currency }`.
- Single resources are returned unwrapped. Lists use `PagedResponse<T>` (`page`, `pageSize` default 20 and max 100, `sort` whitelisted).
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

Follow the module order in `docs/modules/module-roadmap.md` (F → S → L → P). Each module is delivered **end-to-end**: DB → entities/configuration → migration → use cases → API → validation/authorization → frontend → integration → loading/empty/error states → tests → docs. A module is complete only when its backend and frontend work together.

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
