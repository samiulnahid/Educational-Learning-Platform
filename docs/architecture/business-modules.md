# Business Modules, Boundaries and Invariants (Business Vision Expansion, 2026-11-19)

**Status: proposed architecture, documentation only.** The business vision is approved and stated authoritatively in
[MASTER_INSTRUCTION.md](../MASTER_INSTRUCTION.md) Part 22. The module boundaries, events and test designs here are
**proposals** for the owner's approval (decision OB-35, OB-56). Nothing in this document is implemented unless it says
so.

**Labels used in all Business Vision documents:**
- **Approved**: an owner decision;
- **Proposed**: a recommendation awaiting approval;
- **Open (OB-n)**: an unresolved business decision;
- **Future**: a later enhancement;
- **Implemented**: built and merged;
- **Planned**: approved but not built.

**Related designs:**
- [student-access-and-registration.md](student-access-and-registration.md): registration, the class concepts, access and attribution principles;
- [subscription-payment.md](../modules/subscription-payment.md);
- [marketing-commission.md](../modules/marketing-commission.md);
- [content-governance.md](../modules/content-governance.md);
- [operations-governance.md](operations-governance.md);
- [security-zone.md](../modules/security-zone.md);
- [academic-structure.md](../modules/academic-structure.md);
- the milestone plan: [module-roadmap.md](../modules/module-roadmap.md) §7.

## 1. Architecture stays a Modular Monolith (Approved)

- **Unchanged:** the eight backend projects, Clean Architecture, one `AppDbContext` with one PostgreSQL schema per
  module, and the Worker for background jobs (Hangfire planned, `backend-architecture.md` §8). No microservices, and no
  message broker.
- **Integration between modules:** Application-level interfaces called in-process (for example `IClassAccessService`),
  and, where a change must trigger work in another module reliably, **outbox events**. An outbox event is written in the
  same transaction as the change and delivered by the Worker idempotently and with retries. This extends the
  already-approved email-outbox principle (`backend-architecture.md` §8).
- **No module reaches into another module's tables.** The canonical Class is `academic.classes` (L1); it is never
  duplicated.

## 2. Modules (Proposed, OB-35)

The eight requested modules map onto the existing zones. Two pairs could be merged; the recommendation and the reasons
are given per module.

### 2.1 Identity & Security (Zone 2; existing; extended)

- **Responsibilities:**
  - accounts, the 4 fixed roles, statuses and sessions (implemented S1/S2);
  - permissions (implemented S2);
  - audit (implemented);
  - SuperAdmin 2FA (implemented);
  - **open Student registration and verification** (planned, SZ-09);
  - **class access** for staff, Marketing and Students (planned, S4);
  - **device and session management** (extends SZ-06; planned);
  - guardian records and consent, behind gate LG-1 (planned);
  - Marketing profiles and hierarchy data (S3; see §2.5).
- **Owned data:** schema `identity`. That covers users, roles, permissions and role permissions, sessions and refresh
  tokens, account tokens, recovery codes, student profiles (`declared_class_id`), `user_class_access`,
  `student_class_access`, class-change requests (proposed), guardian/consent records (proposed) and device records
  (proposed). The `audit` schema holds the audit log.
- **Main workflows:** registration and verification; invitation; sign-in, 2FA and sessions; status changes; class access
  grant and revoke; class-change request review; device and session revocation.
- **Permissions:** the existing catalog (`users.*`, `roles.manage`, `sessions.manage`, `audit.read`, …), plus S4-D2 and
  later explicit permissions for class-change review (OB-2).
- **Depends on:** Academic (class ids by foreign key only), Notification (verification and security messages, through
  the outbox).
- **Events (proposed):** `StudentRegistered`, `EmailVerified`, `ClassAccessChanged`, `AccountStatusChanged`.
- **Audit:** every account, role, permission, status, class-access, device-revocation and consent action.
- **Failure and retry:**
  - fail closed (`503` when the session cannot be checked);
  - verification messages through the outbox with retries;
  - registration is idempotent per normalized email.
- **Must not own:** subscriptions or entitlements, content, payments, commission.

### 2.2 Academic (Zone 1, L1; implemented)

- **Responsibilities:** the canonical curriculum tree (classes, subjects, chapters, topics, subtopics), its translations
  and its lifecycle (implemented and merged, L1).
- **Owned data:** schema `academic`.
- **Permissions:** `academic.manage`, `academic.publish` (implemented).
- **Depends on:** Identity (`IClassAccessService`, audit).
- **Must not own:** learning content items, the content review workflow, entitlements.
- **Recommendation:** keep it separate from Learning & Content. It already exists, is the canonical reference for every
  module, and changes rarely.

### 2.3 Learning & Content (Zone 1, L2–L9; planned)

- **Responsibilities:**
  - content items (videos, notes, PDFs, examples, formula sheets);
  - the question bank;
  - quizzes and exams;
  - results, progress, mistakes and revision;
  - **content governance**: Draft → Submitted / Under Review → Approved & Published → Revision Requested → Archived,
    with versions;
  - the access level of each item (Public, Free, Premium).
- **Owned data:** a schema per area as modules are built (proposed `content`, `assessment`, `progress`).
- **Workflows:** author, submit, review, approve and publish, request revision, withdraw in an emergency, archive;
  student viewing and attempts.
- **Permissions (proposed):** explicit and scoped author, review and publish permissions
  ([content-governance.md](../modules/content-governance.md) §2).
- **Depends on:**
  - Academic: placement on the tree;
  - Identity: class scope;
  - Subscription: an entitlement check for Premium content, through `ISubscriptionEntitlementService`;
  - Notification.
- **Events (proposed):** `ContentPublished`, `ContentWithdrawn`, `QuestionReported`.
- **Audit:** submission, review decisions, publication, withdrawal and archiving, with version ids.
- **Failure and retry:**
  - video processing status sync is retried by the Worker;
  - a student is never shown a version that is not the current approved and published one.
- **Must not own:** classes (Academic), entitlements (Subscription), payments.

### 2.4 Subscription & Payment (Zone 3, P1–P5; planned)

- **Responsibilities:** plans and durations, package benefits and their class/content entitlements, coupons and
  discounts, purchases, provider-neutral payments, the entitlement lifecycle, renewals, expiry, upgrades,
  cancellations, refunds, invoices and reconciliation
  ([subscription-payment.md](../modules/subscription-payment.md)).
- **Owned data:** schema `subscription`: plans, price versions, coupons, orders, payments and payment events, refunds,
  subscriptions and entitlements, invoices.
- **Permissions (proposed):** plan management, refund review and approval, financial reports (SuperAdmin-only or
  delegable; OB-19).
- **Depends on:** Identity (the Student), Academic (class ids), Marketing (attribution snapshot at purchase),
  Notification.
- **Events (proposed):** `PaymentVerified`, `SubscriptionActivated`, `SubscriptionExpired`, `RefundSettled`,
  `EntitlementRevoked`.
- **Audit:** every financial state change, price or plan change, refund decision and manual reconciliation.
- **Failure and retry:**
  - idempotent payment initiation and callback handling;
  - duplicate callbacks are ignored;
  - activation happens only after verified payment;
  - reconciliation jobs repair missed provider events.
- **Must not own:** class scope (Identity), commission (Commission & Payout), content.

### 2.5 Marketing & Referral (Zone 2 SZ-05 plus the referral part of Zone 7; planned, S3)

- **Responsibilities:** Marketing Members (Layer 1 and 2) and the hierarchy, referral links and codes, the ownership of
  Marketing coupons, **referral attribution** (immutable once locked) and its audit history, self-referral detection
  signals ([marketing-commission.md](../modules/marketing-commission.md) §1–§3).
- **Owned data:**
  - the `identity.marketing_profiles` hierarchy (the existing approved design, security-zone.md §6: database-enforced
    two levels);
  - referral codes and attribution records (proposed schema `marketing`).
- **Permissions:** creating, approving, suspending and reassigning members (administrative; OB-12, OB-33, OB-34).
- **Depends on:** Identity, Academic (Marketing class scope, S4).
- **Events (proposed):** `AttributionLocked`.
- **Audit:** hierarchy changes, attribution creation, lock and refused replacement attempts.
- **Must not own:** money, commission amounts, payouts.

### 2.6 Commission & Payout (Zone 7; planned, after Zone 3 is approved)

- **Responsibilities:** sale-based commission entries, their state machine (pending, approved, payable, paid, reversed,
  adjusted), an append-only commission ledger, recovery after refunds that follow a payout, payout batches, approval and
  reconciliation ([marketing-commission.md](../modules/marketing-commission.md) §4–§7).
- **Owned data:** schema `commission` (proposed): the ledger, commission entries, payouts, recovery items.
- **Permissions (proposed):** commission review, payout approval (SuperAdmin; segregation of duties, OB-30).
- **Depends on:** Subscription (`PaymentVerified`, `RefundSettled`, chargeback events), Marketing (the locked
  attribution and the hierarchy snapshot).
- **Audit:** every state change, payout and recovery. **No silent manual balance edits**: corrections are adjustment
  entries.
- **Failure and retry:** events are processed idempotently (unique per source event); concurrency control per
  marketer's ledger.
- **Must not own:** attribution decisions, payments.
- **Recommendation (OB-35):** keep it **separate** from Marketing & Referral. Financial data needs stricter access,
  immutability and a different lifecycle; Marketing data is identity-adjacent and needed earlier (S3). Both live in the
  same monolith and need no extra infrastructure.

### 2.7 Notification & Communication (Zone 5; partly planned)

- **Responsibilities:** templates in bn and en, email (outbox; the email provider is open, D6), SMS (provider open,
  OB-9), in-app notifications, renewal reminders, delivery status and retries, communication preferences.
- **Owned data:** schema `notification`: the outbox, message metadata (no token-bearing message content), delivery attempts, preferences. Only `notification.outbox_messages` is defined so far (G1 Email Outbox slice S1, migration `20261201013733_Notification_Initial`, committed as `8b56c76` and not applied to the local Development database); the rest is planned.
- **Depends on:** nobody's internals. Other modules publish requests; Notification never decides business rules. It reaches Identity only through Identity-owned Application interfaces (`IAccountRowLock`, `IAccountTokenFormat`; [backend-architecture.md](backend-architecture.md) §8.1.8).
- **Failure and retry:** the outbox with retries and a dead-letter state; security messages (verification, reset) are
  prioritized.
- **Must not own:** the decision **whether** to notify, which belongs to the business module.
- **G1 Email Outbox milestone design (owner-approved directions, 2026-11-30; slice S1 (outbox persistence and payload protection) implemented 2026-12-01, committed as `8b56c76` and pushed to `origin/main`; its migration is not applied to the local Development database; later slices not authorized):**
  encrypted token-only payloads, kept for a dead letter only while re-drive is possible; dispatch-time token
  validity and recipient lookup (no PII snapshot); at-least-once delivery with duplicates as a known residual risk;
  a Worker recurring job on Hangfire, with the outbox as the retry authority; no production dashboard; SuperAdmin-only
  re-drive; least-privilege Worker identity; security messages keep their priority without bypassing any control.
  Metadata retention (roadmap G4, LG-1) and the Worker audit actor (OB-60) are open. Details, open decisions and
  production dependencies: [backend-architecture.md](backend-architecture.md) §8.1.

### 2.8 Platform Operations & Governance (Zones 4, 6, 8, 9 and operations)

- **Responsibilities:**
  - settings, feature flags and maintenance mode (Zone 4);
  - public pages including the Terms and Privacy documents (Zone 6);
  - analytics read models and role-scoped dashboards (Zone 8);
  - support tickets and complaints (Zone 9);
  - fraud and operational monitoring;
  - backup and disaster recovery;
  - data governance (retention, deletion, access reviews).

  Details: [operations-governance.md](operations-governance.md).
- **Owned data:** settings and feature flags (`platform`, existing), support tickets (proposed `support`), analytics
  read models (no source-of-truth data).
- **Must not own:** the source-of-truth data of other modules. Analytics reads through read models and aggregations
  only.

## 3. How content access is decided (Proposed; combines approved rules)

A student may open a content item only if **all** applicable checks pass. Each check is owned by one module and fails
closed.

1. **Identity:** a valid session; the account is Active, not deleted and email-verified. Anonymous users can reach
   Public items only.
2. **Content:** the item's **current approved and published version** exists; drafts, items under review, withdrawn
   items and archived items are never served to students.
3. **Access level of the item:**
   - **Public:** no further check;
   - **Free:** a verified Student, plus approved class access if OB-6 so decides;
   - **Premium:** **both**
     - `IClassAccessService` (Identity) for the item's class, which comes from the Academic tree and never from the
       client; **and**
     - `ISubscriptionEntitlementService` (Subscription) for an active, valid entitlement covering that class and
       package.
4. **Video playback:** a short-lived signed playback token is issued only after checks 1–3
   ([content-governance.md](../modules/content-governance.md) §5).

Permissions (staff) and scope (classes) stay independent, as do scope and entitlement. **Language never takes part.**

## 4. Security and business invariants (Approved as requirements; enforcement and tests proposed)

| # | Invariant | Enforcement (proposed) | Test design (proposed) |
|---|---|---|---|
| I-1 | Public registration creates only a Student account | The registration endpoint fixes the role; no role field in the contract; the database default and an application check | Request bodies with `role`, other types or extra fields still create a Student; a contract test proves there is no role property |
| I-2 | No public endpoint assigns privileged roles | Role changes only by bootstrap or approved admin paths; an endpoint inventory test of anonymous routes | An authorization matrix over all anonymous endpoints; an escalation attempt per role |
| I-3 | Registration alone never grants paid access | A Premium check needs an entitlement; registration creates none | A new verified Student gets the subscription-required answer on Premium items and access on Public and Free items |
| I-4 | A payment callback alone grants nothing until the payment is verified | Activation only on `PaymentVerified` after provider verification (signature, amount, currency, order); callbacks are recorded, not trusted | Forged, unsigned, replayed or amount-mismatched callbacks activate nothing |
| I-5 | Only valid entitlements grant Premium access | `ISubscriptionEntitlementService` checks status, validity window and coverage at request time; no cache across requests | Expired, refunded, revoked, upgraded-away and future-dated entitlements are denied |
| I-6 | Class scope and entitlement are independent checks | Two services, two calls; neither implies the other | All four combinations (scope yes/no × entitlement yes/no); only yes/yes passes |
| I-7 | No user sees another user's progress, payment or account data | `/me` routes use the session's user id; other users' records outside scope answer 404 | IDOR attempts on progress, payment, invoice and profile ids |
| I-8 | Marketing cannot arbitrarily change attribution or hierarchy | Attribution locked and immutable (no update path); hierarchy changes only by administrative permission; the database two-level constraint | Attempts by Students, Layer 1 and Layer 2 to replace attribution or move members are refused and audited |
| I-9 | Commission is sale-based, never recruitment-based | Commission entries are created only from `PaymentVerified` of an eligible sale; no other source event exists | Registration, member creation, link or coupon creation create no ledger entry |
| I-10 | Refunds and chargebacks reverse or recover commission | `RefundSettled` and chargeback events create reversal or recovery entries (§5 of marketing-commission.md) | A refund before approval, after approval, after payout, and a partial refund each produce the correct ledger state |
| I-11 | An author cannot approve their own content | The domain rule plus a database check (reviewer ≠ author of the submitted version). **C0 (`52532ae`, 2026-11-29):** `CHECK actor_id <> author_id` on `content.version_decisions`, with the author copied through a composite foreign key | Self-approval is refused even for holders of every permission, including SuperAdmin (OB-36); covered by C0's schema and API tests |
| I-12 | Only approved and published content is student-visible | Student queries read only the current published version. **C0:** the single published-content reader follows the item's published pointer (a deferred composite key) and re-checks the anchor chain; no Student endpoint uses it yet | Draft, under-review, revision-requested, withdrawn and archived items are invisible; a new draft does not replace the live version |
| I-13 | Every sensitive administrative action is auditable | Audit in the same transaction; append-only (implemented for Security and L1) | Per module: each sensitive action writes exactly one audit event; audit failure rolls back the change |
| I-14 | Anonymous, missing-user, invalid-session and Worker contexts fail closed | Scope and entitlement services return none without a verified user; the Worker runs only as a system actor with explicit, narrow purposes | Composition tests (S4) and Worker-context tests per service |
| I-15 | Expired, suspended, revoked or invalid access is denied | Status and validity are checked per request; leaving Active revokes sessions (implemented) | Each status and each expired or revoked state is denied on the next request |
| I-16 | Retries, duplicate callbacks and concurrency never duplicate payments, subscriptions, commissions or payouts | Idempotency keys and unique constraints per provider event, order, source event and payout item; row locks on balances | Concurrent and duplicate delivery tests create exactly one record each |

**Conflicts with earlier decisions:**
- D11 and S1-E (invitation-only) conflict with I-1, I-2 and open registration. They are marked superseded in place
  (security-zone.md §2, §2a; S1_SECURITY_DECISIONS.md).
- S4-D3, S4-D13 and S4 constraints 2 and 6 are marked superseded in place (security-zone.md §2e).
- **No other existing security decision conflicts.** The fail-closed rules (S4-D16, constraint 8) already match I-14.

## 5. Threats and mitigations (summary)

| Threat | Mitigation |
|---|---|
| Bot and mass registration | Rate limits per IP and identifier; risk-based CAPTCHA; email verification before access (I-1, BV-1) |
| Duplicate or fake accounts for coupon or referral abuse | Unique verified identifiers, device and payment signals, self-referral detection, manual review queue (marketing-commission.md §3) |
| Privilege escalation through public endpoints | I-1, I-2; contract tests; no role input |
| Forged or replayed payment callbacks | Signature verification, server-side verification with the provider, idempotency (I-4, I-16) |
| IDOR on progress, payments or invoices | Session-derived ids; 404 outside scope (I-7) |
| Content leakage (drafts, premium) | Published-only queries (I-12); two-check access (I-6); signed short-lived video tokens |
| Account sharing and video redistribution | Session and device policy, watermarking where supported, anomaly detection. **Not fully preventable** (operations-governance.md §1; content-governance.md §5) |
| Commission fraud (self-referral, refund cycling) | Hold period, fraud checks before approval, reversal and recovery (I-9, I-10) |
| Insider manipulation of balances | Append-only ledger, adjustments only, segregation of duties for payouts, audit (I-13) |
| Data loss and ransomware | Encrypted, isolated backups with restore drills (operations-governance.md §3) |
| Minors' data exposure | Minimization, role-scoped access, privacy-aware analytics, gate LG-1 |

## 6. Decision index (all Business Vision open decisions)

- **OB-1 to OB-17:** [student-access-and-registration.md](student-access-and-registration.md) §8 (OB-17: the verification channel).
- **OB-18 to OB-27:** [subscription-payment.md](../modules/subscription-payment.md) §9.
- **OB-28 to OB-35:** [marketing-commission.md](../modules/marketing-commission.md) §8.
- **OB-36 to OB-44:** [content-governance.md](../modules/content-governance.md) §6. **OB-36 to OB-40 decided
  2026-11-28** (the C0 governance decisions) and **implemented in C0** (committed as `52532ae`, 2026-11-29; §7 there);
  OB-41 to OB-44 are open.
- **OB-45 to OB-55:** [operations-governance.md](operations-governance.md) §9.
- **OB-56:** the reconciled milestone order, [module-roadmap.md](../modules/module-roadmap.md) §7. **Approved 2026-11-25 (Option B); it also resolves OB-15 (registration's placement).**
- **OB-57 to OB-60** (from the implementation impact audit, 2026-11-19):
  - **OB-57 (open):** how an unverified, self-registered Student is told to verify, without account enumeration (recommended: keep the generic sign-in answer and add a resend-verification endpoint that always answers the same way). Decided with the registration milestone.
  - **OB-58 (open):** a distributed rate limiter before public launch (today: per instance, D14).
  - **OB-59 (approved and implemented 2026-11-19):** a per-role permission delegation policy. Academic structure permissions (and future content author, review and publish permissions) go to AcademicAdmin only; Marketing receives only its explicitly defined marketing permissions (`marketing.manage`); `users.read` and `users.manage-status` go to AcademicAdmin only; SuperAdmin's authority is unchanged. Enforced by the database (`identity.permission_role_eligibility` plus a composite foreign key), the API (`422 identity.role.permission_not_delegable_to_role`), the startup check and the Roles page. Existing forbidden grants make the migration fail and stop. Details: [security-zone.md](../modules/security-zone.md) §7.
  - **OB-60 (open):** how background jobs appear as the actor in audit events (system actor type and job id).
- **OB-61 (decided by the owner 2026-12-05; part 1 implemented, not committed):** S3-compatible object storage with
  Cloudflare R2 as the target, behind one storage interface with a private local-disk backend for development and
  tests; downloads only through the API (authorized per request, streamed); PDF, PNG, JPEG and WebP up to 25 MB, type
  detected from the file's bytes. [content-governance.md](../modules/content-governance.md) §6.

Each module document lists its own decisions with options and a recommendation.
