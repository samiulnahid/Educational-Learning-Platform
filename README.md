# LearningPlatform

An educational learning platform for students from **Class 5 to Class 12**: video lessons, notes, question banks, quizzes, tests, progress tracking, revision, and class-wise subscriptions.

This repository is a **monorepo**. The Next.js frontend and the ASP.NET Core backend are developed together in one VS Code workspace.

> Status: **Foundation**. F0 (repository and docs), F1 (backend skeleton) and F1.1 (.NET 10 migration) are done. No business module has been implemented yet, and the frontend starts in F2. See [PROJECT_STATUS.md](PROJECT_STATUS.md).

---

## 1. Repository Layout

| Folder | Responsibility |
|---|---|
| `frontend/` | Next.js (App Router) + React + TypeScript + Tailwind CSS + shadcn/ui. Public website, Student panel, Admin panel, Marketing panel. |
| `backend/` | ASP.NET Core solution `LearningPlatform.sln` (exactly 8 projects). Clean Architecture, modular monolith. |
| `database/` | Database documentation, clearly-labelled seed/demo data, and operational SQL scripts. EF Core migrations themselves live in the backend Infrastructure project. |
| `infrastructure/` | Dockerfiles, Docker Compose, reverse-proxy/CDN notes, deployment configuration. |
| `docs/` | Architecture, API conventions, module documentation, roadmap. |

```
LearningPlatform/
├── frontend/
├── backend/
├── database/
│   ├── seeds/
│   └── scripts/
├── infrastructure/
│   └── docker/
├── docs/
│   ├── architecture/
│   ├── modules/
│   └── api/
├── README.md
├── PROJECT_STATUS.md
├── .gitignore
├── .gitattributes
├── .editorconfig
├── .env.example
└── LearningPlatform.code-workspace
```

## 2. Technology Stack

| Layer | Technology |
|---|---|
| Frontend | Next.js (App Router), React, TypeScript (strict), Tailwind CSS, shadcn/ui |
| Frontend data/forms | TanStack Query (client-side server state), React Hook Form + Zod |
| Backend | ASP.NET Core Web API, C#, .NET 10 (LTS) |
| Architecture | Clean Architecture, Modular Monolith, feature-based Application layer |
| Database | PostgreSQL, EF Core with Npgsql provider, Dapper for selected optimized reads |
| Validation | FluentValidation |
| Caching | Redis |
| Background jobs | Hangfire (PostgreSQL storage), hosted in `LearningPlatform.Worker` |
| Containers | Docker, Docker Compose |
| Edge | Cloudflare (DNS, CDN, WAF), Cloudflare Stream for video |
| Testing | xUnit, integration tests (WebApplicationFactory + Testcontainers), Playwright, k6 |

## 3. Documentation Index

- [System Overview](docs/architecture/system-overview.md): zones, roles, panels, and how the frontend and backend communicate
- [Backend Architecture](docs/architecture/backend-architecture.md): the 8 projects, dependency rules, API/error/pagination/validation conventions, C# conventions
- [Frontend Architecture](docs/architecture/frontend-architecture.md): structure, data fetching, auth handling, TypeScript/React conventions
- [Database Design Principles](docs/architecture/database-design-principles.md)
- [Module Roadmap](docs/modules/module-roadmap.md): module order and dependencies for the Learning, Security and Subscription zones

## 4. Prerequisites (for development)

| Tool | Version |
|---|---|
| .NET SDK | 10.0.114 or a later 10.0.x (pinned in `backend/global.json`) |
| Node.js | 24.x (LTS) |
| Package manager | npm |
| Docker Desktop | Current stable (runs PostgreSQL and Redis locally) |
| VS Code | Current stable, using the recommended extensions in the workspace file |

## 5. Getting Started

**Backend (available now):** see [backend/README.md](backend/README.md) for configuration, build, test and run commands.

```bash
cd backend
dotnet build
dotnet test
dotnet run --project src/LearningPlatform.API --launch-profile http   # http://localhost:5080/swagger
```

**Full stack (local development, since F3):**

```bash
# 1. Copy the environment template (placeholder values; .env is git-ignored)
cp .env.example .env

# 2. Start PostgreSQL (host port 5433) + Redis (6379)
docker compose -f infrastructure/docker/compose.yaml --env-file .env up -d --wait

# 3. Backend: set ConnectionStrings:Postgres and :Redis once with dotnet user-secrets (backend/README.md), then
cd backend && dotnet run --project src/LearningPlatform.API --launch-profile http

# 4. Frontend
cd frontend && npm install && npm run dev
```

Infrastructure details (pgAdmin, logs, shutdown, data reset, troubleshooting): [infrastructure/README.md](infrastructure/README.md).
