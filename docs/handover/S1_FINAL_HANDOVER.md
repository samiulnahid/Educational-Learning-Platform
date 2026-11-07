# S1 Final Handover (Security Zone, SZ-01 + SZ-02 + SZ-06)

_Written 2026-11-07, at the pause after S1.8b A1. Read with [CURRENT_PROJECT_STATE.md](CURRENT_PROJECT_STATE.md), [S1_SECURITY_DECISIONS.md](S1_SECURITY_DECISIONS.md), [NEXT_STEPS.md](NEXT_STEPS.md) and [SESSION_CONTINUATION_PROMPT.md](SESSION_CONTINUATION_PROMPT.md)._

> **Source of truth.** This file is a summary and index. When it differs from [docs/MASTER_INSTRUCTION.md](../MASTER_INSTRUCTION.md), [PROJECT_STATUS.md](../../PROJECT_STATUS.md), [docs/modules/security-zone.md](../modules/security-zone.md) or the code, those win. Detailed per-milestone history (files, tests, mutation checks, defects found): `PROJECT_STATUS.md`, section "S1: Security Zone".

## 1. Status in one table

| Item | Status |
|---|---|
| S1.1 – S1.8 (implementation) | **Completed and approved** (S1.1–S1.3 on 2026-11-05, S1.4–S1.6 on 2026-11-06, S1.7–S1.8 on 2026-11-07) |
| S1.8b A1 (verified backup, restore test, migration SQL for review) | **Completed 2026-11-07: PASS with concerns** (§4) |
| S1.8b A2 – A6 (migration, bootstrap, real API, signed-in checks, closure) | **Pending, not started** |
| S1 operational closure | **Pending**: requires S1.8b A2–A6 |
| Real signed-in flow against the real API | **Never tested.** Signed-in flows were tested only against the test-only stub API (frontend) and disposable Testcontainers databases (backend) |
| SuperAdmin account | **Does not exist.** The bootstrap has never been run on the local database (0 users) |
| Pending migration | `20261105062942_Identity_SessionSecurityStamp` **is not applied** to the local database |
| Git | **All S1 work is uncommitted** (see [CURRENT_PROJECT_STATE.md](CURRENT_PROJECT_STATE.md) §1) |

## 2. Scope and objectives of S1

S1 delivers the Security Zone core ([security-zone.md](../modules/security-zone.md) §1; roadmap [module-roadmap.md](../modules/module-roadmap.md) Phase 1):

- **SZ-01 User and Role Management:** four fixed roles, account statuses, the SuperAdmin bootstrap, invitations (SuperAdmin → AcademicAdmin in S1), user list, details and status changes.
- **SZ-02 Authentication and Login Security:** sign-in and sign-out, JWT access cookie, rotating refresh tokens, CSRF and Origin checks, lockout and rate limits, password reset, the audit **write path**.
- **SZ-06 Session and Account Security:** session list and revocation, administrator revocation, password change.
- **Frontend:** bilingual (bn/en) sign-in, silent session resume, panel guards, user menu and sign-out, forgot/reset password, invitation acceptance, Profile › Security.

Out of S1 by approved decision: Admin › Users frontend (excluded from S1.7), account deletion, role changes (S2), profile editing, manual unlocking, permission tables (S2/SZ-03), audit viewer (S2/SZ-07), 2FA and full CSP (S2/SZ-08), class scope (S4/SZ-04), marketing hierarchy (S3/SZ-05).

## 3. Completion history S1.1 – S1.8

| Milestone | Delivered | Migration | Final verified tests (as recorded) |
|---|---|---|---|
| S1-00 (2026-11-04/05) | Readiness audit; decisions D1–D18, S1-A–S1-K | – | docs only |
| **S1.1** (2026-11-05) | Identity persistence (`IdentityUserContext`, no Identity role tables), Data Protection keys in PostgreSQL encrypted with an X.509 certificate | `20261105013537_Identity_Initial`, **applied locally** 2026-11-05 after a verified backup | backend 121 passed |
| **S1.2** (2026-11-05) | SuperAdmin bootstrap command mode, `IAuditLog` write path with redaction | none | backend 259 passed |
| **S1.3** (2026-11-05, S1.3a–g) | JWT (HS256, `kid`, rotation), CSRF + Origin, PostgreSQL session validation on every request, sign-in, refresh rotation with replay detection, sign-out, permissions catalog, `/me`, rate limits, trusted proxies | `20261105062942_Identity_SessionSecurityStamp` (**verified in containers only, not applied locally**) | backend 527 passed |
| S1.4a (2026-11-05) | Data Protection certificate rotation (previous certificates decrypt only) | none | backend 542 passed |
| **S1.4c–f** (2026-11-06) | Hashed single-use account tokens, `IEmailSender` (Disabled/Development), password reset, invitations | none | backend 819 passed |
| **S1.5** (2026-11-06) | `GET /users`, `GET /users/{id}`, `POST /users/{id}/status` | none | backend 964 passed |
| **S1.6** (2026-11-06) | `/me/sessions` list/revoke, revoke-others, admin revoke, `PUT /me/password` | none | backend 1,035 passed |
| **S1.7** (2026-11-06/07, a–d) | Frontend auth foundation, sign-in and resume, panel guards, recovery pages, Profile › Security | none | `test:unit` 115, `test:e2e` 306 passed / 3 skipped |
| **S1.8** (2026-11-07) | DB-ordered multi-session locking, minimal security headers, `application/problem+json` everywhere, `replacedSessionIds` in audit | none | see §8 |

## 4. S1.8b A1 (completed 2026-11-07)

Read-only on the working database. Nothing was applied, restored into the working database, or changed.

- **Target confirmed:** container `learning-platform-postgres-1`, PostgreSQL 18.6, database `learning_platform`, host port `127.0.0.1:5433`, volume `learning-platform_postgres-data`. The Windows PostgreSQL on 5432 is **not** the project database and was not touched.
- **Baseline:** migrations `20261104040248_Platform_AddLanguagesAndSettings` and `20261105013537_Identity_Initial` (both 10.0.14). Rows: `identity.roles` 4, `platform.languages` 2, `platform.settings` 1, `platform.data_protection_keys` 1, `__ef_migrations_history` 2, **every other table 0 (users 0, sessions 0, audit_logs 0)**. `identity.sessions` has 10 columns, no `security_stamp_hash`, no check constraints. Write counters (ins/upd/del) 921/96/0.
- **Backup:** `D:\My Dream\backups\learning-platform\learning_platform-pre-S1.8b-20261107T022454Z.dump`, custom format (`pg_dump -Fc`), **33,373 bytes**, SHA256 `799C0A7D8D5D1A1727710531BE84506F461C8D4197BCC9FA85E6C35627D0859D`.
- **Verification:** `pg_restore --list` OK (95 TOC lines). Restored into a disposable PostgreSQL 18.6 container (no network, tmpfs data, random hidden password) with `--single-transaction --exit-on-error`, exit 0. Migrations, row counts, columns, constraints and object counts identical. Schema dump identical except 3 check-constraint text lines (`ck_audit_logs_outcome`, `ck_account_tokens_purpose`, `ck_users_status`), a PostgreSQL re-parse of the `IN` list cast, proven equivalent on 22 inputs. Disposable container removed.
- **Working database after A1:** byte-identical snapshot, including the write counters. Re-checked again on 2026-11-07 during this handover: still identical.
- **Migration SQL for review (not applied):** `D:\My Dream\backups\learning-platform\S1.8b-migration-Identity_Initial-to-Identity_SessionSecurityStamp.sql`, **786 bytes**, SHA256 `B9F9AE776B396C7AF9BFFACF37B8D955D7EA51B783B4A87335168EAF74D88FC0`. One transaction; adds `security_stamp_hash bytea`; one UPDATE fills it and revokes active sessions (`security_stamp_migration`; there are 0 sessions); `SET NOT NULL`; check `octet_length = 32`; history row. No DROP/DELETE/TRUNCATE. Not idempotent, transaction-safe.
- **A1 concerns:** listed in [NEXT_STEPS.md](NEXT_STEPS.md) §2.

## 5. Backend implementation (as built)

Clean Architecture, exactly 8 projects (CLAUDE.md §4). Feature folders: Application `Identity/{Authentication,Me,Users,Invitations,PasswordReset,AccountTokens,Bootstrap,Authorization}`, `Common/{Auditing,Email,Paging,Privacy}`; Infrastructure `Identity/*`, `Auditing/EfAuditLog`, `Email/*`, `Platform/DataProtection`; API `Controllers/V1/Identity/{AuthController,MeController,UsersController}`, `Common/Security/*`, `Common/RateLimiting`, `Common/Commands/BootstrapSuperAdminCli`.

Endpoints (full list: [backend/README.md](../../backend/README.md#endpoints-available-now), [docs/api/README.md](../api/README.md)):

| Area | Endpoints |
|---|---|
| Anonymous | `/health/live`, `/health/ready`, `GET /api/v1/system/info`, `GET /api/v1/system/health`, `GET /api/v1/localization`, `GET /api/v1/auth/csrf`, `POST /api/v1/auth/{login,refresh,logout,forgot-password,reset-password,accept-invitation}` (logout is anonymous by D-11; every POST needs Origin + CSRF) |
| Current user | `GET /api/v1/me`, `PUT /api/v1/me/language`, `GET /api/v1/me/sessions`, `DELETE /api/v1/me/sessions/{id}`, `POST /api/v1/me/sessions/revoke-others`, `PUT /api/v1/me/password` |
| Administration (SuperAdmin only in S1) | `POST /api/v1/users/invitations`, `POST /api/v1/users/{id}/invitations/resend`, `GET /api/v1/users`, `GET /api/v1/users/{id}`, `POST /api/v1/users/{id}/status`, `POST /api/v1/users/{id}/sessions/revoke` |
| Command mode | `dotnet run --project src/LearningPlatform.API -- bootstrap-superadmin` (no web server) |

Request pipeline order: forwarded headers (trusted proxies only) → correlation id → localization → request logging → exception handler → CORS → Origin/Referer check → rate limiter → authentication → authorization → anti-forgery → endpoint; `SecurityHeadersMiddleware` is first since S1.8 ([security-zone.md §5.7](../modules/security-zone.md#57-as-implemented-in-s13-authentication-api), §5.11).

## 6. Authentication and session lifecycle

Authoritative text: [security-zone.md §5](../modules/security-zone.md#5-authentication-and-sessions-sz-02-sz-06). Summary:

1. **CSRF token:** the browser calls `GET /api/v1/auth/csrf` → token in the body + `lp_csrf` cookie. Every state-changing request sends `X-CSRF-TOKEN` and must carry an allowed `Origin` (or `Referer`). Tokens are user-bound (D-8): fetch a new one after sign-in, sign-out and password change, and once on `auth.csrf_invalid`.
2. **Sign-in** `POST /auth/login`: per-IP and per-email limits; user row locked; one hash verification for every failure; one generic `401 auth.invalid_credentials`; 5 failures → 15-minute lockout. Success revokes the browser's presented sessions (DB id order, `replacedSessionIds` audited), creates a session (with the SHA-256 of the security stamp) and refresh token, sets `lp_at` (JWT, 15 min, `SameSite=Lax`, `Path=/`) and `lp_rt` (opaque 256-bit, 14 days, `SameSite=Strict`, `Path=/api/v1/auth`), returns `MeResponse`.
3. **Every authenticated request:** JWT only from `lp_at` (Authorization header ignored); one PostgreSQL query checks session not revoked/expired, user active, role unchanged and **security-stamp hash unchanged** (D-1/D-13; nothing cached in Redis). Database unreachable → `503 server.unavailable` (fail closed).
4. **Refresh** `POST /auth/refresh`: session row locked, token consumed by one conditional UPDATE; sliding 14 days; immediate predecessor within 10 s → `409 auth.refresh_in_progress`; older/replayed token → session revoked (`refresh_token_reuse`) and audited. Frontend serializes refreshes with Web Locks.
5. **Sign-out** `POST /auth/logout`: anonymous, Origin + CSRF, revokes only the caller's session(s) in DB id order, always `204`, cookies cleared, one `auth.sign_out` per ended session.
6. **Security stamp:** changed by password reset, password change and password re-hash; a mismatch ends the session at the next request or refresh. **This is why the pending migration is required before any real sign-in.**

## 7. Password reset, invitations, account and session management

- **Password reset:** `POST /auth/forgot-password` always `202` (eligible accounts only get an email); `POST /auth/reset-password` replaces the password through Identity, renews the stamp, clears lockout, revokes all sessions, clears cookies. Token in the URL **fragment** (`/{lang}/reset-password#token=…`), read once and removed from the address bar by the frontend.
- **Invitations (only way to create accounts besides the bootstrap):** S1 allows SuperAdmin → AcademicAdmin only. Account created without a password; accepting sets the password and confirms the email; no session is created; the user then signs in.
- **Account tokens:** 256-bit, only SHA-256 stored, purpose-bound, single-use, superseded on reissue, consumed atomically. Lifetimes: reset 60 min, invitation 7 days.
- **Email:** `Email:Delivery = Disabled` (default; email endpoints answer `503 auth.email_unavailable`) or `Development` (Development only: the email and its **link are written to the API log**). No production provider; an outbox is required before go-live.
- **Status changes** (`Active`, `Suspended`, `Blocked`, `Disabled`): leaving `Active` revokes every session and supersedes every outstanding account token in one transaction. Own account and SuperAdmin targets are refused; only SuperAdmin blocks/unblocks.
- **Sessions:** users list and end their own sessions, or all others; SuperAdmin revokes all sessions of a managed account; password change revokes every session and issues a replacement session.

## 8. Security headers and ProblemDetails (S1.8)

- **Headers** on every API response (`SecurityHeadersMiddleware`) and frontend response (`next.config.ts` `headers()`): `Content-Security-Policy: frame-ancestors 'none'`, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin` (`no-referrer` rejected: it would make same-origin POSTs send `Origin: null`). Full CSP is SZ-08.
- **Errors:** RFC 9457 ProblemDetails with stable `code`, localized `title`/`detail`, `traceId`, `correlationId`. Since S1.8 every ProblemDetails result is `application/problem+json` (`ProblemDetailsContentTypeFilter`, registered as an instance, `Order = int.MaxValue`); success stays `application/json`; `AllowInputFormatterExceptionMessages = false`.
- **Known gap:** the OpenAPI document still lists `application/json` for error bodies because `[Produces("application/json")]` stays on `ApiControllerBase`. **Regenerating `schema.ts` alone will not change this**; aligning it needs a separate, approved change ([NEXT_STEPS.md](NEXT_STEPS.md) §2).

## 9. Frontend implementation (as built)

Details: [frontend-architecture.md §5](../architecture/frontend-architecture.md) (§5.1–§5.4).

- `src/lib/auth/*`: in-memory CSRF store, Web Locks refresh coordinator, request policy (one retry on `auth.csrf_invalid`, one refresh on `401` outside `/api/v1/auth/`), return-path validation, session-ended handling, `session.server.ts` (`requirePanel` guard via `GET /me`).
- `src/lib/api/server.ts`: `authenticatedServerApiClient` forwards only a well-formed `lp_at`, `no-store`, starts with `await connection()` (request-time only).
- `proxy.ts`: panel without `lp_at` → `307` to `/{locale}/login?returnTo=…` (a hint, never proof); `lp_resumed` one-time marker and `resume=0` prevent loops; F4 language-cookie rules kept.
- Pages: `/{locale}/login`, `/forgot-password`, `/reset-password`, `/accept-invitation`, `/register` (invitation-only information page), `/{student,admin,marketing}/security`.
- Test-only `node:http` stub API (`tests/e2e/support/stub-api.mjs`, refuses to start without `LP_STUB_API=test-only`).
- All interface text in `messages/{bn,en}`; **Bangla texts are drafts pending native-speaker review.**

## 10. Latest verified test results

Copied from the recorded reports. **No test was re-run during this handover.**

| Suite | Result | Recorded in |
|---|---|---|
| Backend `dotnet test` | **1,063 passed, 0 skipped** (442 unit + 621 integration, Testcontainers) | S1.8, 2026-11-07 |
| Backend `dotnet build` | 0 warnings, 0 errors | S1.8 |
| Root `npm run check` | passed (backend build, Prettier, `i18n:check` 277 keys, ESLint, typecheck) | S1.8 |
| Frontend `npm run test:unit` | **115 passed** | S1.8 |
| Frontend `npm run test:e2e` (stub API) | **307 passed, 3 skipped** (viewport-conditional by design) | S1.8 |
| Frontend `npm run test:e2e:api` (real API, anonymous reads) | **5 passed** | last run S1.7a (2026-11-06) and S1.6d; **not run in S1.7b–S1.8** |
| Mutation checks S1.8 | 6 of 6 caught | S1.8 |
| Real API + signed-in browser flow | **never run** | pending S1.8b A4–A5 |

## 11. Complete versus pending

**Complete:** S1.1–S1.8 code, tests and docs (approved); S1.8b A1.

**Pending (S1.8b):** A2 migration · A3 bootstrap (user) · A4 API start + anonymous checks · A5 signed-in browser checks (user) · A6 read-only DB verification + docs closure. Then S1 operational closure.

**Deferred (approved, not S1):** Admin › Users frontend; account deletion; role changes (S2); profile editing; manual unlocking; 2FA + full CSP (SZ-08, required before go-live); production email provider + outbox; session/token/audit retention and cleanup; distributed rate limiting; production cookie domain, HTTPS and trusted-proxy values; Dockerfiles, CI, Hangfire; native review of Bangla texts.

**Accepted residual risks:** [security-zone.md §14](../modules/security-zone.md#14-risks).
