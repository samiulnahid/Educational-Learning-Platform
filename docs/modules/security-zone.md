# Security Zone (Zone 2): SZ-01 to SZ-08

**Status: architecture approved 2026-11-04. Nothing is implemented yet.** Implementation starts after F4 (Localization Foundation); see [module-roadmap.md](module-roadmap.md).

Sources:
- [Master Instruction](../MASTER_INSTRUCTION.md): Zone 2, Part 8 (roles and Marketing hierarchy), Part 15 (security) and Part 21 (Bangla and English).
- [system-overview.md](../architecture/system-overview.md) §4 and §7.3.
- [backend-architecture.md](../architecture/backend-architecture.md) §7.7 to §7.10.
- The architecture decisions approved by the project owner on 2026-11-04 (S1-00 assessment), recorded below.

The backend is the only security boundary. Frontend menus, route guards and language settings never grant or deny access.

## 1. Module codes

The repository roadmap keeps its codes (S1–S3). The SZ codes number the Security Zone's functional areas and map onto them:

| SZ code | Area | Roadmap milestone |
|---|---|---|
| SZ-01 | User and Role Management | S1 |
| SZ-02 | Authentication and Login Security (including the audit **write path**) | S1 |
| SZ-06 | Session and Account Security | S1 (after SZ-01/02) |
| SZ-03 | Role and Permission Management | S2 |
| SZ-07 | Audit Log viewer and Security Monitoring | S2 |
| SZ-08 | Advanced Security: SuperAdmin TOTP 2FA, rate limiting, security headers | S2 |
| SZ-04 | Class and Data Scope Authorization | **S4** (separate milestone, approved 2026-11-04; after L1/LZ-01, using the canonical `academic.classes`; subscription-based access completed by P3) |
| SZ-05 | Marketing Hierarchy and Referral Access | S3 (after SZ-04) |

SZ-01 and SZ-02 are delivered together in milestone S1, because user management cannot be used without authentication. Their code stays in separate feature folders (`Identity/Users`, `Identity/Authentication`).

**Approved implementation sequence:** F4 → S1 → S2 → L1 → S4 → S3 → remaining Learning modules → Subscription modules. S1, S2 and S3 keep their meanings; S4 is the added milestone for SZ-04.

## 2. Approved decisions (D1–D18)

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
| D10 | Test database cleanup | Approved | Respawn, in the integration-test project only |
| D11 | Who creates accounts | Approved (corrected 2026-11-04) | Invitations only; no Student self-registration; SuperAdmin does not invite Students. See §3.3 |
| D12 | Roles | Approved | Exactly four fixed system roles; no custom role creation |
| D13 | Class access | Approved (revised) | AcademicAdmin and Marketing need explicitly assigned classes; SuperAdmin has all classes; assignments are implemented in SZ-04 after L1 |
| D14 | Rate limiting | Approved | Per-instance ASP.NET Core rate limiter + database-backed account lockout. Limitation documented (§8) |
| D15 | Security defaults | Approved | Password length ≥ 10, no composition rules; lockout after 5 failures for 15 min; access token 15 min; refresh token 14 days; audit retention **pending** (configurable, no default deletion) |
| D16 | Packages | Approved (revised) | Only what each phase needs (§11) |
| D17 | `IAppDbContext` | Approved | Keep the name; correct its obsolete comment. Atomic multi-write operations get a purpose-built transaction abstraction |
| D18 | Phone/SMS | Approved | Out of scope until a provider is chosen |

Additional approved answers (Q-series, 2026-11-04):
- Reset, verification and invitation tokens are stored hashed (§5.4).
- The four account statuses are those in §3.2.
- Audit events are written from S1.
- Accounts created for other people use email invitations, never temporary passwords.
- AcademicAdmin does not manage Students initially.

## 3. Roles, statuses and account rules

### 3.1 Roles

Exactly four seeded system roles, identified by stable names: `SuperAdmin`, `AcademicAdmin`, `Marketing`, `Student`. Roles cannot be created, renamed or deleted. Marketing Layer 1 and Layer 2 are **not** roles; they are `MarketingProfile.Layer` (Master Instruction §8.1).

### 3.2 Account status

| Status | Meaning | Who sets it | Sign-in |
|---|---|---|---|
| `Active` | Normal | System (on creation/acceptance), authorized admins | Allowed |
| `Suspended` | Temporary restriction, with reason and optional `suspended_until` | Authorized admins | Denied until reinstated or `suspended_until` passes |
| `Blocked` | Security or abuse block, indefinite | SuperAdmin | Denied; only SuperAdmin unblocks |
| `Disabled` | Account deactivated (e.g. staff left) | Authorized admins | Denied |

- **Automatic lockout** after failed sign-ins is separate from the status. It uses Identity's lockout fields and expires by itself.
- An account invited but not yet accepted has status `Active`, no password and an unconfirmed email. It cannot sign in until the invitation is accepted.
- **Every transition away from `Active` revokes all of the user's sessions immediately** (§5.3) and writes an audit event.

### 3.3 Who may create which accounts

| Inviter | May invite | Method |
|---|---|---|
| SuperAdmin | AcademicAdmin (from S1), Marketing Layer 1 (from S3, when Marketing profiles exist) | Email invitation |
| Marketing Layer 1 | Marketing Layer 2 (attached to itself), Student | Email invitation |
| Marketing Layer 2 | Student | Email invitation |
| AcademicAdmin | none | – |
| Public (anonymous) | none: **Student self-registration is not enabled** | – |

- **Marketing Layer 2** cannot invite any Marketing account.
- **SuperAdmin** has no Student-invitation permission at this stage. It can be added later only if an approved requirement asks for it.
- **AcademicAdmin** student management can likewise be added later only with explicit approval, as a permission.
- **All invitations** follow the secure email-invitation workflow (§5.4, §5.5).
- **The SuperAdmin role** is never assigned through the API; only the bootstrap command (D9) creates a SuperAdmin.

## 4. Identity architecture

- **ASP.NET Core Identity provides:**
  - password hashing, with automatic re-hash on upgrade;
  - password validation (length ≥ 10, no composition rules);
  - lockout;
  - the security stamp;
  - the TOTP authenticator for SZ-08.
- **Identity types stay in Infrastructure.** `ApplicationUser : IdentityUser<Guid>` and all Identity configuration live in Infrastructure (`Infrastructure/Identity/`). Domain and Application never reference `Microsoft.AspNetCore.Identity*` types; an architecture test enforces this.
- **Identity tables, without Identity's role tables.** `AppDbContext` derives from **`IdentityUserContext<ApplicationUser, Guid>`**, not `IdentityDbContext`. This maps only users, user claims, user logins and user tokens, and **no Identity role tables**. Roles, permissions and role permissions are our own tables (§6), so there is exactly one role system and one permission system. Identity's role APIs (`RoleManager`, `IsInRoleAsync`) are not used.
- **Application talks to purpose-built interfaces** implemented in Infrastructure with `UserManager<ApplicationUser>`, for example:
  - `IUserAccountService`: create, invite, confirm, set or change password, status changes;
  - `IPasswordSignInService`: check password, lockout;
  - `ISessionService`;
  - `IAccountTokenService`: one-time tokens.
- **Domain owns the business profiles:** `StudentProfile` and `MarketingProfile` reference the user only by `UserId` (Guid).
- **Atomic writes.** Identity's store auto-save is turned off. A user created together with a profile and an audit event is committed in **one transaction**, through a purpose-built transaction abstraction.
- **UUID v7** ids are assigned in the application, as for every entity.

## 5. Authentication and sessions (SZ-02, SZ-06)

### 5.1 Tokens and cookies

| Cookie | Content | Attributes |
|---|---|---|
| `lp_at` | Access token: JWT, 15 min; claims `sub`, `sid` (session id), `role`, `amr` | `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`, `Max-Age=900` |
| `lp_rt` | Refresh token: opaque 256-bit random, 14 days | `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/api/v1/auth` |
| antiforgery cookie | ASP.NET Core Antiforgery cookie token | `HttpOnly`, `Secure`, `SameSite=Strict` |

- `Secure` is configurable so it works over `http://localhost` in Development. It is always `true` outside Development.
- `Domain` is configurable, so cookies can be shared by `www.<domain>` and `api.<domain>` in production. It is unset locally, and `localhost` cookies are shared across ports.
- The JWT bearer handler reads the token from `lp_at`. An `Authorization` header is not accepted from browsers.
- CORS: credentialed requests, explicit origins only (implemented in Step 5).
- Permissions are **not** placed in the JWT. They are resolved on the server per request (cached), so permission changes apply immediately.

### 5.2 CSRF defence (cookie authentication)

CORS is not CSRF protection. Three layers apply to every state-changing request (POST, PUT, PATCH, DELETE), including sign-in and invitation acceptance:

1. **SameSite cookies** (above).
2. **Anti-forgery token (synchronizer pattern):** `GET /api/v1/auth/csrf` returns a token in the response body and sets the antiforgery cookie. The client sends it in `X-CSRF-TOKEN`, and ASP.NET Core Antiforgery validates it. The token is refreshed after sign-in and sign-out, because it is bound to the user.
3. **Origin/Referer validation:** the `Origin` header (or `Referer` when `Origin` is absent) must match a configured CORS origin. A request carrying neither is rejected.

Safe methods (GET, HEAD, OPTIONS) never change state.

### 5.3 Sessions and refresh-token rotation

- Each sign-in creates an `identity.sessions` row. Its id is the `sid` claim.
- **Immediate revocation:** every authenticated request checks that the session is still active (Redis cache, PostgreSQL fallback). The session must not be revoked or expired, and the user's security stamp must be unchanged. Logout, "sign out other sessions", admin revoke, status changes, password changes and role changes therefore take effect at once.
- **Atomic rotation:** `POST /api/v1/auth/refresh` consumes the presented token with a single conditional statement: `UPDATE identity.refresh_tokens SET consumed_at = now() WHERE token_hash = @hash AND consumed_at IS NULL AND expires_at > now() RETURNING …`. Exactly one concurrent request can win. The winner issues a new refresh token in the same transaction and sets `replaced_by_id`.
- **Reuse detection:**
  - An already consumed token presented again **after** a short grace window (10 s, configurable) means theft. The whole session is revoked and audited.
  - Within the window (two tabs refreshing at once), the API answers `409 auth.refresh_in_progress` without revoking.
  - The frontend serializes refreshes across tabs (Web Locks API), so that path is rare.
- Refresh tokens are stored only as SHA-256 hashes.

### 5.4 One-time tokens (password reset, email verification, invitation)

- Generated as 256-bit random values. Only the **SHA-256 hash** is stored, in `identity.account_tokens`, with `purpose`, `expires_at` and `consumed_at`.
- **Consumed atomically**, with the same conditional `UPDATE … WHERE token_hash = @hash AND purpose = @purpose AND consumed_at IS NULL AND expires_at > now() RETURNING user_id`. A token works at most once, even under concurrent requests.
- Issuing a new token of the same purpose invalidates earlier unconsumed ones.
- **Delivered only by email** through `IEmailSender`. In Development, the development sender logs the link on the server only. **Tokens never appear in an API response.** Without a configured provider, production email-dependent flows return a clear "unavailable" error.
- After a valid token is consumed, the password or confirmation change is done with **Identity's `UserManager`** (password validation, re-hash, security-stamp change). Identity's own token mechanism is used only internally within that same request, never sent to users. There is one identity system.
- **Lifetimes (defaults, configurable):** password reset 1 h, email verification 24 h, invitation 7 days.
- **`EmailVerification` is reserved.** No S1 flow uses it, because accepting an invitation already confirms the email address. It remains available for a future approved flow (e.g. changing the email address).
- `POST /auth/forgot-password` always answers `202` with the same body, whether or not the account exists. Login failures use one generic error (`auth.invalid_credentials`), whatever the cause.

### 5.5 Invitations (the only way accounts are created)

- **Student self-registration is not enabled.** No public registration endpoint exists.
- **Flow:**
  1. An authorized inviter (§3.3) submits email, name, preferred language and the role/profile data their rule allows. The API derives the role from the inviter's rule; the client never chooses it freely.
  2. The user is created with status `Active`, no password and an unconfirmed email, and an invitation token is emailed.
  3. Accepting the invitation sets the password through Identity and confirms the email.
- **Expiry and resending:** unaccepted invitations expire (7 days by default). Resending issues a new token and invalidates the previous one.
- **Without a configured email provider**, production invitations are unavailable. In Development, the invitation link is logged on the server only.
- **Student invitations:**
  - They start in S3 (SZ-05), when Marketing profiles exist.
  - The Student's class must be one of the inviting marketer's assigned classes (S4).
  - The referring marketer is recorded at invitation time.

### 5.6 Data Protection keys (D7)

ASP.NET Core Data Protection keys sign or encrypt the anti-forgery tokens, Identity's internal tokens and, from SZ-08, the TOTP authenticator secrets. Persisting them is not enough: they are also encrypted at rest.

- **Storage:** PostgreSQL table `platform.data_protection_keys` (`PersistKeysToDbContext`), so every instance shares one key ring.
- **Encryption at rest:** `ProtectKeysWithCertificate` using an **X.509 certificate with a private key**.

  | Environment | Certificate source | Missing or invalid certificate |
  |---|---|---|
  | Production, Staging | Supplied securely by the hosting environment (secret store or mounted file); never in the repository or the image | **The API (and the Worker) refuse to start** |
  | Development | A **local development certificate** (option b), created per developer and kept outside the repository | Startup fails with a clear message explaining how to create it |

- **Configuration:** only references go in configuration, never the certificate itself:
  - certificate path or store thumbprint;
  - certificate password.

  They live in **User Secrets** (Development) or **environment variables / the host's secret store** (other environments). Configuration keys are defined when S1 implements this (e.g. `DataProtection__Certificate__Path`, `DataProtection__Certificate__Password`).
- **Validation at startup:** the certificate is checked: it loads, has a private key and is within its validity period.
- **Application name:** the API and the Worker use the **same fixed Data Protection application name** (`SetApplicationName`), so data protected by one can be read by the other.
- **Never committed:** certificates, private keys and passwords (`*.pfx`, `*.pem`, `*.key` stay git-ignored).
- **Packages:** no extra package. Certificate protection is part of ASP.NET Core Data Protection; only the planned `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` (S1) is needed for PostgreSQL storage.
- **Rotation:** key rotation is automatic (default 90-day key lifetime). When the **certificate** itself is rotated, the previous certificate must stay available for decryption (`UnprotectKeysWithAnyCertificate`) until all old keys have expired. This procedure is documented with the deployment step.

## 6. Data model

All tables use UUID v7 primary keys (except fixed catalogs), `timestamptz`, snake_case and audit columns where applicable.

| Table | Key columns | Constraints / indexes | Module |
|---|---|---|---|
| `identity.roles` | `id`, `name` (`SuperAdmin`…), `description` | `ux_roles_name`; 4 seeded rows, immutable | SZ-01 |
| `identity.users` (Identity user) | Identity columns (`email`, `normalized_email`, `password_hash`, `security_stamp`, `concurrency_stamp`, `lockout_end`, `access_failed_count`, `email_confirmed`, `two_factor_enabled`…) + `full_name`, `role_id` FK → roles, `status`, `status_reason`, `status_changed_at`, `suspended_until`, `preferred_language_code` FK → `platform.languages` (nullable = platform default), `last_login_at`, `created_*`, `updated_*`, `is_deleted`, `deleted_at`, `deleted_by` | `ux_users_normalized_email` (partial, not deleted); `ix_users_role_id`; status check constraint | SZ-01 |
| `identity.user_claims`, `identity.user_logins`, `identity.user_tokens` | Identity tables | `user_tokens` stores the TOTP authenticator key (encrypted, SZ-08); claims and logins unused initially | SZ-01 |
| `identity.account_tokens` | `id`, `user_id` FK, `purpose` (`PasswordReset`, `EmailVerification`, `Invitation`), `token_hash`, `expires_at`, `consumed_at`, `created_at` | `ux_account_tokens_token_hash`; `ix_account_tokens_user_id_purpose` | SZ-02 |
| `identity.sessions` | `id` (= `sid`), `user_id` FK, `created_at`, `last_seen_at`, `expires_at`, `revoked_at`, `revoked_reason`, `ip_address`, `user_agent`, `mfa_verified` | `ix_sessions_user_id` (partial on active) | SZ-02 |
| `identity.refresh_tokens` | `id`, `session_id` FK, `token_hash`, `expires_at`, `consumed_at`, `replaced_by_id` | `ux_refresh_tokens_token_hash` | SZ-02 |
| `identity.student_profiles` | `user_id` PK/FK, `created_by_user_id` FK, `referred_by_marketing_profile_id` FK (SZ-05, immutable once set), `class_id` FK → `academic.classes` (SZ-04) | FK indexes | SZ-01 (+SZ-04, SZ-05) |
| `identity.permissions` | `id`, `code` (`users.read`…), `description`, `group` | `ux_permissions_code`; catalog defined in code and seeded | SZ-03 |
| `identity.role_permissions` | `role_id` FK, `permission_id` FK | PK (`role_id`, `permission_id`) | SZ-03 |
| `identity.user_class_access` | `user_id` FK, `class_id` FK → `academic.classes`, `granted_by`, `granted_at` | PK (`user_id`, `class_id`) | SZ-04 |
| `identity.marketing_profiles` | `id`, `user_id` FK, `layer` smallint, `parent_marketing_profile_id`, `parent_layer`, `referral_code`, `status`, audit columns | `ux_…_user_id`; `ux_…_referral_code`; `UNIQUE (id, layer)`; FK (`parent_marketing_profile_id`, `parent_layer`) → (`id`, `layer`) `ON UPDATE RESTRICT`; `CHECK (layer IN (1,2))`; `CHECK ((layer = 1 AND parent_marketing_profile_id IS NULL AND parent_layer IS NULL) OR (layer = 2 AND parent_marketing_profile_id IS NOT NULL AND parent_layer = 1))` | SZ-05 |
| `identity.recovery_codes` | `id`, `user_id` FK, `code_hash`, `consumed_at` | | SZ-08 |
| `audit.audit_logs` | `id`, `occurred_at`, `actor_user_id`, `actor_role`, `action`, `entity_type`, `entity_id`, `outcome`, `ip_address`, `user_agent`, `correlation_id`, `changes` jsonb, `metadata` jsonb | append-only trigger; indexes (`occurred_at` desc), (`actor_user_id`, `occurred_at`), (`entity_type`, `entity_id`), (`action`, `occurred_at`) | SZ-02 (write), SZ-07 (read) |
| `platform.languages`, `platform.settings`, `platform.data_protection_keys` | see [localization.md](../architecture/localization.md) | | F4 / S1 |

The marketing constraints enforce **in the database**:
- a Layer 2 profile's parent exists and is Layer 1;
- a Layer 1 profile has no parent;
- there are no deeper levels;
- a Layer 1 profile with Layer 2 children cannot change layer.

The application enforces the same rules with clear errors (`identity.marketing.invalid_parent`…).

**Future modules:**
- Subscription, Learning and Assessment tables reference `identity.users.id`.
- Referral attribution and coupon ownership reference `identity.marketing_profiles.id` (roadmap §4).
- Class scope goes through `IClassAccessService`.
- Every module writes audit events through `IAuditLog`.

## 7. Authorization (SZ-03, SZ-04, SZ-05)

- **Secure by default:** a fallback authorization policy requires an authenticated, active session for every endpoint. Anonymous endpoints are explicit and listed:
  - `/health/live`, `/health/ready`, `GET /api/v1/system/info`, `GET /api/v1/system/health`;
  - `GET /api/v1/auth/csrf`;
  - `POST /api/v1/auth/login`, `/refresh`, `/forgot-password`, `/reset-password`, `/accept-invitation`;
  - Swagger (Development only).
- **Role policies:** `SuperAdminOnly`, `Staff` (SuperAdmin or AcademicAdmin), `MarketingOnly`, `StudentOnly`.
- **Permission policies (SZ-03):** `[RequirePermission(Permissions.Users.Manage)]` resolved from `role_permissions` (cached, invalidated on change).
  - SuperAdmin implicitly has every permission and its mapping cannot be edited.
  - AcademicAdmin and Marketing mappings are editable by SuperAdmin.
  - Initial catalog: `users.read`, `users.invite`, `users.manage-status`, `roles.manage`, `sessions.manage`, `audit.read`, `marketing.manage`, `settings.manage`. Later modules add their own (`academic.manage`…).
- **Resource and scope checks run in the handler, never trusting client-supplied ids:**
  - `/me/...` endpoints always use the session's user id.
  - `IClassAccessService` (SZ-04): SuperAdmin has every class; AcademicAdmin and Marketing only their `user_class_access` classes; Students only their own class and, after P3, an active subscription.
  - `IMarketingScope` (SZ-05): Layer 1 sees itself and its Layer 2 profiles and their students; Layer 2 sees only itself and its own students.
  - Records outside the caller's scope return **404** (`resource.not_found`), not 403, so their existence is not revealed (IDOR protection).
- **Privilege-escalation protection:**
  - Only SuperAdmin changes roles or SuperAdmin-level settings; the SuperAdmin role is never assignable through the API.
  - Users cannot change their own role or status.
  - Layer 2 cannot create Marketing accounts.
  - The **last active SuperAdmin** cannot be suspended, blocked, disabled, deleted or demoted. The check runs inside the same transaction, with a row lock on the SuperAdmin set.
- **Language** (`preferred_language_code`, `Accept-Language`) never takes part in any authorization, scope or subscription decision.

## 8. Lockout and rate limiting (SZ-02, SZ-08)

- **Account lockout** (database, works across instances): 5 failed sign-ins → locked for 15 minutes (Identity lockout).
- **Rate limiting** (ASP.NET Core rate limiter, **per API instance**): on sign-in, forgot/reset password, refresh, invitation creation and invitation acceptance endpoints, partitioned by client IP (and by normalized email for sign-in). Exceeding it returns `429 rate_limit.exceeded`.
- **Known limitation:** with several API instances, each instance counts separately. A distributed limiter (Redis) is a later decision. Account lockout is already global.
- **SZ-08 adds:**
  - mandatory TOTP for SuperAdmin, with QR enrollment and 10 one-time recovery codes. The codes are stored hashed, and the authenticator key is encrypted with Data Protection;
  - sign-in step-up (password → `mfa_required` → `POST /auth/2fa/verify`);
  - security headers on API and frontend.
- **Production go-live requires SZ-08.**

## 9. Audit (write path in S1, viewer in SZ-07)

- `IAuditLog` (Application) records an event **in the same transaction** as the change it describes. Infrastructure implements it.
- **Events from S1:**
  - sign-in success, failure and lockout; sign-out;
  - refresh-token reuse detected;
  - invitation sent, resent and accepted;
  - password reset requested and completed, password changed;
  - account created, status changed, role changed;
  - session revoked.
- **Events added by later modules:** permission mapping changes (SZ-03), class assignments (SZ-04), marketing hierarchy changes (SZ-05), 2FA events (SZ-08), and each business module's sensitive operations.
- **Redaction:** before storing, `changes` and `metadata` are filtered by a deny-list of field names (`password*`, `*token*`, `*secret*`, `*key*`, `security_stamp`, `code`, `recovery*`…) and value patterns. Values are replaced with `"[redacted]"`. Raw request bodies are never logged.
- **Append-only:** a database trigger rejects `UPDATE` and `DELETE` on `audit.audit_logs`. Reading requires `audit.read`.
- **Retention:** pending a separate decision. It stays configurable, and no deletion job exists.

## 10. Endpoints (planned)

| Module | Endpoints |
|---|---|
| SZ-02 | `GET /api/v1/auth/csrf`; `POST /api/v1/auth/login`, `/refresh`, `/logout`, `/forgot-password`, `/reset-password`, `/accept-invitation`; `GET /api/v1/me`; `PUT /api/v1/me/language` |
| SZ-01 | `GET /api/v1/users` (paged, filter by role/status/search); `GET /api/v1/users/{id}`; `POST /api/v1/users/invitations` (SuperAdmin: AcademicAdmin in S1; Marketing Layer 1 from S3, when Marketing profiles exist); `POST /api/v1/users/{id}/status`; `POST /api/v1/users/{id}/invitations/resend` |
| SZ-06 | `GET /api/v1/me/sessions`; `DELETE /api/v1/me/sessions/{id}`; `POST /api/v1/me/sessions/revoke-others`; `PUT /api/v1/me/password`; `POST /api/v1/users/{id}/sessions/revoke` |
| SZ-03 | `GET /api/v1/roles`; `GET /api/v1/permissions`; `PUT /api/v1/roles/{id}/permissions` |
| SZ-07 | `GET /api/v1/audit-logs` (cursor pagination, filters); `GET /api/v1/audit-logs/{id}` |
| SZ-08 | `POST /api/v1/auth/2fa/verify`; `POST /api/v1/me/2fa/setup`, `/enable`; `POST /api/v1/me/2fa/recovery-codes` |
| SZ-04 | `GET/PUT /api/v1/users/{id}/class-access`; `PUT /api/v1/me/class` (student, rules decided with SZ-04) |
| SZ-05 | `GET /api/v1/marketing-profiles` (SuperAdmin); `GET /api/v1/me/marketing-profile`; `GET/POST /api/v1/me/sub-marketers` (Layer 1 invites Layer 2); `GET /api/v1/me/referred-students`; `POST /api/v1/me/students/invitations` (Layer 1 and Layer 2) |

## 11. Packages per phase (to be added only when that phase starts)

| Phase | Backend | Frontend |
|---|---|---|
| S1 | `Microsoft.AspNetCore.Identity.EntityFrameworkCore`, `Microsoft.AspNetCore.Authentication.JwtBearer`, `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore`; tests: `Respawn` | `@tanstack/react-query`, `react-hook-form`, `@hookform/resolvers` |
| SZ-08 | none expected (Identity's authenticator support) | a QR-code renderer |

## 12. Frontend per module

| Module | Pages / components |
|---|---|
| SZ-02 | The existing `/login`, `/forgot-password`, `/reset-password` become functional (bilingual), plus `/accept-invitation`; sign-out in panel top bars; language switcher; `proxy.ts` coarse redirect; panel layouts verify the session server-side through `GET /api/v1/me`. The F2 `/register` page and the public "Create account" links stop offering sign-up (accounts are invitation-only); the exact replacement (an invitation-only notice or removal) is confirmed in the S1 plan |
| SZ-01 | Admin › Users (list, detail, invite AcademicAdmin, change status; inviting Marketing Layer 1 is added in S3) |
| SZ-06 | Profile › Security in each panel (sessions, change password) |
| SZ-03 | Admin › Roles & Permissions |
| SZ-07 | Admin › Audit Log (filters, detail) |
| SZ-08 | 2FA setup (QR, recovery codes) and 2FA challenge pages |
| SZ-04 | Admin › User › Class access; student class selection |
| SZ-05 | Admin › Marketing profiles (view); Marketing › Layer 2 management (Layer 1 only), My students, Invite student (Layer 1 and Layer 2), Referral information |

## 13. Tests (every module)

- **Unit:**
  - Domain rules: status transitions, marketing layer/parent rules, last-SuperAdmin rule;
  - validators; the permission catalog; redaction; token hashing.
- **Architecture:**
  - Domain and Application must not reference `Microsoft.AspNetCore.Identity*`;
  - Application must not reference EF Core or Dapper.
- **Integration** (Testcontainers + migrations + Respawn):
  - every auth flow;
  - concurrent refresh and concurrent token consumption (only one wins);
  - reuse detection; immediate revocation;
  - CSRF (missing or invalid token, foreign `Origin`);
  - account enumeration (identical responses); lockout; 429;
  - an **authorization matrix per endpoint**: anonymous 401, wrong role 403, out of scope 404, allowed 2xx;
  - IDOR and escalation attempts;
  - audit events written and redacted.
- **E2E (Playwright, bilingual):** sign-in/out, panel redirects per role, invitation acceptance, each module's admin pages.

## 14. Risks

- Production cookie sharing between `www.` and `api.` depends on the final domain.
- Redis becomes part of the request path for session checks (PostgreSQL fallback).
- Email-dependent flows (password reset and invitations, which are the only way to create accounts) are unavailable in production until a provider is selected.
- Per-instance rate limiting under horizontal scaling.
- Class scope (SZ-04) depends on L1; subscription-based access on P3.
- SuperAdmin accounts have no 2FA until SZ-08.
