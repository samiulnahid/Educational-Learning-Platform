# Operations, Privacy and Governance (Business Vision Expansion, 2026-11-19)

**Status: planned, not implemented. Design proposed, awaiting approval.** The business rules are in
[MASTER_INSTRUCTION.md](../MASTER_INSTRUCTION.md) Part 22.10; the module boundary (Platform Operations & Governance,
Notification) is in [business-modules.md](business-modules.md) §2.7–§2.8.

**Not defined here:** device or session limits, RPO and RTO targets, retention durations, SLAs, providers, and any
legal-compliance claim. They are open decisions (§9).

## 1. Device and session management

- **Existing (implemented S1.6):** users list and end their own sessions (`/me/sessions`), and admins revoke a user's
  sessions (`POST /users/{id}/sessions/revoke`). A status change away from Active revokes all sessions.
- **Planned extension:**
  - **Records:** a device or browser record per session, shown as recent devices. It holds a coarse user agent, the
    first and last seen time, and an approximate location if collected under the privacy policy.
  - **Concurrency policy:** a configurable number of concurrent sessions or devices per role (the values are OB-45). The
    behavior when it's exceeded (refuse the new sign-in, or end the oldest session) is also OB-45.
  - **User control:** users see their devices and sessions and can end them (extending S1.6).
  - **Admin response:** admin revocation of devices and sessions; suspicious-activity handling (many devices, impossible
    travel, token reuse) feeding monitoring (§8) with a review and response process (OB-46).
- **Honest limits:** account sharing **cannot be fully prevented**. The controls limit concurrency and support
  detection and response.

## 2. Notification and communication (Zone 5)

- **Delivery:** an outbox-based delivery (approved principle, `backend-architecture.md` §8) for email first, SMS where a
  provider exists, and in-app.
- **Content:** templates in bn and en (Part 21).
- **Reliability:** delivery status, retries and a dead-letter state.
- **Consent:** communication preferences per user; security and transactional messages are separate from marketing
  messages (§6).
- **Providers are open:** email (D6) and SMS (OB-9).

## 3. Backup and disaster recovery

- **Scope:** the PostgreSQL databases (all schemas), and critical files (object storage for content and PDFs, Data
  Protection key material and the certificates' secure storage). Video masters live with Cloudflare Stream; whether
  separate originals are kept is OB-49.
- **Protection:**
  - backups are encrypted at rest and in transit;
  - access is restricted to a small operations group;
  - **backups are isolated from ordinary application credentials:** the application cannot read, alter or delete
    backups;
  - off-site or separate-account storage.
- **Retention:** by policy (OB-48).
- **Targets:** **RPO and RTO proposals** are to be set by the owner. No values are assumed (OB-47).
- **Restore-verification tool (G3; committed as `f715c54`, PR #9 open and under review; not merged or deployed):**
  `database/scripts/backup/`. It has not been run against the local or any production database, and no backup or
  restore has been deployed with it.
  - `backup-with-manifest.sh` writes a custom-format backup and an inventory manifest. Rows and migration history
    come from one consistent snapshot. Schema definitions are not snapshot-isolated, so backups must not run while a
    migration or other DDL can run.
  - `verify-backup.sh` checks the signature and SHA-256 and restores into a disposable, network-isolated PostgreSQL
    18.6 container with bounded resources (defaults: 2048 MiB tmpfs, 4096 MiB memory). A backup that does not fit
    fails closed.
  - Both scripts create private files (umask 077).
  - It then compares migrations, the schema inventory, row counts and per-table content hashes with the manifest. It
    fails closed and removes only its own container.
  - Its reports and manifests contain no row contents or secrets, but they are confidential operational records (object
    names, row counts, digests): they are kept with the backups under the same access rules.
  - Usage and limits: `docs/handover/DOCKER_AND_LOCAL_ENVIRONMENT.md` §10.2.1.
  - It is the verification step of a restore drill. It sets no cadence, retention, provider, encryption, RPO or RTO,
    and it is not an application smoke test.
- **Restore drills:** at a regular cadence (OB-49), restored into isolated disposable infrastructure, verified (schema,
  row counts, application smoke test), with **evidence recorded**. The S1.8b backup and disposable-restore procedure is
  the existing precedent.
- **DR runbook:** roles, contact paths, the restore order (database, then keys and certificates, then application, then
  verification), the communication plan, and post-incident review.
- **Timing:** required **before any production data exists** (launch gate, roadmap §7 H).

## 4. Analytics (Zone 8)

- **Areas:** student engagement and learning progress; content and video usage; question performance and common
  mistakes; subscription conversion and renewal; referral and commission performance; revenue, refunds and payout
  reconciliation.
- **Architecture:** read models and aggregations (Dapper); never a second source of truth.
- **Access:** dashboards are **role-scoped**. For example, Marketing sees only its own referral performance, AcademicAdmin
  only its classes' learning analytics, and finance reports are SuperAdmin or delegated.
- **Privacy-aware:** aggregation thresholds for small groups, no personal data in exports without a need, minors' data
  minimized (OB-50).

## 5. Support, ticketing and complaint handling (Zone 9)

- **Tickets:** opened by Students (and guardians, if OB-51 allows), with categories (account, payment or refund,
  content error, abuse, complaint) and assignment to support staff by permission.
- **Links:** to refunds (subscription-payment.md §5) and content reports (content-governance.md §4).
- **Complaints:** a recorded, auditable complaint path with escalation. Response targets are OB-54; none are assumed.
- **Communication history:** kept per ticket under the retention policy.

## 6. Terms, privacy and data governance

- **Documents:**
  - Terms of Service;
  - a Privacy Policy written in age-appropriate language;
  - the refund and subscription policy (with OB-21 to OB-24);
  - a communications and consent notice.

  They are versioned, in bn and en (Zone 6 public pages), and acceptance is recorded per version at registration and on
  material changes.
- **Content:** written and approved by qualified counsel (OB-51); **no compliance claim**.
- **Minors and guardians:** student-access-and-registration.md §6 (gate LG-1).
- **Purpose and minimization:** each collected field has a documented purpose; optional data stays optional.
- **Retention and deletion:** per data category, by policy (OB-14, OB-53), with financial records kept as legally
  required. Deletion or anonymization requests follow a documented process.
- **Consent and preferences:** marketing communication only with consent (OB-52); transactional and security messages
  are separate.
- **Access control and audit:** personal data is accessible only by role and scope; access to sensitive personal or
  financial data by staff is audited; periodic access reviews.

## 7. Platform settings and operational monitoring (Zone 4 and operations)

- **Settings:** settings, feature flags and maintenance mode (Zone 4).
- **Monitoring:** health checks (implemented: `/health/live`, `/health/ready`); error and latency monitoring; job and
  outbox backlog; payment reconciliation differences; backup success; alerting to operations. Tools and thresholds are
  OB-55.

## 8. Fraud monitoring

- **Signals:** duplicate or related accounts, self-referral, coupon abuse, refund cycling, payment anomalies, video
  sharing patterns, device churn.
- **Process:** signals create **review cases**; nothing is auto-punished without a defined rule. Actions (suspend,
  revoke, reverse commission) use the normal audited admin paths. Ownership and thresholds are OB-55.

## 9. Open decisions (owner approval required)

| # | Decision |
|---|---|
| OB-45 | The concurrent device and session policy (values per role; the behavior when exceeded) |
| OB-46 | The suspicious-activity response process |
| OB-47 | **RPO and RTO targets** |
| OB-48 | Backup retention periods |
| OB-49 | Backup storage location and provider, restore drill cadence, whether original video files are kept |
| OB-50 | Analytics retention, aggregation thresholds, dashboard audiences |
| OB-51 | Authorship and legal approval of the Terms, Privacy and Refund policies; whether guardians may open tickets |
| OB-52 | Marketing-communication consent defaults |
| OB-53 | Data export and deletion request process (with OB-14) |
| OB-54 | The support scope and timing, complaint response targets |
| OB-55 | Monitoring and fraud tooling, ownership, alert thresholds |
