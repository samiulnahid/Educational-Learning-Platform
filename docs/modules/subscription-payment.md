# Subscription & Payment (Zone 3: P1–P5; Business Vision Expansion, 2026-11-19)

**Status: planned, not implemented. Design proposed, awaiting approval.** The business rules are in
[MASTER_INSTRUCTION.md](../MASTER_INSTRUCTION.md) Part 22.7; the module boundary is in
[business-modules.md](../architecture/business-modules.md) §2.4; the invariants I-3–I-6, I-10 and I-16 are in §4 there.
The milestones are P1–P5 ([module-roadmap.md](module-roadmap.md) §7).

**Not defined here:** prices, plan durations, payment providers, refund periods, tax rules. They are open decisions
(§9).

## 1. Concepts (three separate states)

| State | Meaning | Grants content access? |
|---|---|---|
| **Payment succeeded** | The provider reports success and the platform has **verified** it (signature, amount, currency, order, server-side status query) | No, on its own |
| **Subscription active** | A subscription record created from a verified payment, with its validity period | No, on its own |
| **Entitlement active** | The subscription's explicit class/package entitlements, each with status and validity | **Only together with** approved class access (I-6) and only for Premium items it covers |

- A verified purchase activates **only** the classes and packages the plan permits.
- Expired, refunded, revoked or invalid entitlements grant nothing (I-5).
- History, progress and results are kept when a subscription ends.

## 2. Data (proposed schema `subscription`)

| Table | Purpose |
|---|---|
| `plans`, `plan_versions` | A plan, a configurable duration (or an academic-year end date), its package benefits and the classes/packages it entitles; prices are versioned, never edited in place |
| `coupons`, `coupon_redemptions` | Coupon rules (value, validity, usage limits, plan/class scope, optional Marketing owner); redemptions are unique per order |
| `orders` | One purchase attempt: Student, plan version, coupon, price snapshot (gross, discount, net, currency), attribution snapshot (from Marketing), status |
| `payments`, `payment_events` | Provider-neutral payment records; every provider callback or event is stored once (unique provider event id) and processed idempotently |
| `subscriptions` | The activated subscription: order, plan version, period, status (active, expired, cancelled, refunded, revoked) |
| `subscription_entitlements` | Per subscription: class id (FK → `academic.classes`), package scope, valid from/until, status |
| `refund_requests`, `refunds` | Request, review, decision, settlement with the provider, link to the original payment |
| `invoices` | Invoice or receipt data as required (OB-25) |

All money is `{ amount, currency }` (API convention); amounts are snapshotted on the order and never recomputed later.

## 3. Payment provider boundary (provider-neutral)

- **Domain boundary:** an `IPaymentGateway` port in Application, with adapters in Infrastructure per provider.
- **No provider is selected** (the roadmap says "gateway still to be decided"; OB-20). Adding one is an adapter, not a
  domain change.
- **Flow:**
  1. Initiate with an idempotency key per order.
  2. Redirect or hand over to the provider.
  3. Receive the callback or webhook: **record it and verify it**, never trust it alone (I-4).
  4. Verify server-side.
  5. Emit `PaymentVerified` in the same transaction as the payment status.
  6. The subscription and its entitlements are activated from that event.
- **Duplicates:** duplicate callbacks and retries are no-ops (a unique provider event id and the order state machine;
  I-16).
- **Reconciliation:** a scheduled Worker job compares the provider's records with local payments and repairs missed
  events through the same idempotent path. Differences are reported, never silently edited.

## 4. Subscription lifecycle

| Operation | Rule (proposed) |
|---|---|
| Activation | Only from `PaymentVerified`; it creates the subscription and the entitlements the plan permits |
| Renewal | A new order and payment; extends or adds entitlements per the renewal policy (OB-24); never before verified payment |
| Expiry | A scheduled job sets the status; access stops at the validity end (checked per request, I-5); data is retained |
| Upgrade or downgrade | An explicit order with a proration or credit policy (OB-22); the old entitlements end or change only through that order, audited |
| Cancellation | By policy (OB-23): an immediate end or no renewal; never deletes history |
| Revocation | By an authorized admin for fraud or abuse, audited, with a reason; affects commission (marketing-commission.md §5) |
| Class change of the Student | Entitlements stay bound to their class; nothing is transferred or deleted automatically (BV-3, OB-8) |

## 5. Refund management

1. **Request:** by the Student, or opened by support or an admin on the Student's behalf.
2. **Review:** eligibility under the refund policy (OB-21), and fraud and abuse checks.
3. **Decision:** approve (full or partial) or reject, with a reason. The decision maker is separated from the requester.
4. **Settlement** with the provider: idempotent and reconciled.
5. **On settlement:**
   - `RefundSettled` revokes or shortens the affected entitlements;
   - Commission & Payout reverses or recovers commission (I-10).
6. **Audit and notification:** every step is audited, and the Student is notified (Notification).

**Chargebacks** reported by a provider follow the same path from step 5, with a `ChargebackReceived` event.

## 6. Renewal reminders

- **Schedule:** configurable reminders before expiry (the schedule is OB-26), sent by a Worker job.
- **Delivery:** through Notification. The channels are email, SMS (if a provider exists) and in-app, depending on the
  Student's communication preferences (operations-governance.md §6).
- **Retry and status:** the outbox retries failures, and each delivery has a recorded status. A failed reminder never
  changes the subscription.

## 7. Reports and audit

- **Admin reports:** sales, active subscriptions, renewals, expiries, refunds, coupon use, and reconciliation
  differences, under role-scoped permissions (OB-19).
- **Student pages:** "Subscription" and "Payment History" for the Student's own data only (I-7).
- **Audit:** plan and price changes, coupon changes, refund decisions, revocations, manual reconciliation actions.

## 8. Tests (proposed acceptance)

- **Payment integrity:**
  - payment state machine and idempotency tests (duplicate, out-of-order and forged callbacks);
  - amount and currency mismatch;
  - concurrency on one order.
- **Access:**
  - an entitlement window test (before, during, after; refunded; revoked);
  - the four-combination class × entitlement test (I-6).
- **Money flows:**
  - refund paths (full, partial, rejected, duplicate settlement);
  - reconciliation repair through the same idempotent path.
- **Security:** IDOR tests on orders, payments, invoices and subscriptions (I-7).
- **End to end:** an E2E purchase against a provider sandbox, once a provider is chosen. Without one, a provider stub
  that mirrors the port contract.

## 9. Open decisions (owner approval required)

| # | Decision |
|---|---|
| OB-18 | Plans: durations, package contents, class/package entitlements, **prices** |
| OB-19 | Who manages plans, coupons and refunds and who sees financial reports (SuperAdmin only, or new delegable permissions) |
| OB-20 | Payment provider(s) and supported methods |
| OB-21 | The refund policy: eligibility, time windows, partial refunds, who approves |
| OB-22 | Upgrades and downgrades: proration or credit rules |
| OB-23 | Cancellation semantics and whether auto-renewal exists (provider-dependent) |
| OB-24 | Renewal stacking and a grace period after expiry (if any) |
| OB-25 | Invoice, receipt and tax requirements (legal and accounting review) |
| OB-26 | The renewal reminder schedule and channels |
| OB-27 | Whether a Student may buy a plan for a class without approved class access (relates to OB-3): (a) only for approved classes; (b) allowed, with access pending approval; (c) the purchase requests approval |
