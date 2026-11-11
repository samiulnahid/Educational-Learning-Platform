# Current Project State (snapshot 2026-11-07)

> **SUPERSEDED — historical snapshot of 2026-11-07.** This file is kept unchanged as the record of the state at the S1 pause, after S1.8b A1. It is **not** the current state: since then S1 was committed locally (`ec84724`), S1.8b A2–A5 were completed (migration applied, SuperAdmin bootstrapped, real-API and signed-in checks) and A6 started. For the current state, see [PROJECT_STATUS.md](../../PROJECT_STATUS.md) ("S1.8b") and [NEXT_STEPS.md](NEXT_STEPS.md).

_Recorded at the S1 pause, after S1.8b A1, with read-only commands. Re-verify anything here before acting on it: the state can change after this date._

## 0. The facts that matter most

- **The database has 0 users.** No SuperAdmin exists.
- **The SuperAdmin bootstrap has NOT been performed.** The API's User Secrets contain no `Bootstrap:SuperAdmin:*` keys.
- **`20261105062942_Identity_SessionSecurityStamp` is still pending:** it is not applied to the local database.
- **No A2 migration has been applied.**
- **No S1.8b operational verification has been completed beyond A1.** The real API has never served a signed-in request.
- **All S1 work (S1.1–S1.8) is uncommitted:** HEAD is still the F4 checkpoint. Losing the working tree would lose S1.

## 1. Git

| Item | Value |
|---|---|
| Branch | `main` (tracking `origin/main`) |
| HEAD | `2c89caa4318dc3ac5e149869d705ab1cf029a592` (`docs: correct source control checkpoint status`) |
| `origin/main` (local ref) | `2c89caa…`: level with HEAD (not re-fetched; no network Git operation was run) |
| Working tree | **Dirty:** 84 tracked changes (83 modified, 1 deleted) and 264 untracked files, before the handover files were added. `git diff --stat`: 84 files changed, 5,534 insertions, 580 deletions |
| Stashes | none |
| Line-ending notice | `AppDbContextModelSnapshot.cs` has CRLF in the working copy; Git will normalize it to LF when it is staged (`.gitattributes`: `* text=auto eol=lf`). Notice only, not an error |
| Last commits | `2c89caa` checkpoint correction · `46e2076` checkpoint after F4 · `4803974` F4.6 · `dd37f37` F4.5 · `7604ebe` F4.1–F4.4 |

The handover itself adds (untracked): `docs/handover/*.md` (6 files), and it modifies `PROJECT_STATUS.md`, `docs/modules/module-roadmap.md` and `docs/modules/security-zone.md` (status lines only).

### 1.1 Tracked changes (`git status --porcelain`, before the handover)

- `.env.example` (modified)
- `PROJECT_STATUS.md` (modified)
- `README.md` (modified)
- `backend/Directory.Packages.props` (modified)
- `backend/README.md` (modified)
- `backend/src/LearningPlatform.API/Common/ApiControllerBase.cs` (modified)
- `backend/src/LearningPlatform.API/Common/Cors/CorsExtensions.cs` (modified)
- `backend/src/LearningPlatform.API/Common/Extensions/ServiceCollectionExtensions.cs` (modified)
- `backend/src/LearningPlatform.API/Common/Extensions/WebApplicationExtensions.cs` (modified)
- `backend/src/LearningPlatform.API/Common/Security/HttpCurrentUser.cs` (modified)
- `backend/src/LearningPlatform.API/LearningPlatform.API.csproj` (modified)
- `backend/src/LearningPlatform.API/Program.cs` (modified)
- `backend/src/LearningPlatform.API/Resources/ErrorMessages.bn.resx` (modified)
- `backend/src/LearningPlatform.API/Resources/ErrorMessages.resx` (modified)
- `backend/src/LearningPlatform.API/appsettings.Development.json` (modified)
- `backend/src/LearningPlatform.API/appsettings.json` (modified)
- `backend/src/LearningPlatform.Application/Common/Abstractions/IAppDbContext.cs` (modified)
- `backend/src/LearningPlatform.Application/Common/Abstractions/ICurrentUser.cs` (modified)
- `backend/src/LearningPlatform.Application/Common/Results/Error.cs` (modified)
- `backend/src/LearningPlatform.Application/DependencyInjection.cs` (modified)
- `backend/src/LearningPlatform.Application/LearningPlatform.Application.csproj` (modified)
- `backend/src/LearningPlatform.Domain/Common/AuditableEntity.cs` (modified)
- `backend/src/LearningPlatform.Infrastructure/DependencyInjection.cs` (modified)
- `backend/src/LearningPlatform.Infrastructure/LearningPlatform.Infrastructure.csproj` (modified)
- `backend/src/LearningPlatform.Infrastructure/Persistence/AppDbContext.cs` (modified)
- `backend/src/LearningPlatform.Infrastructure/Persistence/Interceptors/AuditableEntityInterceptor.cs` (modified)
- `backend/src/LearningPlatform.Infrastructure/Persistence/Migrations/AppDbContextModelSnapshot.cs` (modified)
- `backend/src/LearningPlatform.Worker/Common/SystemCurrentUser.cs` (modified)
- `backend/src/LearningPlatform.Worker/Program.cs` (modified)
- `backend/src/LearningPlatform.Worker/appsettings.Development.json` (modified)
- `backend/src/LearningPlatform.Worker/appsettings.json` (modified)
- `backend/tests/LearningPlatform.IntegrationTests/Infrastructure/ApiFactory.cs` (modified)
- `backend/tests/LearningPlatform.IntegrationTests/Infrastructure/ContainersApiFactory.cs` (modified)
- `backend/tests/LearningPlatform.IntegrationTests/Platform/LocalizationTests.cs` (modified)
- `backend/tests/LearningPlatform.IntegrationTests/Platform/ValidationTests.cs` (modified)
- `backend/tests/LearningPlatform.UnitTests/Architecture/LayerDependencyTests.cs` (modified)
- `docs/api/README.md` (modified)
- `docs/architecture/backend-architecture.md` (modified)
- `docs/architecture/database-design-principles.md` (modified)
- `docs/architecture/frontend-architecture.md` (modified)
- `docs/architecture/localization.md` (modified)
- `docs/architecture/system-overview.md` (modified)
- `docs/modules/module-roadmap.md` (modified)
- `docs/modules/security-zone.md` (modified)
- `frontend/README.md` (modified)
- `frontend/messages/bn/auth.json` (modified)
- `frontend/messages/bn/navigation.json` (modified)
- `frontend/messages/bn/public.json` (modified)
- `frontend/messages/en/auth.json` (modified)
- `frontend/messages/en/navigation.json` (modified)
- `frontend/messages/en/public.json` (modified)
- `frontend/next.config.ts` (modified)
- `frontend/package-lock.json` (modified)
- `frontend/package.json` (modified)
- `frontend/playwright.config.ts` (modified)
- `frontend/scripts/ports.mjs` (modified)
- `frontend/src/app/[locale]/(auth)/forgot-password/page.tsx` (modified)
- `frontend/src/app/[locale]/(auth)/login/page.tsx` (modified)
- `frontend/src/app/[locale]/(auth)/register/page.tsx` (modified)
- `frontend/src/app/[locale]/(auth)/reset-password/page.tsx` (modified)
- `frontend/src/app/[locale]/(public)/page.tsx` (modified)
- `frontend/src/app/[locale]/admin/layout.tsx` (modified)
- `frontend/src/app/[locale]/marketing/layout.tsx` (modified)
- `frontend/src/app/[locale]/providers.tsx` (modified)
- `frontend/src/app/[locale]/student/layout.tsx` (modified)
- `frontend/src/components/layouts/language-switcher.tsx` (modified)
- `frontend/src/components/layouts/panel-shell.tsx` (modified)
- `frontend/src/components/layouts/panel-topbar.tsx` (modified)
- `frontend/src/components/layouts/public-header.tsx` (modified)
- `frontend/src/components/layouts/public-mobile-nav.tsx` (modified)
- `frontend/src/config/navigation.ts` (modified)
- `frontend/src/features/auth/components/auth-unavailable-notice.tsx` (deleted)
- `frontend/src/i18n/formats.ts` (modified)
- `frontend/src/i18n/request.ts` (modified)
- `frontend/src/lib/api/client.ts` (modified)
- `frontend/src/lib/api/schema.ts` (modified)
- `frontend/src/lib/api/server.ts` (modified)
- `frontend/src/lib/auth/roles.ts` (modified)
- `frontend/src/proxy.ts` (modified)
- `frontend/tests/e2e/i18n-content.spec.ts` (modified)
- `frontend/tests/e2e/i18n.spec.ts` (modified)
- `frontend/tests/e2e/proxy.spec.ts` (modified)
- `frontend/tests/e2e/smoke.spec.ts` (modified)
- `frontend/tests/e2e/support/i18n.ts` (modified)

### 1.2 Untracked paths (`git status --porcelain`, directories collapsed; 264 files in total, before the handover)

- `backend/src/LearningPlatform.API/Common/Commands/`
- `backend/src/LearningPlatform.API/Common/Cors/FrontendOrigins.cs`
- `backend/src/LearningPlatform.API/Common/ErrorHandling/ProblemDetailsContentTypeFilter.cs`
- `backend/src/LearningPlatform.API/Common/RateLimiting/`
- `backend/src/LearningPlatform.API/Common/Security/Authentication/`
- `backend/src/LearningPlatform.API/Common/Security/Authorization/`
- `backend/src/LearningPlatform.API/Common/Security/Csrf/`
- `backend/src/LearningPlatform.API/Common/Security/ForwardedHeadersSetup.cs`
- `backend/src/LearningPlatform.API/Common/Security/HttpCurrentUserProfile.cs`
- `backend/src/LearningPlatform.API/Common/Security/HttpRequestContext.cs`
- `backend/src/LearningPlatform.API/Common/Security/SecurityHeadersMiddleware.cs`
- `backend/src/LearningPlatform.API/Controllers/V1/Identity/`
- `backend/src/LearningPlatform.Application/Common/Abstractions/IRequestContext.cs`
- `backend/src/LearningPlatform.Application/Common/Abstractions/ITransactionRunner.cs`
- `backend/src/LearningPlatform.Application/Common/Auditing/`
- `backend/src/LearningPlatform.Application/Common/Email/`
- `backend/src/LearningPlatform.Application/Common/Paging/`
- `backend/src/LearningPlatform.Application/Common/Privacy/`
- `backend/src/LearningPlatform.Application/Identity/`
- `backend/src/LearningPlatform.Contracts/Identity/`
- `backend/src/LearningPlatform.Domain/Audit/`
- `backend/src/LearningPlatform.Domain/Common/IAuditable.cs`
- `backend/src/LearningPlatform.Domain/Identity/`
- `backend/src/LearningPlatform.Infrastructure/Auditing/`
- `backend/src/LearningPlatform.Infrastructure/Email/`
- `backend/src/LearningPlatform.Infrastructure/Identity/`
- `backend/src/LearningPlatform.Infrastructure/Persistence/Configurations/Audit/`
- `backend/src/LearningPlatform.Infrastructure/Persistence/Configurations/Identity/`
- `backend/src/LearningPlatform.Infrastructure/Persistence/Configurations/Platform/DataProtectionKeyConfiguration.cs`
- `backend/src/LearningPlatform.Infrastructure/Persistence/Migrations/20261105013537_Identity_Initial.Designer.cs`
- `backend/src/LearningPlatform.Infrastructure/Persistence/Migrations/20261105013537_Identity_Initial.cs`
- `backend/src/LearningPlatform.Infrastructure/Persistence/Migrations/20261105062942_Identity_SessionSecurityStamp.Designer.cs`
- `backend/src/LearningPlatform.Infrastructure/Persistence/Migrations/20261105062942_Identity_SessionSecurityStamp.cs`
- `backend/src/LearningPlatform.Infrastructure/Persistence/TransactionRunner.cs`
- `backend/src/LearningPlatform.Infrastructure/Platform/DataProtection/`
- `backend/src/LearningPlatform.Worker/Common/SystemCurrentUserProfile.cs`
- `backend/src/LearningPlatform.Worker/Common/SystemRequestContext.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Identity/`
- `backend/tests/LearningPlatform.IntegrationTests/Infrastructure/CapturingEmailSender.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Infrastructure/TestAccounts.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Infrastructure/TestCertificates.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Infrastructure/TestDatabase.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Infrastructure/TestFrontend.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Infrastructure/TestHostEnvironment.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Infrastructure/TestJwt.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Infrastructure/TestSessions.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Infrastructure/TestTimeProvider.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Persistence/`
- `backend/tests/LearningPlatform.IntegrationTests/Platform/AccountEmailTests.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Platform/ApiCompositionTests.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Platform/DataProtectionCertificateTests.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Platform/DataProtectionRotationTests.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Platform/DataProtectionTests.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Platform/EmailConfigurationTests.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Platform/EmailProbe.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Platform/SecurityHeadersTests.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Platform/WorkerCompositionTests.cs`
- `backend/tests/LearningPlatform.IntegrationTests/Security/`
- `backend/tests/LearningPlatform.UnitTests/Application/Common/AuditEventAndPrivacyTests.cs`
- `backend/tests/LearningPlatform.UnitTests/Application/Common/AuditRedactorTests.cs`
- `backend/tests/LearningPlatform.UnitTests/Application/Identity/`
- `backend/tests/LearningPlatform.UnitTests/Domain/Audit/`
- `backend/tests/LearningPlatform.UnitTests/Domain/Identity/`
- `backend/tests/LearningPlatform.UnitTests/TestSupport/`
- `frontend/messages/bn/account.json`
- `frontend/messages/en/account.json`
- `frontend/playwright.api.config.ts`
- `frontend/playwright.unit.config.ts`
- `frontend/src/app/[locale]/(auth)/accept-invitation/`
- `frontend/src/app/[locale]/admin/security/`
- `frontend/src/app/[locale]/marketing/security/`
- `frontend/src/app/[locale]/student/security/`
- `frontend/src/features/account/`
- `frontend/src/features/auth/components/forgot-password-form.tsx`
- `frontend/src/features/auth/components/login-form.tsx`
- `frontend/src/features/auth/components/token-password-form.tsx`
- `frontend/src/features/auth/components/user-menu.tsx`
- `frontend/src/features/auth/lib/`
- `frontend/src/features/auth/queries.ts`
- `frontend/src/features/auth/schemas/`
- `frontend/src/lib/auth/browser-auth.ts`
- `frontend/src/lib/auth/constants.ts`
- `frontend/src/lib/auth/csrf.ts`
- `frontend/src/lib/auth/forwarded-cookie.ts`
- `frontend/src/lib/auth/refresh.ts`
- `frontend/src/lib/auth/return-to.ts`
- `frontend/src/lib/auth/session-ended.ts`
- `frontend/src/lib/auth/session.server.ts`
- `frontend/src/lib/query-client.ts`
- `frontend/src/services/auth.ts`
- `frontend/src/services/me.ts`
- `frontend/tests/e2e/account-security.spec.ts`
- `frontend/tests/e2e/auth-recovery.spec.ts`
- `frontend/tests/e2e/auth.spec.ts`
- `frontend/tests/e2e/support/stub-api.mjs`
- `frontend/tests/e2e/support/stub.ts`
- `frontend/tests/unit/`

## 2. Project folder and architecture

- **Root:** `D:\My Dream\Educational-Learning-Platform` (renamed 2026-11-03; project/solution name `LearningPlatform`).
- **Monorepo:** `frontend/` (Next.js 16.4.4, React 19, TypeScript, Tailwind 4, shadcn/ui, next-intl, TanStack Query, React Hook Form + Zod), `backend/` (ASP.NET Core, .NET 10, SDK 10.0.114, Clean Architecture, modular monolith), `infrastructure/docker/compose.yaml`, `docs/`, `database/`.
- **Backend projects (exactly 8):** Domain, Contracts, Application, Infrastructure, API, Worker, UnitTests, IntegrationTests. Dependency rules: CLAUDE.md §4, enforced by `LayerDependencyTests`.
- **Implemented modules:** Foundation F0–F4; Security S1.1–S1.8 (details: [S1_FINAL_HANDOVER.md](S1_FINAL_HANDOVER.md)). No business module (Learning, Subscription) has started.

## 3. Database and migrations

| Item | Value |
|---|---|
| Project database | Docker PostgreSQL **18.6**, container `learning-platform-postgres-1`, database `learning_platform`, user `lp_app`, host `127.0.0.1:5433` |
| **Not** the project database | The Windows service `postgresql-x64-18` on port **5432** (listening; never touch it) |
| Applied migrations | `20261104040248_Platform_AddLanguagesAndSettings`, `20261105013537_Identity_Initial` (both 10.0.14) |
| **Pending migration** | `20261105062942_Identity_SessionSecurityStamp` (adds `identity.sessions.security_stamp_hash`; **required before any real sign-in**) |
| Rows | `identity.roles` 4 · `platform.languages` 2 · `platform.settings` 1 · `platform.data_protection_keys` 1 · `__ef_migrations_history` 2 · **all other tables 0 (users 0, sessions 0, refresh_tokens 0, account_tokens 0, audit_logs 0)** |
| Data Protection key ring | 1 key, created 2026-11-05T02:03:22Z, expires 2027-02-03T02:03:22Z (90-day default) |
| Re-check during this handover | Snapshot byte-identical to the A1 baseline (write counters ins/upd/del 921/96/0) |

**Backups (outside the repository, never commit them):**

| File | Size | SHA256 | Purpose |
|---|---|---|---|
| `D:\My Dream\backups\learning-platform\learning_platform-pre-S1.8b-20261107T022454Z.dump` | 33,373 bytes | `799C0A7D8D5D1A1727710531BE84506F461C8D4197BCC9FA85E6C35627D0859D` | A1 verified backup (pre-A2) |
| `D:\My Dream\backups\learning-platform\S1.8b-migration-Identity_Initial-to-Identity_SessionSecurityStamp.sql` | 786 bytes | `B9F9AE776B396C7AF9BFFACF37B8D955D7EA51B783B4A87335168EAF74D88FC0` | Migration SQL for review (not applied) |
| `%USERPROFILE%\.learning-platform\backups\learning_platform_before_identity_initial_20261105-075226.dump` | 4,131 bytes | not recorded | Older S1.1 backup (before `Identity_Initial`); superseded by the A1 backup |

Hashes and sizes of the two A1 files were re-verified during this handover and match the A1 report.

## 4. Docker

| Item | Value |
|---|---|
| Docker | Engine 29.9.2, Compose v5.6.1 (Docker Desktop) |
| Compose project | `learning-platform`, file `infrastructure/docker/compose.yaml`, variables from the root `.env` (git-ignored; exists) |
| Services | `postgres` (`postgres:18.6-alpine`), `redis` (`redis:8.10.3-alpine`), `pgadmin` (`dpage/pgadmin4:9.19`, `tools` profile only) |
| Containers at the time of writing | `learning-platform-postgres-1` and `learning-platform-redis-1`: running, healthy, restart policy `unless-stopped`. `learning-platform-pgadmin-1`: exited (137) 3 days before. `naughty_elion` (`hello-world`): exited, unrelated, left alone |
| Volumes | `learning-platform_postgres-data` (mounted at `/var/lib/postgresql`), `learning-platform_redis-data` (`/data`), `learning-platform_pgadmin-data`. **Never delete them** |
| After the handover shutdown | **Stopped** with `npm run infra:stop` (2026-11-07 03:08 UTC, exit 0, clean PostgreSQL shutdown). Containers and all volumes kept. Start again with `npm run infra:up` ([DOCKER_AND_LOCAL_ENVIRONMENT.md](DOCKER_AND_LOCAL_ENVIRONMENT.md) §8–§9) |

## 5. Ports

| Purpose | Port | Source |
|---|---|---|
| PostgreSQL (Docker) | `127.0.0.1:5433` | `.env` `POSTGRES_PORT`, compose default |
| Redis (Docker) | `127.0.0.1:6379` | `.env` `REDIS_PORT` |
| pgAdmin (optional) | `127.0.0.1:5050` | `.env` `PGADMIN_PORT`, `tools` profile |
| API | `http://localhost:15080` (profile `https` adds `https://localhost:15443`) | `launchSettings.json` |
| Frontend dev server | `http://localhost:15300` | `frontend/scripts/ports.mjs` (`PORT`) |
| Frontend e2e server | `http://localhost:15400` | `frontend/scripts/ports.mjs` (`E2E_PORT`) |
| Test-only stub API (e2e) | `127.0.0.1:15480` | `STUB_API_PORT` |
| Windows PostgreSQL (not ours) | `5432` | Windows service |

Windows reserves port blocks below 15000 on this machine (PROJECT_STATUS note #12); 5433/6379/5050 could be reserved after a reboot. If a bind fails, override the port in `.env` and update the connection strings.

## 6. Secrets, User Secrets and certificates (names only, no values)

| Location | Keys present (values never printed) |
|---|---|
| API User Secrets | `ConnectionStrings:Postgres`, `ConnectionStrings:Redis`, `Jwt:SigningKey`, `DataProtection:Certificate:Path`, `DataProtection:Certificate:Password`. **No `Bootstrap:SuperAdmin:*` keys** |
| Worker User Secrets | `DataProtection:Certificate:Path`, `DataProtection:Certificate:Password` only. **No connection strings**: the Worker cannot start from User Secrets alone (known since S1.1) |
| Data Protection certificate (`.pfx`) | Exists, **outside the repository** (path in User Secrets). API and Worker use the same one |
| Root `.env` | Exists, git-ignored (Compose variables) |
| `frontend/.env.local` | Exists, git-ignored |
| Tracked `.pfx`/`.pem`/`.key`/`.env` files | none |

Preserve all of these. Never print, rotate or delete them without explicit approval.

## 7. Test verification history (recorded, not re-run here)

| Date | Step | Backend `dotnet test` | Frontend |
|---|---|---|---|
| 2026-11-05 | S1.1 | 121 passed | `test:e2e` 120 / 3 skipped; `test:e2e:api` 5 |
| 2026-11-05 | S1.2 | 259 passed | `test:e2e` 120 / 3 skipped |
| 2026-11-05 | S1.3g | 527 passed | `test:e2e` 120 / 3; `test:e2e:api` 5 |
| 2026-11-05 | S1.4a | 542 passed | – |
| 2026-11-06 | S1.4f | 819 passed | – |
| 2026-11-06 | S1.5c | 964 passed | – |
| 2026-11-06 | S1.6d | 1,035 passed | `test:e2e` 120 / 3; `test:e2e:api` 5 |
| 2026-11-06 | S1.7a | – | `test:unit` 53; `test:e2e` 120 / 3; `test:e2e:api` 5 |
| 2026-11-06 | S1.7b | – | `test:unit` 92; `test:e2e` 202 / 3 |
| 2026-11-06 | S1.7c | – | `test:unit` 108; `test:e2e` 260 / 3 |
| 2026-11-07 | S1.7d | – | `test:unit` 115; `test:e2e` 306 / 3 |
| 2026-11-07 | **S1.8 (latest)** | **1,063 passed** (442 unit + 621 integration), build 0 warnings | `npm run check` passed; `test:unit` **115**; `test:e2e` **307 passed, 3 skipped** |

## 8. Authentication readiness

| Capability | Ready? |
|---|---|
| Code for sign-in, refresh, sign-out, CSRF, sessions, reset, invitations, user management | Yes (tested against disposable databases and the stub API) |
| Local database schema for sign-in | **No**: needs `Identity_SessionSecurityStamp` (A2) |
| An account to sign in with | **No**: needs the bootstrap (A3) |
| API start against the local database | Verified for anonymous reads in earlier steps; not started since S1.7a/S1.6d |
| Worker start | Needs its connection strings (User Secrets or process environment variables); a decision for A4 |
| Email in Development | `Email:Delivery = Development` in the API: reset/invitation **links are written to the API log** |

## 9. Bootstrap status

**Not performed.** The bootstrap is a one-shot command (`bootstrap-superadmin`, [backend/README.md](../../backend/README.md#first-superadmin-bootstrap)) that needs the migrated database. It is refused once any SuperAdmin exists. It must be run **by the user, in their own terminal**, typing the password themselves (step A3, after A2 and explicit approval).
