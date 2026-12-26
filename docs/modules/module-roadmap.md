# Module Roadmap

This document defines **the order in which modules are built** and **what each one depends on**, for the Foundation, Security (Zone 2), Learning (Zone 1) and Subscription (Zone 3) work. Zones 4–9 are listed at the end for placement only.

Each module is delivered end-to-end: database → entities and configuration → migration → Application use cases → API → validation and authorization → frontend pages and components → API integration → loading, empty and error states → **Bangla and English text** → unit and integration tests → documentation → `PROJECT_STATUS.md`.

Every module is bilingual since F4 ([Master Instruction](../MASTER_INSTRUCTION.md) Part 21, [localization.md](../architecture/localization.md)): interface text comes from localization resources, and educational content uses translation tables.

A module is **complete only when its backend and frontend work together**.

## 1. Module Codes

| Prefix | Area |
|---|---|
| `F` | Foundation (no business features) |
| `S` | Security Zone (Zone 2) |
| `L` | Learning Zone (Zone 1) |
| `P` | Subscription & Payment Zone (Zone 3) |

### 1.1 Functional codes (SZ, LZ)

The roadmap codes above are kept. The functional area codes used in requirements map onto them:

| Functional code | Roadmap code |
|---|---|
| SZ-01 User and Role Management, SZ-02 Authentication and Login Security, SZ-06 Session and Account Security | **S1** |
| SZ-03 Role and Permission Management, SZ-07 Audit Log and Security Monitoring, SZ-08 Advanced Security and Protection | **S2** |
| SZ-05 Marketing Hierarchy and Referral Access | **S3** |
| SZ-09 Open Student Registration, Verification and Guardian Protection (proposed 2026-11-19, BV-1–BV-3) | **Milestone R** of the approved plan (§7; OB-56 approved 2026-11-25): after S4, in parallel with content (C), before Subscription (D) and S3 (E). Placement decision OB-15 is resolved by that approval; its earlier recommendation (after S4 and S3, before P1) is superseded. Not started. |
| SZ-04 Class and Data Scope Authorization | **S4** (new: needs the canonical Class entity from L1; subscription-based access completed in P3) |
| LZ-01 … LZ-09 | **L1 … L9** (same order: LZ-01 = L1 Academic Structure) |

Full Security Zone specification: [security-zone.md](security-zone.md).

## 2. Ordered Roadmap

### Phase 0: Foundation

**Current status (2026-11-23):** Phase 0, S1, S2, L1 and S4 are done and in `main` (`4ad8bc1`); all 9 migrations are applied to the local database. **Since 2026-11-25 the approved order is the reconciled plan in §7** (decision OB-56, Option B): R (Student registration) and C (governed content) are the next workstreams, each subject to its dependencies and approval gates; none has started. The dated record follows.

**Status (2026-11-12): all Phase 0 steps are done:** F0–F3, Step 5 and F4 (F4.1–F4.6). **S1 implementation is closed (2026-11-07):** S1.1–S1.6 (backend), S1.7 (frontend) and S1.8 (hardening) are done and approved. **S1.8b** (verification against the real API) was completed on 2026-11-11 (A1–A6: verified backups, local migration, bootstrap, real-API and signed-in checks, final verification), and **S1 was operationally closed on 2026-11-11**. **S2 was closed on 2026-11-13:** S2.1a (permission catalog schema) completed and accepted 2026-11-11; S2.1b (stored permissions resolved on every request) accepted 2026-11-12; S2.1c (role-permission endpoints) accepted 2026-11-12; S2.2 (Admin › Roles & Permissions, S2.2a–S2.2e, including migration M1 applied locally and the real-API verification) completed and accepted 2026-11-12; S2.3 (Audit Log Read API, SZ-07) completed and accepted 2026-11-12; S2.4 (Admin › Audit log page, SZ-07, including the real-API verification D6) completed and accepted 2026-11-12. **Next planned phase: S2.5c (contracts and documentation of the 2FA backend, SZ-08), only after the owner's explicit approval;** the S2.5–S2.8 split (S2.5 2FA backend, S2.6 2FA frontend, S2.7 full CSP and hardening, S2.8 real-API verification and S2 closure) and the S2.5 design decisions were approved on 2026-11-12 ([security-zone.md §2d](security-zone.md#2d-s25s28-split-and-s25-decisions-sz-08-approved-2026-11-12-design-only)); S2.5b (SuperAdmin TOTP 2FA backend) was completed and accepted on 2026-11-12; S2.5c (the 2FA frontend planned in security-zone §2d as S2.6, pulled forward by the owner's instruction on 2026-11-12, with the regenerated `schema.ts`) was completed and accepted on 2026-11-13 (verified against the test-only stub API only, not against the real API or a real SuperAdmin; M2 not applied locally; no enrollment or rollout); S2.6 (as numbered in §2d) was delivered early through S2.5c, with no remaining implementation; S2.7 (full Content-Security-Policy on API and frontend, security hardening) was completed on 2026-11-13 (steps 1–3 accepted, step 4 documentation review); S2.8 (local real-API verification) was completed on 2026-11-13, closing S2. HTTPS edge, Cloudflare, trusted-proxy, HSTS and single-host checks form the separate Deployment Readiness milestone (not started); deployment is not approved. **L1.1** (L1's academic domain, persistence and migration M3 `Academic_Initial`) was implemented on 2026-11-13 and accepted the same day; M2 and M3 are not applied to the local database. L1.2a, L1.2b and L1.2b.1 (the academic admin API with the owner Rules A and B) followed on 2026-11-13; the binding academic rules are in [academic-structure.md](academic-structure.md). L1.3 (the academic administration frontend) was implemented and, after the M1 correction, formally accepted and closed on 2026-11-18 (independent review PASS WITH FOLLOW-UPS; deferred follow-ups in PROJECT_STATUS). **L1.4** (real-API verification on disposable infrastructure, module documentation) was accepted on 2026-11-18 (independent review PASS WITH FOLLOW-UPS), and **L1 was formally closed on 2026-11-18**; its open follow-ups are carried forward in PROJECT_STATUS ("L1 closure"). Next by the approved order at that time (2026-11-18): S4 (SZ-04): the readiness assessment was accepted and the S4.0 decisions approved on 2026-11-19 ([security-zone.md §2e](security-zone.md#2e-s4-decisions-sz-04-class-and-data-scope-approved-2026-11-19-design-only)); the revised S4.0 was re-approved on 2026-11-19 (OB-1, OB-2, OB-4, OB-16), and S4.1 is implemented as S4.1a (the declared class, M4a) and S4.1b (class-access tables, primary class and permission, M4b), committed (`eb4a5ac`) and pushed on `feature/s4-student-class-access`; S4.2 (the real class scope) is committed (`0396248`) and pushed; S4.3 (the class-access management API, audit and `/me` fields) is committed (`44d715d`) and pushed; S4.4 (the SuperAdmin page `/admin/class-access`) is committed (`7542beb`) and pushed; S4.5 (final verification and closure) was approved 2026-11-21 and committed (`e43595e`); **S4 was completed and merged into `main` on 2026-11-23 (`4ad8bc1`, together with OB-59 and Next.js 16.4.6), after S4.5 (owner decision D-F), and all 9 migrations were applied to the local database the same day.** **Business Vision Expansion (2026-11-19):** the Student side of S4.0 was revised (declared vs approved class vs entitlement; open registration as the proposed SZ-09) and was re-approved on 2026-11-19 before S4.1 (OB-1, OB-2, OB-4, OB-16); see [student-access-and-registration.md](../architecture/student-access-and-registration.md). S3 has not started. Details in [PROJECT_STATUS.md](../../PROJECT_STATUS.md).

| Code | Module | Delivers | Depends on |
|---|---|---|---|
| F0 | Monorepo foundation | Folders, root files, architecture and convention docs, this roadmap | – |
| F1 | Backend solution skeleton | `LearningPlatform.sln`, the 8 projects with references, `Directory.Build.props`, central package management, API versioning, Swagger, ProblemDetails, Serilog, health checks, `AppDbContext` shell, paging contract, architecture tests | F0 |
| F2 | Frontend skeleton & design system | Next.js app, Tailwind, shadcn/ui, design tokens, the 4 layout shells (Public, Student, Admin, Marketing), shared states (loading, empty, error), API client, env config, OpenAPI type generation | F0, F1 (OpenAPI document exists) |
| F3 | Local infrastructure | Docker Compose (PostgreSQL, Redis, optional pgAdmin), Redis connection and readiness check, Testcontainers integration tests. (Dockerfiles, Hangfire and CI were deferred by decision; no initial migration.) | F1, F2 |
| Step 5 | Frontend ↔ backend integration | API base URL, CORS, validation filter, `/api/v1/system/health`, generated API types, dev health page, root scripts, VS Code configuration | F2, F3 |
| F4 | Localization Foundation (**done**, F4.1–F4.6) | `platform.languages` (`bn`, `en`) and `platform.settings` (default language) with the first migration; API request localization and resources; `next-intl`, `[locale]` routing for public and auth pages, message catalogs (F2 text extracted), Bengali font, number/date helpers (Western digits), language switcher; tests in both languages. F4.5 also fixed a language-cookie race in `proxy.ts` (only page loads write the cookie). See [localization.md](../architecture/localization.md) | Step 5 |

### Phase 1: Security core (Zone 2)

| Code | Module | Delivers | Depends on |
|---|---|---|---|
| S1 | Users, Roles & Authentication (**SZ-01 + SZ-02 + SZ-06**) | ASP.NET Core Identity isolated in Infrastructure; the 4 fixed roles (`users.role_id`); account statuses; SuperAdmin bootstrap command; SuperAdmin invites AcademicAdmin accounts (Marketing Layer 1 invitations follow in S3 with Marketing profiles; no Student self-registration; *superseded 2026-11-19 (BV-1): open Student self-registration is planned in SZ-09*); login/logout; JWT + rotating refresh tokens in HttpOnly cookies; anti-forgery tokens; hashed single-use account tokens (reset, verification, invitation); password policy and reset; lockout; secure-by-default authorization; **audit write path**; admin user management (invite, status); session list/revoke and change password; user language preference; bilingual auth pages; route-area guards | F1–F4 |
| S2 | Permissions, Audit Viewer & Advanced Security (**SZ-03 + SZ-07 + SZ-08**) | Permission catalog and role→permission mapping; permission policies; audit log viewer, search and monitoring; mandatory SuperAdmin TOTP 2FA with recovery codes; rate limiting; security headers. Afterwards, **scheduled separately after S2 closure** (owner decision 2026-11-12): minimal Zone 4 settings page for the default language | S1 |
| S3 | Marketing Hierarchy (**SZ-05**) | `MarketingProfile` (Layer 1/2, parent, database-enforced two-level rule), SuperAdmin invites Marketing Layer 1, referral code per marketer, Layer 1 invites Layer 2 (Layer 2 invites no Marketing accounts), Layer 1 and Layer 2 invite Students into their assigned classes, student → referring marketer attribution recorded at invitation (**revised 2026-11-19, BV-5:** referral links and coupons; attribution at registration or the first eligible purchase under an immutable policy, OB-11; Layer 2 creation under administrative control, OB-12; Student invitations by Marketing: OB-13; Marketing never changes a Student's approved class or entitlement), Marketing panel: dashboard shell, My Students, Layer 2 management, referral info | S4 |
| S4 | Class and Data Scope Authorization (**SZ-04**) | `IClassAccessService` real implementation for staff and marketing (`identity.user_class_access` → `academic.classes`), student class assignment, class-scope enforcement in all class-bound endpoints (404 outside scope). Subscription-backed student access follows in P3 | L1 |

### Phase 2: Learning core (Zone 1)

| Code | Module | Delivers | Depends on |
|---|---|---|---|
| L1 | Academic Structure (**LZ-01**) | Class (5–12) → Subject → Chapter → Topic → Subtopic, with ordering, publish state and admin CRUD, **bilingual translation tables** (publishable when the platform-default language exists; missing translations shown to admins); student browsing of the tree; Redis caching of the tree | S2, F4 |
| L2 | Chapter Content (Notes, PDFs, Examples, Formula Sheets) | Content items attached to chapters, topics or subtopics; file storage abstraction (object storage + CDN); admin authoring; student viewer | L1 |
| L3 | Video Learning | Video metadata linked to topics and subtopics, Cloudflare Stream upload and status sync (Worker), signed playback tokens, player UI, watch progress heartbeats; free demo-lesson flag | L1, F3 (Worker) |
| L4 | Question Bank | MCQ and CQ questions, options, answers, explanations, difficulty, tags, mapping to the academic tree, admin authoring and bulk import | L1 |
| L5 | Practice & Quiz | Quiz definitions built from the question bank, attempts, auto-grading for MCQ, instant feedback | L4 |
| L6 | Tests & Examinations | Timed tests, scheduling, CQ submission and manual grading workflow, previous exam papers | L4, L5 |
| L7 | Results & Progress | Results per attempt, aggregated progress per subject/chapter/topic (video + practice + tests), Dapper read models | L3, L5, L6 |
| L8 | Mistakes & Revision | Automatic mistake log from wrong answers, revision sets, spaced-revision suggestions | L5, L6, L7 |
| L9 | Student Tools & Learning Dashboard | Bookmarks, notes-to-self, a Student dashboard aggregating progress, continue-watching and upcoming tests. **L9a (2026-12-22; merged into `main` by PR #26 at `5595b2a`, 2026-12-26):** bookmarks, plain-text notes, upcoming tests and the Student dashboard ([student-tools.md](student-tools.md)); continue-watching and recent-lesson tracking excluded by the owner | L7, L8 |

### Phase 3: Subscription & Payment (Zone 3)

| Code | Module | Delivers | Depends on |
|---|---|---|---|
| P1 | Plans, Pricing & Academic Duration | Class-wise subscription plans, price versions, academic duration (for example, an academic-year end date), public pricing page | L1 |
| P2 | Coupons | Coupon rules (percentage or fixed, validity, usage limits, plan/class scope), **coupon owner** (optional Marketing profile), validation endpoint, admin and Marketing "My Coupons" views | P1, S3 |
| P3 | Student Subscriptions & Class-based Access Control | Subscription lifecycle (pending → active → expired/cancelled). **Class-based access enforcement** (`IClassAccessService`) applied to L2–L9 paid content, with demo content excluded. **Revised 2026-11-19 (BV-4):** each subscription has explicit class/package entitlements; a Student may hold several; premium content needs approved class access **and** an active entitlement (two independent checks, proposed `ISubscriptionEntitlementService`); expired, refunded, revoked or invalid entitlements grant nothing; designated public/free content is available without a subscription; class changes never silently transfer or delete entitlements (OB-8). Snapshots of price, discount, coupon, coupon owner and referring marketer. | P1, P2, S3, L1–L9 |
| P4 | Payments | Payment gateway integration (gateway still to be decided), idempotent payment initiation, callbacks/webhooks, verification, immutable transaction records, activation of the subscription on success | P3 |
| P5 | Renewals, Invoices & Reports | Renewal flow and reminders (Worker), invoice generation, refunds, admin subscription and revenue reports, Student "Subscription" and "Payment History" pages, Marketing "Subscription Overview" | P4 |

> **Business Vision Expansion (2026-11-19):** a reconciled, dependency-aware plan is **proposed** in §7 (decision OB-56). Until it is approved, the order below stands as recorded history.
>
> **Approved 2026-11-25 (OB-56, Option B):** the plan in §7 is now the approved order and replaces the sequence below, which is kept as history.
>
> **Approved implementation sequence (2026-11-04):** F4 → S1 → S2 → L1 → S4 → S3 → remaining Learning modules → Subscription modules. S1, S2 and S3 keep their meanings; S4 is the added milestone for SZ-04 and uses the canonical Class entity from L1 (no duplicate Class entity).
>
> **Order of the Security milestones:** S1 → S2 → L1 → S4 → S3. S4 (class scope) needs the canonical `academic.classes` from L1, and S3 (marketing) needs S4 because marketers invite students only into their assigned classes. **Production go-live requires S2** (mandatory SuperAdmin 2FA).
>
> **Why does class-based access come in P3, after Learning?** Access depends on subscriptions. During L1–L9, content endpoints are built so they already call `IClassAccessService`. Until P3 that service has a development implementation that grants access to authenticated students. P3 replaces it with the real subscription-backed implementation, so no learning code has to be rewritten.

## 3. Dependency Graph

```mermaid
flowchart TD
    F0 --> F1 --> F2 --> F3 --> S5[Step 5] --> F4
    F1 --> F3
    F4 --> S1 --> S2
    S2 --> L1
    F4 --> L1
    L1 --> S4 --> S3
    L1 --> L2
    L1 --> L3
    L1 --> L4 --> L5 --> L6
    L3 --> L7
    L5 --> L7
    L6 --> L7
    L7 --> L8 --> L9
    L1 --> P1 --> P2 --> P3 --> P4 --> P5
    S3 --> P2
    S3 --> P3
    L9 --> P3
```

## 4. Data That Must Be Preserved for the Future Commission Zone

Zone 7 (Marketing & Commission) is **not implemented** until Zone 3 is complete and approved. These modules must still record:

| Data | Captured in |
|---|---|
| Referring marketer of each student (`referred_by_marketing_profile_id`) | S3 (attribution recorded when a marketer invites the student). **Revised 2026-11-19 (BV-5):** recorded at registration or the first eligible purchase under a documented, immutable policy (OB-11), with its source, lock time and policy version; registration and recruitment never generate commission |
| Marketing hierarchy (Layer, parent) at the time of the transaction | S3; snapshotted in P3 |
| Coupon owner (`coupon_owner_marketing_profile_id`) | P2; snapshotted in P3 |
| Gross amount, discount, net amount and currency per subscription | P3 |
| Immutable payment transactions with status history | P4 |
| Refunds linked to the original payment | P5 |

Placeholder only: the Marketing panel may show a "Commission (coming soon)" section, with no calculation logic.

## 5. Later Zones (placement only, not part of the current plan)

| Zone | Earliest sensible start | Notes |
|---|---|---|
| 4 Platform Management | After S2 | Feature flags and maintenance mode may be introduced earlier, in minimal form, if a module needs them |
| 5 Notification & Communication | After S1 (email for password reset) | The full module comes after P5 (renewal reminders) |
| 6 Website & CMS | After F2 | Public pages start as static code in F2. CMS-managed content comes later. |
| 7 Marketing & Commission | After P5 is **approved** | Uses the attribution data listed in §4. **2026-11-19:** proposed as two modules, Marketing & Referral (S3, milestone E) and Commission & Payout (milestone F); see marketing-commission.md |
| 8 Analytics & Reporting | After L7 and P5 | Builds on Dapper read models; role-scoped and privacy-aware (operations-governance.md §4, milestone G5) |
| 9 Helpdesk & Support | After S2 | Tickets and complaints (operations-governance.md §5, milestone G6, after registration) |

## 6. Rules for Every Module

1. Before starting: inspect the existing frontend and backend, read this roadmap and the architecture docs, and confirm that dependencies are done. Since F4, every user-facing text is added in Bangla and English (resources, not hard-coded), and content entities use translation tables.
2. Give a brief plan, then implement end-to-end.
3. Do not duplicate entities, endpoints or components. Extend what exists.
4. Regenerate frontend API types whenever a contract changes.
5. Update the module doc (`docs/modules/<module>.md`), `PROJECT_STATUS.md` and, if conventions changed, the architecture docs.
6. Report: what was created, files changed, migrations, APIs, frontend pages, tests run, remaining work, and run commands.

## 7. Reconciled milestone plan (Business Vision Expansion, 2026-11-19; **approved 2026-11-25, decision OB-56**)

The approved order (F4 → S1 → S2 → L1 → S4 → S3 → remaining Learning → Subscription) is **kept as history**. Open
registration, entitlements, content governance and the money flows change its dependencies. The plan below is a
**proposal** and replaces that order only once the owner approves OB-56. **The owner approved OB-56 on 2026-11-25 (Option B): the plan below is the approved order.** Approving the order resolves no other open decision; every milestone keeps its own dependencies and approval gates. Business rules:
[MASTER_INSTRUCTION.md](../MASTER_INSTRUCTION.md) Part 22. Modules and invariants:
[business-modules.md](../architecture/business-modules.md).

**Done:** F0–F4, S1, S2 and L1, merged into `main` (`06ef573`); OB-59 and milestone B (S4), merged into `main` on
2026-11-23 (`4ad8bc1`) and migrated locally. **C (first slice):** Student academic browsing is implemented and merged:
C.1a, C.1c and C.1d through PR #2 (`a7212dc`, 2026-11-28), and C.1b, the Redis cache, off by default (`5c039d0`,
2026-11-28). **C0** (the content workflow framework, versions and permissions) is implemented, verified,
committed and pushed (`52532ae`, 2026-11-29), and its migration `Content_Initial` is applied locally
([content-governance.md](content-governance.md) §7). L2–L9 are not started. **Every other milestone below is planned; none is implemented. The order
itself was approved on 2026-11-25 (OB-56).**

### 7.1 Order and dependencies

```
A  Reconciliation (docs) ──▶ B  S4 Class Access (revised) ──▶ R  SZ-09 Registration & Verification ──┐
                                   │                                                                    │
                                   └──▶ C  Content governance + L2–L9 (slices) ─────────────────────────┤
G1 Notification (email outbox first) ──▶ R, D                                                           ▼
G3 Backup/DR + monitoring (can start now, docs/ops) ─────────────────────────────▶  D  P1–P5 Subscription & Payment
G4 Terms/Privacy/data governance + LG-1 legal review ──▶ R (production)                                 │
                                                                                                         ▼
                                                     E  S3 Marketing & Referral ──▶ F  Zone 7 Commission & Payout
G2 Devices/sessions (after B) · G5 Analytics (after L7, P5) · G6 Support (after R) · G7 Fraud monitoring (with D–F)
                                                                                                         ▼
                                                                         H  End-to-end business testing & launch readiness
```

- **Critical path:** B → R → D → F → H.
- **E and D:** the plan puts E **before** D's go-live if OB-11 locks attribution at registration. If attribution locks
  at the first eligible purchase, E may follow D's core and must precede F.
- **Parallel work:** C (content slices) with R and D; G3 and G4 from now on (documentation, operations, legal review);
  G1 before R.
- **Changes against the old order:** S3 (E) moves **after** S4, registration and, at least partly, Subscription;
  registration (R) is new; content governance is part of C. The S4 dependency of S3 is unchanged.

### 7.2 Milestones

| | Goal | Included | Excluded | Depends on | Acceptance and tests | Migration and deployment risks | Approval gates |
|---|---|---|---|---|---|---|---|
| **A** | One authoritative blueprint | Master Instruction Part 22, the design documents, the decision register | Implementation | – | Coverage audit passes; no contradictions remain | None (docs only) | Owner review of the reconciliation; OB-56 (**approved 2026-11-25**) |
| **B S4** | Real class scope | Staff and Marketing class access (S4.0, still valid); approved Student class access with Admin grant and revoke; `declared_class_id`; `/me` fields; `/admin/class-access` (security-zone.md §2e as revised) | Registration, change requests, entitlements | L1 | I-6, I-7, I-14, I-15; the authorization matrix; IDOR; composition test (API, Worker); real-API run on disposable infrastructure | M4 adds tables and an alternate key on `users`; default deny for existing AcademicAdmins; local database migrated on 2026-11-23 | ~~Re-approval of the revised S4.0, OB-1, OB-2, OB-4, OB-16; S4.1 approval~~ **done 2026-11-19** (S4.1 implemented as S4.1a and S4.1b, committed and pushed; S4.2 committed `0396248` and pushed; S4.3 approved 2026-11-20 with D-A–D-G, committed `44d715d` and pushed; S4.4 approved 2026-11-20 with D-1–D-6, committed `7542beb` and pushed; the Student "My class" card deferred, D-3; S4.5 approved 2026-11-21 with D-1–D-6, committed `e43595e` and pushed; S4 implementation complete 2026-11-23; D-1 closed by the owner's waiver of the native Bangla review, not a native-speaker approval); merged into `main` on 2026-11-23 (`4ad8bc1`) after S4.5 was complete and verified (owner decision D-F, replacing the S4.3 gate of D1), with its own approval; M4 (M4a and M4b) verified on disposable infrastructure, then applied locally on 2026-11-23 with its own approval after a verified backup |
| **R SZ-09** | Open Student registration | Registration (Student only), email verification (OB-17), risk-based abuse controls, declared class, class-change requests and the Admin review queue, Terms acceptance, the guardian step behind LG-1 | Payments, attribution locking (E) | B, G1 (email outbox and provider) | I-1, I-2, I-3, I-15; enumeration-safe answers; rate-limit tests; bilingual E2E | Email provider required (D6); legal gate LG-1 before production | OB-3, OB-9, OB-10, OB-17 (OB-15, the placement, was resolved by the OB-56 approval of 2026-11-25); LG-1 for production |
| **C** | Governed learning content | Student academic browsing first (L1 decision B4; scope approved 2026-11-25); C0: the workflow framework, versions and permissions (content-governance.md); then L2, L3 (video security), L4 (question bank), L5–L9; free preview lessons with the first lesson content (owner requirement, 2026-11-25) | Payments | L1, B; L3 also the Worker | I-11, I-12, I-13; per-type workflow tests; published-only queries; signed playback tests | New schemas per slice; permission catalog growth (startup check) | OB-36–OB-40 (decided 2026-11-28; C0 implemented and committed, `52532ae`), OB-41–OB-44; OB-61 (file storage) and OB-7 (locked-lesson answer) before L2 Student lesson access; per-slice approval |
| **D P1–P5** | Revenue with correct entitlements | Plans and prices, coupons (platform-owned first), orders, provider-neutral payments, entitlements, renewals and reminders, refunds, invoices, reconciliation (subscription-payment.md) | Commission | B, R, C (content to sell), G1 | I-3–I-6, I-10 (as events), I-16; idempotency and concurrency; forged callbacks; provider sandbox E2E | Financial schema; immutable records; provider integration risk | OB-18–OB-27; payment provider selection; legal review of the refund and tax terms |
| **E S3** | Controlled marketing | Marketing Members (Layer 1, 2), administrative hierarchy control, referral links, Marketing-owned coupons, locked attribution, self-referral flags (marketing-commission.md §1–§3) | Commission amounts | B; R (if attribution locks at registration) | I-8, I-9; hierarchy constraint tests; attribution immutability | Profiles and attribution tables; existing hierarchy constraint | OB-11, OB-12, OB-13, OB-32–OB-35 |
| **F Zone 7** | Sale-based commission and payouts | Ledger, state machine, hold period, reversal and recovery, payout batches with segregation of duties (marketing-commission.md §4–§6) | – | D and E, both approved | I-9, I-10, I-13, I-16; refund-before and refund-after-payout tests | Financial ledger; no silent edits | OB-28–OB-31; Zone 3 completed and approved |
| **G1** | Reliable messages | Outbox, email first (provider), SMS later, templates in bn and en, preferences, delivery status | Marketing campaigns | S1 | Retry and dead-letter tests | Email provider decision | D6 provider; OB-9; design directions approved 2026-11-30; slice S1 (outbox persistence and payload protection) implemented 2026-12-01, committed as `8b56c76` and pushed to `origin/main`; its migration is not applied to the local Development database; slice S2 (dispatcher core) implemented 2026-12-03, committed as `802838d` and pushed, its migration not applied to the local Development database; slice S3 (backoff, configuration and metrics) implemented and verified 2026-12-03, committed as `0f8eba4` and pushed, no migration; slice S4a (Worker host hardening) implemented and verified 2026-12-03, committed as `abc4c97`, fast-forward merged into `main` at `ddaabe3` (feature branch pushed and kept), `main` pushed to `origin/main` on 2026-12-04 (GitHub `main` verified at `364c744` after the push), no migration; S4b (scheduling) blocked on G1-18 and G1-14; S5–S7 not authorized ([backend-architecture.md](../architecture/backend-architecture.md) §8.1: S1 in §8.1.8, S2 in §8.1.10, S3 in §8.1.11, S4a in §8.1.12, open decisions §8.1.5, production dependencies §8.1.6 incl. G4/LG-1 retention, OB-55, OB-60) |
| **G2** | Device and session control | Device records, concurrency policy, suspicious-activity handling (operations-governance.md §1) | Promises of full prevention | B | Policy and revocation tests | Session table extension | OB-45, OB-46 |
| **G3** | Resilience | Backups, encryption, isolation, restore drills, DR runbook, monitoring (operations-governance.md §3, §7) | – | – (start now) | A documented restore drill with evidence | Credential isolation | OB-47–OB-49, OB-55; **before production data** |
| **G4** | Privacy and terms | Terms, Privacy, Refund policies (versioned, bn and en), consent records, retention and deletion process, access reviews | Compliance claims | – (legal review) | Acceptance recording tests | – | OB-51–OB-53, OB-14; LG-1 |
| **G5** | Analytics | Role-scoped, privacy-aware dashboards (operations-governance.md §4) | Raw personal-data exports | L7, P5 | Role-scope tests | Read models only | OB-50 |
| **G6** | Support | Tickets, complaints, links to refunds and content reports | – | R | Access and scope tests | – | OB-54 |
| **G7** | Fraud monitoring | Signals and review cases (operations-governance.md §8) | Auto-punishment without rules | D, E, F | Case-creation tests | – | OB-55, OB-32 |
| **H** | Launch readiness | End-to-end business tests (register → verify → purchase → access → renew → refund → commission and recovery → payout); the existing Deployment Readiness milestone (HTTPS edge, Cloudflare, proxy, HSTS) | – | B–G | All 16 invariants as E2E or integration tests; restore drill evidence; legal review done | Production deployment | Owner go-live approval |

**For every milestone:** documentation updates (module doc, PROJECT_STATUS, the architecture docs if conventions
change), bilingual text, and the existing L1 follow-ups kept visible and not bundled silently.
