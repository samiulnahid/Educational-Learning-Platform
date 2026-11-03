# Module Roadmap

This document defines **the order in which modules are built** and **what each one depends on**, for the Foundation, Security (Zone 2), Learning (Zone 1) and Subscription (Zone 3) work. Zones 4–9 are listed at the end for placement only.

Each module is delivered end-to-end: database → entities and configuration → migration → Application use cases → API → validation and authorization → frontend pages and components → API integration → loading, empty and error states → unit and integration tests → documentation → `PROJECT_STATUS.md`.

A module is **complete only when its backend and frontend work together**.

## 1. Module Codes

| Prefix | Area |
|---|---|
| `F` | Foundation (no business features) |
| `S` | Security Zone (Zone 2) |
| `L` | Learning Zone (Zone 1) |
| `P` | Subscription & Payment Zone (Zone 3) |

## 2. Ordered Roadmap

### Phase 0: Foundation

| Code | Module | Delivers | Depends on |
|---|---|---|---|
| F0 | Monorepo foundation | Folders, root files, architecture and convention docs, this roadmap | – |
| F1 | Backend solution skeleton | `LearningPlatform.sln`, the 8 projects with references, `Directory.Build.props`, central package management, API versioning, Swagger, ProblemDetails, Serilog, health checks, `AppDbContext` shell, paging contract, architecture tests | F0 |
| F2 | Frontend skeleton & design system | Next.js app, Tailwind, shadcn/ui, design tokens, the 4 layout shells (Public, Student, Admin, Marketing), shared states (loading, empty, error), API client, env config, OpenAPI type generation | F0, F1 (OpenAPI document exists) |
| F3 | Local infrastructure | Docker Compose (PostgreSQL, Redis), Dockerfiles for API, Worker and frontend, Worker with the Hangfire server, initial migration, CI build/test pipeline | F1, F2 |

### Phase 1: Security core (Zone 2)

| Code | Module | Delivers | Depends on |
|---|---|---|---|
| S1 | Users, Roles & Authentication | User entity, the 4 roles, registration (Student), login/logout, JWT + rotating refresh tokens in HttpOnly cookies, password policy and reset, session management (list/revoke), auth pages, route-area guards | F1–F3 |
| S2 | RBAC, User Management & Audit Logs | Permission model and policies, admin user management (create/disable/assign role), audit log write path and viewer, rate limiting on auth | S1 |
| S3 | Marketing Hierarchy | `MarketingProfile` (Layer 1/2, `ParentMarketingId`), rules (Layer 2 must have a Layer 1 parent; maximum 2 levels), referral code per marketer, student → referring marketer attribution at registration, Marketing panel: dashboard shell, My Students, Layer 2 management, referral info | S1, S2 |

### Phase 2: Learning core (Zone 1)

| Code | Module | Delivers | Depends on |
|---|---|---|---|
| L1 | Academic Structure | Class (5–12) → Subject → Chapter → Topic → Subtopic, with ordering, publish state and admin CRUD; student browsing of the tree; Redis caching of the tree | S2 |
| L2 | Chapter Content (Notes, PDFs, Examples, Formula Sheets) | Content items attached to chapters, topics or subtopics; file storage abstraction (object storage + CDN); admin authoring; student viewer | L1 |
| L3 | Video Learning | Video metadata linked to topics and subtopics, Cloudflare Stream upload and status sync (Worker), signed playback tokens, player UI, watch progress heartbeats; free demo-lesson flag | L1, F3 (Worker) |
| L4 | Question Bank | MCQ and CQ questions, options, answers, explanations, difficulty, tags, mapping to the academic tree, admin authoring and bulk import | L1 |
| L5 | Practice & Quiz | Quiz definitions built from the question bank, attempts, auto-grading for MCQ, instant feedback | L4 |
| L6 | Tests & Examinations | Timed tests, scheduling, CQ submission and manual grading workflow, previous exam papers | L4, L5 |
| L7 | Results & Progress | Results per attempt, aggregated progress per subject/chapter/topic (video + practice + tests), Dapper read models | L3, L5, L6 |
| L8 | Mistakes & Revision | Automatic mistake log from wrong answers, revision sets, spaced-revision suggestions | L5, L6, L7 |
| L9 | Student Tools & Learning Dashboard | Bookmarks, notes-to-self, a Student dashboard aggregating progress, continue-watching and upcoming tests | L7, L8 |

### Phase 3: Subscription & Payment (Zone 3)

| Code | Module | Delivers | Depends on |
|---|---|---|---|
| P1 | Plans, Pricing & Academic Duration | Class-wise subscription plans, price versions, academic duration (for example, an academic-year end date), public pricing page | L1 |
| P2 | Coupons | Coupon rules (percentage or fixed, validity, usage limits, plan/class scope), **coupon owner** (optional Marketing profile), validation endpoint, admin and Marketing "My Coupons" views | P1, S3 |
| P3 | Student Subscriptions & Class-based Access Control | Subscription lifecycle (pending → active → expired/cancelled). **Class-based access enforcement** (`IClassAccessService`) applied to L2–L9 paid content, with demo content excluded. Snapshots of price, discount, coupon, coupon owner and referring marketer. | P1, P2, S3, L1–L9 |
| P4 | Payments | Payment gateway integration (gateway still to be decided), idempotent payment initiation, callbacks/webhooks, verification, immutable transaction records, activation of the subscription on success | P3 |
| P5 | Renewals, Invoices & Reports | Renewal flow and reminders (Worker), invoice generation, refunds, admin subscription and revenue reports, Student "Subscription" and "Payment History" pages, Marketing "Subscription Overview" | P4 |

> **Why does class-based access come in P3, after Learning?** Access depends on subscriptions. During L1–L9, content endpoints are built so they already call `IClassAccessService`. Until P3 that service has a development implementation that grants access to authenticated students. P3 replaces it with the real subscription-backed implementation, so no learning code has to be rewritten.

## 3. Dependency Graph

```mermaid
flowchart TD
    F0 --> F1 --> F2 --> F3
    F1 --> F3
    F3 --> S1 --> S2 --> S3
    S2 --> L1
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
| Referring marketer of each student (`referred_by_marketing_profile_id`) | S3 (registration attribution) |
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
| 7 Marketing & Commission | After P5 is **approved** | Uses the attribution data listed in §4 |
| 8 Analytics & Reporting | After L7 and P5 | Builds on Dapper read models |
| 9 Helpdesk & Support | After S2 | – |

## 6. Rules for Every Module

1. Before starting: inspect the existing frontend and backend, read this roadmap and the architecture docs, and confirm that dependencies are done.
2. Give a brief plan, then implement end-to-end.
3. Do not duplicate entities, endpoints or components. Extend what exists.
4. Regenerate frontend API types whenever a contract changes.
5. Update the module doc (`docs/modules/<module>.md`), `PROJECT_STATUS.md` and, if conventions changed, the architecture docs.
6. Report: what was created, files changed, migrations, APIs, frontend pages, tests run, remaining work, and run commands.
