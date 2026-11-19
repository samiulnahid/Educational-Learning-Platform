# S1 Security Decisions (preserved record)

_Compiled 2026-11-07 at the S1 pause._

> **How to read this file.** Parts A and B are **verbatim copies** of the approved decision text (copied by script on 2026-11-07 from [CLAUDE.md](../../CLAUDE.md) §4a and [docs/modules/security-zone.md](../modules/security-zone.md) §2, §2a, §2b and §3). Part C is an index by topic that points to the authoritative sections; it adds no new rule. **If anything here differs from `docs/MASTER_INSTRUCTION.md`, `CLAUDE.md` or `security-zone.md`, those files win**, in that order. Do not change a decision without the project owner's explicit approval.

## Part A. Permanent security rules (verbatim from CLAUDE.md §4a)

- **The backend is the only security boundary.** Frontend menus, route guards and language never grant access.
- **Identity:**
  - ASP.NET Core Identity stays inside Infrastructure. Domain and Application never reference `Microsoft.AspNetCore.Identity*`; they use purpose-built interfaces.
  - Exactly one identity system and one role/permission system: `AppDbContext` uses `IdentityUserContext`, and Identity's role tables are not used.
- **Roles:**
  - Exactly four fixed roles (SuperAdmin, AcademicAdmin, Marketing, Student) and one role per user (`users.role_id`). No custom roles.
  - Marketing Layer 1/2 is `MarketingProfile.Layer`, never a role.
- **Account statuses:** `Active`, `Suspended`, `Blocked`, `Disabled`. Lockout is separate. Leaving `Active` revokes sessions immediately.
- **Tokens:** refresh tokens and account tokens (reset, verification, invitation) are stored hashed, expire, are single-use, and are consumed atomically. Tokens never appear in API responses or logs.
- **Cookie authentication** always uses anti-forgery tokens plus `Origin`/`Referer` validation. CORS is not CSRF protection.
- **Secure by default:** every endpoint requires an authenticated session unless it is explicitly listed as anonymous.
- **Scope checks:** use ids from the session, never trust ids from the client, and return 404 outside the caller's scope.
- **The last active SuperAdmin is protected.** The SuperAdmin role is assigned only by the bootstrap command.
- **Audit events** are written in the same transaction as the change, with secrets removed. Audit logs are append-only.

## Part B. Approved decisions (verbatim from security-zone.md)

### 2. Approved decisions (D1–D18)

| # | Decision | Status | Final rule |
|---|---|---|---|
| D1 | SZ-01 + SZ-02 delivery | Approved | One milestone (S1), separate code boundaries |
| D2 | Identity approach | Approved (revised) | ASP.NET Core Identity, **isolated in Infrastructure** (§4) |
| D3 | Roles per user | Approved (revised) | Exactly one primary role per user: `identity.users.role_id` FK. No `user_roles` table |
| D4 | Class reference | Approved (revised) | No Class entity in Security. Security owns `IClassAccessService` and the scope contracts; assignment tables reference the canonical `academic.classes` (L1/LZ-01) |
| D5 | Login identifier | Approved | Email. Phone/SMS login out of scope |
| D6 | Email delivery | Approved | `IEmailSender` abstraction. Development may log a development link **server-side only**. No production provider selected; production email-dependent flows stay unavailable until one is configured |
| D7 | Data Protection keys | Approved (extended 2026-11-04) | Persisted in PostgreSQL (`platform.data_protection_keys`) **and encrypted at rest with an X.509 certificate**. See §5.6 |
| D8 | SuperAdmin 2FA | Approved | Mandatory TOTP + recovery codes, in SZ-08 |
| D9 | First SuperAdmin | Approved | One-time bootstrap command reading environment variables or user-secrets; refuses to run if any SuperAdmin exists; never logs credentials; no hard-coded account |
| D10 | Test database cleanup | Approved | Respawn, in the integration-test project only. Not used so far (S1.8): every test class gets its own disposable container, so nothing needs cleaning |
| D11 | Who creates accounts | Approved (corrected 2026-11-04); **superseded 2026-11-19 (BV-1, [details](../architecture/student-access-and-registration.md))** | Invitations only; no Student self-registration; SuperAdmin does not invite Students. See §3.3 |
| D12 | Roles | Approved | Exactly four fixed system roles; no custom role creation |
| D13 | Class access | Approved (revised) | AcademicAdmin and Marketing need explicitly assigned classes; SuperAdmin has all classes; assignments are implemented in SZ-04 after L1 |
| D14 | Rate limiting | Approved | Per-instance ASP.NET Core rate limiter + database-backed account lockout. Limitation documented (§8) |
| D15 | Security defaults | Approved | Password length ≥ 10, no composition rules; lockout after 5 failures for 15 min; access token 15 min; refresh token 14 days; audit retention **pending** (configurable, no default deletion) |
| D16 | Packages | Approved (revised) | Only what each phase needs (§11) |
| D17 | `IAppDbContext` | Approved | Keep the name; correct its obsolete comment. Atomic multi-write operations get a purpose-built transaction abstraction |
| D18 | Phone/SMS | Approved; **partly superseded 2026-11-19 (BV-1):** mobile verification supported where practical and required by the risk policy (provider pending) | Out of scope until a provider is chosen |

Additional approved answers (Q-series, 2026-11-04):
- Reset, verification and invitation tokens are stored hashed (§5.4).
- The four account statuses are those in §3.2.
- Audit events are written from S1.
- Accounts created for other people use email invitations, never temporary passwords.
- AcademicAdmin does not manage Students initially.

### 2a. S1 implementation decisions (S1-A–S1-K, approved 2026-11-05)

| # | Decision | Rule |
|---|---|---|
| S1-A | Milestones | S1.1 identity persistence and Data Protection → S1.2 bootstrap and audit write path → S1.3 authentication API → S1.4 account tokens and email → S1.5 user management → S1.6 sessions and account security → S1.7 frontend → S1.8 hardening, tests and docs. Review and approval after each |
| S1-B | JWT signing | HMAC-SHA256, key of at least 256 random bits in `Jwt:SigningKey` (user secrets or environment variables only), validated `Jwt:Issuer` and `Jwt:Audience`. **Rotation:** tokens are signed with the current key (with a `kid`); keys listed in `Jwt:PreviousSigningKeys` are still accepted for an overlap of at least the access-token lifetime (15 min), then removed. Refresh tokens are opaque and unaffected (S1.3) |
| S1-C | Data Protection certificate | §5.6; development procedure in [backend/README.md](../../backend/README.md#data-protection-certificate). Tests use temporary certificates generated in memory |
| S1-D | First SuperAdmin | A one-shot command mode of the API that does not start the web server (S1.2) |
| S1-E | `/register` | No public account creation: the links are removed and `/register` becomes a localized invitation-only page (S1.7). **Superseded 2026-11-19 (BV-1):** Student self-registration is allowed; the page changes in the registration milestone |
| S1-F | `student_profiles` | Basic table in S1 (no `class_id`, no referral fields); class in S4, referral in S3 |
| S1-G | Panel authentication | `proxy.ts` redirects when `lp_at` is absent (a hint, never proof of authentication); panel layouts check `GET /api/v1/me` at request time; the API stays authoritative; the F4.5 cookie rules are kept |
| S1-H | Language preference | Applied after sign-in through a page load; explicit switches also call `PUT /api/v1/me/language`; background fetches never write `lp_locale` |
| S1-I | Localization endpoint | `GET /api/v1/localization` is on the explicit anonymous list (§7) |
| S1-J | Git checkpoint | Verified with `git ls-remote` (2026-11-05): all F4 commits are on GitHub |
| S1-K | Packages | Stable versions compatible with .NET 10, added only in the milestone that needs them; `zod` declared explicitly; no unrelated upgrades |
| – | Cookie domain | Host-only by default (no `Domain` attribute) until the deployment domain is decided |
| – | Session lifetime | **Sliding 14 days:** every successful refresh issues a new refresh token valid for 14 days and moves `sessions.expires_at` forward. **There is no separate absolute maximum session lifetime in S1** (§5.3) |

#### 2b. S1.3 decisions (approved 2026-11-05)

| # | Decision | Rule |
|---|---|---|
| D-1 | Security stamp | `identity.sessions.security_stamp_hash` (SHA-256 of the stamp at sign-in), added by the additive migration `Identity_SessionSecurityStamp`; checked on every request and refresh |
| D-2 | Permissions before SZ-03 | A code-defined catalog (`Application/Identity/Authorization/Permissions.cs`) and `[RequirePermission]` policies. SuperAdmin holds every permission; the other roles hold none until S2. No permission tables before S2 |
| D-3 | JWT signing key | Created by the developer in user secrets (command in `backend/README.md`); never generated or printed by tooling |
| D-4 | Rate limits (per IP unless stated) | Sign-in 10/minute and 5 per normalized email per 5 minutes; refresh 30/minute; CSRF token 60/minute; sign-out and language update 20/minute |
| D-5 | Redis session cache | Superseded by D-13 (no session cache) |
| D-6 | Error codes | `auth.session_invalid` for every refresh/session failure, plus `auth.csrf_invalid`, `auth.origin_invalid`, `auth.invalid_credentials`, `auth.refresh_in_progress` |
| D-7 | Failed sign-in audit | Unknown (and deleted) accounts: masked email and `unknown_account`; known accounts: referenced by user id only |
| D-8 | CSRF token binding | User-bound tokens; the client fetches a new token after sign-in and sign-out, and once more on `auth.csrf_invalid` |
| D-9 | Generated API types | The frontend's `schema.ts` is regenerated in S1.7 |
| D-10 | Remember me | No `rememberMe`; the 14-day sliding session always applies; the checkbox is removed in S1.7 |
| D-11 | Sign-out | `POST /auth/logout` is anonymous (works after the access token expired), always behind Origin + CSRF, and revokes only the caller's own session |
| D-12 | Unknown routes | The secure-by-default fallback policy lets requests that match no endpoint through, so they keep their 404 |
| D-13 | Session validation | **PostgreSQL is authoritative for every authenticated request** (one indexed query); nothing is cached in Redis, so a committed revocation is effective on the next request |

### 3. Roles, statuses and account rules

#### 3.1 Roles

Exactly four seeded system roles, identified by stable names: `SuperAdmin`, `AcademicAdmin`, `Marketing`, `Student`. Roles cannot be created, renamed or deleted. Marketing Layer 1 and Layer 2 are **not** roles; they are `MarketingProfile.Layer` (Master Instruction §8.1).

#### 3.2 Account status

| Status | Meaning | Who sets it | Sign-in |
|---|---|---|---|
| `Active` | Normal | System (on creation/acceptance), authorized admins | Allowed |
| `Suspended` | Temporary restriction, with reason and optional `suspended_until` | Authorized admins | Denied until reinstated or `suspended_until` passes |
| `Blocked` | Security or abuse block, indefinite | SuperAdmin | Denied; only SuperAdmin unblocks |
| `Disabled` | Account deactivated (e.g. staff left) | Authorized admins | Denied |

- **Automatic lockout** after failed sign-ins is separate from the status. It uses Identity's lockout fields and expires by itself.
- An account invited but not yet accepted has status `Active`, no password and an unconfirmed email. It cannot sign in until the invitation is accepted.
- **Every transition away from `Active` revokes all of the user's sessions immediately** (§5.3) and writes an audit event. As implemented in S1.5: §5.9.

#### 3.3 Who may create which accounts

| Inviter | May invite | Method |
|---|---|---|
| SuperAdmin | AcademicAdmin (from S1), Marketing Layer 1 (from S3, when Marketing profiles exist) | Email invitation |
| Marketing Layer 1 | Marketing Layer 2 (attached to itself), Student | Email invitation |
| Marketing Layer 2 | Student | Email invitation |
| AcademicAdmin | none | – |
| Public (anonymous) | none: **Student self-registration is not enabled**. **Superseded 2026-11-19 (BV-1):** Student accounts only, through self-registration with email verification | – |

- **Marketing Layer 2** cannot invite any Marketing account.
- **SuperAdmin** has no Student-invitation permission at this stage. It can be added later only if an approved requirement asks for it.
- **AcademicAdmin** student management can likewise be added later only with explicit approval, as a permission.
- **All invitations** follow the secure email-invitation workflow (§5.4, §5.5).
- **The SuperAdmin role** is never assigned through the API; only the bootstrap command (D9) creates a SuperAdmin.

## Part C. Index by topic (pointers; the linked sections are authoritative)

| Topic | Rule in brief | Authoritative section |
|---|---|---|
| **Identity architecture** | ASP.NET Core Identity only in Infrastructure; `AppDbContext : IdentityUserContext<ApplicationUser, Guid>`; no Identity role tables or role APIs; Application uses purpose-built interfaces; atomic writes through a transaction abstraction; UUID v7 ids | [security-zone.md §4](../modules/security-zone.md#4-identity-architecture); D2, D17 |
| **Roles and permissions** | Four fixed roles, one per user (`users.role_id`); Marketing layers are `MarketingProfile.Layer`; code-defined permission catalog, SuperAdmin holds all, other roles none until S2 (D-2); permission tables in SZ-03 | §3.1, §7; D3, D12, D-2 |
| **Authentication** | Email + password; JWT HS256 in `lp_at` only (15 min), key rotation via `Jwt:PreviousSigningKeys`; generic `auth.invalid_credentials`; lockout 5 failures / 15 min | §5.1, §5.7; S1-B, D-3, D5, D15 |
| **Authorization** | Secure by default (fallback policy); explicit anonymous list; role and permission policies; scope checks in handlers with ids from the session; out of scope → 404; last active SuperAdmin protected; language never affects authorization | §7; D-12 |
| **Sessions and refresh tokens** | `identity.sessions` row per sign-in; PostgreSQL check on every request incl. security-stamp hash (D-1, D-13, nothing cached); opaque 256-bit refresh token in `lp_rt` (`Path=/api/v1/auth`), SHA-256 stored; atomic rotation; 10 s grace → `409`; replay → session revoked; sliding 14 days, no absolute maximum in S1; multi-session operations lock in PostgreSQL id order | §5.3, §5.7, §5.10, §5.11 |
| **CSRF protection** | SameSite cookies + Antiforgery token in `X-CSRF-TOKEN` (user-bound, D-8) + exact `Origin`/`Referer` match; every state-changing request, no opt-out; CORS is not CSRF protection | §5.2, §5.7 |
| **Data Protection** | Keys in `platform.data_protection_keys`, encrypted with an X.509 certificate (RSA private key) validated at startup; API and Worker share one application name and certificate; previous certificates decrypt only (rotation S1.4a) | §5.6; D7, S1-C |
| **Certificates and secrets** | Never in `appsettings*.json` or the repository; User Secrets (Development) or environment / host secret store; `*.pfx`, `*.pem`, `*.key` git-ignored; error messages never show paths or passwords; JWT key created by the developer, never by tooling | §5.6; S1-B, D-3; CLAUDE.md §6 |
| **Invitations** | Only way to create accounts (besides the bootstrap) *(superseded in part 2026-11-19, BV-1: Students may also self-register)*; role derived from the inviter's rule, never from the client; S1: SuperAdmin → AcademicAdmin only; no Student self-registration; 7-day single-use hashed token in the URL fragment | §3.3, §5.5, §5.8; D11, S1-E |
| **Password reset** | `forgot-password` always `202`; reset renews the stamp, revokes all sessions, clears cookies; 60-minute single-use hashed token; email only, never in an API response | §5.4, §5.8 |
| **Email** | `IEmailSender`; `Disabled` default, `Development` logs links server-side only; production provider needs an outbox | D6; §5.8 |
| **Audit logging** | `IAuditLog` stages events in the same transaction; redaction rules; append-only trigger on `audit.audit_logs`; retention pending | §9, §9.1 |
| **SuperAdmin bootstrap** | One-shot `bootstrap-superadmin` command mode; refused if any SuperAdmin exists; row-lock serialized; password never logged; exit codes 0/1/2/3; the SuperAdmin role is never assigned through the API | §9.2; D9, S1-D |
| **Rate limiting** | Per API instance (limits D-4, §5.8); database lockout is global | §8; D14, D-4 |
| **Security headers / errors** | Minimal headers on API and frontend; `application/problem+json` for every error; full CSP and 2FA in SZ-08 | §5.11, §8; D8 |

## Part D. Student-facing and child-friendly authentication UX

**What is documented and approved:**
- Master Instruction Part 10: "Student-friendly learning interface", "Accessible forms and validation messages", "Clear loading, empty, success and error states".
- Master Instruction Part 21 and CLAUDE.md §4b: every text in Bangla and English; the user's language preference is stored.
- S1 decisions that keep student sign-in simple: email + password only (D5); no "remember me" checkbox, the 14-day sliding session always applies (D-10); invitation-only accounts with no public sign-up form (D11, S1-E; *superseded 2026-11-19 by open Student registration, BV-1*); password length ≥ 10 with **no composition rules** (D15); one generic sign-in error (D-6); silent session resume so idle users are not asked to sign in again (S1.7 decision 2).

**Not yet specified:** no approved document defines further age-specific authentication UX requirements (for example wording level, guardian involvement, or a separate student sign-in method). On 2026-11-07 the project owner asked that student-facing authentication stay **simple and age-appropriate**. Treat that as a standing instruction. Any concrete change it implies (new flows, wording rules, guardian features) needs its own proposal and explicit approval, because it would touch approved decisions (D5, D11, D15).

## Part E. Open security decisions (not decided; do not assume)

From `PROJECT_STATUS.md` note #14 and security-zone §14: audit-log retention; session, refresh-token and account-token retention/cleanup; distributed rate limiting; production cookie domain; production HTTPS and trusted-proxy values; a production email provider and outbox; aligning the OpenAPI error content type.
