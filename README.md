# LearningPlatform

An educational learning platform for students from **Class 5 to Class 12**: video lessons, notes, question banks, quizzes, tests, progress tracking, revision, and class-wise subscriptions.

This repository is a **monorepo**. The Next.js frontend and the ASP.NET Core backend are developed together: open the repository **root folder** in VS Code.

> Status: **Foundation complete, bilingual.** Backend skeleton (F1, .NET 10), frontend foundation (F2), local PostgreSQL + Redis (F3), the frontend ↔ API integration (Step 5) and the Bangla/English localization foundation (F4) are done. No business module has been implemented yet. See [PROJECT_STATUS.md](PROJECT_STATUS.md).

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
├── package.json        developer shortcuts (no dependencies)
└── .vscode/            settings, recommended extensions, tasks, debug configurations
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
- [Localization](docs/architecture/localization.md): Bangla/English architecture, language routing and cookie, backend localization, tests, known limitations
- [Database Design Principles](docs/architecture/database-design-principles.md)
- [Module Roadmap](docs/modules/module-roadmap.md): module order and dependencies for the Learning, Security and Subscription zones
- [Security Zone](docs/modules/security-zone.md): approved authentication and authorization design (from S1)
- [Message catalogs](frontend/messages/README.md): interface texts, glossary, Bangla review status
- [API reference](docs/api/README.md): current endpoints and conventions
- [Infrastructure](infrastructure/README.md): Docker Compose, pgAdmin, data reset, troubleshooting

## 4. Prerequisites (for development)

| Tool | Version |
|---|---|
| .NET SDK | 10.0.114 or a later 10.0.x (pinned in `backend/global.json`) |
| Node.js | 24.x (LTS) |
| Package manager | npm |
| Docker Desktop | Current stable (runs PostgreSQL and Redis locally) |
| VS Code | Current stable; open the root folder and install the recommended extensions (`.vscode/extensions.json`) |

## 5. Local Ports

All local services use `localhost` (not `127.0.0.1`: CORS compares exact origins).

| Service | URL | Configured in | Override |
|---|---|---|---|
| Frontend dev server | http://localhost:15300 | `frontend/scripts/ports.mjs` | `PORT` |
| Frontend e2e server (Playwright) | http://localhost:15400 | `frontend/scripts/ports.mjs` | `E2E_PORT` |
| API (HTTP) | http://localhost:15080 (Swagger: `/swagger`) | `backend/src/LearningPlatform.API/Properties/launchSettings.json` | `ASPNETCORE_URLS` / `--urls` |
| API (HTTPS, optional profile `https`) | https://localhost:15443 | same | same |
| PostgreSQL (Docker) | localhost:5433 | root `.env` (`POSTGRES_PORT`) | `.env` |
| Redis (Docker) | localhost:6379 | root `.env` (`REDIS_PORT`) | `.env` |
| pgAdmin (Docker, optional) | http://localhost:5050 | root `.env` (`PGADMIN_PORT`) | `.env` |

Why ports above 15000: on the main development machine, Windows' dynamic port range is 1024–15000 and WinNAT reserves blocks inside it (`PROJECT_STATUS.md`, note #12). If you change the frontend ports, add the new origins to the API's `Cors:AllowedOrigins`.

## 6. Getting Started

**One-time setup**

```bash
cp .env.example .env                    # root: Docker settings (placeholders; git-ignored)
cp .env.example frontend/.env.local     # then keep only the "Frontend (Next.js)" section (incl. LOCALE_FALLBACK)
npm --prefix frontend install
# API connection strings (values from your .env), stored outside the repository:
cd backend
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5433;Database=learning_platform;Username=lp_app;Password=<POSTGRES_PASSWORD>" --project src/LearningPlatform.API
dotnet user-secrets set "ConnectionStrings:Redis" "localhost:6379,password=<REDIS_PASSWORD>" --project src/LearningPlatform.API
cd ..
npm run infra:up      # start PostgreSQL + Redis
npm run db:migrate    # apply the EF Core migrations (again after pulling new ones)
```

Also once: create the local **Data Protection certificate** and store its path and password as user secrets for the API and the Worker (PowerShell steps: [backend/README.md → Data Protection certificate](backend/README.md#data-protection-certificate)). Without it, the API and the Worker refuse to start. The Worker has its own user-secret store: to run it, also set its two connection strings (same commands with `--project src/LearningPlatform.Worker`). The API also needs a **JWT signing key** in its user secrets (PowerShell steps: [backend/README.md → JWT signing key](backend/README.md#jwt-signing-key-s13)); without it the API refuses to start.

**Start** (three terminals, from the repository root; the same commands work in PowerShell and Bash)

```bash
npm run infra:up      # PostgreSQL + Redis, waits until healthy
npm run api           # API on http://localhost:15080 (Swagger: /swagger)
npm run web           # frontend on http://localhost:15300
```

Then open http://localhost:15300: it redirects to `/bn` or `/en` (the platform default language, or your browser's). http://localhost:15300/dev/health (development only) checks the API from the Next.js server and from the browser.

**Stop**

- API and frontend: `Ctrl+C` in their terminals.
- Containers: `npm run infra:stop` (data is kept). `npm run infra:down` also removes the containers but keeps the data volumes. Never use `down -v` unless you mean to delete all local data ([infrastructure/README.md](infrastructure/README.md)).

**VS Code** (open the root folder)

- *Tasks: Run Task* → **Dev: full stack** starts the containers, the API and the frontend. Other tasks: `Infra: up/stop/status`, `API: run`, `Frontend: dev`, `Backend: build/test`, `Frontend: check`, `Frontend: e2e smoke`, `Frontend: e2e API integration`, `API: generate frontend types`.
- *Run and Debug* → **Full stack (API + frontend)** debugs the API (.NET) and the Next.js server together; `Frontend: browser (Chrome)` attaches a browser debugger to http://localhost:15300.

**Root scripts** (`package.json`, no dependencies, nothing to install)

| Script | Does |
|---|---|
| `infra:up` / `infra:stop` / `infra:down` / `infra:ps` / `infra:logs` / `infra:pgadmin` | Docker Compose for PostgreSQL, Redis, optional pgAdmin |
| `db:migrate` | Apply the EF Core migrations to the local database (never done automatically) |
| `api` / `worker` | Run the API / the Worker |
| `web` | Frontend dev server |
| `api:types` | Regenerate `frontend/src/lib/api/schema.ts` from the running API |
| `build` | Build the backend and the frontend |
| `check` | Backend build + frontend format, `i18n:check` (message catalogs), lint, typecheck |
| `test` | Backend tests (Docker required) + frontend e2e tests in both languages |
| `test:backend` / `test:frontend` / `test:e2e:api` | Individual suites; `test:e2e:api` needs the API running |

Details: [backend/README.md](backend/README.md), [frontend/README.md](frontend/README.md), [infrastructure/README.md](infrastructure/README.md).
