# Marketing & Referral and Commission & Payout (S3 / SZ-05 and Zone 7; Business Vision Expansion, 2026-11-19)

**Status: planned, not implemented. Design proposed, awaiting approval.**
- **Business rules:** [MASTER_INSTRUCTION.md](../MASTER_INSTRUCTION.md) Part 22.5 and 22.8.
- **Boundaries:** [business-modules.md](../architecture/business-modules.md) §2.5–§2.6. The recommendation is **two
  modules** (OB-35).
- **Invariants:** I-8–I-10 and I-16.
- **Timing:** Zone 7 starts only after Zone 3 is completed and approved (Master Instruction Part 7, Zone 7).

**Not defined here:** commission percentages, revenue-sharing ratios, hold periods, payout schedules or minimums. They
are open decisions (§8).

## 1. Marketing Members and the two-level hierarchy

- **Model (approved earlier, unchanged):** role `Marketing` plus `MarketingProfile.Layer` (1 or 2) and the parent
  reference. The database enforces two levels (a Layer 2 parent must be Layer 1; Layer 1 has no parent;
  security-zone.md §6).
- **Who does what (proposed; OB-12, OB-33):**

| Action | Who |
|---|---|
| Create or invite a Layer 1 member | SuperAdmin (existing plan) |
| Create or invite a Layer 2 member | SuperAdmin, or Layer 1 only with an explicit administrative permission, an approval step and/or a limit (OB-12) |
| Approve a new member before activation | SuperAdmin or a delegated administrative permission (OB-33) |
| Suspend or reactivate a member | SuperAdmin or a delegated administrative permission (OB-33); uses the existing account statuses |
| Assign classes to a member | SuperAdmin (S4-D2; Layer 1 does not assign Layer 2 classes in S4, S4-D5) |
| Reassign a Layer 2 to another Layer 1 | SuperAdmin only, audited, and under a policy deciding past versus future commission (OB-34) |

- **Protections:**
  - **Circular relationships are impossible:** only two levels exist, the database constraint requires a Layer 2's
    parent to be Layer 1, and Layer 1 has no parent.
  - A member cannot be its own parent.
  - Reassignment is administrative only and audited.
  - No member changes the hierarchy, and no one has unlimited subordinate creation.
- **No recruitment rewards:** creating or recruiting members never creates commission (I-9). There are no pyramid-style
  rewards, and no commission flows from a subordinate's recruitment.

## 2. Referral links, codes and coupons

- **Links and codes:** each member has referral codes or links assigned and managed administratively. Generating a
  link or coupon never creates commission.
- **Coupons:** owned by Subscription & Payment (P2), optionally with a Marketing owner. The coupon owner is snapshotted
  on the order.

## 3. Attribution (one authoritative attribution; immutable once locked)

- **Record:** proposed `marketing.referral_attributions`, one locked row per Student under the policy (OB-11). It holds
  the source (a referral link at registration, or a coupon or referral at the first eligible purchase), the member, the
  lock time and the policy version.
- **Immutable:** there is no update path. Later codes are recorded as **attempts** in the attribution history and never
  replace the lock (I-8).
- **Rules the policy must decide (OB-11, from student-access-and-registration.md §7):**
  - organic registrations;
  - coupon versus referral precedence;
  - existing accounts;
  - conflicting codes.
- **Self-referral detection:** for example, a member referring their own or a related account, matched on verified
  identifiers, payment instruments, devices or IP patterns. Detected cases are **flagged for review**, not
  auto-punished. The signals are OB-32.
- **Audit history:** every attribution creation, lock, refused replacement and administrative correction (a correction
  is a new audited record, never an edit).

## 4. Commission (sale-based only)

- **Created only from** a `PaymentVerified` event of an **eligible** subscription sale (I-9), using the locked
  attribution and the hierarchy snapshot at the time of the sale.
- **Never created from:** registration, account creation, recruitment, link or coupon creation.
- **Eligibility** (which plans, whether the first purchase only or renewals too, Layer 1 vs Layer 2 share) is OB-28.
- **State machine:**

| State | Meaning |
|---|---|
| Pending | Created from a verified sale; not yet payable |
| Approved | After the hold period (refund and chargeback window, OB-29) and fraud checks pass |
| Payable | Included in a payout batch that is ready for payment |
| Paid | The payout was executed and reconciled |
| Reversed | Cancelled before payment (for example, a refund during Pending or Approved) |
| Adjusted | Corrected through an explicit adjustment entry (partial refund, administrative correction) |

- **Ledger:** append-only (proposed `commission.ledger_entries`). A balance is the sum of entries. **No silent manual
  balance edits**: every correction is an adjustment entry with a reason and an approver, and is audited.
- **Idempotency:** one commission entry per eligible sale and member, unique on the source event (I-16).

## 5. Refunds, chargebacks and recovery

| Situation | Handling |
|---|---|
| Refund **before** payout, commission Pending or Approved | The commission entry is reversed in full, or recalculated as an adjustment for a partial refund |
| Refund **after** payout (commission Paid) | A **recovery entry** (negative ledger amount) is created. It is offset against the member's future payable balance; if no balance remains within the recovery policy, a documented receivable/recovery process applies (OB-31) |
| Chargeback | As a refund, from the provider's chargeback event |
| Revocation for fraud | Commission reversed or recovered; a review case is opened |

Every recovery is audited and visible to the member in their statement. Recovery never silently reduces other members'
balances.

## 6. Payouts

- **Eligibility:** Approved entries not yet paid, the member is active and not under fraud review, and any minimum
  threshold is met (OB-30).
- **Process:**
  1. A payout batch is prepared (Worker).
  2. It is reviewed and approved by an authorized approver, separate from the preparer (segregation of duties).
  3. It is executed through the chosen payout method (OB-30).
  4. It is reconciled.
  5. Its entries become Paid.
- **Integrity:**
  - idempotent per payout item;
  - row locks on a member's ledger during batch preparation;
  - reconciliation differences are reported, not edited;
  - every step is audited.

## 7. Tests (proposed acceptance)

- **No unearned commission:** registration, recruitment and link or coupon creation create no commission (I-9).
- **Correct ledger states:** one entry per sale under duplicate or concurrent events (I-16); refunds before approval,
  after approval, after payout, and partial refunds (I-10); chargebacks.
- **Protected attribution and hierarchy:** a locked attribution cannot be replaced by a Student, a member or a
  mistaken flow (I-8); hierarchy changes only through administrative paths, with no third level and no self-parent.
- **Fraud and controls:** self-referral flagging; payout segregation of duties; no direct balance edit path exists.

## 8. Open decisions (owner approval required)

| # | Decision |
|---|---|
| OB-28 | Commission eligibility and **rates**: which sales, first purchase and/or renewals, Layer 1 and Layer 2 shares |
| OB-29 | The hold period before approval (tied to the refund and chargeback windows, OB-21) |
| OB-30 | Payout schedule, minimum threshold, payout methods, approvers |
| OB-31 | The recovery policy after payout: offset rules, the receivable process, limits, write-off authority |
| OB-32 | Self-referral and fraud signals, and the review process |
| OB-33 | Who approves and suspends Marketing Members (SuperAdmin only or a delegated permission) |
| OB-34 | The reassignment policy (allowed at all? the effect on past and future commission) |
| OB-35 | The module boundary: Marketing & Referral and Commission & Payout as separate modules (recommended) or one zone |
