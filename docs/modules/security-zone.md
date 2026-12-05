# Security Zone (Zone 2): SZ-01 to SZ-08

**Status: architecture approved 2026-11-04. S1's implementation is closed (2026-11-07): all eight reviewed milestones (S1.1–S1.8, §2a) are completed and approved. S1.1–S1.6 (backend) are completed: identity persistence and Data Protection, the SuperAdmin bootstrap and audit write path, the authentication API (§5.7), account tokens, email, password reset and invitations (§5.8), user management (§5.9), and sessions and account security (§5.10). S1.7 (frontend) is completed: S1.7a (client foundation), S1.7b (sign-in, session resume, panel guards, user menu and sign-out), S1.7c (forgot password, password reset, invitation acceptance) and S1.7d (Profile › Security: account summary, sessions, password change). S1.8 (hardening, §5.11) is completed and approved. The real-API verification (S1.8b) was completed on 2026-11-11 (A1–A6: verified backups, local migration, SuperAdmin bootstrap, real-API checks, signed-in browser checks, final verification), and S1 was operationally closed on 2026-11-11 with the owner's approval. S2 (SZ-03, SZ-07, SZ-08) was closed on 2026-11-13: S2.1a (the permission catalog schema, §6) was completed and accepted on 2026-11-11, S2.1b (stored permissions resolved on every request, §7) was accepted on 2026-11-12, S2.1c (the role-permission endpoints, §7) was accepted on 2026-11-12, S2.2 (the Admin › Roles & Permissions page, §7; S2.2a–S2.2e, including migration M1 applied locally and the real-API verification) was completed and accepted on 2026-11-12, and S2.3 (the audit-log read API, §9) and S2.4 (the Admin › Audit log page, §9, including the real-API verification D6) were completed and accepted on 2026-11-12. The S2.5–S2.8 split and the S2.5 design decisions were approved on 2026-11-12 (§2d). S2.5b (the SuperAdmin TOTP 2FA backend, §2d) was completed and accepted on 2026-11-12, including the security-review corrections; its migration M2 was tested on disposable databases first and has been applied to the local database since 2026-11-23 (verified, after a verified backup). S2.5c (the 2FA frontend that §2d plans as S2.6, pulled forward by the owner's instruction on 2026-11-12, with the regenerated `schema.ts`) was completed and accepted on 2026-11-13; it was verified against the test-only stub API only (not against the real API or a real SuperAdmin), M2 has been applied locally since 2026-11-23, and nothing is enrolled or rolled out. S2.6 (as numbered in §2d) was delivered early through S2.5c, with no remaining implementation; S2.7 (full Content-Security-Policy on API and frontend, security hardening) was completed on 2026-11-13 (steps 1–3 accepted, step 4 documentation review), §5.12; S2.8 (readiness assessment with decisions G1/G3/G4, local real-API verification on disposable infrastructure) was completed on 2026-11-13, closing S2. M2 is not applied to the owner's local database, no real SuperAdmin is enrolled, deployment and rollout are not approved, and the HTTPS edge, Cloudflare, trusted-proxy, HSTS and single-host checks belong to the separate Deployment Readiness milestone (system-overview §7.6); no production readiness claim is made. Decisions in §2c.** Accounts are created by the bootstrap command (the first SuperAdmin, §9.2) and by invitation (§5.8). Frontend behavior: [frontend-architecture.md §5](../architecture/frontend-architecture.md#5-auth-handling-on-the-frontend-from-s1-design-in-security-zonemd-5). See [module-roadmap.md](module-roadmap.md).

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
| SZ-04 | Class and Data Scope Authorization | **S4** (separate milestone, approved 2026-11-04; after L1/LZ-01, using the canonical `academic.classes`; subscription-based access completed by P3). **S4.0 decisions approved 2026-11-19 (§2e); revised S4.0 re-approved 2026-11-19 with OB-1, OB-2, OB-4 and OB-16; S4.1a (declared class, M4a) and S4.1b (the rest of M4: class-access tables, primary class, permission; M4b) implemented 2026-11-19, committed (`eb4a5ac`) and pushed on `feature/s4-student-class-access`; S4.2 (the real class scope) committed (`0396248`) and pushed 2026-11-20; S4.3 (class-access management API, audit, `/me` fields) committed (`44d715d`) and pushed 2026-11-20; S4.4 (the SuperAdmin page `/admin/class-access`) committed (`7542beb`) and pushed 2026-11-21; S4.5 (final verification and closure) approved 2026-11-21, committed (`e43595e`) and pushed; **S4 implementation complete 2026-11-23** (D-1 closed by the owner's waiver of the native Bangla review, not a native-speaker approval); merged into `main` on 2026-11-23 (`4ad8bc1`) after S4.5 was complete and verified (owner decision D-F); M4a and M4b applied to the local database on 2026-11-23** |
| SZ-05 | Marketing Hierarchy and Referral Access | S3 (after SZ-04) |
| SZ-09 (proposed 2026-11-19) | Open Student Registration, Verification and Guardian Protection (BV-1–BV-3) | Milestone R of the approved plan (module-roadmap.md §7; OB-56 approved 2026-11-25), after S4 and before Subscription and S3; placement decision OB-15 resolved by that approval ([student-access-and-registration.md](../architecture/student-access-and-registration.md)). Not started. |

SZ-01 and SZ-02 are delivered together in milestone S1, because user management cannot be used without authentication. Their code stays in separate feature folders (`Identity/Users`, `Identity/Authentication`).

**Approved implementation sequence:** F4 → S1 → S2 → L1 → S4 → S3 → remaining Learning modules → Subscription modules. S1, S2 and S3 keep their meanings; S4 is the added milestone for SZ-04. **Superseded 2026-11-25 (OB-56, Option B):** the reconciled plan in module-roadmap.md §7 is the approved order; S3 (milestone E) follows S4, registration and, at least partly, Subscription.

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
| D10 | Test database cleanup | Approved | Respawn, in the integration-test project only. Not used so far (S1.8): every test class gets its own disposable container, so nothing needs cleaning |
| D11 | Who creates accounts | Approved (corrected 2026-11-04); **superseded 2026-11-19 (BV-1)** | Invitations only; no Student self-registration; SuperAdmin does not invite Students. See §3.3. **Superseded:** public Student self-registration is allowed (email verification mandatory; Students only); invitations and Admin-created accounts remain ([student-access-and-registration.md](../architecture/student-access-and-registration.md), MASTER_INSTRUCTION Part 22) |
| D12 | Roles | Approved | Exactly four fixed system roles; no custom role creation |
| D13 | Class access | Approved (revised) | AcademicAdmin and Marketing need explicitly assigned classes; SuperAdmin has all classes; assignments are implemented in SZ-04 after L1 |
| D14 | Rate limiting | Approved | Per-instance ASP.NET Core rate limiter + database-backed account lockout. Limitation documented (§8) |
| D15 | Security defaults | Approved | Password length ≥ 10, no composition rules; lockout after 5 failures for 15 min; access token 15 min; refresh token 14 days; audit retention **pending** (configurable, no default deletion) |
| D16 | Packages | Approved (revised) | Only what each phase needs (§11) |
| D17 | `IAppDbContext` | Approved | Keep the name; correct its obsolete comment. Atomic multi-write operations get a purpose-built transaction abstraction |
| D18 | Phone/SMS | Approved; **partly superseded 2026-11-19 (BV-1)** | Out of scope until a provider is chosen. **Now:** mobile verification is supported where practical and required by the approved risk policy; it still needs a provider (decision OB-9). Phone login stays out of scope (D5) |

Additional approved answers (Q-series, 2026-11-04):
- Reset, verification and invitation tokens are stored hashed (§5.4).
- The four account statuses are those in §3.2.
- Audit events are written from S1.
- Accounts created for other people use email invitations, never temporary passwords.
- AcademicAdmin does not manage Students initially.

## 2a. S1 implementation decisions (S1-A–S1-K, approved 2026-11-05)

| # | Decision | Rule |
|---|---|---|
| S1-A | Milestones | S1.1 identity persistence and Data Protection → S1.2 bootstrap and audit write path → S1.3 authentication API → S1.4 account tokens and email → S1.5 user management → S1.6 sessions and account security → S1.7 frontend → S1.8 hardening, tests and docs. Review and approval after each |
| S1-B | JWT signing | HMAC-SHA256, key of at least 256 random bits in `Jwt:SigningKey` (user secrets or environment variables only), validated `Jwt:Issuer` and `Jwt:Audience`. **Rotation:** tokens are signed with the current key (with a `kid`); keys listed in `Jwt:PreviousSigningKeys` are still accepted for an overlap of at least the access-token lifetime (15 min), then removed. Refresh tokens are opaque and unaffected (S1.3) |
| S1-C | Data Protection certificate | §5.6; development procedure in [backend/README.md](../../backend/README.md#data-protection-certificate). Tests use temporary certificates generated in memory |
| S1-D | First SuperAdmin | A one-shot command mode of the API that does not start the web server (S1.2) |
| S1-E | `/register` | No public account creation: the links are removed and `/register` becomes a localized invitation-only page (S1.7). **Superseded 2026-11-19 (BV-1):** `/register` becomes the Student self-registration page in the registration milestone (OB-15); until then the implemented invitation-only page stays unchanged |
| S1-F | `student_profiles` | Basic table in S1 (no `class_id`, no referral fields); class in S4, referral in S3 |
| S1-G | Panel authentication | `proxy.ts` redirects when `lp_at` is absent (a hint, never proof of authentication); panel layouts check `GET /api/v1/me` at request time; the API stays authoritative; the F4.5 cookie rules are kept |
| S1-H | Language preference | Applied after sign-in through a page load; explicit switches also call `PUT /api/v1/me/language`; background fetches never write `lp_locale` |
| S1-I | Localization endpoint | `GET /api/v1/localization` is on the explicit anonymous list (§7) |
| S1-J | Git checkpoint | Verified with `git ls-remote` (2026-11-05): all F4 commits are on GitHub |
| S1-K | Packages | Stable versions compatible with .NET 10, added only in the milestone that needs them; `zod` declared explicitly; no unrelated upgrades |
| – | Cookie domain | Host-only by default (no `Domain` attribute) until the deployment domain is decided |
| – | Session lifetime | **Sliding 14 days:** every successful refresh issues a new refresh token valid for 14 days and moves `sessions.expires_at` forward. **There is no separate absolute maximum session lifetime in S1** (§5.3) |

### 2b. S1.3 decisions (approved 2026-11-05)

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

### 2c. S2 decisions (approved 2026-11-11)

| # | Decision | Rule |
|---|---|---|
| 1 | Order | SZ-03 → SZ-07 → SZ-08 |
| 2 | SuperAdmin permissions | Implicit: SuperAdmin always holds every permission; no stored or editable mappings for SuperAdmin |
| 3 | SuperAdmin-only permissions | `roles.manage`, `settings.manage`, `sessions.manage`, `users.invite`: never grantable to AcademicAdmin or Marketing |
| 4 | Initial mappings | AcademicAdmin and Marketing start empty |
| 5 | Lookup | Stored permissions are read from PostgreSQL on every request, without an application cache; changes apply on the next request (§5.1 is corrected when this is implemented in S2.1b) |
| C-a, N6 | S3 invitations | `users.invite` stays SuperAdmin-only; S3 introduces separate marketing-specific invitation permissions |
| N1, R6 | Database enforcement | `role_permissions` accepts only AcademicAdmin and Marketing rows and only delegable permissions, enforced by constraints and foreign keys (also against direct SQL) |
| N2 | Classification | Every catalog entry declares its delegability explicitly; the default for new entries is SuperAdmin-only; tests keep the code catalog and the database identical |
| N3 | `PUT /roles/{id}/permissions` | Replaces the complete set; only AcademicAdmin and Marketing are targets; SuperAdmin, unknown and non-delegable codes are rejected; concurrent updates serialized by row locking; added and removed codes audited |
| N4 | Read access | `GET /roles` and `GET /permissions` require `roles.manage` (SuperAdmin only) |
| N5 | Audit | `identity.role_permissions_changed`, entity `role`, added and removed codes, never secrets |
| R1 | `audit.read` | Temporarily **not delegable** (also in the database); making it delegable needs SZ-07 decision 6 (audit access, visible fields, privacy) and a separately approved change |
| R2 | Labels | The database `description` is concise technical English; interface labels and explanations come from the `bn`/`en` message catalogs, keyed by the stable code. Groups: `users`, `sessions`, `roles`, `audit`, `marketing`, `settings` |
| R7 | Ids | Fixed, stable permission ids defined in code and used by the migration seed and the tests |

### 2d. S2.5–S2.8 split and S2.5 decisions (SZ-08; approved 2026-11-12, design only)

**Status: these are approved design decisions (2026-11-12). Their backend implementation, S2.5b, was completed and accepted on 2026-11-12 (details, review corrections and evidence in `PROJECT_STATUS.md`). S2.5c, the 2FA frontend planned below as S2.6 (pulled forward by the owner's instruction on 2026-11-12; the table is kept as approved), was completed and accepted on 2026-11-13 (frontend-architecture.md §5.7): verified against the test-only stub API only, not against the real API or a real SuperAdmin. S2.6 is therefore delivered early through S2.5c, with no remaining implementation (owner clarification, 2026-11-13); its row below is kept as the historical plan. M2 was applied to the owner's local database on 2026-11-23 (with its own approval, after a verified backup); no real SuperAdmin is enrolled before a separately approved rollout (the owner's SuperAdmin had no 2FA enrolled as of 2026-11-23).**

**Phase split (approved):**

| Phase | Content |
|---|---|
| S2.5 | SuperAdmin TOTP 2FA, **backend** |
| S2.6 | 2FA frontend: QR enrollment and recovery-code presentation, the 2FA challenge page |
| S2.7 | Full Content-Security-Policy on API and frontend, and security hardening, including the recorded `Cache-Control: no-store` gap on responses produced before the controller action runs |
| S2.8 | Real-API verification and S2 closure |

**S2.5 decisions (approved):**

| # | Decision | Rule |
|---|---|---|
| S2.5-1 | Scope | Mandatory TOTP 2FA applies to **SuperAdmin only** (D8). Other roles stay outside S2.5 |
| S2.5-2 | Enrollment | The existing SuperAdmin must complete enrollment at the **next sign-in after rollout**. No grace period |
| S2.5-3 | Partial sign-in | A correct password alone never creates a usable authenticated session. It yields a purpose-bound, **5-minute, single-use opaque intermediate token**, stored hashed and delivered in an `HttpOnly`, `Secure` cookie (`Secure` as for every auth cookie, §5.1). It grants access only to the matching 2FA setup or verification operations |
| S2.5-4 | TOTP parameters | SHA-1, 6 digits, 30-second period, a fixed ±1 time-step clock-skew window |
| S2.5-5 | Replay | The last accepted time step is recorded and enforced atomically: a code is never accepted twice |
| S2.5-6 | Failures | Failed 2FA attempts count toward the existing lockout policy (D15). The verification endpoint has an explicit rate limit (D14) |
| S2.5-7 | Recovery codes | 10 one-time codes, displayed only once; only their hashes are stored (`identity.recovery_codes`, §6) |
| S2.5-8 | Regeneration | Requires the password **and** a valid TOTP code; invalidates all previous recovery codes |
| S2.5-9 | Enabling 2FA | Revokes all existing sessions; the owner signs in again with 2FA |
| S2.5-10 | Recovery-code use | Consumes that code atomically and revokes the user's other active sessions |
| S2.5-11 | Break-glass | A local CLI procedure (command mode, like the bootstrap, D9/S1-D), with explicit operator confirmation and an audit event; **never a public API bypass**. It must exist and be tested before the real SuperAdmin is enrolled |
| S2.5-12 | Migration M2 | Tested on disposable databases. Applying it to the owner's local database needs a separate explicit approval and verified backups before and after |

**Already fixed elsewhere:** the authenticator key is encrypted with Data Protection (§5.6, §6, §8); `amr` is already a session claim (§5.1).

**Still open (not decided by these approvals):** rate limits for the other 2FA endpoints (setup, enable, recovery-code regeneration; only the verification endpoint is decided); the QR renderer and its package (S2.6, §11; chosen in S2.5c: `qrcode-generator` 1.4.4, rendered locally as SVG; accepted with S2.5c on 2026-11-13); a full-CSP proof of concept (S2.7; done: the CSP is enforced on API and frontend, §5.12); the real-API verification plan (S2.8).

**Outside S2.5–S2.8:** the minimal Zone 4 default-language settings page is scheduled separately, after S2 closure (owner decision 2026-11-12); it stays on the roadmap.

### 2e. S4 decisions (SZ-04, class and data scope; approved 2026-11-19, design only)

Approved by the owner on 2026-11-19 after the S4-A readiness assessment (verdict READY AFTER DECISIONS). S4.0 records them; nothing is implemented yet. They extend D4 and D13 and the S4 outline in §5.5, §6, §7, §10 and §12, which are updated to match.

| # | Topic | Decision |
|---|---|---|
| S4-D1 | Admin UI | A dedicated page `/admin/class-access`. The full Admin › Users module is **not** brought forward. |
| S4-D2 | Permission | A new **SuperAdmin-only, non-delegable** permission for managing class access, seeded by M4 and covered by the startup catalog check (R5). Proposed: code `users.manage-class-access`, group `users`, fixed id `00000000-0000-7000-8000-000000000111` (the catalog grows to 11). The code is confirmed in S4.1. **Confirmed by the owner 2026-11-19 and implemented in S4.1b:** `users.manage-class-access`, id `…0111`, group `users`, SuperAdmin-only; it covers both the class assignments of AcademicAdmin and Marketing and the approved class access of Students (OB-2). |
| S4-D3 | Student class (**superseded 2026-11-19 by S4-D3R below**) | SuperAdmin can assign or change a Student's class; S4 delivers the backend capability and the administrative workflow. In S3, the Marketing invitation flow uses the same assignment rules: the inviting marketer can assign only one of its own authorized classes. Student self-selection (`PUT /me/class`) is **deferred**. A Student without an assigned class has **no** class access. |
| S4-D4 | Backward compatibility | **Default deny.** Existing AcademicAdmin accounts get no implicit class access; SuperAdmin assigns their classes explicitly. M4 backfills nothing. |
| S4-D5 | Marketing scope | Marketing class assignments and their authorization are built in S4 and exercised with **test data** until S3 provides real Marketing invitations and accounts. Layer 1 does **not** manage Layer 2 class assignments in S4; any such delegation needs a separate future decision. |
| S4-D6 | Errors | Out-of-scope academic resources keep L1's **level-specific 404s** (`academic.<level>.not_found`), not a generic `resource.not_found`. |
| S4-D7 | Database integrity | A **database-level** constraint restricts `user_class_access` to AcademicAdmin and Marketing accounts: a composite foreign key or an equivalent enforceable constraint. It is not weakened to an application-only check without the owner's approval. Compatibility with PostgreSQL and EF Core must be verified before the design is final (see the design note below). |
| S4-D8 | In-flight requests | **Next-request semantics**, as for permissions (S2.1b): a revocation applies from the user's next request. **Known limitation:** the scope check runs before a write's transaction, so a request already authorized and in flight may complete after a concurrent revocation. |
| S4-D9 | Query frequency | **Request-scoped memoization** only: within one request the scope is read once. No cross-request cache and no Redis cache for class scope. |
| S4-D10 | Concurrent updates | **Full-set replacement with a lock on the target user's row**, following S2.1c. A no-op update changes nothing and writes no audit event. |
| S4-D11 | Inactive accounts | Assignments are **kept** when an account becomes Suspended, Blocked or Disabled. Such an account gets no access while inactive (it cannot hold a session, and the scope service also requires an active account); reactivation restores the retained assignments. A **deleted** account never gets access. |
| S4-D12 | AcademicAdmin invitation | No classes are assigned as part of an AcademicAdmin invitation in S4; SuperAdmin assigns them separately after the account is provisioned. |
| S4-D13 | `GET /me` (**superseded 2026-11-19 by S4-D13R below**) | The authenticated profile exposes the Student's `classId`, or `null` when none is assigned. |
| S4-D14 | Migration | M4 is implemented and verified on **disposable infrastructure only**. The local `learning_platform` database is not migrated or modified; any future local migration needs a separate approval and a verified backup. |

**Mandatory constraints (owner, 2026-11-19):**
1. Reuse `academic.classes`; never introduce a duplicate Class entity (D4).
2. ~~Invitation-only registration stays; there is no public Student registration (D11).~~ **Superseded 2026-11-19 by constraint 2R below.**
3. One role per user stays (D3).
4. SuperAdmin has every class **without** stored assignment rows.
5. AcademicAdmin and Marketing have only their explicitly assigned classes.
6. ~~A Student has only its single assigned class.~~ **Superseded 2026-11-19 by constraint 6R below.**
7. Permissions and class scope are **independent** requirements: an operation needs both.
8. Fail closed: anonymous requests, a missing user and Worker or other no-user contexts get **no** class.
9. `IClassAccessService` stays in the Security/Application contract boundary.
10. The real implementation **replaces** `UnscopedClassAccessService` (done in S4.2: `ClassAccessService`; the development implementation is deleted).
11. An S4 composition test covers the API and the Worker.
12. The deferred L1 follow-ups stay visible; S4 is not expanded to unrelated work.
13. The student-facing UI stays simple and age-appropriate.

**Design note on S4-D7 (verified against the existing code, 2026-11-19; final confirmation in S4.1 schema tests):** the proven S2.1a pattern applies.
- `role_permissions` references `permissions(id, is_delegable)` through an EF Core alternate key and a composite foreign key (`PermissionConfiguration`, `RolePermissionConfiguration`).
- For S4, `user_class_access` would store `role_id` with `CHECK (role_id IN (<AcademicAdmin id>, <Marketing id>))` and a composite foreign key (`user_id`, `role_id`) → `identity.users (id, role_id)`. That target needs a unique alternate key on `users (id, role_id)`.
- This is compatible with PostgreSQL and EF Core: `ApplicationUser.RoleId` is set only in its constructor and never changed today, and role changes are a deferred feature.
- **Consequence:** while the alternate key exists, EF cannot change a user's `role_id`. A future role-change feature therefore needs a reviewed migration path, and assignments must be removed before a role leaves AcademicAdmin or Marketing (the composite key enforces this).
- `IdentityModelDriftTests` and the schema tests will reflect the new key.

**Design details settled in S4.1 within these decisions (no new policy):**
- the exact permission code;
- the error codes of the new endpoints (for example, an ineligible target role, an unknown class id);
- ~~whether SuperAdmin may also clear a Student's class (`null`), which by S4-D3 leaves the Student without class access;~~ superseded by the revocation of approved class access (S4-D3R);
- the behaviour when a Student account has no `student_profiles` row (Students are created only from S3; until then they exist only as test data). **Settled by the owner 2026-11-19 (S4.1b):** approved access references the Student *user*, so a Student may hold approved access without a profile; without a profile there is no primary class; a profile created later may set its primary class only to an already approved class. Profiles are never created automatically.
- **Primary class on revocation (owner, 2026-11-19, S4.1b):** revoking the class that is the primary class clears the primary class in the same transaction; a primary class never points to revoked access (enforced by the database, see §6).

#### S4.0 revision for the Business Vision Expansion (2026-11-19; **re-approved by the owner 2026-11-19**)

The owner's business decisions BV-1–BV-6 of 2026-11-19 ([student-access-and-registration.md](../architecture/student-access-and-registration.md), MASTER_INSTRUCTION Part 22) change the Student side of S4. This revision is documentation only.

- **Still valid, unchanged:** S4-D1, S4-D2, S4-D4, S4-D6, S4-D7, S4-D8, S4-D9, S4-D10, S4-D11, S4-D12, S4-D14, and constraints 1, 3, 4, 5 and 7–13.
- **Still valid, with a clarification:** S4-D5. Marketing class assignments are unchanged, but Marketing never sets or changes a Student's approved class or entitlement (BV-3).
- **Superseded:** S4-D3, S4-D13, and constraints 2 and 6. They are replaced as follows.

| # | Revised decision (proposed; needs the owner's approval) |
|---|---|
| S4-D3R | **Student class access is *approved* class access** and may cover several classes. It is granted and revoked only by an authorized Admin (who exactly: OB-2), never by Marketing. The Student's **declared** class (registration or invitation) grants nothing. A Student without approved access has no class scope. Students request changes; an Admin reviews them (BV-3). If Marketing Student invitations remain (OB-13), the marketer may propose only one of its own classes as the declared class; approval stays with the Admin. Revocation keeps history (status and audit) and never deletes learning progress or results. |
| S4-D13R | `GET /me` exposes, for Students, the **declared** class id (nullable) and the **approved** class ids (possibly empty), plus a primary/current class if OB-4 keeps one. Field names are settled in S4.1. Subscription entitlements are not part of `/me` in S4 (P3). |
| S4-D15 | **Data model:** approved Student class access is stored separately (recommended OB-1 (a): `identity.student_class_access` with status, approver, approved/revoked times; several rows per Student possible). `student_profiles.declared_class_id` replaces the planned `class_id` and is never an access source. S4-D7's constraint on `user_class_access` (AcademicAdmin and Marketing only) stays as approved. |
| S4-D16 | **Student scope rule:** `IClassAccessService` gives a Student exactly its approved classes, and only for an active, non-deleted account with a verified email. Everything else gets no class (fail closed). |
| S4-D17 | **Entitlements are separate:** `IClassAccessService` never decides subscriptions. Premium content additionally needs an independent entitlement check of the Subscription module (P3; proposed `ISubscriptionEntitlementService`). |
| S4-D18 | **S4's Student scope (OB-16, recommended (a)):** S4 builds approved Student class access, its Admin grant and revoke (API, audit, `/admin/class-access`), and the declared-class column. Registration, the declared-class capture and the change-request workflow come with the registration milestone (OB-15). |

- **Constraint 2R:** public Student self-registration is allowed (BV-1), in the registration milestone, not in S4. It creates only Student accounts and needs email verification; invitations and Admin-created accounts remain.
- **Constraint 6R:** a Student has only its **approved** classes, possibly several. The declared class grants nothing. Premium content also needs an active entitlement, checked independently (P3).
- **Checked against the complete prompt (2026-11-19):** consistent with the invariants I-6, I-7, I-14 and I-15 and the module boundaries (business-modules.md). S4 keeps class scope separate from subscription entitlement, which belongs to the Subscription module (P3). The device and session extension (operations-governance.md §1) builds on SZ-06 and is not part of S4. S4 is milestone B in the proposed plan (roadmap §7).
- **Re-approval:** the revised S4.0 needs the owner's re-approval of S4-D3R, S4-D13R and S4-D15–S4-D18, constraints 2R and 6R, and the open choices that S4.1 depends on: OB-1, OB-2, OB-4 and OB-16. OB-3 is also needed before Students can receive access other than by Admin approval. S4.1 does not start before that re-approval.
- **Re-approved (owner, 2026-11-19):** S4-D3R, S4-D13R, S4-D15–S4-D18 and constraints 2R and 6R, with these choices:
  - **OB-1:** approved Student class access is stored in a separate `identity.student_class_access` table;
  - **OB-2:** during S4, only SuperAdmin grants or revokes Student class access;
  - **OB-4:** a nullable primary/current class may be stored, but it must always reference one of the Student's currently approved classes, and it never grants access by itself;
  - **OB-16:** S4 supports Admin grant and revoke only; registration-based class assignment and Student class-change requests belong to later milestones.
  - OB-3, OB-17 and OB-56 remain open. (OB-56 was approved on 2026-11-25; OB-3 and OB-17 are still open.)
- **S4.1 is delivered in two parts (2026-11-19; committed (`eb4a5ac`) and pushed on `feature/s4-student-class-access`).** S4.1a is the declared class (migration M4a); S4.1b is the rest of the planned "domain, persistence, M4" (migration M4b). Both migrations stay separate.
- **S4.1a as implemented (the declared class):**
  - `StudentProfile.DeclaredClassId` (nullable) with `DeclareClass(Guid?)`; an empty id is refused. Descriptive only.
  - `identity.student_profiles.declared_class_id`: nullable `uuid`, foreign key `fk_student_profiles_classes_declared_class_id` → the canonical `academic.classes` with `ON DELETE RESTRICT`, and an index. Existing profiles keep `NULL`; nothing is backfilled.
  - Migration `20261119111027_Identity_StudentDeclaredClass` (additive; Down removes only the column, its key and index). Verified on disposable databases only; **not applied** to the local `learning_platform` database.
  - The declared class is read by no authorization code: `IClassAccessService` was unchanged in S4.1 (the development `UnscopedClassAccessService`, replaced in S4.2), Students still get `403` on academic endpoints, and a test asserts that the class scope is the same with and without a declared class.
- **S4.1b as implemented (the rest of M4; migration `20261119114059_Identity_ClassAccess`):**
  - **Domain:** `UserClassAccess` (AcademicAdmin or Marketing only; granted by, granted at; a revocation removes the row, S4-D10); `StudentClassAccess` with `StudentClassAccessStatus` `Approved`/`Revoked`, `Revoke(by, at, profile)` (clears the profile's primary class when it is the revoked class) and `Approve(by, at)` (re-approval reuses the row); `StudentProfile.PrimaryClassId` with `SetPrimaryClass(access)` (an approved class of this Student only) and `ClearPrimaryClass()`.
  - **Database:** the alternate key `ux_users_id_role_id`; `identity.user_class_access` and `identity.student_class_access` (both start empty); `student_profiles.primary_class_id` with the generated `primary_class_access_status` and a deferred composite foreign key; the permission `users.manage-class-access` (no eligibility row). Details in §6.
  - **Not in S4.1** (later phases, each needing approval): the real `IClassAccessService` (S4.2), the management API, audit events and `/me` fields (S4.3, S4-D13R), `/admin/class-access` (S4.4) and the real-API verification (S4.5). At S4.1, the development `UnscopedClassAccessService` still gave every signed-in session every class; S4.2 replaces it (below).
- **S4.2 as implemented (2026-11-19; independent review PASS WITH FOLLOW-UPS, all approved follow-ups completed 2026-11-20; committed as `0396248` and pushed on `feature/s4-student-class-access` 2026-11-20; owner decisions D1–D5):**
  - **The real `IClassAccessService`:** `ClassAccessService` (Application) replaces the development `UnscopedClassAccessService`, which is deleted (constraint 10). It reads identity and role from the database-checked `ICurrentUserProfile` of the request, never from token claims alone.
    - SuperAdmin: every class, without rows and without a query.
    - AcademicAdmin and Marketing: exactly their `user_class_access` classes; none without rows (default deny, S4-D4).
    - Student: exactly its **Approved** `student_class_access` classes; never revoked rows, the declared class or the primary class.
    - No profile (anonymous, the Worker), an unknown role, or an account that is not eligible: no class (fail closed, constraint 8).
  - **Pure rules:** `ClassScopeRules` (role → basis; account state → scope), unit-tested for every role and state.
  - **Purpose-built reads (decision I3, owner decision D2):** `IClassAccessReadQueries` (Application) with `ClassAccessReadQueries` (Infrastructure, EF Core): one SQL statement per read; the statement itself requires the stated role, a not-deleted account usable now (`Active`, or `Suspended` with an ended suspension, as `AccountAccess`) and, for a Student, a confirmed email. `ClassScopeRules` applies the same conditions again. `CurrentUserProfile` is unchanged.
  - **Once per request:** the scope is read at most once per request (scoped service, result kept for the request only; no cross-request or Redis cache, S4-D9); a grant or revocation applies from the next request (S4-D8).
  - **Registration:** `AddApplication` registers `IClassAccessService` → `ClassAccessService` for the API and the Worker; `AddInfrastructure` registers the reads. No migration.
  - **Consequence (owner decision D1, approved):** an AcademicAdmin sees no class until it is assigned classes, and S4.3 provides the assignment API; until then assignments are test data. S4 is not merged into `main` before S4.3 is complete and approved (**superseded 2026-11-20 by owner decision D-F:** not before S4.5 is complete and verified).
  - **Unchanged:** the `IClassAccessService` contract and its academic consumers, permissions (checked independently), the level-specific 404s (S4-D6), the API contract and the frontend. Subscriptions are not involved (S4-D17).
- **S4.3 owner decisions (approved 2026-11-20, after the S4.3 readiness assessment READY WITH DECISIONS):**
  - **D-A:** the complete planned S4.3 scope: staff assignments, Student approval and revocation, and the `/me` fields.
  - **D-B:** one shared `GET`/`PUT /api/v1/users/{id}/class-access` with full-set replacement for every eligible role.
  - **D-C:** `/me` exposes a nullable `studentClassAccess` object for Students only, with the **effective** approved classes.
  - **D-D:** existing accounts that are not eligible may hold stored access: Suspended (until the suspension ends), Blocked and Disabled accounts get no class scope, and a Student also needs a verified email before its approved classes give any scope. **Corrected 2026-11-21 (S4.4 review M1):** an invitation-pending AcademicAdmin or Marketing account is Active and the staff rule (S4.2) needs no confirmed email, so it does have class scope; it cannot use it until it can sign in (after accepting the invitation). The same holds while a sign-in lockout lasts. The rules themselves are unchanged. Deleted accounts are `404`.
  - **D-E:** no API sets a primary class in S4.3; revoking the primary class still clears it.
  - **D-F:** S4 is not merged into `main` before S4.5 is complete and verified (replaces the S4.3 gate of D1).
  - **D-G:** the real-API e2e fixture sets the AcademicAdmin's classes through the new API (no direct SQL) and restores them.
- **S4.3 as implemented (2026-11-20; final review PASS WITH FOLLOW-UPS; committed as `44d715d` and pushed 2026-11-20):**
  - **Endpoints** (`UsersController`; both require `users.manage-class-access`, SuperAdmin-only and never delegable; the handlers check the SuperAdmin role again and answer `403` otherwise; `PUT` needs the anti-forgery token and an allowed Origin):
    - `GET /api/v1/users/{id}/class-access` → `UserClassAccessResponse { userId, role, classIds }` (grade order): the assignments of an AcademicAdmin or Marketing account, or a Student's **approved** classes.
    - `PUT /api/v1/users/{id}/class-access` with `ReplaceClassAccessRequest { classIds }` replaces the complete set; an empty list removes everything. The response is the set this request committed.
  - **Refusals:** `400 validation.failed` (missing list, an unknown or empty class id, a duplicate, more entries than the 8 canonical classes); `403 auth.forbidden`; `404 identity.user.not_found` (unknown or deleted); `422 identity.class_access.superadmin_implicit` (a SuperAdmin account, also the caller's own: every class without rows, constraint 4); `422 identity.class_access.role_not_eligible` (any other role; none exists today). Every refusal changes nothing; the messages are in Bangla and English (`ErrorMessages.resx`, `ErrorMessages.bn.resx`).
  - **One transaction (S4-D10):** the target's user row is locked (`SELECT … FOR UPDATE`, the user-management lock order) and its role is read under the lock, never from the request; the stored set is read and only the difference is written; the audit event is recorded in the same transaction. A no-op rolls back: no write, no audit event. Concurrent updates of one account are serialized, and an update waits for a concurrent status change of the same account.
  - **AcademicAdmin and Marketing:** added classes are inserted (`granted_by` = the SuperAdmin, `granted_at` = now) and removed ones deleted (S4-D10). Audit `identity.class_access_changed`, entity `user`, `changes { added, removed }` (class ids, grade order), `metadata { role }`.
  - **Students:** added classes are approved (a new row, or the revoked row approved again: one row per Student and class); removed ones are revoked and kept (S4-D3R). Revoking the primary class clears it in the same transaction (OB-4, enforced by the database too). Audit `identity.student_class_access_changed`, `changes { approved, revoked }`, `metadata { role, primaryClassCleared }`.
  - **Status not checked (D-D):** an inactive or unverified account keeps or receives stored access; the class scope (S4.2) still gives it no class until it is usable.
  - **`/me`, sign-in and the second sign-in step (D-C):** `MeResponse.studentClassAccess` is `null` for every role but Student, without a further query. For a Student, one SQL statement reads the account state, the approved rows and the profile; the stored approved classes pass through `ClassScopeRules` (the scope rule of S4.2), so `approvedClassIds` is empty for an inactive, deleted or unverified Student; `declaredClassId` is shown as stored (never an access source); `primaryClassId` only when it is one of the effective approved classes. Sign-in answers before a session profile exists, so the reader (`StudentClassAccessReader`) is keyed by the user id.
  - **Code:** Application `Identity/ClassAccess/` (`IClassAccessRepository`, `IClassAccessManagementReadQueries`, `GetUserClassAccessHandler`, `ReplaceUserClassAccessHandler`, the request validator, `StudentClassAccessReader`); Infrastructure `ClassAccessRepository`, `ClassAccessManagementReadQueries`; contracts `ClassAccessContracts.cs` and `MeResponse.StudentClassAccess`. No migration: the S4.1 schema already covers every rule.
  - **Frontend integration:** `schema.ts` regenerated; the Audit log labels the two new actions in Bangla and English; the real-API academic spec assigns the fake AcademicAdmin Class 9 through the API and restores it (D-G). The page `/admin/class-access` is S4.4.
  - **Not in S4.3:** the page (S4.4), the real-API closure (S4.5), primary-class selection (D-E), registration, change requests, entitlements, role changes and Marketing delegation.
- **S4.4 owner decisions (approved 2026-11-20, after the S4.4 readiness assessment READY WITH DECISIONS):**
  - **D-1:** the class-access response (GET and PUT) adds a nullable `student { declaredClassId, primaryClassId }` for Students (`null` for staff), as stored; read-only, no primary-class API.
  - **D-2:** the response adds `effectiveClassIds`, decided by the server with the existing class-scope rules (S4.2); the frontend never decides; the stored classes stay separate.
  - **D-3:** the Student "My class" card is deferred to a later milestone.
  - **D-4:** Bangla terms «শ্রেণির প্রবেশাধিকার» (class access), «নির্ধারিত শ্রেণি» (staff), «অনুমোদিত শ্রেণি» (Students), «উল্লেখ করা শ্রেণি» (declared), «প্রধান শ্রেণি» (primary), the existing status words; the staff audit label is «শ্রেণির প্রবেশাধিকার পরিবর্তন করা হয়েছে» / "Class access changed"; the S1/S2 backend "SuperAdmin" wording stays; a native Bangla review before S4.5 closes (waived by the owner on 2026-11-23, S4.5 D-1; not a native-speaker approval).
  - **D-5:** confirmation only when a save removes or revokes classes (for a Student, the dialog says when the primary class is cleared).
  - **D-6:** the academic stub's missing class scope is a known test limitation; the real-API specs verify the server-side scope.
- **S4.4 as implemented (2026-11-20; review PASS WITH FOLLOW-UPS, follow-ups fixed; committed as `7542beb` and pushed 2026-11-21):**
  - **Response contract:** `UserClassAccessResponse { userId, role, classIds, effectiveClassIds, student }`. `effectiveClassIds` is `ClassScopeRules.Resolve` (the S4.2 basis of the role and the account state: usable status, not deleted, and for Students a confirmed email) applied to the stored classes; for `PUT` the account state is the one read under the target's row lock, so the answer is the state the request committed. Staff semantics are unchanged (no email requirement). `student` holds the profile's declared and primary class (`null` fields without a profile); a primary class cleared by the save shows as `null`. No new endpoint, rule or migration.
  - **OpenAPI (follow-up L1):** `NullableReferencePropertySchemaFilter` (targeted; no global rewrite) wraps a nullable reference property as `allOf` + `nullable`, so the generated `schema.ts` says `| null` for `MeResponse.studentClassAccess` and `UserClassAccessResponse.student`; non-nullable references are unchanged (integration tests check both).
  - **Page `/admin/class-access`:** guarded by `users.manage-class-access` (the localized 404 page and nothing fetched otherwise); navigation item with the same permission. The account picker lists one role at a time from `GET /api/v1/users` (search on submit, at most 100 characters, 20 per page; status, invitation and email badges). The panel shows the stored and the effective classes (the server's answer), notes from the stored account fields (suspension, block, disabling, a pending invitation, a Student's unconfirmed email, a sign-in lockout) that explain but never decide; for an account that cannot sign in yet (pending invitation) or at the moment (`lockedOutUntil` in the future) the effective classes are labelled "once it signs in" / "once the lockout ends" (both together when both apply), never "can use now" (review follow-ups M1, L1), and a Student's declared class (never an access source) and primary class. The editor follows the Roles form (runtime-checked answers, no automatic retry, reload after every save, uncertain outcomes, changed-elsewhere warning, `beforeunload`) and asks for confirmation only for removals (D-5). The API decides every request.
  - **Stub (follow-up L2):** the stub `/me` returns `studentClassAccess`; `stub-class-access.mjs` serves the user list, user details and class access.
  - **Known limitation (D-6):** the academic stub has no class scope. Not in S4.4: the Student "My class" card (D-3), registration, entitlements, role changes, delegation, primary-class selection.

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
- **Every transition away from `Active` revokes all of the user's sessions immediately** (§5.3) and writes an audit event. As implemented in S1.5: §5.9.

### 3.3 Who may create which accounts

| Inviter | May invite | Method |
|---|---|---|
| SuperAdmin | AcademicAdmin (from S1), Marketing Layer 1 (from S3, when Marketing profiles exist) | Email invitation |
| Marketing Layer 1 | Marketing Layer 2 (attached to itself), Student | Email invitation. **2026-11-19 (BV-5):** Layer 2 creation stays under administrative permission control (no unlimited subordinates; decision OB-12); whether Marketing still invites Students is decision OB-13 |
| Marketing Layer 2 | Student | Email invitation |
| AcademicAdmin | none | – |
| Public (anonymous) | ~~none: **Student self-registration is not enabled**~~ **Superseded 2026-11-19 (BV-1):** a Student account only, through self-registration with mandatory email verification (registration milestone; not implemented) | Public registration ([student-access-and-registration.md](../architecture/student-access-and-registration.md) §4) |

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
- `Domain` is configurable but stays **unset** in production (host-only cookies): the approved layout serves the frontend and the API from one host, `https://<domain>` and `https://<domain>/api/...` (S2.8 decision G1, system-overview §7.6), so no parent-domain cookie is needed. It is unset locally, and `localhost` cookies are shared across ports.
- The JWT bearer handler reads the token from `lp_at`. An `Authorization` header is not accepted from browsers.
- CORS: credentialed requests, explicit origins only (implemented in Step 5).
- Permissions are **not** placed in the JWT. They are resolved on the server on every request from PostgreSQL, without an application-level cache (S2 decision 5, as implemented in S2.1b), so a permission change applies on the next request.

### 5.2 CSRF defence (cookie authentication)

CORS is not CSRF protection. Three layers apply to every state-changing request (POST, PUT, PATCH, DELETE), including sign-in and invitation acceptance:

1. **SameSite cookies** (above).
2. **Anti-forgery token (synchronizer pattern):** `GET /api/v1/auth/csrf` returns a token in the response body and sets the antiforgery cookie. The client sends it in `X-CSRF-TOKEN`, and ASP.NET Core Antiforgery validates it. The token is refreshed after sign-in and sign-out, because it is bound to the user.
3. **Origin/Referer validation:** the `Origin` header (or `Referer` when `Origin` is absent) must match a configured CORS origin. A request carrying neither is rejected.

Safe methods (GET, HEAD, OPTIONS) never change state.

### 5.3 Sessions and refresh-token rotation

- Each sign-in creates an `identity.sessions` row. Its id is the `sid` claim.
- **Lifetime (sliding):** a refresh token is valid for 14 days from issue (D15). Every successful refresh issues a new one, valid for another 14 days, and moves `sessions.expires_at` forward. A session therefore ends when it is not refreshed for 14 days, or when it is logged out or revoked. **There is no separate absolute maximum session lifetime in S1.**
- **Immediate revocation:** every authenticated request checks that the session is still active in PostgreSQL (one indexed query, nothing cached: D-13). The session must not be revoked or expired, and the user's security stamp must be unchanged. Logout, "sign out other sessions", admin revoke, status changes, password changes and role changes therefore take effect at once.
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
- **As implemented (S1.4c–S1.4f):** §5.8.
- **`EmailVerification` is reserved.** No S1 flow uses it, because accepting an invitation already confirms the email address. It remains available for a future approved flow (e.g. changing the email address).
- `POST /auth/forgot-password` always answers `202` with the same body, whether or not the account exists. Login failures use one generic error (`auth.invalid_credentials`), whatever the cause.

### 5.5 Invitations (the only way accounts are created)

*Superseded in part 2026-11-19 (BV-1): invitations are no longer the only way. Public Student self-registration is added (§5.5a); invitations and Admin-created accounts remain for every other account type. The heading is kept as history.*

- ~~**Student self-registration is not enabled.** No public registration endpoint exists.~~ **Superseded 2026-11-19 (BV-1):** see §5.5a. (As implemented today, no public registration endpoint exists yet.)
- **Flow:**
  1. An authorized inviter (§3.3) submits email, name, preferred language and the role/profile data their rule allows. The API derives the role from the inviter's rule; the client never chooses it freely.
  2. The user is created with status `Active`, no password and an unconfirmed email, and an invitation token is emailed.
  3. Accepting the invitation sets the password through Identity and confirms the email.
- **Expiry and resending:** unaccepted invitations expire (7 days by default). Resending issues a new token and invalidates the previous one.
- **Without a configured email provider**, production invitations are unavailable. In Development, the invitation link is logged on the server only.
- **As implemented (S1.4e):** SuperAdmin → AcademicAdmin only; Marketing and Student invitations follow in S3/S4. Details in §5.8.
- **Student invitations:**
  - They start in S3 (SZ-05), when Marketing profiles exist.
  - The Student's class must be one of the inviting marketer's assigned classes (S4; the assignment rules are those of §2e S4-D3, which S3's invitation flow reuses).
  - The referring marketer is recorded at invitation time.

### 5.5a Open Student registration (BV-1, BV-2; approved 2026-11-19; design only, not implemented)

- **Who:** anyone can register, but only as a **Student**. The role is fixed by the endpoint, never taken from the client. Privileged roles are created only by invitation or the bootstrap command.
- **Verification:** email verification is mandatory before normal authenticated access. It reuses the hashed, single-use, expiring `EmailVerification` account token (S1.4c). Mobile verification is supported where practical and required by the risk policy (OB-9; it needs an SMS provider).
- **Abuse controls:**
  - rate limits per IP and per identifier on registration, login, OTP sends and verification attempts (the existing fixed-window limiter, §8);
  - risk-based CAPTCHA or an equivalent (OB-10);
  - a unique normalized email, and a unique verified phone if phone is collected;
  - duplicate and suspicious-account controls.
- **Minors (BV-2):** data minimization, age-appropriate notices in bn and en, and guardian information and consent where required. **Gate LG-1:** the guardian-consent policy needs qualified Bangladeshi legal review before the guardian workflow is finalized and before production enablement. No compliance is claimed.
- **Class:** a declared class may be chosen; it grants nothing (S4-D3R).
- **Attribution:** registration never creates commission. Attribution follows the immutable policy (OB-11, S3).
- **Production:** it depends on a configured email provider (D6).
- **Details:** [student-access-and-registration.md](../architecture/student-access-and-registration.md) §4–§7.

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

  They live in **User Secrets** (Development) or **environment variables / the host's secret store** (other environments). **Configuration keys (S1.1):** `DataProtection:Certificate:Path` + `DataProtection:Certificate:Password` (a `.pfx` file), or `DataProtection:Certificate:Thumbprint` (a certificate in the CurrentUser or LocalMachine "My" store). As environment variables: `DataProtection__Certificate__Path`, `DataProtection__Certificate__Password`, `DataProtection__Certificate__Thumbprint`.
- **Validation at startup:** the certificate is loaded while services are registered and checked: it loads, has an RSA private key and is within its validity period. Otherwise the API and the Worker refuse to start, in every environment; error messages never contain the path or the password. The startup log shows only the thumbprint and expiry date, and warns 30 days before expiry. The development procedure (PowerShell and OpenSSL) is in [backend/README.md](../../backend/README.md#data-protection-certificate).
- **Application name:** the API and the Worker use the **same fixed Data Protection application name** (`SetApplicationName`), so data protected by one can be read by the other.
- **Never committed:** certificates, private keys and passwords (`*.pfx`, `*.pem`, `*.key` stay git-ignored).
- **Packages:** no extra package. Certificate protection is part of ASP.NET Core Data Protection; only the planned `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` (S1) is needed for PostgreSQL storage.
- **Rotation:** key rotation is automatic (default 90-day key lifetime). **Certificate rotation (implemented in S1.4a):** the current certificate (`DataProtection:Certificate:*`) encrypts new keys (`ProtectKeysWithCertificate`); `DataProtection:PreviousCertificates:N:*` lists older certificates that only decrypt (`UnprotectKeysWithAnyCertificate` with the current and all previous certificates). Previous certificates are validated at startup like the current one (load, RSA private key, not not-yet-valid, no duplicates) except that an expired one is accepted: existing keys are never re-encrypted and the key active at the switch stays the default until it expires, so the old certificate stays configured until every key it encrypted has expired (at most about 90 days after the switch). Multi-instance rollouts use two phases (add as previous everywhere, then switch). Procedure: [backend/README.md](../../backend/README.md#rotating-the-data-protection-certificate-s14a).

### 5.7 As implemented in S1.3 (authentication API)

**Request pipeline (order):** forwarded headers (trusted proxies only) → correlation id → localization → request logging → exception handler → CORS → **Origin/Referer check** → **rate limiter** → **authentication** (JWT from `lp_at` + PostgreSQL session check) → **authorization** (fallback, role and permission policies) → **anti-forgery check** → endpoint.

**Access token (S1-B):**
- HS256 JWT, 15 minutes (`Jwt:AccessTokenMinutes`), claims `sub`, `sid`, `role`, `amr` (`pwd`), `jti`, `iss`, `aud`, `iat`, `nbf`, `exp`. Permissions are never in the token.
- Accepted **only from the `lp_at` cookie**; an `Authorization` header is ignored. Only HS256, `typ` `JWT`, a known `kid` (derived from the key: first 8 bytes of its SHA-256), the configured issuer and audience, and a lifetime checked against `TimeProvider` with 30 s skew. No error details are sent to clients.
- **Key rotation:** new tokens are signed with `Jwt:SigningKey`; keys in `Jwt:PreviousSigningKeys` are still accepted. Keep a previous key for at least 15 minutes, then remove it. Every key is base64 with at least 256 bits; the API refuses to start otherwise (the message names the setting, never the value). The bootstrap command mode needs no JWT settings.

**Session check (every authenticated request, D-1/D-13):** one query (session joined to its user by primary key). The session must belong to the token's `sub` and be neither revoked nor expired; the user must not be deleted, must be `Active` (or `Suspended` past `suspended_until`), must still have the token's role, and must have the security stamp recorded at sign-in (SHA-256, constant-time comparison). Otherwise the request is anonymous (protected endpoints: `401`). If the database cannot be reached the request is never authenticated and protected endpoints answer `503 server.unavailable`. The same query supplies the safe profile used by `GET /me`.

**Cookies** (all `HttpOnly`; `Secure` everywhere except Development over `http://localhost`, enforced at startup; host-only unless `Auth:Cookies:Domain` is set):

| Cookie | Content | SameSite | Path | Max-Age |
|---|---|---|---|---|
| `lp_at` | access token | Lax | `/` | 900 s |
| `lp_rt` | refresh token (opaque, 256 bits, base64url; only its SHA-256 is stored) | Strict | `/api/v1/auth` | 14 days |
| `lp_csrf` | antiforgery cookie token | Strict | `/` | browser session |

**CSRF (§5.2):** every state-changing request (anything but GET, HEAD, OPTIONS, TRACE) to an endpoint needs (1) an `Origin` (or, without it, the origin of `Referer`) that exactly matches `Cors:AllowedOrigins` (`403 auth.origin_invalid`; no header, `Origin: null` and lookalikes are rejected) and (2) the token from `GET /api/v1/auth/csrf` in `X-CSRF-TOKEN` (`403 auth.csrf_invalid`), bound to the current caller (D-8). Both checks apply to every endpoint type and have no opt-out; requests matching no endpoint keep their 404. Tokens use the shared Data Protection key ring, so every instance accepts them.

**Sign-in** (`POST /auth/login`): per-IP and per-email limits; one transaction locks the user row (`SELECT … FOR UPDATE`) so concurrent attempts cannot lose failure counts. Every failure (unknown or deleted account, wrong password, lockout, status, unconfirmed email, no password) returns the same `401 auth.invalid_credentials` after exactly one password-hash verification. Five failures lock the account for 15 minutes (end set with `TimeProvider`). Success: failure count reset, `last_login_at`, the browser's previous sessions revoked (`replaced_by_sign_in`; the access cookie's and the refresh cookie's, locked in the database's id order since S1.8, §5.11; their ids are in the `auth.sign_in` metadata as `replacedSessionIds`), a new session (with the current stamp hash, including a stamp renewed by password re-hashing) and refresh token, then `auth.sign_in`; the response is `MeResponse`.

**Refresh** (`POST /auth/refresh`, token only from `lp_rt`): the session row is locked first, then the token is consumed atomically with `UPDATE identity.refresh_tokens SET consumed_at = @now WHERE token_hash = @hash AND consumed_at IS NULL AND expires_at > @now`, so concurrent requests serialize without deadlocks and exactly one can win.
- Won: session active, user allowed, stamp unchanged → new token (linked through `replaced_by_id`), session expiry slides to now + 14 days, `last_seen_at` updated; `204` with new cookies. A stamp or account change instead revokes the session (`security_stamp_changed` / `account_inactive`).
- The immediate predecessor of the current unconsumed token, consumed at most `Auth:Refresh:ReuseGraceSeconds` (10) ago → `409 auth.refresh_in_progress`; nothing changes.
- Otherwise (outside the grace period, or an older token) → replay: the session is revoked (`refresh_token_reuse`), every remaining token of the family is consumed, and `auth.refresh_token_reused` is audited.
- Every failure: `401 auth.session_invalid` and both cookies cleared.

**Sign-out** (`POST /auth/logout`, D-11): revokes the session of a valid access token and/or of the `lp_rt` cookie (the latter only if it belongs to the same user when a valid access token is present; both are locked in the database's id order since S1.8, §5.11), consumes its refresh tokens, and audits `auth.sign_out` per session actually revoked; always `204` with both cookies cleared. Expired or already revoked sessions are left unchanged.

**Every revocation** (sign-out, replay, account or stamp change found at refresh, sign-in replacement) locks the session row, applies only to an active session and consumes the family's remaining refresh tokens.

**Current user:** `GET /api/v1/me` returns `MeResponse` (id, email, full name, role, permissions, preferred and effective language, session id and access-token expiry). `PUT /api/v1/me/language` (`bn`, `en` or `null`; enabled languages only) changes only the session's own user and keeps the session valid (the stamp is unchanged). Language changes are not audited.

**Rate limits:** D-4; `429 rate_limit.exceeded` with `Retry-After`, the same whether or not an account exists. The per-email limit is keyed by the SHA-256 of the normalized address.

**Trusted proxies (S1.3g; production model approved in S2.8, decision G3, not implemented yet, see [system-overview.md §7.6](../architecture/system-overview.md#76-production-deployment-s28-decisions-2026-11-13-not-implemented-yet)):** `X-Forwarded-For` / `X-Forwarded-Proto` are honored only from loopback and from `ForwardedHeaders:KnownProxies` / `KnownNetworks`, last hop only. In production only the origin reverse proxy is trusted; it accepts traffic only from Cloudflare and overwrites `X-Forwarded-For` from `CF-Connecting-IP`. They decide the client IP (rate-limit partition, session and audit IP) and the scheme (the `Secure` antiforgery cookie is issued only over HTTPS).

**Audit events written:** `identity.superadmin_bootstrapped`, `identity.superadmin_bootstrap_refused` (S1.2); `auth.sign_in`, `auth.sign_in_failed`, `auth.lockout`, `auth.refresh_token_reused`, `auth.sign_out` (S1.3); `auth.password_reset_requested`, `auth.password_reset_completed`, `auth.password_reset_failed` (S1.4d); `identity.invitation_created`, `identity.invitation_resent`, `identity.invitation_accepted`, `identity.invitation_accept_failed` (S1.4e); `identity.user_status_changed` (S1.5b); `auth.session_revoked`, `auth.other_sessions_revoked` (S1.6a); `identity.user_sessions_revoked` (S1.6b); `auth.password_changed`, and `auth.lockout` with source `failed_password_changes` (S1.6c). Successful refreshes and language changes are not audited. Tests scan audit rows, response bodies and verbose application logs for passwords, tokens, cookie values, stamps, hashes and keys.

**Code map:** Application `Identity/Authentication/{Login,Refresh,Logout}`, `Identity/Me/*`, `Identity/Authorization/Permissions.cs`; Infrastructure `Identity/PasswordSignInService.cs`, `Identity/Sessions/*`; API `Common/Security/{Authentication,Authorization,Csrf}`, `Common/RateLimiting`, `Controllers/V1/Identity/{AuthController,MeController}`.

### 5.8 As implemented in S1.4c–S1.4e (account tokens, email, password reset, invitations)

**Account tokens (S1.4c):** `IAccountTokenStore` over `identity.account_tokens` (no schema change). 256-bit random values (base64url, 43 characters); only the SHA-256 is stored. Lifetimes `AccountTokens:{PasswordResetMinutes=60, InvitationDays=7, EmailVerificationHours=24}` (verification reserved). Issuing locks the user's row and supersedes every unused, unexpired token of the same user and purpose (`consumed_at` set, approved Option A). Consuming locks the owner's user row first (the same lock order as issuing, so forgot/reset and resend/accept for one user cannot deadlock), then runs one conditional `UPDATE … WHERE token_hash AND purpose AND consumed_at IS NULL AND expires_at > now RETURNING user_id`. All times come from `TimeProvider`. `ITransactionRunner.ExecuteWithOutcomeAsync` commits or rolls back by an explicit `TransactionOutcome`.

**Email (S1.4c):** `IEmailSender` with `Email:Delivery = Disabled` (default: nothing can be sent, and email-dependent endpoints answer `503 auth.email_unavailable` for every request) or `Development` (Development environment only, enforced at startup: the message and its link are written to the server log). `IAccountEmails` renders embedded English/Bangla templates (text and HTML, values HTML-encoded) in the recipient's language, else the platform default. Links come only from `Frontend:BaseUrl` (HTTPS outside Development), never from the request's host: `/{lang}/reset-password#token=…`, `/{lang}/accept-invitation#token=…`. Emails are sent only after the transaction that issued the token committed, and are not cancelled with the request. A delivery failure keeps the committed token and is logged with the user id and exception type only. A production provider needs an outbox: sending synchronously would reveal through response times which addresses have accounts.

**Password reset (S1.4d):**
- `POST /auth/forgot-password` always answers `202` (no body). Only an eligible account (exists, not deleted, status allows use, email confirmed, has a password) gets a token and an email. Audit `auth.password_reset_requested` (`Success`: token issued; `Failure` with a `reason`, unknown addresses only masked).
- `POST /auth/reset-password`: one transaction consumes the token, re-checks eligibility, replaces the password through Identity (remove + add: re-hash, new security stamp), clears the lockout, revokes every session and refresh-token family (`password_reset`) and audits `auth.password_reset_completed`. Answer: `204`, authentication cookies cleared. A password rejected by Identity's policy rolls everything back (the link stays usable; `400 validation.failed` on `newPassword`). A valid token for an account that is no longer eligible is consumed for good and audited as `auth.password_reset_failed` (user id, reason). Every unusable token gets the same `400 auth.token_invalid`, with no change and no audit.

**Invitations (S1.4e):**
- **Rules:** `InvitationPolicy` (Application) derives the role from the requested account **type**; a role is never accepted from the client. S1: SuperAdmin invites AcademicAdmin only. `InvitationTypes` contains only `AcademicAdmin` (any other type is `400`); SuperAdmin is never invitable or manageable. Marketing and Student invitations come with S3/S4. The policy is enforced on create and resend in addition to `[RequirePermission(users.invite)]` (only SuperAdmin holds it before S2).
- `POST /users/invitations` `{email, fullName, preferredLanguage?, type}`: one transaction creates the account through Identity's `CreateAsync` (no password, email unconfirmed, status `Active`, the derived role, `created_by` = the inviter), issues an invitation token (7 days) and audits `identity.invitation_created` (actor and role of the inviter; metadata `role`, `expiresAt`); the email follows the commit. `201 InvitationResponse` (`userId`, `email`, `fullName`, `role`, `preferredLanguage`, `invitationExpiresAt`, `emailSent`), never the token. `409 identity.account.email_taken` for an address already in use (also by a deleted account). Concurrent invitations for one address are serialized with a transaction-scoped advisory lock on the normalized address, so exactly one succeeds and the others get `409` instead of a unique-index error.
- `POST /users/{id}/invitations/resend`: the account row is locked; the invitation must still be pending (not deleted, status allows use, no password, email unconfirmed) and of a role the caller may manage, otherwise `404 identity.invitation.not_found`. A new token supersedes the earlier ones; audit `identity.invitation_resent` (`superseded`, `expiresAt`); `202 InvitationResponse`. 3 per invitation per hour.
- `POST /auth/accept-invitation` `{token, password}` (anonymous, Origin + CSRF, 10 per IP per 15 minutes): one transaction consumes the token (invitation purpose only), checks that the invitation is still pending, sets the password through Identity (policy, hash, new security stamp), confirms the email and audits `identity.invitation_accepted` (actor = the user). The role is never read or changed. `204`; no session or cookie is created, the user signs in. A rejected password rolls everything back (`400 validation.failed` on `password`, the link stays usable). A valid token for an account that can no longer accept (blocked, already accepted, …) is consumed for good with `identity.invitation_accept_failed` (user id, reason). Every unusable token gets the same `400 auth.token_invalid`.

**Rate limits (per API instance):** forgot-password 5 per IP per 15 minutes and 3 per normalized address per hour; reset-password 5 per IP per 15 minutes; accept-invitation 10 per IP per 15 minutes; invitation create 10 per IP per hour; invitation resend 3 per invitation per hour. Email keys are normalized at the limiter (trim, NFC, Identity's upper-invariant normalizer) and kept only as SHA-256.

**Response codes (final, S1.4):**

| Endpoint | Success | Errors |
|---|---|---|
| `POST /api/v1/auth/forgot-password` | `202`, no body (always the same) | `400 validation.failed`, `403 auth.origin_invalid` / `auth.csrf_invalid`, `429 rate_limit.exceeded`, `503 auth.email_unavailable` |
| `POST /api/v1/auth/reset-password` | `204`, cookies cleared | `400 auth.token_invalid`, `400 validation.failed` (shape, or `newPassword` rejected by the policy), `403`, `429` |
| `POST /api/v1/auth/accept-invitation` | `204`, no session | `400 auth.token_invalid`, `400 validation.failed` (shape, or `password` rejected by the policy), `403`, `429` |
| `POST /api/v1/users/invitations` | `201 InvitationResponse` | `400 validation.failed`, `401`, `403 auth.forbidden` (no `users.invite`) / `identity.invitation.type_forbidden`, `409 identity.account.email_taken`, `429`, `503 auth.email_unavailable` |
| `POST /api/v1/users/{id}/invitations/resend` | `202 InvitationResponse` | `401`, `403`, `404 identity.invitation.not_found`, `429`, `503 auth.email_unavailable` |

All errors are RFC 9457 ProblemDetails with a stable `code`, localized `title`/`detail` (English and Bangla) and `traceId`/`correlationId`. No response contains a token, a link, a password or a hash. `InvitationResponse` = `userId`, `email`, `fullName`, `role`, `preferredLanguage`, `invitationExpiresAt`, `emailSent`.

**Development and production configuration:**

| Setting | Development | Production / Staging |
|---|---|---|
| `Frontend:BaseUrl` (API and Worker) | `http://localhost:15300` (`appsettings.Development.json`) | required, `https`; the host refuses to start otherwise |
| `Email:Delivery` | `Development` in the API (links in the server log), `Disabled` in the Worker | `Disabled` (the only allowed value until a provider exists): forgot-password and invitations answer `503 auth.email_unavailable` |
| `AccountTokens:*` | 60 min / 7 days / 24 h | the same approved defaults |
| `RateLimiting:*` | the approved limits (`appsettings.json`) | the same; they count per API instance |

The API and the Worker share the Infrastructure registration: the token store, the email services and their startup checks run in both (the Worker sends no email yet), as do the Data Protection key ring, its certificate and its fixed application name (§5.6). Account tokens do not use Data Protection, so certificate rotation never invalidates an email link.

**Sensitive data:** tokens exist in plain form only in memory and in the email; the database keeps their SHA-256. `IssuedAccountToken` and `EmailMessage` print neither the token nor the bodies, and `EmailMessage` masks the recipient; the server-side outcomes of the use cases are never logged. Audit metadata holds ids, counts, expiry times and reasons only (unknown addresses masked, `a***@example.com`), and passes through the redactor. Server logs hold the user id and the exception type of a failed delivery; only the Development sender writes a link, and it cannot run outside Development. `LogExposureTests` signs in, resets a password and invites, resends and accepts with every log event captured, and finds no token, link, password, address, stamp or hash.

**Known limitations and deferred work:**
- **Production email outbox (required before go-live with a real provider):** the token and an outbox message must be written in the same transaction, and the Worker must deliver the message with retries. Sending synchronously from the request, as S1.4 does with the Development sender, would reveal through response times which addresses have accounts (forgot-password) and couples delivery to the request. Once delivery is asynchronous, `emailSent` in `InvitationResponse` will mean "queued", and its meaning (or name) must be revisited. Not implemented in S1.4.
- **S1.5 follow-up: done.** A status change to a non-active status supersedes every outstanding account token of the user in the same transaction (§5.9). Deletion has no endpoint yet; when it is added, it must do the same.
- **Cleanup:** consumed and expired account tokens, and invited accounts that never accept, are not deleted (with the retention decision).
- **Rate limits are per API instance** (with N instances, up to N times the limit); lockout and token single use are global.
- **Invitations:** only SuperAdmin → AcademicAdmin. No invitation preview endpoint; no list of pending invitations (user management, S1.5).
- **Bangla email and error texts** are drafts pending native-speaker review, like all Bangla UI text.
- **Frontend (S1.7c):** the forgot-password, reset-password and accept-invitation pages (`/{lang}/forgot-password`, `/{lang}/reset-password`, `/{lang}/accept-invitation`) handle these endpoints. The token is read from the fragment, removed from the address bar at once and kept in memory only. See [frontend-architecture.md §5.3](../architecture/frontend-architecture.md#53-forgot-password-reset-password-and-invitation-acceptance-s17c).

**Code map:** Application `Identity/AccountTokens`, `Common/Email`, `Identity/PasswordReset/*`, `Identity/Invitations/*`; Infrastructure `Identity/AccountTokens`, `Email/*` (templates in `Email/Templates`), `Identity/UserAccountService.cs`; API `Controllers/V1/Identity/{AuthController,UsersController}`.

### 5.9 As implemented in S1.5 (user management: list, details, status)

Backend only: the Admin › Users pages are built in S1.7. Deletion, role changes, profile editing and manual unlocking are deferred (approved S1.5 decisions 2–4).

**Access (approved decision 9):** `users.read` (list, details) and `users.manage-status` (status) are held only by SuperAdmin; no other role is granted either. The handlers also apply a visibility rule: only SuperAdmin sees accounts. Any other caller, even one granted `users.read` later in S2, gets an empty list and `404` for details and status changes until scope rules (marketing S3, classes S4) are approved. Reads are not audited. No extra rate limit; no ETag/If-Match.

**`GET /api/v1/users`:** `PagedResponse<UserSummaryResponse>`.
- Query: `page` (from 1, default 1, at most 100,000), `pageSize` (1–100, default 20), `sort` (comma-separated, whitelist `createdAt`, `fullName`, `email`, `lastLoginAt`, `-` for descending; default `-createdAt`; the id is always the final tie-breaker), `search` (at most 100 characters; trimmed, Unicode NFC; a case-insensitive substring of the email or full name, with `%`, `_` and `\` matched literally), `role` and `status` (exact names), `invitationPending` (`true`/`false`). Anything else is `400 validation.failed`.
- Deleted accounts are always excluded. Names sort with the database's collation; accounts that never signed in sort last by `lastLoginAt` in both directions. ICU collation and trigram indexes are deferred.
- Item fields: `id`, `email`, `fullName`, `role`, `status`, `suspendedUntil`, `emailConfirmed`, `invitationPending`, `lastLoginAt`, `createdAt`.

**`GET /api/v1/users/{id}`:** `UserDetailResponse`, or `404 identity.user.not_found` (unknown, deleted, or not visible). Fields: the summary fields plus `statusReason`, `statusChangedAt`, `invitationExpiresAt` (the newest usable invitation link, else `null`), `preferredLanguage`, `lockedOutUntil` (read-only; `null` once the lockout has ended), `createdBy`.

**Never returned:** password hashes, security and concurrency stamps, tokens or their hashes, lockout counters, normalized names, phone or two-factor fields. The read queries project only the documented fields, so these are not even read.

**`POST /api/v1/users/{id}/status`** `{status, reason?, suspendedUntil?}` (Origin + CSRF): `200 UserDetailResponse`.
- **Body:** `status` is `Active`, `Suspended`, `Blocked` or `Disabled` (exact). `reason` is required for the three non-active statuses (1–500 characters after trimming, no control characters) and is ignored and cleared for `Active`. `suspendedUntil` is optional, only with `Suspended`, and must be in the future (injected clock). Otherwise `400 validation.failed`.
- **Transitions:** any status may follow any other, and repeating the current status updates the reason or end and is audited again. Restrictions: own account `422 identity.user.self_change_forbidden`; a SuperAdmin target `422 identity.user.last_superadmin` (no other active SuperAdmin) or `422 identity.user.superadmin_protected` (SuperAdmin accounts are never changed through this endpoint); setting or leaving `Blocked` by anyone but SuperAdmin `403 identity.user.unblock_forbidden`; unknown, deleted or not visible `404 identity.user.not_found`.
- **One transaction, explicit outcome, user row first:** lock the target's user row; for a SuperAdmin target then also take the SuperAdmin role lock (the bootstrap's lock; since M1 a transaction-scoped advisory lock, `backend-architecture.md` §8.1.15) and count the other active SuperAdmins; stage the status (`status_reason`, `suspended_until`, `status_changed_at`); for any non-active result, supersede every unused, unexpired account token of every purpose (password reset, invitation, email verification; `consumed_at` set) and revoke every active session and refresh-token family with reason `account_status_changed`; audit `identity.user_status_changed`; commit. Every refusal rolls back, so status, tokens, sessions and audit stay unchanged. The security stamp is not renewed: sessions are revoked explicitly and validated against the status on every request.
- **Lock order and concurrency:** sign-in, reset, invitation acceptance, invitation resend and forgot-password also lock the user row first; refresh locks only the session row; so status changes serialize with them and cannot deadlock. Tests run blocking concurrently with sign-in, refresh, reset and acceptance (no server error; the account always ends with no active session, refresh token or usable link), and concurrent status changes on one account (each sees the previous one; the audit forms one from → to chain).
- **Returning to `Active`** clears the reason and end and restores no session or link: the user signs in again, and a pending invitee needs a resend.
- **Suspension end:** once `suspended_until` has passed, sign-in and refresh work again (`AccountAccess`) while the stored status stays `Suspended` until an administrator changes it.
- **Audit `identity.user_status_changed`:** actor and actor role; entity `user`; `changes` with `from`/`to` for `status`, `statusReason` and `suspendedUntil`; metadata `revokedSessions` and `superseded`. No token, password or email address.

**Code map:** Application `Common/Paging`, `Identity/Users/*` (read-query interface, visibility rule, validators, handlers, `ChangeStatus/`); Domain `Identity/AccountStatusRules.cs`; Infrastructure `Identity/Users/UserReadQueries.cs`, `Identity/UserAccountService.cs`, `Identity/AccountTokens/AccountTokenStore.cs`; API `Controllers/V1/Identity/UsersController.cs`.

### 5.10 As implemented in S1.6 (sessions and account security)

The Profile › Security pages were built in S1.7d (frontend-architecture §5.4). Every endpoint requires a signed-in session (the secure-by-default policy); the state-changing ones also require an allowed `Origin` and the CSRF token. The user is always the session's own user, never an id from the client, except for the administrator endpoint.

**`GET /api/v1/me/sessions`** (S1.6a): a plain array (bounded: active sessions only, not revoked and not expired), most recently seen first. Fields: `id`, `createdAt`, `lastSeenAt`, `expiresAt`, `ipAddress` (in full, to its owner), `userAgent` (as received, at most 512 characters; the frontend must escape it), `isCurrent`. `lastSeenAt` is the last sign-in or refresh; nothing is written on ordinary requests (D-13). Never returned: the security-stamp hash, refresh tokens or their hashes, `mfa_verified`. Not audited.

**`DELETE /api/v1/me/sessions/{id}`** (S1.6a): `204`. Ends one of the caller's own active sessions (reason `revoked_by_user`) and consumes its refresh tokens. Ownership is checked under the session row lock in the store (the handler passes the session's user id): another user's session, an unknown id or an already ended session is the same `404 auth.session_not_found` and changes nothing. Ending the current session is a sign-out: the API clears `lp_at` and `lp_rt`. Audit `auth.session_revoked` (`sessionId`, `current`).

**`POST /api/v1/me/sessions/revoke-others`** (S1.6a): `200 {revokedSessions}`. Ends every other active session of the caller (reason `revoked_by_user`; rows locked in id order) and consumes their refresh tokens; the current session stays. It does not lock the user row: a sign-in that completes at the same time may create a session that survives (accepted as created after the operation). Audit `auth.other_sessions_revoked` (`keptSessionId`, `revokedSessions`), also when nothing was revoked.

**`POST /api/v1/users/{id}/sessions/revoke`** (S1.6b): `200 {revokedSessions}`. Requires `sessions.manage` (SuperAdmin only) and applies the S1.5 target rules through `ManagedAccountGuard` (shared with the status change): only SuperAdmin sees accounts (`404 identity.user.not_found` otherwise, and for unknown or deleted accounts); not your own account (`422 identity.user.self_change_forbidden`); not a SuperAdmin (`422 identity.user.last_superadmin` / `identity.user.superadmin_protected`, under the SuperAdmin role lock). One transaction, user row first: every active session revoked (reason `revoked_by_admin`), every unused refresh token of the user consumed (also of already expired sessions), audit `identity.user_sessions_revoked` (`revokedSessions`, also 0). The account's status, security stamp and account tokens are not changed.

**`PUT /api/v1/me/password`** `{currentPassword, newPassword}` (S1.6c): `204` with new `lp_at` and `lp_rt` cookies (fetch a new CSRF token afterwards).
- **Protection:** 5 attempts per user per 15 minutes (`RateLimiting:PasswordChange`, keyed by the hashed user id, per API instance; every attempt that reaches the endpoint counts) on top of the Identity lockout.
- **One transaction, user row first:** lock the user's row; the account must still be allowed and the caller's session (locked next) still active, otherwise `401 auth.session_invalid` and the cookies are cleared (no failure is counted). Then Identity verifies the current password. A wrong one, and any attempt while the account is locked out, is the same `400 auth.password_incorrect` (generic message); the failure counts toward the lockout (5 failures, 15 minutes; the end set from the injected clock), only that is committed, and reaching the lockout records `auth.lockout` with source `failed_password_changes`. The new password must pass the policy (at least 10 characters, no composition rules), otherwise `400 validation.failed` on `newPassword` and everything rolls back.
- **On success, committed together:** the new hash and a renewed security stamp (Identity remove + add; the failure count cleared), outstanding password-reset links superseded (invitation and email-verification links are not touched), every session of the user revoked including the current one (reason `password_changed`), a replacement session created under the new stamp with its refresh token, and audit `auth.password_changed` (`revokedSessions` including the replaced session, `replacedSessionId`, `newSessionId`, `superseded`). The access token for the new session is issued after the commit.

**Immediate effect:** sessions are checked in PostgreSQL on every request (revocation, expiry, account status, role and security stamp), so a revoked session's access token fails on its next request, and its refresh tokens are consumed and refused. Revocation and its audit event commit together.

**Concurrency (tested):** self-service revocation locks session rows (one, or the caller's others in id order); admin revocation and the password change lock the user row first, then the user's sessions in id order (the order of sign-in, reset, invitations and status changes); refresh locks only its own session row. The password change checks the current session by locking all of the user's active sessions in id order: locking the current one first deadlocked with a concurrent revoke-others from another session (found and fixed in S1.6d; regression test `Change_RacingRevokeOthersFromAnotherSession_NeverDeadlocks`). Tests race revocation with refresh, two revoke-others with each other, admin revocation with refresh, sign-in and a status change, two password changes from one session (exactly one wins, the other gets `401`), and a password change with refreshes, a reset, sign-in and a status change: no server error, and no live session or refresh token survives where none should. Sign-in and sign-out with two presented sessions joined the same id order in S1.8 (§5.11).

**Audit and logs:** the events above carry ids, counts and flags only; no password, cookie, token, hash or stamp. `LogExposureTests` covers a wrong and a successful password change with every log event captured.

**Deferred:** cleanup of expired and revoked sessions and consumed refresh tokens (no job and no retention rule exist; with the pending session and audit-retention decision); an administrator view of another user's sessions (not documented, not built); per-IP limiting of the password change (not required); a frontend for these endpoints (S1.7).

**Code map:** Application `Identity/Me/Sessions/*`, `Identity/Me/ChangePassword/*`, `Identity/Users/ManagedAccountGuard.cs`, `Identity/Users/RevokeSessions/*`; Infrastructure `Identity/Sessions/{SessionStore,SessionReadQueries}.cs`, `Identity/UserAccountService.cs`, `Identity/AccountTokens/AccountTokenStore.cs`; API `Controllers/V1/Identity/{MeController,UsersController}.cs`, `Common/RateLimiting/RateLimitingSetup.cs` (`PasswordChangeRateLimiter`).

### 5.11 As implemented in S1.8 (hardening)

**Session lock order for sign-in and sign-out.** The access cookie and the refresh cookie can name different sessions (rare: the app always sets and clears them together). Sign-in and sign-out used to end them one at a time in arbitrary order. They could then deadlock with an operation locking the same user's sessions in id order (revoke-others, password change, password reset, status change, administrator revocation). PostgreSQL aborted one transaction, which became a `500`; nothing partial was ever committed.
- **Now:** both go through `ISessionStore.RevokeManyAsync`, which sorts the ids **in PostgreSQL** (`ORDER BY id`, the `uuid` order of every bulk revocation; never .NET's `Guid` order, which differs). It then locks and revokes each still-active session through `SessionFamily`, the session row before its tokens.
- Sign-in still revokes whatever this browser presented, whoever owns it (switching accounts on a shared device). Its `auth.sign_in` metadata now names them: `replacedSessionIds` (ids only) next to the `replacedSessions` count.
- Sign-out still writes one `auth.sign_out` per session actually ended, each with its `sessionId`.
- **No retry policy was added:** a retried sign-in would count a failed password twice.
- **Tests:**
  - `MultiSessionLockOrderTests`: deterministic interleavings for sign-in and sign-out. A raw transaction holds the lower session; once the request is seen waiting for a lock (`pg_stat_activity`), it asks for the higher one. With the arbitrary order this deadlocked.
  - Stress tests race two presented sessions against revoke-others, a password change, a status change and an administrator revocation.
  - Functional and audit tests.

**Minimal security headers** on every API response (`SecurityHeadersMiddleware`, first in the pipeline, applied when the response starts so error responses keep them, never duplicated) and every frontend response (`next.config.ts` `headers()`):
- `Content-Security-Policy: frame-ancestors 'none'` and `X-Frame-Options: DENY` (no framing);
- `X-Content-Type-Options: nosniff`;
- `Referrer-Policy: strict-origin-when-cross-origin`. `no-referrer` was ruled out: browsers would send `Origin: null` on same-origin POSTs under the one-host topology, and the Origin check would reject them.

The full Content-Security-Policy was delivered in S2.7 (SZ-08): the API policy in step 1 and the enforced frontend policy in step 3 (§5.12, frontend-architecture §5.8).

**Fix from S1.8b A4 (2026-11-11):** `GET /api/v1/auth/csrf` carried ASP.NET Core Antiforgery's default `X-Frame-Options: SAMEORIGIN`, added when it issues tokens; the middleware never overrides an existing header, so the approved `DENY` was missing there (`frame-ancestors 'none'` was present). `CsrfSetup` now sets `AntiforgeryOptions.SuppressXFrameOptionsHeader = true`, so the middleware's `DENY` applies. Regression test: `CsrfProtectionTests.CsrfEndpoint_CarriesEveryApprovedSecurityHeaderExactlyOnce`.

**Error bodies are `application/problem+json` everywhere.**
- `[Produces("application/json")]` on `ApiControllerBase` (kept, for the OpenAPI document) labelled controller errors `application/json`: the model-binding `400` for an unreadable body and every `Result` error.
- A global result filter (`ProblemDetailsContentTypeFilter`, registered as an instance so its order applies after `[Produces]`) now labels every ProblemDetails result `application/problem+json`. Success bodies stay `application/json`.
- `AllowInputFormatterExceptionMessages = false`: an unreadable body gets the generic model-binding message, never System.Text.Json's exception text.

### 5.12 As implemented in S2.7 step 1 (API security headers; 2026-11-13)

Owner decisions D1–D8 (2026-11-13). Step 1 covered the API only; the frontend CSP followed in step 2 (Report-Only) and step 3 (enforced), below (D1 option B). S2.7 was completed on 2026-11-13.

**Headers on every API response** (`SecurityHeadersMiddleware`, still first in the pipeline, added when the response starts, never duplicated):

| Header | Value |
|---|---|
| `Content-Security-Policy` | `default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'` |
| `X-Frame-Options` | `DENY` |
| `X-Content-Type-Options` | `nosniff` |
| `Referrer-Policy` | `strict-origin-when-cross-origin` |
| `Permissions-Policy` | `camera=(), microphone=(), geolocation=(), usb=()` (D5; payment is not restricted) |
| `Cross-Origin-Resource-Policy` | `same-site` (approved 2026-11-13 after the COOP/CORP inspection) |
| `Cache-Control` | `no-store` by default (D7), when the response has not set its own |

- **`no-store` gap closed (S2.3 finding):** responses produced before a controller action now carry `Cache-Control: no-store` too: the authentication challenge (401), the Origin and CSRF refusals (403), the authorization refusal (403), the automatic 400s (model binding and the validation filter), the rate limiter's 429, 404 and 500, plus health and localization. A response that sets its own `Cache-Control` keeps it (Antiforgery and the exception handler already include `no-store`). The 30 controller-level `no-store` declarations stay for now (D8).
- **Swagger UI (D6):** only when the host is Development **and** Swagger is enabled, paths under `/swagger` get `default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'` (Swashbuckle 10.3.1 loads only same-origin scripts; no inline script, no `unsafe-eval`). Every other environment keeps the strict policy on every path, even with Swagger enabled. Swagger UI's page keeps its own `Cache-Control: max-age=0, private`: this applies only to the Swagger documentation resources (where Swagger is enabled, never in Production), not to ordinary API responses, which are `no-store`. Production: `Swagger:Enabled` is `false` (`appsettings.Production.json`), so `/swagger/*` is 404.
- **HSTS (D4):** `Strict-Transport-Security: max-age=31536000` (one year), without `includeSubDomains` or `preload`. Added by `UseHsts` outside Development, on HTTPS requests, not for `localhost` hosts (ASP.NET Core defaults). Frontend HSTS: S2.8 decision G4 (2026-11-13): one HSTS source per response; `/api/*` keeps the API's HSTS, the edge supplies the same value for frontend routes, never two HSTS headers on one response; verified in the Deployment Readiness milestone.
- **CORP (follow-up, approved 2026-11-13):** `Cross-Origin-Resource-Policy: same-site` stops other sites from embedding API responses as `no-cors` resources. It does not affect the frontend: its credentialed CORS requests are not subject to CORP, the Next.js server is not a browser, local development uses `localhost` ports (same site) and production is planned as one host (frontend-architecture §5.1). **Deployment constraint:** if the frontend and the API ever move to different sites (registrable domains), this policy must be reassessed before that deployment.
- **Not added:** `Cross-Origin-Opener-Policy` (affects only documents; considered in the frontend step) and `Cross-Origin-Embedder-Policy`.
- **Frontend, S2.7 step 3 (enforcement, accepted 2026-11-13; S2.7 completed):** production builds send ONE enforced `Content-Security-Policy` with the full policy (`frame-ancestors 'none'` included) and no Report-Only header; the development server stays Report-Only; the build-time, server-only rollback switch `FRONTEND_CSP_MODE=report-only` restores the step 2 headers (rebuild and redeploy); invalid values fail the build. Same-origin production topology (D-D). Accepted residual risks: `'unsafe-inline'` scripts and styles (D1, D2). No `upgrade-insecure-requests` until S2.8; Cloudflare and real production headers are S2.8 checks. Details: frontend-architecture §5.8.
- **Frontend, S2.7 step 2 (Report-Only, accepted 2026-11-13):** `Content-Security-Policy-Report-Only` from `frontend/src/config/security-headers.ts` (policy, `connect-src` per environment, the Zod `jitless` fix and the review corrections: no `upgrade-insecure-requests` until S2.8, `base-uri 'none'`, configured-but-invalid API URL fails the build, `'unsafe-eval'` only for the Next.js development server phase: frontend-architecture §5.8); the enforced frontend CSP stays `frame-ancestors 'none'`; static rendering unchanged (no nonce, D1 option B). Enforcement is a later step with its own approval.
- **Tests:** `IntegrationTests/Platform/SecurityHeadersTests.cs` (200, 204, both automatic 400s, 401, Origin and CSRF 403, 404, a controller error, 429, 500, health, the CSRF token endpoint, HSTS on HTTPS and not on HTTP, Swagger outside Development, a Development host with Swagger UI and its assets, a Production host with Swagger disabled) and `IntegrationTests/Security/SecurityHeadersWithSessionTests.cs` (authorization 403 on two policies, signed-in 200 and 204, localization, readiness), each header exactly once (CORP included, also on every Swagger UI asset in Development).

## 6. Data model

All tables use UUID v7 primary keys (except fixed catalogs), `timestamptz`, snake_case and audit columns where applicable.

| Table | Key columns | Constraints / indexes | Module |
|---|---|---|---|
| `identity.roles` | `id`, `name` (`SuperAdmin`…), `description` | `ux_roles_name`; 4 seeded rows, immutable | SZ-01 |
| `identity.users` (Identity user) | Identity columns (`email`, `normalized_email`, `password_hash`, `security_stamp`, `concurrency_stamp`, `lockout_end`, `access_failed_count`, `email_confirmed`, `two_factor_enabled`…) + `full_name`, `role_id` FK → roles, `status`, `status_reason`, `status_changed_at`, `suspended_until`, `preferred_language_code` FK → `platform.languages` (nullable = platform default), `last_login_at`, `created_*`, `updated_*`, `is_deleted`, `deleted_at`, `deleted_by` | `ux_users_normalized_email` (partial, not deleted); `ix_users_role_id`; status check constraint; **alternate key `ux_users_id_role_id` (`id`, `role_id`), the target of the class-access composite keys (S4.1b, M4b): `role_id` cannot change through EF, and the database refuses to change the role of an account that holds class access** | SZ-01 |
| `identity.user_claims`, `identity.user_logins`, `identity.user_tokens` | Identity tables | `user_tokens` stores the TOTP authenticator key (encrypted, SZ-08); claims and logins unused initially | SZ-01 |
| `identity.account_tokens` | `id`, `user_id` FK, `purpose` (`PasswordReset`, `EmailVerification`, `Invitation`), `token_hash`, `expires_at`, `consumed_at`, `created_at` | `ux_account_tokens_token_hash`; `ix_account_tokens_user_id_purpose` | SZ-02 |
| `identity.sessions` | `id` (= `sid`), `user_id` FK, `created_at`, `last_seen_at`, `expires_at`, `revoked_at`, `revoked_reason`, `ip_address`, `user_agent`, `mfa_verified` | `ix_sessions_user_id` (partial on active) | SZ-02 |
| `identity.refresh_tokens` | `id`, `session_id` FK, `token_hash`, `expires_at`, `consumed_at`, `replaced_by_id` | `ux_refresh_tokens_token_hash` | SZ-02 |
| `identity.student_profiles` | `user_id` PK/FK, `created_by_user_id` FK, audit columns. **Added later:** `referred_by_marketing_profile_id` FK (SZ-05/S3, immutable once set), ~~`class_id` FK → `academic.classes` (SZ-04/S4)~~ **revised 2026-11-19:** `declared_class_id` FK → `academic.classes` (nullable; never an access source; S4-D15; **implemented in S4.1a**, migration M4a `20261119111027_Identity_StudentDeclaredClass`, `ON DELETE RESTRICT`, not applied locally); `primary_class_id` (nullable; OB-4) and the generated `primary_class_access_status` (always `'Approved'`) with the composite foreign key `fk_student_profiles_student_class_access_primary_class` (`user_id`, `primary_class_id`, `primary_class_access_status`) → `student_class_access (student_user_id, class_id, status)`, `DEFERRABLE INITIALLY DEFERRED`, created by SQL (**S4.1b**, M4b): the primary class is always an approved class of this Student; revoking it without clearing it fails at commit | FK indexes | SZ-01 (basic table in S1.1; +SZ-04, SZ-05) |
| `identity.student_class_access` (OB-1 (a), **approved 2026-11-19; implemented in S4.1b**, M4b `20261119114059_Identity_ClassAccess`) | `student_user_id`, generated `role_id` (always the Student role), `class_id` FK → `academic.classes`, `status` (`Approved`/`Revoked`), `approved_by` FK, `approved_at`, `revoked_by` FK, `revoked_at` | PK (`student_user_id`, `class_id`): one row per Student and class, kept on revocation and reused on re-approval; Students only: composite FK (`student_user_id`, `role_id`) → `users (id, role_id)`; checks `ck_student_class_access_status` and `ck_student_class_access_revocation` (revocation data exactly while revoked, not before the approval); unique (`student_user_id`, `class_id`, `status`) as the primary-class key target; index on `class_id`; every FK `RESTRICT`; starts empty | SZ-04 (S4.1b) |
| `identity.permissions` | `id`, `code` (`users.read`…), `group`, `is_delegable`, `description` | `ux_permissions_code`; unique (`id`, `is_delegable`); catalog defined in code and seeded with fixed ids (S2.1a) | SZ-03 |
| `identity.role_permissions` | `role_id` FK, `permission_id`, generated `is_delegable` | PK (`role_id`, `permission_id`); check: AcademicAdmin or Marketing only; composite FK (`permission_id`, `is_delegable`) → delegable permissions only (S2.1a); **composite FK (`permission_id`, `role_id`) → `permission_role_eligibility` (OB-59): only grants the per-role policy allows** | SZ-03 |
| `identity.permission_role_eligibility` (OB-59, 2026-11-19) | `permission_id` FK → `permissions`, `role_id` FK → `roles` | PK (`permission_id`, `role_id`); check: AcademicAdmin or Marketing only; seeded from the code catalog (5 rows) by migration `Identity_PermissionRoleEligibility`; checked at startup (R5) | SZ-03 |
| `identity.user_class_access` | `user_id` FK, `role_id`, `class_id` FK → `academic.classes`, `granted_by`, `granted_at` | PK (`user_id`, `class_id`); index on `class_id`; database-level eligibility (§2e S4-D7): `CHECK (role_id` = AcademicAdmin or Marketing`)` and the composite FK (`user_id`, `role_id`) → `users (id, role_id)` (unique alternate key on `users`); no rows for SuperAdmin (implicit all classes); `granted_by` FK → `users`; every FK `RESTRICT`; starts empty (S4-D4); a revocation removes the row (S4-D10), with the history in the audit log (S4.3) | SZ-04 (approved 2026-11-19; **implemented in S4.1b**, M4b `20261119114059_Identity_ClassAccess`, not applied locally) |
| `identity.marketing_profiles` | `id`, `user_id` FK, `layer` smallint, `parent_marketing_profile_id`, `parent_layer`, `referral_code`, `status`, audit columns | `ux_…_user_id`; `ux_…_referral_code`; `UNIQUE (id, layer)`; FK (`parent_marketing_profile_id`, `parent_layer`) → (`id`, `layer`) `ON UPDATE RESTRICT`; `CHECK (layer IN (1,2))`; `CHECK ((layer = 1 AND parent_marketing_profile_id IS NULL AND parent_layer IS NULL) OR (layer = 2 AND parent_marketing_profile_id IS NOT NULL AND parent_layer = 1))` | SZ-05 |
| `identity.recovery_codes` | `id`, `user_id` FK, `code_hash`, `consumed_at` | | SZ-08 |
| `audit.audit_logs` | `id`, `occurred_at`, `actor_user_id`, `actor_role`, `action`, `entity_type`, `entity_id`, `outcome`, `ip_address`, `user_agent`, `correlation_id`, `changes` jsonb, `metadata` jsonb | append-only trigger; indexes (`occurred_at` desc), (`actor_user_id`, `occurred_at`), (`entity_type`, `entity_id`), (`action`, `occurred_at`) | SZ-02 (write), SZ-07 (read) |
| `platform.languages`, `platform.settings`, `platform.data_protection_keys` | see [localization.md](../architecture/localization.md) | | F4 / S1 |

**As implemented in S1.1** (migration `20261105013537_Identity_Initial`):
- Identity's tables use schema version 2, fixed in `AppDbContext` (no passkey table); Identity's role tables do not exist.
- `users`: unique partial indexes `ux_users_normalized_email` and `ux_users_normalized_user_name` (`is_deleted = false`); check constraint on `status`; FKs to `identity.roles` and `platform.languages`.
- `account_tokens`, `refresh_tokens`: check constraint `octet_length(token_hash) = 32` (SHA-256).
- `audit.audit_logs`: trigger `trg_audit_logs_append_only` (function `audit.reject_audit_log_change()`) rejects every UPDATE and DELETE. No foreign key to users, so audit rows never block or depend on other tables. Integration tests never delete audit rows: every test class uses its own fresh container (Respawn is not used, S1.8). If Respawn is ever introduced, it must exclude this table.
- Down removes exactly these objects and drops the `identity` and `audit` schemas with `RESTRICT`; it never touches `platform.languages`, `platform.settings` or their history row (verified by `MigrationSafetyTests`).

**As implemented in S2.1a** (migration `20261111173147_Identity_RolePermissions`, 2026-11-11; not used by authorization yet):
- `identity.permissions`: `id` (fixed ids `00000000-0000-7000-8000-000000000101` … `…108`, R7), `code` (unique, `ux_permissions_code`), `group`, `is_delegable`, `description`; unique key (`id`, `is_delegable`) `ux_permissions_id_is_delegable`. Seeded from the code catalog (`Permissions.Catalog`): `users.read`, `users.manage-status` and `marketing.manage` delegable; `audit.read` (R1), `roles.manage`, `settings.manage`, `sessions.manage` and `users.invite` SuperAdmin-only.
- `identity.role_permissions`: PK (`role_id`, `permission_id`); check constraint `ck_role_permissions_role_id` (only the AcademicAdmin and Marketing ids, R6); `is_delegable` is a generated column (`GENERATED ALWAYS AS (true) STORED`), and the composite foreign key `fk_role_permissions_permissions_delegable` (`permission_id`, `is_delegable`) → (`permissions.id`, `permissions.is_delegable`) accepts only delegable permissions (N1). Foreign key to `identity.roles`; both foreign keys restrict deletes. Seeded empty (decision 4).
- The database rejects, also for direct SQL: SuperAdmin, Student or any other role; every non-delegable permission (including `audit.read`); unknown permissions; writing `is_delegable`; duplicates; deleting a granted permission or making it non-delegable (`RolePermissionSchemaTests`).
- Down drops exactly the two tables. Since S2.1b, authorization reads these mappings on every request (§7).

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
  - `GET /api/v1/localization` (F4; the frontend's language routing reads it without a session, S1-I);
  - `GET /api/v1/auth/csrf`;
  - `POST /api/v1/auth/login`, `/refresh`, `/forgot-password`, `/reset-password`, `/accept-invitation`;
  - Swagger (Development only).
- **Role policies:** `SuperAdminOnly`, `Staff` (SuperAdmin or AcademicAdmin), `MarketingOnly`, `StudentOnly`.
- **Permission policies:** `[RequirePermission(Permissions.UsersRead)]`. **As implemented in S1.3 (D-2):** a code-defined catalog; SuperAdmin holds every permission, the other roles none. **SZ-03 (S2)** adds `role_permissions` (editable for AcademicAdmin and Marketing) behind the same attribute.
  - **As implemented in S2.1b:** the session check's single per-request query also reads the role's stored permission codes (no second query, no cache, nothing in the token). `RolePermissions.Resolve` gives SuperAdmin every permission without stored rows; AcademicAdmin and Marketing exactly their stored delegable mappings, in catalog order; every other role none. The permission handler grants only what that resolution produced for the current request (no profile means nothing is granted). Sign-in reads the same mappings, so its response matches `GET /me`. Grants and revocations apply on the next request.
  - **Startup check (R5):** the API compares the code catalog with `identity.permissions` (ids, codes, groups, descriptions, delegability) when it starts. A missing table or any difference stops startup with a message that names permission codes and fields only (`PermissionCatalogMismatchException`); an unreachable database is logged as a warning and the API starts, failing closed per request (`503`) as before. The bootstrap command mode and the EF tools do not run the check, so migrations can always be applied.
  - **As implemented in S2.1c (endpoints):** `GET /roles`, `GET /permissions` and `PUT /roles/{id}/permissions` all require `roles.manage`, so only SuperAdmin reaches them (N4); the handlers check the caller's role again.
    - `GET /roles`: the four roles in fixed order, each with `isEditable` and the permissions it holds now (the same resolution as authorization). `GET /permissions`: the catalog from `identity.permissions` (id, code, group, delegability; no description, R2).
    - `PUT` replaces the complete set (N3). Validation (`400 validation.failed`): a list is required (empty removes everything), at most as many entries as the catalog has (8 in S2; 10 since L1.1; 11 since S4.1b), each an exact known code, no duplicates. Then `404 identity.role.not_found`; `422 identity.role.superadmin_protected` (SuperAdmin); `422 identity.role.not_editable` (Student; this code was added in S2.1c because R3 named none for Student); `422 identity.role.permission_not_delegable` for any SuperAdmin-only code, including `audit.read` (R1). Every refusal changes nothing. All messages exist in `bn` and `en`.
    - One transaction: the role is locked (originally the role's row, `SELECT … FOR UPDATE`; since M1 a transaction-scoped advisory lock, `backend-architecture.md` §8.1.15), so concurrent updates of one role are serialized and each sees the previous result; different roles do not block each other. With no difference (R4) the transaction is rolled back: `200` with the current set, no insert, update or delete, no audit row. Otherwise the grants, removals and the audit event `identity.role_permissions_changed` (entity `role`, `changes.added` and `changes.removed` codes in catalog order, `metadata.role`; never secrets, N5) are committed together; a failed audit write rolls back the change.
    - The response is the set this request committed, so a concurrent update never appears in another request's response. Changes apply on the role's next request. No one can grant themselves anything: the only caller is SuperAdmin, whose role is never a target. Origin and CSRF are required as for every state-changing request.
  - **As implemented in S2.2 (frontend, Admin › Roles & Permissions, `/admin/roles`):** shown only with `roles.manage` (SuperAdmin; AcademicAdmin gets the localized 404 page and the page fetches nothing). SuperAdmin and Student are read-only; AcademicAdmin and Marketing have one form each, where only delegable permissions can be selected and Save sends the complete set. After every save the roles are reloaded; an uncertain outcome is decided by the reloaded set; with unsaved edits a change made elsewhere is shown as a warning and saving replaces it (last save wins). Changes apply on the role's next request. Details: [frontend-architecture.md](../architecture/frontend-architecture.md) §5.5.
  - SuperAdmin implicitly has every permission and its mapping cannot be edited.
  - AcademicAdmin and Marketing mappings are editable by SuperAdmin.
  - **Per-role delegation policy (owner decision OB-59, approved and implemented 2026-11-19):** delegability is no longer one global flag. Every catalog entry names the exact roles it may be granted to (`PermissionDefinition.Delegable(…, roles)`): users.read, users.manage-status, academic.manage, academic.publish → AcademicAdmin only; marketing.manage → Marketing only; users.invite, roles.manage, sessions.manage, audit.read, settings.manage → SuperAdmin only. Future content author, review and publish permissions go to AcademicAdmin only (enforced for the `academic` group by a unit test). SuperAdmin's authority is unchanged.
    - **Database:** `identity.permission_role_eligibility` holds the policy, and a composite foreign key from `role_permissions` (`permission_id`, `role_id`) refuses any other grant, also through direct SQL. The startup check (R5) compares the stored policy with the code catalog; a database without the table or with a different policy stops startup.
    - **API:** `GET /permissions` returns `delegableTo` (the role names). `PUT /roles/{id}/permissions` refuses a delegable code for the wrong role with `422 identity.role.permission_not_delegable_to_role` (bn and en); `RolePermissions.Resolve` also ignores such stored codes.
    - **Migration:** `20261119050312_Identity_PermissionRoleEligibility`. Approved behaviour for existing forbidden grants: the migration **fails and stops**, naming them; an administrator removes them through the audited Roles API first. It was verified on disposable databases first, then **applied to the local `learning_platform` database on 2026-11-23** (with M2, M3, M4a and M4b, after a verified backup; 0 stored role grants, so the check passed).
    - **Validation (2026-11-19):** backend 644 unit and 917 integration tests; frontend 306 unit tests; full e2e 817 passed (5 known skips); real API 31 passed on throwaway PostgreSQL and Redis, where the suite's role-permission changes all passed the policy. Implemented, validated, **committed and pushed** on `feature/ob59-role-delegation` (`9713af4` Next.js 16.4.6, `150b708` OB-59); merged into `main` with S4 on 2026-11-23 (`4ad8bc1`).
  - Initial catalog: `users.read`, `users.invite`, `users.manage-status`, `roles.manage`, `sessions.manage`, `audit.read`, `marketing.manage`, `settings.manage`. Later modules add their own: **L1.1 (2026-11-13)** added `academic.manage` (`…0109`) and `academic.publish` (`…0110`), both delegable, group `academic`, with no seeded role mapping (migration M3 `Academic_Initial`; the catalog has 10 entries). **S4.1b (2026-11-19)** added `users.manage-class-access` (`…0111`), group `users`, SuperAdmin-only with no eligibility row (migration M4b; the catalog has 11 entries).
- **Resource and scope checks run in the handler, never trusting client-supplied ids:**
  - `/me/...` endpoints always use the session's user id.
  - Class-access management (S4.3, §2e): `GET/PUT /api/v1/users/{id}/class-access` require `users.manage-class-access` (SuperAdmin only, non-delegable); the handlers check the role again; the target's role is read under its row lock.
  - `IClassAccessService` (SZ-04; the real implementation `ClassAccessService` since S4.2, §2e): SuperAdmin has every class; AcademicAdmin and Marketing only their `user_class_access` classes; Students only their **approved** classes (`student_class_access`, S4-D16), never their declared class. Subscription entitlements are a separate, independent check (S4-D17, P3).
    - **S4 rules (approved 2026-11-19, §2e):**
      - The role and user come from the database-resolved profile of the request (`ICurrentUserProfile`), never from the token claim alone. The account must be active and not deleted.
      - Anonymous, missing-user and no-user (Worker) contexts get no class.
      - ~~A Student without a class gets no class.~~ **Revised 2026-11-19 (S4-D16):** a Student gets exactly its *approved* classes (active, non-deleted, email verified); the declared class grants nothing; without approved access, no class.
      - **Premium content (from P3)** needs this class scope **and** an independent subscription entitlement (S4-D17); `IClassAccessService` never decides entitlements.
      - The scope is read once per request (memoized), with no cross-request cache.
      - Revocations apply from the next request; one already-authorized request in flight may complete.
      - Out-of-scope academic resources keep the level-specific 404s.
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
- **As implemented in S1.3:** sign-in, refresh, sign-out, CSRF token and language update (limits in D-4, configurable under `RateLimiting`). Forgot/reset password and invitations were added in S1.4 (limits in §5.8). Behind a reverse proxy the client IP comes from `X-Forwarded-For` only via trusted proxies (§5.7).
- **Known limitation:** with several API instances, each instance counts separately. A distributed limiter (Redis) is a later decision. Account lockout is already global.
- **SZ-08 adds:**
  - mandatory TOTP for SuperAdmin, with QR enrollment and 10 one-time recovery codes. The codes are stored hashed, and the authenticator key is encrypted with Data Protection;
  - sign-in step-up (password → `mfa_required` → `POST /auth/2fa/verify`);
  - the full Content-Security-Policy on API and frontend (the minimal headers are in place since S1.8, §5.11; the API policy and hardening since S2.7 step 1, the enforced frontend policy since S2.7 step 3, §5.12).
- **S2.5–S2.8 split and S2.5 decisions:** §2d (approved 2026-11-12; the S2.5b backend completed and accepted 2026-11-12; the S2.5c frontend completed and accepted 2026-11-13, stub API only; S2.6 delivered early through S2.5c (no remaining implementation); S2.7 completed 2026-11-13; S2.8 completed 2026-11-13 (local real-API verification); S2 closed 2026-11-13).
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
- **Events added by later modules:** permission mapping changes (SZ-03), class assignments (SZ-04; implemented in S4.3: `identity.class_access_changed` and `identity.student_class_access_changed`, §2e), marketing hierarchy changes (SZ-05), 2FA events (SZ-08), and each business module's sensitive operations.
- **Redaction:** before storing, `changes` and `metadata` are filtered by field names and value patterns (exact rules in §9.1). Values are replaced with `"[redacted]"`. Raw request bodies are never logged.
- **Append-only:** a database trigger rejects `UPDATE` and `DELETE` on `audit.audit_logs`. Reading requires `audit.read`.
- **As implemented in S2.3 (read API, SZ-07; decisions D1–D6):**
  - `GET /api/v1/audit-logs` and `GET /api/v1/audit-logs/{id}` require `audit.read`, which only SuperAdmin holds and which stays non-delegable (R1); both handlers check the role again. Responses are `no-store`. Reading is not audited in S2; there is no export.
  - The list returns summary fields only (id, time, action, outcome, actor id and role, entity type and id), never the IP address, user agent, correlation id, `changes` or `metadata`. The detail returns every field; email addresses inside `changes` and `metadata` string values are masked on output (`a***@example.com`), at any depth, without touching other text or the stored rows. Actors are shown by id and role, without name or email lookups.
  - Keyset paging in the order `occurred_at DESC, id DESC` (the approved cursor exception to `PagedResponse`). The cursor holds the last position, a fingerprint of all filters and its issue time; it is protected with ASP.NET Core Data Protection (purpose `LearningPlatform.Audit.AuditLogCursor.v1`, the existing key ring, no new secret) and valid for 24 hours. Any change, another purpose's payload, other filters or expiry give `400 audit.cursor_invalid`.
  - The existing indexes serve every query shape (verified with 50,000 seeded rows: no sequential scan, well under a millisecond). No migration was added.
  - **As implemented in S2.4 (frontend, Admin › Audit log, `/admin/audit-logs`):** shown only with `audit.read` (SuperAdmin; AcademicAdmin gets the localized 404 page and the page fetches nothing); the summary list with filters and cursor paging, and a detail sheet with the approved fields; labels for all 20 action codes in `bn` and `en`, unknown codes shown raw (`translate="no"`, `lang="en"`). Read-only. Real-API verified on 2026-11-12 (D6; real cursor paging, focus restoration and English not exercised there, see `PROJECT_STATUS.md`). Details: [frontend-architecture.md §5.6](../architecture/frontend-architecture.md#56-admin--audit-log-s24).
  - **Scope boundary (D2):** S2 provides this read-only viewer only. Alerts, anomaly detection, dashboards, statistics, scheduled reports, external exports and retention or cleanup jobs are outside S2 and need separate approval.
- **Retention:** pending a separate decision. It stays configurable, and no deletion job exists.

### 9.1 As implemented in S1.2

- **API:** `IAuditLog.Record(AuditEvent)` (Application, `Common/Auditing`). It only **stages** the row in the current unit of work; it never saves on its own, so the row commits or rolls back with the change (`ITransactionRunner`). Implementation: `Infrastructure/Auditing/EfAuditLog`.
- **Action names** are lower-case dotted names (`identity.superadmin_bootstrapped`), at most 100 characters; anything else throws (`AuditEvent.IsValidAction`).
- **Filled automatically:** `occurred_at` (`TimeProvider`), the actor (`ICurrentUser`, unless the event sets one), and from `IRequestContext` the IP address, user agent and correlation id. The trace id goes into `metadata.traceId`. `IRequestContext` has one implementation per host: `HttpRequestContext` (API requests), `SystemRequestContext` (Worker), and the command's own context (bootstrap: no IP, user agent `LearningPlatform.API bootstrap-superadmin`, a new correlation id per run).
- **Redaction rules** (`AuditRedactor`, recursive through objects and arrays, case-insensitive). Field names are split into words (camelCase, snake_case, kebab-case, acronyms):
  - always redacted when a word is one of: password(s), passwd, pwd, passphrase, secret(s), cookie(s), credential(s), certificate(s), cert, pfx, otp, totp, pin, recovery, signature;
  - key(s) and token(s) are redacted unless the next word only describes them (`keyId`, `tokenCount`, `tokenType`, `…Name`, `…Version`, `…Purpose`, `…Expiry`);
  - the pairs security stamp, connection string, authorization header/value; `authorization` and `code` alone; `code` after verification, reset, auth, confirmation, invitation, mfa, access or security;
  - **not** redacted (tested false positives): `email`, `fullName`, `keyboardLayout`, `monkey`, `languageCode`, `errorCode`, `statusCode`, `authorizationPolicy`, `secretary`, `traceId`, GUIDs, URLs, slugs, timestamps;
  - by value, whatever the field name: JWT-like strings, `Bearer`/`Basic` credentials, PEM blocks, `password=`/`secret=`/`token=`/`api_key=` assignments (connection strings), and opaque secrets of 40+ characters (hex only, or base64 mixing digits, upper and lower case);
  - a redacted document longer than 16 KiB is stored as `{"_truncated":true}`.
- **Emails** are an identifier: the full address is stored only in the audit record. Console output and logs show it masked (`a***@example.com`, `EmailMask`).

### 9.2 First SuperAdmin bootstrap (D9, S1-D, implemented in S1.2)

- **Command:** `dotnet run --project src/LearningPlatform.API -- bootstrap-superadmin` (from `backend/`). Command mode is entered only when the first argument is exactly `bootstrap-superadmin`; the web server and hosted services are never started. Operator steps: [backend/README.md](../../backend/README.md#first-superadmin-bootstrap).
- **Configuration:** `Bootstrap:SuperAdmin:Email`, `FullName`, `Password`, and optional `PreferredLanguage` (`bn` or `en`), from user secrets (Development) or environment variables `Bootstrap__SuperAdmin__*`. A normal API start ignores them.
- **Rules:**
  - Refused when **any** SuperAdmin exists, whatever its status or soft deletion.
  - Concurrent runs are serialized by the SuperAdmin role lock inside the transaction, so exactly one SuperAdmin is created. Originally a row lock (`SELECT … FOR UPDATE` on the SuperAdmin role row); since M1 a transaction-scoped advisory lock with the same serialization (`backend-architecture.md` §8.1.15).
  - The password policy is Identity's (§4, D15); the account is `Active` with the email confirmed.
  - The user and the success event are committed in one transaction. A refused attempt creates no user, but its failure event is committed.
  - The password is never logged, displayed or stored in audit data; `BootstrapSuperAdminCommand.ToString()` hides it.
- **Exit codes:** `0` created; `1` unexpected error (nothing committed); `2` invalid configuration or password rejected; `3` a SuperAdmin already exists.
- **Audit events:** `identity.superadmin_bootstrapped` (success; `entity_type` `user`, changes `email`, `role`, `emailConfirmed`; metadata `source` `bootstrap-superadmin`) and `identity.superadmin_bootstrap_refused` (failure; metadata `reason` = the error code). Missing or malformed configuration is rejected before the transaction and writes nothing.
- **Identity core services (S1.2 decision A):** `AddIdentityCore<ApplicationUser>` with the no-auto-save user store, the D15 password and lockout options, and unique emails. There are no sign-in services, token providers or role store yet (S1.3/S1.4).
- **Schema preserved (approved option (a)):** registering Identity's options would give `users.phone_number`, `user_logins.login_provider`/`provider_key` and `user_tokens.login_provider`/`name` a maximum length. They are pinned to unbounded `text`, as `Identity_Initial` created them, so no migration was needed. `IdentityModelDriftTests` fails if the model and the migrated schema ever differ.

## 10. Endpoints (SZ-02 implemented in S1.3–S1.4; SZ-01 invitations in S1.4e; the rest planned)

| Module | Endpoints |
|---|---|
| SZ-02 | **Implemented (S1.3):** `GET /api/v1/auth/csrf`; `POST /api/v1/auth/login`, `/refresh`, `/logout`; `GET /api/v1/me`; `PUT /api/v1/me/language`. **Implemented (S1.4d/e):** `POST /api/v1/auth/forgot-password`, `/reset-password`, `/accept-invitation` (§5.8) |
| SZ-01 | **Implemented (S1.4e):** `POST /api/v1/users/invitations` (SuperAdmin: AcademicAdmin in S1; Marketing Layer 1 from S3, when Marketing profiles exist), `POST /api/v1/users/{id}/invitations/resend` (§5.8). **Implemented (S1.5):** `GET /api/v1/users` (paged, filter by role/status/pending invitation, search); `GET /api/v1/users/{id}`; `POST /api/v1/users/{id}/status` (§5.9). **Deferred:** deletion, role changes (S2), profile editing, manual unlocking |
| SZ-06 | **Implemented (S1.6):** `GET /api/v1/me/sessions`; `DELETE /api/v1/me/sessions/{id}`; `POST /api/v1/me/sessions/revoke-others`; `PUT /api/v1/me/password`; `POST /api/v1/users/{id}/sessions/revoke` (§5.10) |
| SZ-03 | `GET /api/v1/roles`; `GET /api/v1/permissions`; `PUT /api/v1/roles/{id}/permissions` |
| SZ-07 | `GET /api/v1/audit-logs` (cursor pagination, filters); `GET /api/v1/audit-logs/{id}` |
| SZ-08 | `POST /api/v1/auth/2fa/verify`; `POST /api/v1/me/2fa/setup`, `/enable`; `POST /api/v1/me/2fa/recovery-codes` |
| SZ-04 | **Implemented in S4.3 (2026-11-20, §2e; committed `44d715d`; S4.4 adds `effectiveClassIds` and `student` to the response, committed `7542beb`):** `GET/PUT /api/v1/users/{id}/class-access` (`users.manage-class-access`, SuperAdmin only; full-set replacement for AcademicAdmin and Marketing assignments and for Students' approved class access, approve and revoke); `GET /api/v1/me`, sign-in and the second sign-in step add `studentClassAccess` (Students only: declared class, effective approved classes, primary class; S4-D13R, D-C). **Superseded:** the single Student `classId` (S4-D13) and `PUT /api/v1/me/class` (S4-D3). Registration, declared-class capture and class-change requests belong to the registration milestone |
| SZ-05 | `GET /api/v1/marketing-profiles` (SuperAdmin); `GET /api/v1/me/marketing-profile`; `GET/POST /api/v1/me/sub-marketers` (Layer 1 invites Layer 2); `GET /api/v1/me/referred-students`; `POST /api/v1/me/students/invitations` (Layer 1 and Layer 2) |

## 11. Packages per phase (to be added only when that phase starts)

| Phase | Backend | Frontend |
|---|---|---|
| S1 | `Microsoft.AspNetCore.Identity.EntityFrameworkCore`, `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` (S1.1), `Microsoft.AspNetCore.Authentication.JwtBearer` (S1.3; all 10.0.14); tests: `Respawn` (not needed so far: each test class uses a fresh container) | `@tanstack/react-query`, `react-hook-form`, `@hookform/resolvers` |
| SZ-08 | none (own RFC 6238 implementation, S2.5b) | `qrcode-generator` 1.4.4 (S2.5c: MIT, no dependencies, ships its typings; computes the QR matrix locally, drawn by React as SVG; no network, no data URL) |

## 12. Frontend per module

| Module | Pages / components |
|---|---|
| SZ-02 | The existing `/login`, `/forgot-password`, `/reset-password` become functional (bilingual), plus `/accept-invitation`; sign-out in panel top bars; language switcher; `proxy.ts` coarse redirect; panel layouts verify the session server-side through `GET /api/v1/me`. The F2 `/register` page and the public "Create account" links stop offering sign-up (accounts are invitation-only; *superseded 2026-11-19 (BV-1): `/register` becomes Student self-registration in SZ-09; the S1.7 implementation is unchanged until then*). **S1.7b done:** login with silent session resume, the proxy redirect, the panel guards, sign-out in the user menu, the saved language preference, and `/register` as an invitation-only information page (the sign-up links are removed). **S1.7c done:** forgot password, reset password and invitation acceptance |
| SZ-01 | Admin › Users (list, detail, invite AcademicAdmin, change status; inviting Marketing Layer 1 is added in S3). Not built yet, on the S1.4–S1.5 APIs. **Excluded from S1.7** (approved 2026-11-06); scheduled separately |
| SZ-06 | Profile › Security in each panel (sessions, change password), as panel-specific routes with shared components. **S1.7d done:** `/student/security`, `/admin/security`, `/marketing/security` with a read-only account summary, the session list (browser-only, current session marked, confirmed endings) and the password change; see [frontend-architecture.md §5.4](../architecture/frontend-architecture.md#54-profile--security-s17d) |
| SZ-03 | Admin › Roles & Permissions (`/admin/roles`, S2.2a–S2.2e, real-API verified 2026-11-12) |
| SZ-07 | Admin › Audit log (`/admin/audit-logs`, S2.4: filters, cursor paging, detail; stub-API verified; real-API verified 2026-11-12, D6) |
| SZ-08 | 2FA setup (QR, recovery codes) and 2FA challenge pages. **S2.5c (completed and accepted 2026-11-13; verified against the stub API only):** the second sign-in step and the mandatory enrollment inside `/[locale]/login` (no separate route, nothing in the URL), recovery-code regeneration on `/admin/security` (SuperAdmin only); see [frontend-architecture.md §5.7](../architecture/frontend-architecture.md#57-superadmin-two-factor-authentication-s25c) |
| SZ-04 | **Implemented in S4.4 (2026-11-20, §2e; committed `7542beb`):** the dedicated page `/admin/class-access` (SuperAdmin: AcademicAdmin and Marketing assignments, Students' approved class access granted and revoked; stored and effective classes; a Student's declared and primary class). **Deferred (D-3):** the Student "My class" view. **Not in S4:** the full Admin › Users module and student class selection |
| Registration (proposed SZ-09, OB-15) | Student self-registration (`/register`), email (and, where required, mobile) verification, age-appropriate notices, the guardian step behind gate LG-1, class-change requests and the Admin review queue (BV-1–BV-3; not scheduled) |
| SZ-05 | Admin › Marketing profiles (view); Marketing › Layer 2 management (Layer 1 only), My students, Invite student (Layer 1 and Layer 2), Referral information |

## 13. Tests (every module)

- **Unit:**
  - Domain rules: status transitions, marketing layer/parent rules, last-SuperAdmin rule;
  - validators; the permission catalog; redaction; token hashing.
- **Architecture:**
  - Domain and Application must not reference `Microsoft.AspNetCore.Identity*`;
  - Application must not reference EF Core or Dapper.
- **Integration** (Testcontainers + migrations; one disposable container per test class, so no Respawn):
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
- Every authenticated request queries PostgreSQL for its session (D-13); a database outage makes protected endpoints answer `503` (fail closed).
- Email-dependent flows (password reset and invitations, which are the only way to create accounts; *from 2026-11-19 also open registration, whose email verification is mandatory (BV-1)*) are unavailable in production until a provider is selected. Open registration therefore also depends on the provider.
- Per-instance rate limiting under horizontal scaling.
- A session created by a sign-in that completes while revoke-others runs survives it (accepted in S1.6a: created after the operation).
- No retry policy for database errors: an unexpected deadlock or serialization failure is a `500`, never silently retried (S1.8: every multi-session operation now locks in one order, so none is expected).
- The OpenAPI document still lists `application/json` for error bodies; the API sends `application/problem+json` (S1.8). The generated frontend types are unaffected. Regenerating them (`npm run api:types`) alone does not change this, because `[Produces("application/json")]` stays on `ApiControllerBase`; aligning the document needs a separate approved change (corrected 2026-11-07).
- Expired and revoked sessions and consumed refresh tokens are not deleted yet; clean-up is still deferred to a session-management/retention decision (with the pending audit-retention decision). S1.6 added no cleanup job and no retention rule.
- Rate limiting and recorded client IPs depend on the trusted-proxy configuration (`ForwardedHeaders`) in every deployment behind a reverse proxy.
- Class scope (SZ-04) depends on L1; subscription-based access on P3.
- SuperAdmin accounts have no 2FA until SZ-08.
