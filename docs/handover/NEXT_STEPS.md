# Next Steps (updated 2026-12-05: G1-6a (2026-12-04): the Worker's least-privilege database grants are designed and tested as a **proposal** (`database/scripts/roles/grant-g1-6-worker.PROPOSED.sql`, PROPOSED / NOT APPROVED FOR DEPLOYMENT) on `feature/g1-6-worker-grants` (from `main` at `97b7830`); implemented, verified and committed (`f9ecdff`, status docs `af8c02a`), pushed to `origin/feature/g1-6-worker-grants` (the remote branch was last verified at `af8c02a` before this documentation update); PR #5 (base `main`) open and awaiting review as of 2026-12-05, not approved, not merged, not deployed; final grants remain M2; see `backend-architecture.md` §8.1.14. Earlier, 2026-12-04: G1 finding N1 (Worker localization refresh read-only) implemented and verified on `feature/g1-n1-worker-localization-readonly`, committed as `1126686`, merged into `main` via PR #3 (merge commit `65fe8dc`), not deployed; see `docs/architecture/backend-architecture.md` §8.1.13 "N1 fix". Earlier, 2026-12-04: G1 Email Outbox milestone slice S4b-1 (Hangfire scheduling) implemented and verified, committed as `1d5c341` on `feature/g1-s4b-hangfire-integration` (feature branch pushed), fast-forward merged into local `main`, `main` pushed; local `main` and `origin/main` both at `5e855bd` and in sync; see `docs/architecture/backend-architecture.md` §8.1.13. Earlier, 2026-12-04: G1 Email Outbox milestone slice S4a (Worker host hardening) implemented, verified, committed as `abc4c97`, fast-forward merged into local `main` at `ddaabe3` (feature branch pushed and kept), `main` pushed to `origin/main` on 2026-12-04 (GitHub `main` verified at `364c744` after the push), no migration; S4b scheduling blocked; see `docs/architecture/backend-architecture.md` §8.1.12. Earlier, 2026-12-03: G1 Email Outbox milestone slice S3 (backoff, configuration and metrics) implemented and verified, committed as `0f8eba4b4b2026f2669591fdbfd18f3a176a03bc` and pushed to `origin/main` (local `main` and `origin/main` synchronized), no migration; see `docs/architecture/backend-architecture.md` §8.1.11. Earlier, 2026-12-03: G1 Email Outbox milestone slice S2 (dispatcher core) implemented and verified, committed as `802838dd1842e1ffb444e61d53d0d368d483d02f` and pushed to `origin/main` (local `main` and `origin/main` synchronized); its migration `20261203104514_Notification_Dispatch` is not applied to the local Development database; see `docs/architecture/backend-architecture.md` §8.1.10. Earlier, 2026-12-01: G1 Email Outbox milestone slice S1 (outbox persistence and payload protection) implemented 2026-12-01, committed as `8b56c76` and pushed to `origin/main`; its migration is not applied to the local Development database; S2 not authorized; see `docs/architecture/backend-architecture.md` §8.1.8. Earlier, 2026-11-30: G1 Email Outbox milestone technical design directions approved (documentation and design only; implementation not authorized); open decisions and production dependencies in `docs/architecture/backend-architecture.md` §8.1.5–8.1.6. Earlier, 2026-11-30: the C0 repository transaction guard (content writes check for a transaction before any SQL starts) is committed and pushed to GitHub `main` as `de48b9c` (documented in `5d8b62e`); `ContentApiTests` 47 of 47. Earlier, 2026-11-30: the C0 frontend hardening (Defect B, Restore hidden on archived items, Defect A L1–L3) is committed and pushed as `a20f2b3`; content unit tests 33 of 33 and the mocked content-workflow spec 24 of 24; the C0 real-API spec was not rerun. Earlier, 2026-11-30: the complete real-API suite `npm run test:e2e:api` passed 50 of 50 on a disposable stack with the sign-in fix `0364e6f`, committed and pushed (local `main`, `origin/main` and GitHub `main` at `0364e6f`). Earlier, 2026-11-30: the shared real-API disposable-target guard is committed in `ecd2419` (guard unit tests 32 of 32). Earlier, 2026-11-30: the C0 real-API browser spec `real-api-content.spec.ts` passed 8 of 8 in one isolated disposable-stack run; the spec is committed in `5bdda6a`. Earlier, 2026-11-29: the C0 Defect A fix committed and pushed as `ce08f44`; C0 content governance committed and pushed (`52532ae`) and migrated locally (10 migrations, 0 pending); C.1b committed and pushed as `5c039d0`, off by default. Earlier, 2026-11-28: Student academic browsing (C.1a, C.1c, C.1d) implemented and verified, merged into `main` through PR #2 (merge commit `a7212dc`); C.1b (the Redis cache) implemented and verified on 2026-11-28 (committed later that day as `5c039d0`) and off by default; free preview lessons not started. Earlier: L1 merged; S4, OB-59 and Next.js 16.4.6 merged into `main` at `4ad8bc1`; all 9 migrations applied locally; D-1 closed by owner waiver; OB-56 approved 2026-11-25: reconciled plan, R and C next)

_First written at the S1 pause (2026-11-07); updated to the verified state of 2026-11-11. Every step needs the project owner's **fresh, explicit approval** before it starts. One step at a time: run it, report, wait. "Confirmed" = recorded in the approved documents or verified. "Recommendation" = a proposal that still needs approval. Full evidence for each step: [PROJECT_STATUS.md](../../PROJECT_STATUS.md), section "S1.8b"._

## 0. Restart point (2026-12-05): G1-6a, the Worker's proposed least-privilege grants (committed and pushed to `origin/feature/g1-6-worker-grants`; PR #5 open, awaiting review)

- **State:** implemented and verified in the worktree `D:\My Dream\Educational-Learning-Platform-g1-6-grants` on
  `feature/g1-6-worker-grants` (from `main` at `97b7830`); **committed as
  `f9ecdff39042ba99d71eff7729a83af097542f41` (parent `97b7830`) and `af8c02a56df67472e5caef1aed1c9a4fea4001f3` (status
  docs, parent `f9ecdff`); both pushed to `origin/feature/g1-6-worker-grants` (the remote branch was last verified at `af8c02a` before this documentation update); PR #5 open
  and awaiting review (as of 2026-12-05), not approved, not merged, not deployed**. Full record:
  `docs/architecture/backend-architecture.md` §8.1.14 and PROJECT_STATUS "G1-6a".
- **The script is a proposal:** `database/scripts/roles/grant-g1-6-worker.PROPOSED.sql` is PROPOSED / NOT APPROVED
  FOR DEPLOYMENT. It never ran outside disposable Testcontainers.
- **Security hardening done (2026-12-04, included in `f9ecdff`):** migration `Identity_HasPassword` (generated
  `has_password`; the Worker no longer reads `password_hash`), the roles-script comment, and tests that migrate as
  `lp_migrator` acting as `lp_schema_owner`. The new migration is **not** applied to the Development database.
- **PR #5 security-review follow-up done (2026-12-05, not committed):** README deployment order corrected against the
  tests (L1); the proposed grant script pins a transaction-local `search_path = pg_catalog`, with a hostile-search_path
  regression test (L3); the unused test-only ownership-transfer draft and its helper removed (L2). `WorkerGrantsTests`
  154 passed; Worker, Hangfire and migration suites 388 passed; build 0 warnings, 0 errors. The full integration suite
  was **not** rerun after these changes. Disposable Testcontainers only; no Development or Production database change;
  the grant script remains PROPOSED / NOT APPROVED FOR DEPLOYMENT.
- **Next (each needs the owner's approval):** review PR #5 (G1-6a, against `main`) and merge it into `main` (separate authorizations); decide the PUBLIC-defaults policy and its open
  questions in §8.1.14 (migration `TEMPORARY`, `CREATE` on `public` for the history table, the `postgres` maintenance
  database, PUBLIC `EXECUTE`); then M1 (`lp_api` grants,
  including `SELECT (has_password)`) and the M2 close-out.

## 0.000 Earlier restart point (2026-12-04): G1 Email Outbox milestone, slice S4b-1 committed, merged into `main` and pushed

- **State:** slice S4b-1 (Hangfire scheduling of the outbox dispatch) is implemented under the owner's explicit
  authorization of 2026-12-04 and verified. It was developed in the worktree
  `D:\My Dream\Educational-Learning-Platform-g1-s4b` on `feature/g1-s4b-hangfire-integration` (from `main` at
  `b248987`). Full record: `docs/architecture/backend-architecture.md` §8.1.13 and PROJECT_STATUS "slice S4b-1".
- **Git state:**
  - **implementation committed:** `1d5c341f4d31f826e772ecba44cae78c089d18d1`
    (`feat(worker): integrate Hangfire outbox dispatch`, parent `b248987`, 30 files), on
    `feature/g1-s4b-hangfire-integration`;
  - **feature branch pushed:** `origin/feature/g1-s4b-hangfire-integration` verified at `1d5c341`; the branch is kept;
  - **locally merged into `main`:** fast-forward only, no merge commit; local `main` moved from `b248987` to `1d5c341`;
  - **`main` pushed to GitHub:** the documentation commit `5e855bd` (parent `1d5c341`) followed, and `main` was pushed
    with a normal fast-forward push (`b248987..5e855bd`, no force); the later documentation commit `b89cb65` (parent
    `5e855bd`) was then pushed as a fast-forward (`5e855bd..b89cb65`); N1 was then merged via PR #3
    (merge commit `65fe8dc`), so local `main` and `origin/main` are both at `65fe8dc` and in sync.
- **Verification:** `dotnet build -warnaserror` 0 warnings, 0 errors; unit 978/978; installer 21/21; Worker Hangfire
  16/16; boundary and S4a Worker host 22/22; full integration suite **1357 passed, 0 failed, 0 skipped** (11 m 27 s, `dotnet test` exit 0, Ryuk enabled); API and Worker Release publish exit 0; no vulnerable
  package. Disposable Testcontainers only.
- **Next:**
  - **N1 fix (2026-12-04, completed):** implemented and verified on `feature/g1-n1-worker-localization-readonly` (from `main` at
    `b89cb65`): the Worker's localization refresh is read-only (localization-specific permissions: `USAGE` on schema
    `platform`, `SELECT` on `platform.settings` and `platform.languages`), the API still seeds, and the Worker's refresh failures are sanitized. Full integration suite 1399/1399. Committed as
    `1126686`; merged into `main` via PR #3 (merge commit `65fe8dc`); not deployed.
  - **Documentation status:** the post-push status correction (`PROJECT_STATUS.md`, this file and
    `backend-architecture.md`) is committed as `b89cb65` (`docs: sync G1 S4b-1 post-push status`, parent `5e855bd`;
    documentation only, after the S4b-1 implementation commit `1d5c341`) and pushed; `main` has since moved to the N1 merge commit
    `65fe8dc` (PR #3), so local `main` and `origin/main` are both at `65fe8dc` and in sync.
  - **Blocked, not authorized and not scheduled:** running the role provisioning script and the Hangfire installer on
    the Development database (D-11). It needs the owner's separate, explicit approval, a verified backup first, and the
    deployment-readiness prerequisites (the blockers and gates below).
- **Original working directory:** stays on `spike/g1-18-hangfire-compat` with its three uncommitted changes; do not
  touch it without instruction.
- **Pre-commit review remediation (2026-12-04, included in commit `1d5c341`):** findings M1–M3, L1–L7, I1, I2 and I4 are addressed
  (record: `backend-architecture.md` §8.1.13 "Pre-commit review remediation"). After it:
  - build: 0 warnings;
  - unit: 978/978;
  - installer and roles: 50/50;
  - full integration suite: **1392/1392**;
  - Release publish: exit 0;
  - vulnerable packages: none.
  The verification line above is from before the remediation.
- **Blockers and gates:**
  - **API database isolation is not established (M1):** the API and the Worker connect as `lp_app`, a superuser in the
    Compose image. Isolation needs the API to connect as `lp_api` (or a similar identity) without `USAGE` on
    `hangfire`. Deployment Readiness / G1-6 prerequisite.
  - **API and Worker deployment under the role model is blocked (M2)** until the G1-6 application-schema grants and the
    ownership and migration responsibilities are defined.
  - **No production deployment with these packages (M3)** until the full dependency licence inventory is complete; that
    is an open G1-18 condition.
- **Open:**
  - the final G1-6 grants (Deployment Readiness, M2); the N1 grant question is resolved by the N1 fix (for localization the Worker
    needs `USAGE` on schema `platform` and `SELECT` on `platform.settings` and `platform.languages`; these are not the
    complete Worker grant set; fix committed as `1126686` and merged into `main` via PR #3, merge commit `65fe8dc`);
  - the Worker-wide logging boundary outside Hangfire (N2; a separate decision). Partly open: Data Protection's framework
    logs and `Program.cs:47` remain; the localization path is covered by the N1 fix;
  - Failed-job and last-success alerting (OB-55);
  - the readiness transport;
  - the clock-skew threshold;
  - the full dependency licence inventory.

## 0.00 Earlier restart point (2026-12-04): G1 Email Outbox milestone, slice S4a merged into `main` and pushed

- **State:** slice S4a (Worker host hardening) is implemented under the owner's authorization of 2026-12-03 and
  verified, on branch `feature/g1-s4-worker-host` (created from `f28d488`; `main` unchanged). It is committed as
  `abc4c97220513da9a4120d5fa9fff8addd1e4d13` (`feat(notification): harden worker host for G1 S4a`, parent `f28d488`, 16 files), followed by
  the status-documentation commit `ddaabe30113aec57187e03aae41d2d47e3d08dfc`. The feature branch is pushed to `origin` and kept;
  it was **fast-forward merged into local `main`** at `ddaabe3` (no merge commit). The local merge-status documentation
  commit `f0947cf383c3cc52b32f7b342b736953995b6216` and the clarification commit
  `364c74439505ce05979dc9e864dfc3a392e01edb` followed the merge point `ddaabe3` on `main`. On 2026-12-04 `main` was
  **pushed** with a normal fast-forward push (`f28d488..364c744`, no force); a read-only `git ls-remote` then verified
  GitHub `main` at `364c744`. The feature branch stays at `ddaabe3` locally and remotely.
  One owner-approved addition: a `Microsoft.Extensions.Hosting` package reference in Infrastructure (central version
  unchanged). No migration, schema, API, frontend or configuration-key change. Full record:
  `docs/architecture/backend-architecture.md` §8.1.12 and PROJECT_STATUS "G1 Email Outbox milestone, slice S4a".
- **Verification:** `dotnet build -warnaserror` (whole solution) 0 warnings, 0 errors, exit 0; unit suite **977 passed, 0 failed, 0 skipped**, exit 0 (Notification unit tests 117/117); the 17 new Worker host integration tests passed 17/17 (`--filter FullyQualifiedName~WorkerHost`); full integration suite **1315 passed, 0 failed, 0 skipped** (8 m 1 s), from `backend/` with `TESTCONTAINERS_RYUK_DISABLED=true dotnet test tests/LearningPlatform.IntegrationTests --no-build`, `dotnet test` exit code 0 (captured directly), including the S2/S3 dispatcher, concurrency, configuration, Data Protection, model-drift and migration-safety tests. Integration tests ran only on disposable Testcontainers or unreachable ports; the Worker was never connected to the Development database, and no persistent Docker service, secret, certificate, Data Protection key, `.env` file or `.next` was touched. **After the review corrections L1–L4 (2026-12-03):** `dotnet build -warnaserror` 0 warnings, 0 errors, exit 0; unit suite **978 passed, 0 failed, 0 skipped**, exit 0 (Notification unit tests 118/118); the Worker host integration tests **18 passed, 0 failed** (the 17 earlier plus the expired-only key-ring test), exit 0; focused integration tests (`--filter` Notification, WorkerComposition, DataProtection) **159 passed, 0 failed**, exit 0. The full integration suite was **not** rerun after the corrections; its 1315/1315 result predates them.
- **Review corrections L1–L4 applied (2026-12-03):** see PROJECT_STATUS "slice S4a" and §8.1.12 (expired-only key ring
  fails closed, tested; cancellation during the backlog read not counted; clock-skew precision and gauge staleness
  documented).
- **Next:** no further G1 step is authorized; each needs the owner's explicit approval. Do not stage, commit, push, merge, reset, stash or clean
  without the owner's instruction.
- **Open owner decisions:** the clock-skew threshold; the external health-reporting transport (G1-16 not yet exposed).
- **Blocked:** S4b scheduling (G1-18 packages, G1-14 schema install, or an approved alternative to G1-3).
- **Not authorized (each needs its own approval):** S4b–S7; applying the S1 or S2 migration to the
  local Development database; OB-3, OB-17, Content L2.

## 0.0 Earlier restart point (2026-12-03): G1 Email Outbox milestone, slice S3 complete (committed and pushed)

- **State:** slice S3 (full-jitter backoff, the two configurable retry delays within G1-4, in-process metrics) is
  implemented under the owner's authorization of 2026-12-03 and verified. It is committed on `main` as
  `0f8eba4b4b2026f2669591fdbfd18f3a176a03bc` (`feat(notification): implement G1 outbox S3`, parent `e55cb63`) and
  pushed to `origin/main` without force; local `main` and `origin/main` are synchronized. No migration, package, contract, API, frontend, Worker job or `appsettings*.json` change. Full
  record: `docs/architecture/backend-architecture.md` §8.1.11 and PROJECT_STATUS "G1 Email Outbox milestone, slice S3".
- **Verification:** `dotnet build -warnaserror` (whole solution) 0 warnings, 0 errors, exit 0; unit suite **970 passed, 0 failed, 0 skipped**, exit 0; full integration suite **1298 passed, 0 failed, 0 skipped** (15 m), run **before** the pre-commit review corrections F1/F2, from `backend/` with `TESTCONTAINERS_RYUK_DISABLED=true dotnet test tests/LearningPlatform.IntegrationTests --no-build`, `dotnet test` exit code 0 (captured directly). **After F1/F2:** the focused dispatcher and configuration integration tests (`--filter FullyQualifiedName~Notification.OutboxDispatch`) **52 passed, 0 failed**, exit 0; the full integration suite was **not** rerun after F1/F2. The run includes the model-drift tests (`IdentityModelDriftTests`), `MigrationSafetyTests` and the S2 crash, takeover, stale-worker and concurrency tests. Integration tests ran only on disposable Testcontainers; the Development database, the project's Docker containers and volumes, secrets, certificates, Data Protection keys, `.env` files and `.next` were not touched.
- **Next:** no further G1 step is authorized; each needs the owner's explicit approval. Do not stage, commit, push,
  reset, stash or clean without the owner's instruction.
- **Not authorized (each needs its own approval):** applying the S1 or S2 migration to the local
  Development database; S4–S7 (S7 must classify provider configuration and authentication failures before production,
  D-S3-5); OB-3, OB-17, Content L2.

## 0.1 Earlier restart point (2026-12-03): G1 Email Outbox milestone, slice S2 complete (committed and pushed)

- **State:** slice S2 (dispatcher core) is implemented under the owner's authorization of 2026-12-03 and verified on
  disposable Testcontainers only. It is committed on `main` as `802838dd1842e1ffb444e61d53d0d368d483d02f`
  (`feat(notification): implement G1 outbox S2 dispatcher`, parent `12830d9`) and pushed to `origin/main` without
  force; local `main` and `origin/main` are synchronized. **The S2 migration `20261203104514_Notification_Dispatch` is
  NOT applied to the local Development database** (only disposable Testcontainers). Full record: `docs/architecture/backend-architecture.md` §8.1.10 and PROJECT_STATUS
  "G1 Email Outbox milestone, slice S2".
- **Verification:** separate runs, never added together: `dotnet build -warnaserror` (whole solution) 0 warnings, 0 errors; unit 903/903; full integration suite, final run after the migration-inventory tests in `MigrationSafetyTests` were updated for the S2 migration (with new checks for `claim_id` and the active index): **1275 passed, 0 failed, 0 skipped** (duration 6 m 47 s), from `backend/` with `TESTCONTAINERS_RYUK_DISABLED=true dotnet test tests/LearningPlatform.IntegrationTests --no-build -nologo`; the result is taken from the test run's summary line (the process exit code of `dotnet test` was not captured separately). Integration tests ran only on disposable Testcontainers (`TESTCONTAINERS_RYUK_DISABLED=true` for the test process only); the Development database, the project's Docker containers and volumes, secrets and `.next` were not touched.
- **Next:** no further G1 step is authorized; each needs the owner's explicit approval. Do not stage, commit, push,
  reset, stash or clean without the owner's instruction.
- **Not authorized (each needs its own approval):** applying the S1 or S2 migration to the local Development
  database; S3–S7 (scheduling is S4; the invitation and reset flows move in S5, which also needs the G1-7 approval);
  OB-3, OB-17, Content L2.

## 0a. Earlier restart point (2026-12-01): G1 Email Outbox milestone, slice S1 complete

"G1" is the roadmap milestone G1 Email Outbox (not the S2.8 deployment decision G1); "slice S1" is its first slice
(not the Security Zone S1). Full record: `docs/architecture/backend-architecture.md` §8.1.8 and PROJECT_STATUS
"G1 Email Outbox milestone, slice S1".

- **Source control:** branch `main`. `8b56c76` `feat(notification): implement G1 outbox S1` (27 backend source,
  migration and test files; parent `b285455`), then the documentation commit `docs(notification): record G1 outbox S1
  completion` (6 Markdown files, this handover included). Both pushed to `origin/main` without force on 2026-12-01.
- **State:** S1 (outbox persistence and payload protection, with the review corrections M1, M2 and Option B) is
  implemented, documented, committed and pushed. No email flow uses the outbox. **The S1 migration
  `20261201013733_Notification_Initial` is NOT applied to the local Development database** (applied only to
  disposable Testcontainers). **S2 has not started and is not authorized.**
- **Tests (2026-12-01, separate runs, never added together):** final run before the commit: `dotnet build
  -warnaserror` 0 warnings, 0 errors; unit 870/870; focused S1 integration including the model-drift tests 56/56;
  integration regression (Worker composition, account email, password reset, invitations, log exposure, email
  configuration, account token store, Identity core services) 173/173. Earlier the same day: focused 53/53 and the
  final read-only audit (model drift, boundary, token format) 19/19.
- **Open findings, S2 prerequisites:** **L1:** resolved 2026-12-03; implementation and independent security review
  complete, no L1 work remains open (decryption failures classified as `KeyRingUnavailable`, `KeyUnavailable` or
  `Invalid`, never purged; backend-architecture.md §8.1.9). Commit and push status: see the Git history and the owner's
  authorization. **L2:** resolved 2026-12-03 (the token no longer takes part in the equality or hash codes of
  `AccountTokenEmail` and `TokenPayloadResult.Valid`; backend-architecture.md §8.1.8, which also records a separate Low
  follow-up for `IssuedAccountToken` and `EmailMessage`). Also Low: the Notification boundary scan does not cover every
  dependency form (attributes, local variable types, generic constraints, events, some generic method arguments,
  `calli`).
- **First recommended task (done):** the read-only G1 S2 design brief, followed by the S2 implementation
  (2026-12-03; see §0).
- **Not authorized (each needs its own approval):** applying the S1 migration to the local Development database; S2
  implementation; any later slice (S3–S7), including moving the invitation and reset flows (S5, also needs the G1-7
  approval).
- **Resume:** `git switch main`, `git pull --ff-only`, `git log --oneline -3` (the S1 code and documentation commits
  on top of `b285455`) and `git status` (clean). Start Docker Desktop only when a task needs it. Backend checks from
  `backend/`: `dotnet build -warnaserror`, `dotnet test tests/LearningPlatform.UnitTests`, and integration tests only
  on disposable Testcontainers (`TESTCONTAINERS_RYUK_DISABLED=true` for the test process). The project's Docker
  containers (`learning-platform-postgres-1`, `-redis-1`, `-pgadmin-1`) were stopped and their volumes kept. Neither
  starting them nor running the API applies a migration (no startup migration exists in `backend/src`); applying the
  S1 migration locally is a separate, explicitly approved step.

## 1. S1.8b sequence

| Step | What | Who | Status |
|---|---|---|---|
| **A1** | Verified backup, disposable restore test, migration SQL generated for review | Claude | **PASS (with concerns), 2026-11-07** |
| **A2** | Apply `20261105062942_Identity_SessionSecurityStamp` to the local Docker database | Claude, after approval | **PASS, 2026-11-11.** 3 migrations; no pending migration or model change. Post-A2 backup made and verified |
| **A3** | SuperAdmin bootstrap | **The owner**, in their own terminal | **PASS, 2026-11-11.** Exit 0; exactly 1 SuperAdmin; 1 `identity.superadmin_bootstrapped` audit row |
| **A4** | API startup, readiness and anonymous API tests | Claude; API started and stopped by the owner | **PASS, 2026-11-11, after the T7 fix.** First run failed at T7 (`X-Frame-Options: SAMEORIGIN` on `/api/v1/auth/csrf`); fixed with `SuppressXFrameOptionsHeader` and a regression test; re-run passed T1–T11 and O1–O3 |
| **A5** | Browser-based signed-in verification | **The owner** (Claude verified log and database) | **PASS with deviations, 2026-11-11.** A1–A3 and B1–B9 passed. Deviations: an unplanned sign-in cycle before B1, two legitimate refreshes in B7. Limitation: the final shutdown line wasn't captured in the log file |
| **A6** | Final verification and documentation closure | Claude, after approval | **PASS, 2026-11-11.** V1 (database and audit), V2 (`api:types`, no diff), documentation review, V3 (`npm run check`), V4 (frontend unit and e2e), V6 (links, `git diff --check`), V7 (final snapshot): all PASS |

**S1 was operationally closed on 2026-11-11**, with the owner's approval, after A6 passed. This closes S1 (SZ-01, SZ-02, SZ-06) only; at that time S2 and the later milestones had not started (since then: S2.1 and S2.2 completed and accepted on 2026-11-12, see §3).

### A6 results and S1 closure record (2026-11-11)

- **V1** database and audit verification: PASS. **V2** `api:types` contract-drift check: PASS (no diff; a clean API shutdown line was captured).
- **Documentation review:** done, with the owner's corrections (three outdated status rows; R1–R6).
- **V3** `npm run check`: exit 0. **V4** frontend with the stub API: `test:unit` 115 passed; `test:e2e` 307 passed, 3 known viewport-conditional skips.
- **V6** documentation: 138 relative links, 0 problems; `git diff --check` exit 0.
- **V7** final read-only snapshot: identical to A6 V1 and the A5 end state (table below); write counters 941/114/0.
- **Backend tests:** 442 unit + 622 integration = 1,064 passed.
- **S1 operationally closed (2026-11-11)**, approved by the owner. Recorded A5 deviations and limitation: (1) an additional unplanned sign-in cycle; (2) two refreshes during B7, the trigger of the second not confirmed; (3) the A5 log did not capture the final shutdown line, although the processes had exited and the ports were free (A6 V2 later captured a clean shutdown line).
- **Git at closure:** branch `main`, HEAD `ec84724c67ddd448d14aea0e17dcfb13a79a679b`, 1 commit ahead of the local `origin/main` (not pushed); 10 expected modified files (the T7 fix and the S1.8b/A6 documentation), none staged, none untracked. The T7 code and test changes are **uncommitted and unpushed**.
- **Still open at closure:** the owner's decision on committing and pushing. Claude never stages, commits or pushes without being asked. **S2** starts only after the owner's explicit approval.
- **Resolved 2026-11-11:** the T7 fix and the A6 documentation were committed as `9148263` and `129fb42` and pushed together with `ec84724` (`origin/main` = `129fb42`).

### Verified state after A5 (2026-11-11, re-verified in A6 V1 and V7)

| Item | Value |
|---|---|
| Database | Docker PostgreSQL 18.6, `learning_platform` on `127.0.0.1:5433` (not the Windows instance on 5432) |
| Migrations | 3, none pending |
| Users | 1 SuperAdmin: `Active`, email confirmed, lockout enabled, 0 failed attempts, not locked out, preference `bn` |
| Sessions / refresh tokens / account tokens | 2 (both revoked, `logout`) / 4 (all consumed) / 0 |
| Audit | 6 rows: `identity.superadmin_bootstrapped` 1, `auth.sign_in` 2, `auth.sign_in_failed` 1, `auth.sign_out` 2. No lockout or token reuse; no secrets |
| Backend tests | 1,064 passed (442 unit + 622 integration), after the T7 fix |
| Git | `main` at `ec84724` (S1, committed locally by the owner), 1 commit ahead of `origin/main`, **not pushed**. Uncommitted: the T7 fix (`CsrfSetup.cs`, `CsrfProtectionTests.cs`) and the A6 documentation. **Superseded 2026-11-11:** committed and pushed (`origin/main` = `129fb42`) |

**Backups (outside the repository; never commit them):**

| File | Size | SHA256 |
|---|---|---|
| `D:\My Dream\backups\learning-platform\learning_platform-pre-S1.8b-20261107T022454Z.dump` (A1, before A2) | 33,373 bytes | `799C0A7D8D5D1A1727710531BE84506F461C8D4197BCC9FA85E6C35627D0859D` |
| `D:\My Dream\backups\learning-platform\S1.8b-migration-Identity_Initial-to-Identity_SessionSecurityStamp.sql` (migration SQL, not a backup) | 786 bytes | `B9F9AE776B396C7AF9BFFACF37B8D955D7EA51B783B4A87335168EAF74D88FC0` |
| `D:\My Dream\backups\learning-platform\learning_platform-post-A2-pre-A3-20261111T140353Z.dump` (after A2, before the bootstrap) | 33,564 bytes | `0AA6783560ED4006C7BF70B9AF388539BB884958A7BC78BD7C082470D2850A15` |

## 2. Known concerns

| # | Concern | Status / handling |
|---|---|---|
| C1 | S1 work was uncommitted at the pause | **Resolved:** committed by the owner as `ec84724` (2026-11-07); the T7 fix and the A6 documentation committed as `9148263` and `129fb42`; all pushed on 2026-11-11 (`origin/main` = `129fb42`). **New since S2:** the S2.1a–S2.2 work is uncommitted (as of 2026-11-12), and migration M1 is applied to the local database while its source is uncommitted. Do not run `git reset`, `git clean`, `git checkout -- .` or `git stash` |
| C2 | Worker User Secrets lack the connection strings | Open. The Worker was not started in S1.8b (no S1 job); still open on 2026-11-23 (the Worker has not been started against the migrated database) |
| C3 | No account deletion exists | Open. A5 created no account; only `Disabled` is possible for accounts |
| C4 | OpenAPI still lists `application/json` for errors | Open. A6 V2 confirmed it: regenerating `schema.ts` changed nothing. Aligning it needs a separate approved change (e.g. ProblemDetails response annotations) |
| C5 | Development email writes reset/invitation links (tokens) to the API log | Open. Not triggered in S1.8b (forgot-password and invitations were excluded) |
| C6 | The SuperAdmin password is the owner's alone | Kept: the owner ran A3 and every sign-in; Claude never saw the password (according to the recorded S1.8b work) |
| C7 | (A1) The connection counter rose by 5 during `dotnet ef migrations script` | Informational; no writes happened |
| C8 | (A1) 3 check-constraint texts differ after a restore | Proven equivalent; expect the same in future restores |
| C9 | (A1) `D:\My Dream\backups` was created with the backup folder | Informational |
| C10 | (A1) Unrelated stopped containers exist (`naughty_elion`, `hello-world`) | Leave them |
| C11 | (A1) Container `/tmp` cleanup and Git Bash path conversion | **Superseded:** the backup procedure in DOCKER_AND_LOCAL_ENVIRONMENT §10.1 now streams the dump (no container temporary file). The earlier `MSYS_NO_PATHCONV` + `docker cp` version failed and was corrected on 2026-11-11 |
| C12 | `test:e2e:api` had not run since S1.7a | **Resolved:** 5 passed against the real API in the A4 re-run (2026-11-11) |
| C13 | Bangla texts are drafts | Open: native-speaker review pending |
| C14 | Docker ports 5433/6379/5050 lie in Windows' reserved range (note #12) | Open; no bind failure so far |
| C15 | Line-ending notice for `AppDbContextModelSnapshot.cs` | Informational; expect it in `git diff --check` |
| C16 | Pending security decisions (retention and cleanup of sessions, tokens and audit; distributed rate limiting; production cookie domain; HTTPS and trusted proxies; email provider and outbox) | Partly decided (S2.8, 2026-11-13): production cookie domain (host-only, single host, G1), trusted proxies (G3) and HSTS sources (G4) are decided, not implemented (Deployment Readiness milestone; system-overview §7.6). Still open: retention and cleanup, distributed rate limiting, email provider and outbox. S1.8b left revoked sessions and consumed tokens in the database, by design |
| C17 | (A4) Antiforgery's default `X-Frame-Options: SAMEORIGIN` on `/api/v1/auth/csrf` | **Resolved** by the T7 fix (`SuppressXFrameOptionsHeader = true`) and its regression test; verified in the A4 re-run |
| C18 | (A5) Teeing the API log with `Tee-Object` can lose the final line on Ctrl+C | Limitation of the capture method; the A5 shutdown message was not captured (process exit verified). It was captured in both A4 runs and in A6 V2 |
| C19 | (S4.1b, 2026-11-19; low priority, test stability) The smoke test "internal links on every page resolve and use the right URL shape" (`frontend/tests/e2e/smoke.spec.ts`, desktop) failed by exceeding its 30 s limit in three S4.1b runs: (1) the first full frontend e2e run, after 44.6 s (the failing request was not identified in the report); (2) a rerun of five spec files (not a full-suite run); (3) the final full frontend e2e run, at `GET /marketing`. It passed 3 of 3 times alone (9.7–17.3 s), and it already needed 23.6 s in the last passing full run before S4.1. | Open. The cause is **not proven** (load-sensitivity is suspected, a regression is not ruled out). To establish it, run the full suite at commit `150b708` in a separate worktree under the same conditions and compare. The timeout is unchanged; any change to it needs approval |

- **C0 follow-ups (2026-11-29):** a role with only content permissions has no navigation to content pages (the entry
  is on the academic pages, which need `academic.manage`); L1 soft deletes are guarded by the application reference
  check, not re-checked by the database; the submit-time default-language snapshot can lag a settings change by up to
  60 seconds (approved C1); the review's Low findings (PROJECT_STATUS "C0: Content governance"; the targeted
  backend test gaps from the C0 audit are now covered). Unknown JSON fields in content request bodies are rejected with
  `400 validation.failed` since 2026-12-14 (`feature/c0-reject-unknown-json-fields`, implemented and committed). Defect B, the Restore offer on an archived item and the three Defect A Low findings are fixed in
  `a20f2b3` (2026-11-30). Redis on 6379 can be blocked again by a Windows port reservation after a reboot or WinNAT restart.
  Unrelated to C0: `student-academic-a11y.spec.ts` "every text reaches the AA contrast
  minimum (dark, …)" fails intermittently (PROJECT_STATUS "C0: Content governance").

## 3. Future roadmap (do not start any of these without approval)

**Current position (2026-11-28):** **Student academic browsing, the first slice of workstream C, is implemented, verified and merged into `main` through PR #2 (merge commit `a7212dc`; commits `052a6cc`, `97f13af`, `8a4c803`).** It covers C.1a (backend API), C.1c (frontend) and C.1d (final verification); the module record is in [academic-structure.md](../modules/academic-structure.md) §10, and the results are in PROJECT_STATUS "Student academic browsing".
- **Do not plan or implement it again.**
- **C.1b (the Redis cache):** implemented and verified on 2026-11-28, committed and pushed as `5c039d0`, **off by default** (PROJECT_STATUS "C.1b"; academic-structure.md §10). Enabling it per environment after measurement needs the owner's approval.
- **C0 is done:** implemented, committed and pushed (`52532ae`) and migrated locally on 2026-11-29. What remains are
  follow-ups (the record below and "C0 follow-ups" in §2), not C0 implementation awaiting approval.
- **C0 (record):** its governance decisions OB-36–OB-40 were decided on 2026-11-28 (content-governance.md §6), its
  database design directions were approved, and **C0 is implemented, verified, committed and pushed (`52532ae`,
  2026-11-29)**: content-governance.md §7 and
  [the implementation notes](../modules/content-governance-c0-implementation.md). **`Content_Initial` is applied to
  the local database (2026-11-29; 10 migrations)** after the verified backup `learning_platform-pre-C0-20261129T113312Z.dump`
  (SHA-256 `1bb8625b8b2154534539138e6a37c9c71130ab25163f3788502b399adb312dd7`); the Development API starts and is healthy. **Defect A** (stale draft editor
  overwrites) is fixed, committed and pushed as `ce08f44` (frontend only, with the mocked spec
  `content-workflow.spec.ts`; previously reported: 72 passed, 0 failed, 0 skipped; its three Low findings were later fixed in `a20f2b3`).
  **Real-API browser E2E (2026-11-29 UTC, i.e. 2026-11-30 local time):** `frontend/tests/e2e/integration/real-api-content.spec.ts` passed 8 of 8 in one isolated,
  disposable-stack run (Development API and database untouched); the spec is **committed** in `5bdda6a`
  (`test(content): add isolated real-api content coverage`); the complete `test:e2e:api` suite with it passed 50 of 50 on 2026-11-30 (below). **Targeted backend coverage (2026-11-30;
  committed in `1605679`):** two new `ContentApiTests` tests cover explicit Student and Marketing 403 calls on all 13 content
  endpoints and the "edition not active" refusal of publish and restore (filtered class: 29 passed, 0 failed,
  0 skipped, on disposable Testcontainers). **L1 delete versus content create (2026-11-30; committed in `156e7fd`):** a
  deterministic concurrency test (8 cases, both lock orders) passes; the filtered class 37 passed, 0 failed,
  0 skipped. **Still open:** the L1 soft-delete guard stays application-only; a database-level guard is an owner
  decision (PROJECT_STATUS "C0: Content governance"). **Shared real-API disposable-target guard (2026-11-30;
  committed in `ecd2419`):** every authenticated real-API spec must pass it before sign-in or writes; anonymous-only
  tests remain usable without `LP_IT_ACCOUNTS`; C0 keeps its additional CSP check; guard unit tests 32 passed, 0
  failed, 0 skipped; typecheck, ESLint, Prettier and `git diff --check` passed. Review finding L2 (the guard's
  per-test environment resolution) is resolved: it ran across the authenticated specs of the 50/50 run below without
  a false refusal (verified for that suite and configuration, not for every possible environment).
  **Full real-API E2E (2026-11-30):** `npm run test:e2e:api` passed 50 of 50 (one run, 1 worker, 0 retries; all seven
  specs) on a disposable PostgreSQL/Redis stack with fake accounts, with the sign-in fix `0364e6f` (the sessions test
  uses Marketing; per run SuperAdmin 4, AcademicAdmin 4, Student 2, Marketing 4 sign-ins; the API limit of 5 per
  account per 300 seconds unchanged). Development API ports unused, Development containers stopped, Development
  database not accessed; disposable resources and secrets cleaned up; `.next` restored byte-identically. The guard verifies the API origin, not the
  database behind it (procedural limitation); it cannot detect a Development API on a non-standard port (only 15080
  and 15443 are blocked); the non-C0 real-API specs do not perform the CSP `connect-src` check themselves (only C0
  keeps it). **C0 frontend hardening (2026-11-30; committed and pushed as `a20f2b3`, `fix(content): harden frontend
  content workflows`):** request bodies hold only their contract's fields (route ids in the URL only; Defect B); Restore
  is not offered on an archived item (the API stays the authority); Defect A L1–L3 (test cleanup after failures, the
  conflict wording, a notice when a version leaves Draft while editing). Targeted: content unit tests 33 of 33, the
  mocked content-workflow spec 24 of 24; the full frontend unit suite 408 of 408 before the F1–F3 test hardening; the
  C0 real-API spec was not rerun (frontend-only change). **C0 repository transaction guard (2026-11-30; committed
  and pushed as `de48b9c403e6e1c7400426fd5a09471e115d3a22`, `fix(content): enforce transaction guard before writes`, to
  GitHub `main`):** `ContentItemRepository.Update` now takes a statement factory and checks for a transaction before
  any SQL starts (before, an `UPDATE` could commit before the guard threw) for `SubmitAsync`, `RetractAsync`,
  `RequestRevisionAsync`, `ArchiveVersionAsync` and `ArchiveItemAsync`. The five new no-transaction tests failed
  before the fix and pass after it; five positive controls pass; `ContentApiTests` 47 of 47 (L1 race 8 of 8);
  architecture tests 7 of 7; build 0 warnings. Independent review: PASS WITH FINDINGS (no Critical, High or Medium;
  the Low settling-window note is informational). No Student content endpoint or Student
  lesson access.
- **Next, each only with its own approval:** by the approved plan, R (blocked as below); G1 Email Outbox (design directions approved 2026-11-30; slice S1 implemented 2026-12-01, committed
  as `8b56c76` and pushed; applying its migration locally needs a separate approval; S2 (after L1 and L2 were
  resolved) is implemented on 2026-12-03, committed as `802838d` and pushed (backend-architecture.md §8.1.10); each later slice needs
  its own approval and the decisions open in backend-architecture.md §8.1.5); the C0 follow-ups; L2 once
  its gates below are met.
  - **L2:** needs the open file-storage decision OB-61, recorded 2026-11-28 (no provider selected; L2 not authorized),
    and OB-7 before Student lesson access.
- **Free preview lessons:** an approved future requirement of C0 and L2/L3; not started.
- **Testcontainers:** the integration tests now publish container ports on `127.0.0.1` only. Ryuk, Testcontainers' cleanup container, still publishes on all interfaces unless it is disabled for a run (`backend/README.md`, "Testcontainers isolation").

**Current position (2026-11-25):** **OB-56 approved (Option B):** the reconciled plan in [module-roadmap.md](../modules/module-roadmap.md) §7 is the approved order, and OB-15 (registration's placement) is resolved by it. Next workstreams, none started: R (Student registration; blocked by G1 and D6, OB-3, OB-9, OB-10, OB-17 and OB-57; LG-1 before production) and C (content: Student academic browsing first, which needs only its own approval; C0 after OB-36–OB-40; L2 after a recorded and approved file-storage provider decision). G3 and G4 may proceed where ready, after their own readiness assessment and approval. D, E (S3), F and H follow by their dependencies (PROJECT_STATUS "OB-56"). OB-3 and OB-17 are not worked on unless the owner lifts that restriction. The Student academic browsing scope and the free preview lessons requirement were approved on 2026-11-25 (PROJECT_STATUS "Student academic browsing"); implementing them needs its own approval.

**Current position (2026-11-23):** S4 is complete and, with OB-59 and Next.js 16.4.6, merged into `main` at `4ad8bc1`; the local database has all 9 migrations (backup `learning_platform-pre-M2-20261123T112654Z.dump`); the verification passed: before the merge and the migrations, the full backend run (754 unit and 1,005 integration, on `e43595e`, not rerun afterwards); after them, targeted backend 639 unit and 837 integration, frontend unit 247, mocked E2E 638 and isolated real-API E2E 34 (PROJECT_STATUS "Post-S4 merge"). At that time the next module was not decided (OB-56 was approved on 2026-11-25, see above). Owner actions outside any module: enrolling the SuperAdmin's 2FA; the Worker's connection strings (C2).

**Current position (2026-11-19):** L1 was merged into `main` through PR #1 (`06ef573`). For S4 (SZ-04), the read-only readiness assessment was accepted and the 14 S4.0 decisions were approved and recorded in `docs/modules/security-zone.md` §2e. S4.1 (domain, persistence, migration M4 on disposable infrastructure only) is next and needs separate approval.

**Business Vision Expansion (2026-11-19):**
- **Approved:** BV-1–BV-6, recorded in Master Instruction Part 22 and `docs/architecture/student-access-and-registration.md`. They cover open Student registration with email verification; minors' protection behind legal gate LG-1; declared vs approved class vs entitlement; multi-class subscriptions with a two-check premium access rule; and immutable attribution with no commission for registration or recruitment.
- **Effect on S4.0:** S4-D3, S4-D13 and constraints 2 and 6 are superseded by revised decisions, documented in security-zone.md §2e.
- **Before S4.1:**
  1. the owner re-approves the revised S4.0;
  2. the owner decides OB-1, OB-2, OB-4 and OB-16.
- **Before registration and P-modules:** the remaining open choices (OB-3, OB-5–OB-15), the email provider and gate LG-1.
- **Complete prompt reconciled (2026-11-19):**
  - Master Instruction §22.7–§22.14;
  - new designs for modules and invariants, subscription and payment, marketing and commission, content governance, and operations;
  - the proposed milestone plan in roadmap §7 (A–H; OB-56);
  - open decisions OB-1–OB-56 (index: `docs/architecture/business-modules.md` §6).
- **OB-59 and the Next.js 16.4.6 upgrade (2026-11-19):** implemented and validated on `feature/ob59-role-delegation`, **not committed, pushed or merged** at that time (later committed as `9713af4` and `150b708`, and merged into `main` with S4 on 2026-11-23; PROJECT_STATUS "OB-59"). Validation: backend 644 unit and 917 integration passed; frontend 306 unit; full e2e 817 passed, 0 failed, 5 known skips; real API 31 passed on throwaway PostgreSQL and Redis; production build and root `npm run check` passed. Migration `20261119050312_Identity_PermissionRoleEligibility` is **not applied** to the local database.
- **S4.4 (2026-11-20):** the SuperAdmin page `/admin/class-access` (owner decisions D-1–D-6): account search, staff assignments, Students' approval and revocation, stored versus effective classes (decided by the server, `effectiveClassIds`), the Student's declared and primary class (`student`), confirmation only for removals; follow-ups L1 (nullable OpenAPI references) and L2 (stub `/me`) resolved; committed as `7542beb` and pushed (PROJECT_STATUS "S4.4"). final verification after the review follow-ups (2026-11-21): backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **754 passed**; integration **1005 passed, 0 failed** (disposable Testcontainers; a first run lost the connection to the `MigrationSafetyTests` container under parallel load, 2 failures in 1 ms each; that class passed alone, and the complete suite then passed with nothing else running); frontend format, i18n (11 namespaces, 781 keys, bn = en), ESLint and typecheck passed, `test:unit` **332 passed**; the complete stub e2e suite **880 passed, 1 failed, 5 skipped** (the designed device-specific skips; the failure was the unchanged `smoke.spec.ts` link crawler exceeding its 30 s timeout on a slow run, which then passed alone, 49 passed and 3 designed skips; the class-access and accessibility specs passed on desktop and mobile, including the invitation-pending, running-lockout, both-together and ended-lockout labels); real API `test:e2e:api` **32 passed, 0 failed, 0 skipped** (throwaway PostgreSQL and Redis; the page used against the real API, the server's scope checked; afterwards no staff assignment and no approved Student class remained, and the audit log shows exactly the page's changes and their restore). Logs: the session's `s44/final` folder. Review follow-ups M1 (invitation-pending wording, D-D statement corrected), L1 (lockout wording) and L2 (schema-filter comment) are fixed; the native Bangla review is still pending before S4 closes. Known limitation: the academic stub has no class scope (D-6). Deferred: the Student "My class" card (D-3). **S4.5 (approved 2026-11-21; committed as `e43595e` and pushed 2026-11-23; S4 implementation complete; D-1 closed on 2026-11-23 by the project owner's waiver of the native-speaker review requirement (the 98 S4 Bangla entries received an AI-assisted review only; no native Bengali speaker reviewed or signed; not a native-speaker approval or certification); closure audit 2026-11-23 on `e43595e`: backend `dotnet build -warnaserror` 0 warnings, 0 errors, unit **754 passed**, integration **1005 passed, 0 failed** (disposable Testcontainers); frontend format, i18n (781 keys, bn = en), ESLint and typecheck passed, `test:unit` **332 passed**; and, in a separate run after the push the same day, real API `test:e2e:api` **34 passed, 0 failed, 0 skipped** (fresh throwaway PostgreSQL and Redis on tmpfs, removed afterwards)):** approved with D-1–D-6; the wording corrections, the extended real-API roles and SuperAdmin specs (class-access refusals, the Student's `studentClassAccess`, a Marketing assignment across suspension and reactivation with its audit trail) and the complete verification (PROJECT_STATUS "S4.5"). backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **754 passed**; integration **1005 passed, 0 failed** (disposable Testcontainers); frontend format, i18n (11 namespaces, 781 keys, bn = en), ESLint and typecheck passed, `test:unit` **332 passed**; real API `test:e2e:api` **34 passed, 0 failed, 0 skipped** (32 before S4.5 plus the two new tests; throwaway PostgreSQL and Redis on tmpfs; afterwards no staff assignment and no approved Student class remained, all four fake accounts were Active, and the audit log shows each class-access and status change with its restore; the containers and throwaway secrets were removed). The complete stub e2e suite is **not green in one run**: run 1 **879 passed, 2 failed, 5 skipped**, run 2 **876 passed, 5 failed, 5 skipped**; every failure was a 30 s timeout in a spec S4.5 does not touch (the `smoke.spec.ts` link crawler in both runs, the `academic.spec.ts` subject lifecycle in run 1, four mobile `roles-permissions-editing.spec.ts` cases in run 2), and each passed when rerun on its own (academic + smoke 83 passed, 3 designed skips; `roles-permissions-editing` 76 passed; one rerun was cut by a system sleep and repeated). Known timing fragility, left outside S4.5 (D-5). Logs: the session's `s45/logs` folder. **2026-11-22:** 13 Bangla values received AI-assisted language corrections (A5, B3, B17, C5, C17, D5, D15, E12, E13, E21, E24, E26, F1; not a native-speaker approval) and the E13 English now matches the Bangla (the change takes effect from the account's next request; no new sign-in); targeted frontend checks and e2e passed; after the E13 alignment, `class-access.spec.ts` and `class-access-a11y.spec.ts` 64 passed, 0 failed (desktop and mobile, bn and en) (the E13 description is displayed after every successful save in these specs, but its exact text is not asserted by any e2e test; it is covered by the localization (i18n) and type checks only). Owner-approved follow-up the same day (AI-assisted owner review, not a native-speaker sign-off): the Bangla D5 word order revised (consistent with D6); E13 kept with «পরবর্তী অনুরোধ থেকে»; English consistency corrections to `editor.confirmStudentTitle`, `editor.confirmStudent`, `editor.confirmPrimaryCleared`, `access.primaryHint`, `editor.confirmStaffTitle` and the `users.manage-class-access` permission description; the class-access, accessibility, CSP and Roles specs 308 passed, 0 failed. F1 (`overview.noClasses`) has no automated rendered-state test (the academic stub always returns classes, D-6). The stub e2e timing instability remains a separate pre-existing limitation. D-1 was closed on 2026-11-23 by the owner's waiver (PROJECT_STATUS "S4.5"). The merge into `main` (`4ad8bc1`; D-F satisfied) and the local migrations followed on 2026-11-23, each with its own approval (PROJECT_STATUS "Post-S4 merge"). **S4.3** is committed as `44d715d` and pushed.
- **S4.1 (2026-11-19):** the revised S4.0 was re-approved with OB-1, OB-2, OB-4 and OB-16. The Student declared-class foundation (`student_profiles.declared_class_id`, migration `20261119111027_Identity_StudentDeclaredClass`) is implemented on `feature/s4-student-class-access` (S4.1a; committed with S4.1b as `eb4a5ac` and pushed). Backend: 647 unit and 926 integration tests passed at S4.1a. The migration is not applied locally. **S4.1b (2026-11-19):** the rest of M4 is implemented on the same branch (committed as `eb4a5ac` and pushed): `user_class_access`, `student_class_access`, the primary class with its deferred database key, the alternate key on `users` and the SuperAdmin-only permission `users.manage-class-access` (migration M4b `20261119114059_Identity_ClassAccess`, not applied locally). Backend: 669 unit tests passed (including the 2 review follow-up tests); integration: the relevant classes rerun after the follow-up passed 153, 0 failed (the complete suite was not rerun after the follow-up; its last complete run passed 956). **S4.3 (2026-11-20):** the class-access management API (`GET/PUT /api/v1/users/{id}/class-access`, SuperAdmin only; staff assignments and Students' approved access, audited in the same transaction) and the Student fields of `/me` and sign-in (owner decisions D-A–D-G); uncommitted, awaiting review (PROJECT_STATUS "S4.3"). backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **741 passed** (41 new; the layer tests included); integration **998 passed, 0 failed** (22 new cases; disposable Testcontainers); frontend format, i18n (692 keys, bn = en), ESLint and typecheck passed, `test:unit` **307 passed**; academic and Audit log e2e specs **166 passed, 2 skipped** (the designed mobile skips; stub API); real API `test:e2e:api` **31 passed, 0 failed, 0 skipped** (throwaway PostgreSQL and Redis; the AcademicAdmin's Class 9 assigned and restored through the API, D-G); `schema.ts` regenerated from the disposable API (205 lines added, none removed). S4 is not merged into `main` before S4.5 (D-F); S4.4 (the page) needs approval. **S4.2 (2026-11-19):** the real class scope (`ClassAccessService`) replaces the development implementation, which is deleted; committed as `0396248` and pushed 2026-11-20; at the time uncommitted; final review PASS WITH FOLLOW-UPS, follow-ups completed 2026-11-20; awaiting commit approval (PROJECT_STATUS "S4.2"). An AcademicAdmin now sees no class until assigned (owner decision D1); S4 is not merged into `main` before S4.3 (**superseded 2026-11-20 by owner decision D-F:** S4 is not merged into `main` until S4.5 is complete and verified). The S4.2 final review (PASS WITH FOLLOW-UPS) follow-ups M1, L1, L2, L3, L5 and the optional L4 are completed (the read-query account conditions are now checked against `AccountAccess.IsAllowed` for every status, deletion and a suspension end before, at and after a fixed time; a failed read keeps no scope; documentation, a test name and the using order corrected); backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **700 passed** (31 new); integration **976 passed, 0 failed** (18 new cases; disposable Testcontainers); frontend format, i18n, ESLint and typecheck passed, `test:unit` **307 passed**; academic and Roles e2e specs **216 passed** (stub API); real API `test:e2e:api` **31 passed, 0 failed, 0 skipped** (throwaway PostgreSQL and Redis, with the D3 fixture). The full frontend e2e suite was not rerun (no frontend source change). S4.3–S4.5 need approval. OB-59 and the Next.js upgrade were committed and pushed on `feature/ob59-role-delegation` (not merged).
- **Next owner steps:**
  1. ~~approve (or not) committing OB-59 and the Next.js upgrade~~ (committed `9713af4`, `150b708`; pushed); review S4.1 (S4.1a and S4.1b);
  2. review the reconciliation;
  3. decide OB-56 (sequence) and OB-17; (**OB-56 decided 2026-11-25:** Option B approved; OB-17 is still open)
  4. re-approve the revised S4.0 with OB-1, OB-2, OB-4 and OB-16;
  5. then authorize S4.1.

**Position on 2026-11-18:** S2 was closed on 2026-11-13. L1 (LZ-01, Academic Structure) is implemented: L1.1–L1.2b.1 (domain, migration M3, the admin API with Rules A and B) were accepted on 2026-11-13, and L1.3 (Admin › Academic structure) was accepted and closed on 2026-11-18. L1.4 (real-API verification on disposable infrastructure and the module documentation) was accepted on 2026-11-18 (independent review PASS WITH FOLLOW-UPS, no product defect), and **L1 was formally closed on 2026-11-18**. Its open follow-ups (L1.3 review: M2, L1–L8, I1, I3, N1–N6; L1.4 review: L1–L5, I1–I6; and the items below) are carried forward in `PROJECT_STATUS.md` ("L1 closure"). Student browsing and the Redis tree cache are not part of L1 (decision B4: after S4). Each of these needs separate approval:
- applying M2 and M3 (and now the OB-59 migration) to the local `learning_platform` database (with verified backups);
- ~~the Next.js security upgrade~~: done 2026-11-19 (16.4.6, uncommitted with OB-59);
- S4 (next by the approved order);
- committing the uncommitted L1 work;
- native review of the Bangla class labels, the test-duration optimization, `IAcademicTreeReader` (open follow-ups); the S4 composition test is done in S4.2.

Deferred L1.3 follow-ups: `PROJECT_STATUS.md` ("L1.3"). Details: `PROJECT_STATUS.md` ("L1: Academic Structure").

**Earlier position (2026-11-12):** S2.1 (SZ-03 backend; migration M1 applied locally), S2.2 (Admin › Roles & Permissions, verified against the real API), S2.3 (Audit Log Read API, SZ-07) and S2.4 (Admin › Audit log page, SZ-07, verified against the real API in D6) are completed and accepted. **S2.5b (SuperAdmin TOTP 2FA backend, SZ-08) was completed and accepted on 2026-11-12** (M2 tested on disposable databases only, not applied locally; no real enrollment). **S2.5c (the 2FA frontend, planned in §2d as S2.6 and pulled forward by the owner's instruction on 2026-11-12, plus the regenerated `schema.ts`) was completed and accepted on 2026-11-13:** verified against the test-only stub API only (not against the real API or a real SuperAdmin), M2 not applied locally, no enrollment or rollout. S2.6 delivered early through S2.5c (no remaining implementation); S2.7 (full CSP on API and frontend, security hardening) was completed on 2026-11-13; S2.8 (local real-API verification on disposable infrastructure) was completed and **S2 was closed on 2026-11-13**. Nothing further starts without separate explicit approval: L1 (next by the approved order); the separate Deployment Readiness milestone (HTTPS edge, Cloudflare, trusted proxy, HSTS sources, single-host layout, `upgrade-insecure-requests`); applying M2 to the original local database; real SuperAdmin enrollment; deployment or rollout (not approved; no production readiness claim). The S2.5–S2.8 split (S2.5 2FA backend, S2.6 2FA frontend, S2.7 full CSP and hardening, S2.8 real-API verification and S2 closure) and the S2.5 design decisions were approved on 2026-11-12 ([security-zone.md §2d](../modules/security-zone.md#2d-s25s28-split-and-s25-decisions-sz-08-approved-2026-11-12-design-only)); they settle the earlier SZ-08 decision items 8 (2FA flow), 10 (break-glass), 13 (other roles) and 15 (Zone 4: after S2), and item 9 (key encryption) was already fixed. Still open: item 14 beyond the verification endpoint (rate-limit scope), 11 (QR renderer: `qrcode-generator` 1.4.4, chosen in S2.5c and accepted 2026-11-13), 12 (full CSP: done in S2.7, enforced on API and frontend) and 16 (real-API verification, S2.8). Details: [PROJECT_STATUS.md](../../PROJECT_STATUS.md) "S2".

**Superseded 2026-11-25 (OB-56, Option B):** the approved order is now the reconciled plan in [module-roadmap.md](../modules/module-roadmap.md) §7 (R and C next, then D, E, F and H by their dependencies). Earlier record: **Confirmed approved order** ([module-roadmap.md](../modules/module-roadmap.md) §2–§3, [security-zone.md](../modules/security-zone.md) §1): **S1 (operational closure) → S2 → L1 → S4 → S3 → remaining Learning modules (L2–L9) → Subscription (P1–P5).**

| Milestone | Scope | Confirmed dependency |
|---|---|---|
| **S2** | SZ-03 role and permission management (permission tables, editable AcademicAdmin/Marketing mappings), SZ-07 audit log viewer and monitoring, SZ-08 mandatory SuperAdmin TOTP 2FA with recovery codes, full CSP, rate limiting. Then, **scheduled separately after S2 closure** (owner decision 2026-11-12), a minimal Zone 4 default-language settings page | S1. **Production go-live requires S2** |
| **L1** | LZ-01 Academic Structure: Class 5–12 → Subject → Chapter → Topic → Subtopic, bilingual translation tables, admin CRUD (student browsing and the Redis tree cache moved after S4 by decision B4); **formally closed 2026-11-18** | S2, F4 |
| **S4** | SZ-04 class and data-scope authorization: real `IClassAccessService`, `identity.user_class_access` → canonical `academic.classes`, student class assignment, 404 outside scope. **S4.0 decisions approved 2026-11-19** (security-zone §2e); complete 2026-11-23 (S4.1–S4.5); merged into `main` at `4ad8bc1` and migrated locally on 2026-11-23 | **L1** (needs `academic.classes`; no duplicate Class entity, D4) |
| **S3** | SZ-05 marketing hierarchy: `MarketingProfile` Layer 1/2, referral codes, Marketing Layer 1 invitations, Layer 1 → Layer 2, Students invited into assigned classes, attribution | **S4** (marketers invite students only into assigned classes) |

**Conflict with the order in the pause request:** the request listed "S2, S3 (SZ-05), SZ-04 class and data-scope foundation, L1". The approved documents put SZ-04 **after** L1 and S3 **after** SZ-04. A "class-scope foundation" before L1 is not in any approved document. **Recommendation:** keep the approved order. Any change needs an explicit decision by the project owner.

**Separately scheduled, not in the ordered roadmap (each needs a decision):** Admin › Users frontend (excluded from S1.7); account deletion; role changes; profile editing; manual unlocking; production email provider and outbox; Dockerfiles, CI, Hangfire; retention and cleanup jobs.
