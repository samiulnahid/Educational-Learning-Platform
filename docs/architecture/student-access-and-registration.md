# Student Registration, Class Access and Entitlements (Business Vision Expansion, 2026-11-19)

**Status: business decisions approved by the owner on 2026-11-19.** Implemented so far (2026-11-19): the persistence of the three-concept model in S4.1 (the declared class, approved Student class access, the primary class; security-zone.md §2e and §6; committed (`eb4a5ac`) and pushed on `feature/s4-student-class-access`) the class-scope service in S4.2 (a Student gets exactly its approved classes while active, not deleted and email-verified; committed `0396248`) and, in S4.3 (committed `44d715d`), the SuperAdmin's approval and revocation of Student class access (`PUT /api/v1/users/{id}/class-access`) and the `/me` field `studentClassAccess` (declared class, effective approved classes, primary class; owner decision D-C); in S4.4 (committed `7542beb`) the SuperAdmin page `/admin/class-access`, which shows a Student's approved, effective, declared and primary class. The Student's own "My class" view is deferred (D-3). Not implemented: registration, verification, change requests and entitlements. This document
reconciles the expanded business vision with the existing architecture. The authoritative product rules are in
[MASTER_INSTRUCTION.md](../MASTER_INSTRUCTION.md) Part 22. The security design lives in
[security-zone.md](../modules/security-zone.md): §2e for S4 as revised, §3.3 and §5.5a for registration. Open business
choices are in §8 below and need the owner's approval. Nothing here is a legal-compliance claim.

**Superseded by this document** (kept as history and marked in place):
- **D11** "invitations only; no Student self-registration" and **S1-E** (`/register` as an invitation-only page), in
  security-zone.md §2/§2a and `docs/handover/S1_SECURITY_DECISIONS.md`;
- the "Public: none" row of security-zone.md §3.3, the first bullet of §5.5 and the matching lines of
  system-overview.md §4;
- **S4.0's S4-D3, S4-D13 and constraints 2 and 6**, and the planned single `student_profiles.class_id` as the
  Student's access source;
- **D18** in part: phone/SMS is no longer out of scope; it is supported where practical, subject to a provider and the
  risk policy.

The Modular Monolith architecture is unchanged: registration belongs to Security (Zone 2), entitlements to Subscription
(Zone 3), the free/premium designation of content to the Learning modules (Zone 1), and attribution to Marketing (S3,
Zone 7 later).

## 1. Business decisions (BV-1 to BV-6, approved 2026-11-19)

| # | Topic | Decision (summary; full text in MASTER_INSTRUCTION Part 22) |
|---|---|---|
| BV-1 | Open registration and verification | Public Student self-registration is allowed. Email verification is mandatory before normal authenticated access. Mobile verification is supported where practical and required by the approved risk policy. Rate limits on registration, login, OTP and verification. Risk-based CAPTCHA or equivalent, not a default obstacle. Duplicate and suspicious accounts are prevented. Public registration creates **only** Student accounts, never privileged roles or Marketing accounts. Invitations and Admin-created accounts remain supported. |
| BV-2 | Minors and guardians | Data minimization; age-appropriate registration and privacy notices; guardian information and consent workflows for minors where required; Bangladesh-specific requirements identified for qualified legal review (§6). No compliance claim without professional review. Registration is not blocked entirely by the pending guardian-consent policy; the policy and its implementation gate are marked explicitly. |
| BV-3 | Class selection and changes | A Student may select an intended class at registration. A **declared** class is not an entitlement. Three concepts stay distinct: declared class, verified/approved class access, purchased subscription entitlement. Students may **request** a class change; an authorized Admin reviews and approves it. Marketing never changes a Student's verified class or entitlement. Learning progress and results are preserved across class changes. Old and new class subscriptions during a change are handled explicitly; paid entitlements are never silently transferred or deleted. |
| BV-4 | Multiple classes and subscription access | A Student may hold valid subscriptions for several classes. Each subscription has explicit class/package entitlements. A single `student_profiles.class_id` is not the source of truth for access. **Premium content needs BOTH** authorized class access **and** an active, valid entitlement covering that class/content: two independent checks. Expired, refunded, revoked or invalid entitlements grant nothing. Unsubscribed or expired Students may use explicitly designated public/free content. Accounts, purchase history, results and progress are retained according to the approved retention policy. |
| BV-5 | Marketing, referral and coupons | Marketing Members promote the platform through assigned referral links and coupons. Registration alone generates **no** commission, and neither does recruiting Marketing Members. Commission is based only on verified eligible subscription sales (Zone 7, later). Attribution is recorded at registration or at the first eligible purchase under a documented, **immutable** policy; a locked attribution cannot be replaced by the Student. The two-level hierarchy stays under administrative control; Marketing Members cannot create unlimited subordinates or change the hierarchy. |
| BV-7 | Complete prompt (2026-11-19) | The complete prompt adds: public registration never creates Marketing accounts; a verified purchase activates only the permitted class and package entitlements; safe error messages; and the full Subscription, Commission, Content Governance, Operations, Module, Invariant and Roadmap requirements (Master Instruction §22.7–§22.14; design documents listed there). |
| BV-6 | Documentation | MASTER_INSTRUCTION.md is updated (Part 22), and the related documents are reconciled, with superseded decisions marked rather than deleted. |

## 2. The three Student class concepts (BV-3, BV-4)

| Concept | Meaning | Grants access? | Who sets it | Proposed storage |
|---|---|---|---|---|
| **Declared class** | What the Student says at registration (intended class) | **No** | The Student, at registration; later only through a change request | `identity.student_profiles.declared_class_id` (nullable FK → `academic.classes`) |
| **Approved class access** | Classes the platform has verified/approved for the Student | Necessary, not sufficient, for premium content | An authorized Admin, through approval (decision OB-3) | `identity.student_class_access` (Student, class, status, approver, approved/revoked times; several classes possible) |
| **Subscription entitlement** | What the Student purchased: class/package, validity period, status | Necessary, not sufficient, for premium content | The Subscription module (P3–P5) after verified payment, refund or revocation | `subscription.subscription_entitlements` (per subscription: class/package, valid from/until, status) |

- **Optional primary/current class:** a simple "current class" for the Student panel may be derived (for example, the
  most recently approved class) or stored. Decision OB-4.
- **History:** approvals, revocations and changes are kept as status transitions plus audit events, never as deleted
  rows. Learning progress and results reference the Student and the content (whose class comes from L1), never the
  Student's current class, so a class change cannot lose them.

## 3. Access rules

- **Staff and Marketing (unchanged from S4.0):** `IClassAccessService` gives SuperAdmin every class without rows, and
  AcademicAdmin and Marketing exactly their `identity.user_class_access` classes. Permissions are checked separately.
- **Students:** `IClassAccessService` gives a Student exactly its **approved** class access (status approved; account
  active, not deleted, email verified). The declared class grants nothing. A Student without approved access has no
  class scope.
- **Premium content (L2–L9, enforced from P3):** both `IClassAccessService.CanAccessClassAsync(class)` **and** a new,
  independent entitlement check (proposed `ISubscriptionEntitlementService` in the Subscription module) for that
  class/content must succeed. Expired, refunded, revoked or invalid entitlements fail the second check.
- **Free and public content:** content explicitly designated as free or public is reachable without an entitlement.
  - **Proposed designation:** a content access level on each learning content item (L2–L9), set only by authorized
    content staff and defaulting to premium. Two levels are proposed: *Public* (visible without an account, for example
    demo lessons) and *Free* (any signed-in, verified Student).
  - Whether free content also requires approved class access is decision OB-6.
  - **Free preview lessons (owner requirement, approved 2026-11-25):** authorized academic administrators designate individual, limited, early lessons as free previews from the backend, so a Student without a subscription can evaluate a course. Only published lessons whose required ancestors are published can be previewed; the backend enforces it (never only the interface); a designation never grants other lessons or the course; every other lesson keeps the entitlement check. Previews are an exception to the entitlement check only: approved class access, an active account and a verified email stay mandatory. The Student interface shows preview lessons apart from subscription-locked ones, with a subscription call to action. Which assets of a lesson a preview covers is not decided (the safe default: only explicitly designated assets).
  - L1's academic structure (classes, subjects, chapters, topics, subtopics) is managed in the admin area only, and
    student browsing of it comes after S4 (L1 decision B4).
  - **Student academic browsing (owner scope, approved 2026-11-25):** an eligible Student (Active, email verified, approved class access) may browse the published structure of their approved classes without a subscription: structure, names and metadata only, never lesson content, videos, notes, PDFs or questions. The pages and APIs are for the Student role only (staff keep their administrative interfaces; the Student policy is not broadened). A Student without approved class access sees a helpful empty state (contact an Academic Admin) and no academic data of unapproved classes.
- **Failure answers:** out-of-scope resources keep the existing 404 behaviour (S4-D6). For content that is in class
  scope but not entitled, the answer is decision OB-7 (for example, a "subscription required" response that shows
  which plans apply).
- **Language never affects any of these checks.**

## 4. Registration and verification flow (BV-1; design only)

1. **Registration:** name, email, password, preferred language, optionally a declared class, and the age or guardian
   data the legal review requires (§6). It creates an account with role **Student** only (the role is fixed by the
   endpoint, never accepted from the client) and a `student_profiles` row. The email is unverified, and there is no
   normal access yet.
2. **Email verification:** a hashed, single-use, expiring `EmailVerification` account token (the purpose already exists
   since S1.4c). Until it is verified the account cannot use authenticated features; at most it can resend the
   verification.
3. **Mobile verification:** where the risk policy requires it, an OTP to a verified phone number. It needs an SMS
   provider (D18 previously out of scope; decision OB-9).
4. **Abuse controls:**
   - rate limits per IP and per identifier for registration, login, OTP sends and verification attempts (the existing
     fixed-window limiter);
   - risk-based CAPTCHA or an equivalent only on risk signals;
   - unique normalized email, and a unique verified phone if phone is collected;
   - duplicate and suspicious-account review.

   The thresholds and the CAPTCHA provider are decision OB-10.
5. **Production gate:** open registration depends on email delivery, and production email remains unavailable until a
   provider is selected (D6).

**Invitations and Admin-created accounts remain** for staff and Marketing (security-zone.md §3.3) and, where approved,
for Students (decision OB-13).

## 5. Class changes and subscriptions (BV-3)

- **Requesting:** a Student requests a class change. Proposed: `identity.student_class_change_requests` with the
  requested class, a reason, a status (Pending, Approved, Rejected, Cancelled), the reviewer and timestamps.
- **Review:** an authorized Admin approves or rejects. Who that is (SuperAdmin only, or also AcademicAdmin through a
  permission) is decision OB-2.
- **Approval:** approving grants approved access to the new class. Whether access to the old class is revoked or kept
  is decision OB-5.
- **Entitlements during a change:** entitlements stay bound to the class they were purchased for. They are **never
  silently transferred or deleted**. Any transfer, upgrade, credit or refund is an explicit, audited operation of the
  Subscription module, under a policy still to be decided (OB-8). No refund periods or amounts are defined here.
- **Marketing** never changes a Student's approved class or entitlements.
- **Every request, decision and access change** is audited.

## 6. Minors and guardians: legal review gate (BV-2)

- **Data minimization:** collect only what education and account operation need. Phone, date of birth and guardian data
  are collected only if the legal review or the risk policy requires them.
- **Notices:** age-appropriate registration and privacy notices in Bangla and English.
- **Guardian workflow (proposed shape, pending the legal review):**
  - guardian contact information for Students below an age threshold to be confirmed;
  - a consent step (for example, a confirmation link sent to the guardian);
  - restrictions that apply until consent, such as no purchase.
- **Implementation gate LG-1:** the guardian-consent policy (threshold, form of consent, what is restricted until it is
  given, data retention) must be confirmed by qualified Bangladeshi legal counsel **before** the guardian workflow is
  finalized and before open registration is enabled in production. Registration design and implementation may proceed
  meanwhile, with the guardian step behind this gate.
- **Topics for qualified legal review.** This list identifies candidate instruments only. Their applicability, current
  status and requirements must be confirmed by counsel, because the legislation may have changed. **No compliance is
  claimed.**
  - the Children Act 2013 (definition of a child; protections for minors);
  - personal-data-protection legislation (the current status of Bangladesh's data-protection law, whether enacted or
    in draft, and its consent, minors, cross-border transfer and retention rules);
  - cyber-security legislation (the Digital Security Act 2018 was replaced by the Cyber Security Act 2023; later
    amendments or ordinances must be checked);
  - the Information and Communication Technology Act 2006;
  - consumer-protection rules for subscriptions and refunds (Consumer Rights Protection Act 2009);
  - payment and e-commerce rules (Bangladesh Bank regulations for payment services, and any applicable digital-commerce
    guidelines);
  - telecom rules for SMS/OTP messaging (Bangladesh Telecommunication Act 2001 and BTRC directives);
  - age and consent rules for marketing communications to minors;
  - data retention and deletion obligations.

## 7. Marketing attribution (BV-5; for S3 and the later Zone 7)

- **Principles:**
  - attribution is recorded once, under a documented policy, and is then **immutable** (locked);
  - a Student cannot replace a locked attribution;
  - registration and recruitment never create commission;
  - commission comes only from verified eligible subscription sales (Zone 7, after Zone 3).
- **Cases the policy must define (decision OB-11):**
  - direct, organic registrations (no attribution until an eligible event, or "organic" permanently?);
  - a referral link at registration (lock at registration, or only at the first eligible purchase?);
  - a coupon of a Marketing Member used at a purchase (does it set the attribution if none is locked, and does it ever
    override?);
  - existing accounts that arrive through a new referral link (no change once locked);
  - conflicting codes (for example, a referral link of member A and a coupon of member B in one flow);
  - attempts to change a locked attribution (refused and audited).
- **Data:** the existing roadmap §4 items still apply (the referring marketer, the coupon owner, the hierarchy snapshot
  at the transaction), plus the attribution's source, the time it was locked, and the policy version.
- **Hierarchy (BV-5):** Layer 2 members are created only within administrative control. Whether Layer 1 may invite
  Layer 2 subject to a permission, an approval and/or a limit, or only Admins create Layer 2, is decision OB-12. No
  limit values are defined here.

## 8. Open business choices (need the owner's approval)

| # | Choice | Options | Recommendation |
|---|---|---|---|
| OB-1 | Where Student approved class access is stored | (a) a separate `identity.student_class_access` with approval metadata; (b) extend `identity.user_class_access` to Students (changes S4-D7's role constraint) | (a): keeps S4-D7 intact and carries the approval data. **Approved 2026-11-19: (a).** |
| OB-2 | Who approves class access and class changes | (a) SuperAdmin only; (b) SuperAdmin plus AcademicAdmin through a new delegable permission | (a) in S4; (b) later if needed. **Approved 2026-11-19: (a) during S4.** |
| OB-3 | How a Student first gets approved access | (a) only through Admin approval of the declared class; (b) automatic approval of the declared class after email verification; (c) granted with the first verified purchase | Needs a business decision; (a) is the safest, (b) the smoothest |
| OB-4 | A primary/current class | (a) derived from the approved classes; (b) stored explicitly; (c) none | (b), simple and explicit, set at approval. **Approved 2026-11-19:** a nullable stored primary/current class, which must always reference one of the Student's currently approved classes and never grants access by itself. |
| OB-5 | The old class after an approved change | (a) revoked; (b) kept; (c) the Admin decides per request | (c), with an audit trail |
| OB-6 | Whether free content needs approved class access | (a) yes; (b) no, any verified Student | Business decision. **Partly decided 2026-11-25 (owner):** free preview lessons and Student browsing of the published structure require approved class access (option (a) for these two). Still open for any other designated free or public content. |
| OB-7 | The answer for in-scope content without an entitlement | (a) 403 with a stable "subscription required" code; (b) a 200 preview with locked items | Decided with L2/P3. **Related owner requirement (2026-11-25):** Student listings show subscription-locked lessons as locked, apart from free previews, with a subscription call to action. The answer when a locked lesson's content is requested stays open. |
| OB-8 | Entitlements during a class change | transfer, credit, refund or keep (explicit and audited in every case) | Business and legal decision (Zone 3); nothing automatic |
| OB-9 | Mobile verification | (a) optional; (b) required by risk signals; (c) always required; plus the SMS provider choice | (b), once a provider exists |
| OB-10 | Abuse thresholds and the CAPTCHA provider | The values and the provider | Decided with the registration milestone; no values assumed |
| OB-11 | The attribution policy (§7 cases) | lock at registration vs at the first eligible purchase; coupon precedence; conflicts | Business decision before S3 |
| OB-12 | Layer 2 creation | (a) only Admins; (b) Layer 1 with a permission, approval and/or limit | Business decision before S3 |
| OB-13 | Student accounts by invitation | Whether Marketing or Admins may still invite Students (BV-1 keeps invitations "supported") | Clarify the inviters |
| OB-14 | The retention policy for inactive Students' data | durations and deletion or anonymization rules | Business and legal decision (with LG-1 and the pending audit retention, D15) |
| OB-15 | The registration milestone's placement | (a) a new SZ-09 milestone after S4 and S3, before P1; (b) inside S4; (c) after P | (a): referral links exist from S3, and subscriptions need registered Students. **Resolved 2026-11-25 by the owner's approval of OB-56 (Option B):** registration is milestone R of the approved plan (module-roadmap.md §7), after S4, in parallel with content (C) and before Subscription (D) and S3 (E). The recommendation (a) is superseded; (b) and (c) were not chosen. |
| OB-17 | The verification channel (a conflict between two approved statements: the business decisions say email verification is **mandatory**; the complete prompt says "verify the email address or mobile number according to the approved verification design") | (a) email mandatory, mobile additional by risk policy; (b) email or mobile, either one sufficient | (a), the more specific later decision; owner to confirm |
| OB-16 | S4's Student scope after the revision | (a) S4 builds approved class access and Admin grant/revoke; declared class and change requests come with SZ-09; (b) S4 also builds declared class and change requests | (a): keeps S4 focused; testable with test data. **Approved 2026-11-19: (a)** (Admin grant and revoke only; registration-based assignment and change requests later). S4 still adds the `declared_class_id` column (S4-D18), implemented in S4.1. |

**Not defined here, on purpose:** subscription prices, commission percentages, refund periods, payout schedules,
device limits, abuse threshold values, and any legal-compliance statement.
