# S1 Final Handover (Security Zone, SZ-01 + SZ-02 + SZ-06)

_Written 2026-11-07, at the pause after S1.8b A1; updated 2026-11-11 to the verified state at S1 operational closure (S1.8b A1–A6 completed). Read with [S1_SECURITY_DECISIONS.md](S1_SECURITY_DECISIONS.md) and [NEXT_STEPS.md](NEXT_STEPS.md). [CURRENT_PROJECT_STATE.md](CURRENT_PROJECT_STATE.md) and [SESSION_CONTINUATION_PROMPT.md](SESSION_CONTINUATION_PROMPT.md) are superseded 2026-11-07 snapshots._

> **Source of truth.** This file is a summary and index. When it differs from [docs/MASTER_INSTRUCTION.md](../MASTER_INSTRUCTION.md), [PROJECT_STATUS.md](../../PROJECT_STATUS.md), [docs/modules/security-zone.md](../modules/security-zone.md) or the code, those win. Detailed per-milestone history (files, tests, mutation checks, defects found): `PROJECT_STATUS.md`, section "S1: Security Zone".

## 1. Status in one table

| Item | Status |
|---|---|
| S1.1 – S1.8 (implementation) | **Completed and approved** (S1.1–S1.3 on 2026-11-05, S1.4–S1.6 on 2026-11-06, S1.7–S1.8 on 2026-11-07) |
| S1.8b A1 (verified backup, restore test, migration SQL for review) | **Completed 2026-11-07: PASS with concerns** (§4) |
| S1.8b A2 – A5 (migration, bootstrap, real API, signed-in checks) | **Completed 2026-11-11:** A2 PASS, A3 PASS, A4 PASS after the T7 fix, A5 PASS with deviations (§4a) |
| S1.8b A6 (final verification, documentation) | **Completed 2026-11-11:** V1–V7 PASS (§4a) |
| S1 operational closure | **Closed 2026-11-11**, approved by the owner (§4a) |
| Real signed-in flow against the real API | **Verified in A5 (2026-11-11)** by the owner in the browser: sign-in, panel guard, Security page, language save, silent resume, sign-out |
| SuperAdmin account | **Exists** (1 user): created by the owner with the bootstrap command in A3 (2026-11-11) |
| Migrations | **All 3 applied** to the local database (`Identity_SessionSecurityStamp` in A2, 2026-11-11); none pending (at S1 closure; S2 added `Identity_RolePermissions` on 2026-11-12, so 4 are applied now) |
| Git | S1 **committed locally** by the owner as `ec84724` (2026-11-07), **not pushed** (1 commit ahead of `origin/main`). Uncommitted: the T7 fix and the A6 documentation. **Update 2026-11-11:** committed as `9148263` and `129fb42` and pushed; `origin/main` = `129fb42` |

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

## 4a. S1.8b A2–A6 (2026-11-11)

Full evidence: [PROJECT_STATUS.md](../../PROJECT_STATUS.md), section "S1.8b".

- **A2, PASS:** `20261105062942_Identity_SessionSecurityStamp` applied with an explicit EF target after a read-only preflight. 3 migrations, `security_stamp_hash` `bytea NOT NULL` with its 32-byte check, no pending model change. Post-A2 backup `D:\My Dream\backups\learning-platform\learning_platform-post-A2-pre-A3-20261111T140353Z.dump` (33,564 bytes, SHA256 `0AA6783560ED4006C7BF70B9AF388539BB884958A7BC78BD7C082470D2850A15`), verified.
- **A3, PASS:** the owner ran the bootstrap command in their own terminal (exit 0). Exactly 1 SuperAdmin, `Active`, email confirmed; 1 `identity.superadmin_bootstrapped` audit row without secrets.
- **A4, PASS after the T7 fix:** the first run found `X-Frame-Options: SAMEORIGIN` on `GET /api/v1/auth/csrf` (§8). After the fix, the re-run passed every check (health, system, localization, CSRF token and cookie, `401 problem+json`, security headers on every response, correlation ids, `test:e2e:api` 5 passed, unknown route, Origin check, CORS preflight), with the database unchanged.
- **A5, PASS with deviations:** all browser checks passed. Deviations: an unplanned sign-in cycle by the owner before B1 (accepted as observations, steps re-checked); two legitimate refreshes in B7 (both resume paths verified, the second trigger not confirmed). Limitation: the final shutdown log line wasn't captured. End state: 1 SuperAdmin (`Active`, preference `bn`), 2 revoked sessions, 4 consumed refresh tokens, 6 audit rows, no lockout or token reuse, no secrets in audit data.
- **A6, PASS (2026-11-11):** V1 database and audit verification PASS; V2 `npm run api:types` contract-drift check PASS (`schema.ts` unchanged; a clean API shutdown line was captured); documentation reviewed and corrected; V3 `npm run check` exit 0; V4 frontend `test:unit` 115 passed and `test:e2e` 307 passed with 3 known viewport-conditional skips (stub API); V6 138 relative links, 0 problems, and `git diff --check` exit 0; V7 final read-only snapshot identical to A6 V1 and the A5 end state (write counters 941/114/0). Backend tests: 442 unit + 622 integration = 1,064 passed.
- **S1 operationally closed (2026-11-11)**, approved by the owner. Recorded A5 deviations and limitation: (1) an additional unplanned sign-in cycle; (2) two refreshes during B7, the trigger of the second not confirmed; (3) the A5 log did not capture the final shutdown line, although the processes had exited and the ports were free (A6 V2 later captured a clean shutdown line). Git at closure: branch `main`, HEAD `ec84724c67ddd448d14aea0e17dcfb13a79a679b`, 1 commit ahead of the local `origin/main` (not pushed); 10 expected modified files (the T7 fix and the S1.8b/A6 documentation), none staged, none untracked. The T7 code and test changes are **uncommitted and unpushed**. This closes S1 only; S2 and the later milestones have not started.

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
6. **Security stamp:** changed by password reset, password change and password re-hash; a mismatch ends the session at the next request or refresh. **This is why the `Identity_SessionSecurityStamp` migration had to be applied before any real sign-in; it was applied in S1.8b A2 on 2026-11-11.**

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
- **Fix from S1.8b A4 (2026-11-11):** `GET /api/v1/auth/csrf` returned Antiforgery's default `X-Frame-Options: SAMEORIGIN`, because the middleware never overrides an existing header. `CsrfSetup` now sets `AntiforgeryOptions.SuppressXFrameOptionsHeader = true`, so `DENY` applies there too. Regression test: `CsrfProtectionTests.CsrfEndpoint_CarriesEveryApprovedSecurityHeaderExactlyOnce`.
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

Copied from the recorded reports (updated 2026-11-11).

| Suite | Result | Recorded in |
|---|---|---|
| Backend `dotnet test` | **1,064 passed, 0 skipped** (442 unit + 622 integration, Testcontainers) | S1.8b, 2026-11-11 (after the T7 fix; 1,063 in S1.8) |
| Backend `dotnet build` | 0 warnings, 0 errors | S1.8b, 2026-11-11 |
| Root `npm run check` | **exit 0** (backend build 0 warnings, Prettier, `i18n:check` 7 namespaces / 277 keys, ESLint, typecheck) | S1.8b A6 V3, 2026-11-11 (also passed in S1.8) |
| Frontend `npm run test:unit` | **115 passed** | S1.8b A6 V4, 2026-11-11 (also 115 in S1.8) |
| Frontend `npm run test:e2e` (stub API) | **307 passed, 3 skipped** (viewport-conditional by design) | S1.8b A6 V4, 2026-11-11 (also in S1.8) |
| Frontend `npm run test:e2e:api` (real API, anonymous reads) | **5 passed** | S1.8b A4 re-run, 2026-11-11 |
| Mutation checks S1.8 | 6 of 6 caught | S1.8 |
| Real API anonymous checks | **PASS** (T1–T11, O1–O3) | S1.8b A4 re-run, 2026-11-11 |
| Real API + signed-in browser flow | **PASS with deviations** | S1.8b A5, 2026-11-11 |

Documentation (A6 V6): 138 relative links, 0 problems; `git diff --check` exit 0.

## 11. Complete versus pending

**Complete:** S1.1–S1.8 code, tests and docs (approved); S1.8b A1–A6 (A6 V1–V7 PASS); the T7 security-header fix with its regression test; **S1 operational closure (2026-11-11).**

**Open after closure:** the owner's decision on committing (the T7 fix and the S1.8b/A6 documentation are uncommitted) and pushing (`ec84724` is not pushed). S2 and the later milestones start only after the owner's explicit approval. **Resolved 2026-11-11:** the T7 fix was committed as `9148263` and the S1 closure documentation as `129fb42`; `ec84724`, `9148263` and `129fb42` are all committed and pushed (`origin/main` = `129fb42`); S2 has since started (S2.1 and S2.2 completed on 2026-11-12).

**Deferred (approved, not S1):** Admin › Users frontend; account deletion; role changes (S2); profile editing; manual unlocking; 2FA + full CSP (SZ-08, required before go-live); production email provider + outbox; session/token/audit retention and cleanup; distributed rate limiting; production cookie domain, HTTPS and trusted-proxy values; Dockerfiles, CI, Hangfire; native review of Bangla texts.

**Accepted residual risks:** [security-zone.md §14](../modules/security-zone.md#14-risks).
