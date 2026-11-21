# Next Steps (updated 2026-11-20: L1 merged; OB-59 and Next.js 16.4.6 pushed on their branch; revised S4.0 re-approved; S4.1, S4.2 and S4.3 committed and pushed; S4.4 implemented, uncommitted)

_First written at the S1 pause (2026-11-07); updated to the verified state of 2026-11-11. Every step needs the project owner's **fresh, explicit approval** before it starts. One step at a time: run it, report, wait. "Confirmed" = recorded in the approved documents or verified. "Recommendation" = a proposal that still needs approval. Full evidence for each step: [PROJECT_STATUS.md](../../PROJECT_STATUS.md), section "S1.8b"._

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
| C2 | Worker User Secrets lack the connection strings | Open. The Worker was not started in S1.8b (no S1 job) |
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

## 3. Future roadmap (do not start any of these without approval)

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
- **OB-59 and the Next.js 16.4.6 upgrade (2026-11-19):** implemented and validated on `feature/ob59-role-delegation`, **not committed, pushed or merged** (PROJECT_STATUS "OB-59"). Validation: backend 644 unit and 917 integration passed; frontend 306 unit; full e2e 817 passed, 0 failed, 5 known skips; real API 31 passed on throwaway PostgreSQL and Redis; production build and root `npm run check` passed. Migration `20261119050312_Identity_PermissionRoleEligibility` is **not applied** to the local database.
- **S4.4 (2026-11-20):** the SuperAdmin page `/admin/class-access` (owner decisions D-1–D-6): account search, staff assignments, Students' approval and revocation, stored versus effective classes (decided by the server, `effectiveClassIds`), the Student's declared and primary class (`student`), confirmation only for removals; follow-ups L1 (nullable OpenAPI references) and L2 (stub `/me`) resolved; uncommitted, awaiting review (PROJECT_STATUS "S4.4"). final verification after the review follow-ups (2026-11-21): backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **754 passed**; integration **1005 passed, 0 failed** (disposable Testcontainers; a first run lost the connection to the `MigrationSafetyTests` container under parallel load, 2 failures in 1 ms each; that class passed alone, and the complete suite then passed with nothing else running); frontend format, i18n (11 namespaces, 781 keys, bn = en), ESLint and typecheck passed, `test:unit` **332 passed**; the complete stub e2e suite **880 passed, 1 failed, 5 skipped** (the designed device-specific skips; the failure was the unchanged `smoke.spec.ts` link crawler exceeding its 30 s timeout on a slow run, which then passed alone, 49 passed and 3 designed skips; the class-access and accessibility specs passed on desktop and mobile, including the invitation-pending, running-lockout, both-together and ended-lockout labels); real API `test:e2e:api` **32 passed, 0 failed, 0 skipped** (throwaway PostgreSQL and Redis; the page used against the real API, the server's scope checked; afterwards no staff assignment and no approved Student class remained, and the audit log shows exactly the page's changes and their restore). Logs: the session's `s44/final` folder. Review follow-ups M1 (invitation-pending wording, D-D statement corrected), L1 (lockout wording) and L2 (schema-filter comment) are fixed; the native Bangla review is still pending before S4.5. Known limitation: the academic stub has no class scope (D-6). Deferred: the Student "My class" card (D-3). Next: S4.5 (final verification and closure), which needs approval; S4 is not merged into `main` before S4.5 (D-F). **S4.3** is committed as `44d715d` and pushed.
- **S4.1 (2026-11-19):** the revised S4.0 was re-approved with OB-1, OB-2, OB-4 and OB-16. The Student declared-class foundation (`student_profiles.declared_class_id`, migration `20261119111027_Identity_StudentDeclaredClass`) is implemented on `feature/s4-student-class-access` (S4.1a; committed with S4.1b as `eb4a5ac` and pushed). Backend: 647 unit and 926 integration tests passed at S4.1a. The migration is not applied locally. **S4.1b (2026-11-19):** the rest of M4 is implemented on the same branch (committed as `eb4a5ac` and pushed): `user_class_access`, `student_class_access`, the primary class with its deferred database key, the alternate key on `users` and the SuperAdmin-only permission `users.manage-class-access` (migration M4b `20261119114059_Identity_ClassAccess`, not applied locally). Backend: 669 unit tests passed (including the 2 review follow-up tests); integration: the relevant classes rerun after the follow-up passed 153, 0 failed (the complete suite was not rerun after the follow-up; its last complete run passed 956). **S4.3 (2026-11-20):** the class-access management API (`GET/PUT /api/v1/users/{id}/class-access`, SuperAdmin only; staff assignments and Students' approved access, audited in the same transaction) and the Student fields of `/me` and sign-in (owner decisions D-A–D-G); uncommitted, awaiting review (PROJECT_STATUS "S4.3"). backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **741 passed** (41 new; the layer tests included); integration **998 passed, 0 failed** (22 new cases; disposable Testcontainers); frontend format, i18n (692 keys, bn = en), ESLint and typecheck passed, `test:unit` **307 passed**; academic and Audit log e2e specs **166 passed, 2 skipped** (the designed mobile skips; stub API); real API `test:e2e:api` **31 passed, 0 failed, 0 skipped** (throwaway PostgreSQL and Redis; the AcademicAdmin's Class 9 assigned and restored through the API, D-G); `schema.ts` regenerated from the disposable API (205 lines added, none removed). S4 is not merged into `main` before S4.5 (D-F); S4.4 (the page) needs approval. **S4.2 (2026-11-19):** the real class scope (`ClassAccessService`) replaces the development implementation, which is deleted; committed as `0396248` and pushed 2026-11-20; at the time uncommitted; final review PASS WITH FOLLOW-UPS, follow-ups completed 2026-11-20; awaiting commit approval (PROJECT_STATUS "S4.2"). An AcademicAdmin now sees no class until assigned (owner decision D1); S4 is not merged into `main` before S4.3 (**superseded 2026-11-20 by owner decision D-F:** S4 is not merged into `main` until S4.5 is complete and verified). The S4.2 final review (PASS WITH FOLLOW-UPS) follow-ups M1, L1, L2, L3, L5 and the optional L4 are completed (the read-query account conditions are now checked against `AccountAccess.IsAllowed` for every status, deletion and a suspension end before, at and after a fixed time; a failed read keeps no scope; documentation, a test name and the using order corrected); backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **700 passed** (31 new); integration **976 passed, 0 failed** (18 new cases; disposable Testcontainers); frontend format, i18n, ESLint and typecheck passed, `test:unit` **307 passed**; academic and Roles e2e specs **216 passed** (stub API); real API `test:e2e:api` **31 passed, 0 failed, 0 skipped** (throwaway PostgreSQL and Redis, with the D3 fixture). The full frontend e2e suite was not rerun (no frontend source change). S4.3–S4.5 need approval. OB-59 and the Next.js upgrade were committed and pushed on `feature/ob59-role-delegation` (not merged).
- **Next owner steps:**
  1. ~~approve (or not) committing OB-59 and the Next.js upgrade~~ (committed `9713af4`, `150b708`; pushed); review S4.1 (S4.1a and S4.1b);
  2. review the reconciliation;
  3. decide OB-56 (sequence) and OB-17;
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

**Confirmed approved order** ([module-roadmap.md](../modules/module-roadmap.md) §2–§3, [security-zone.md](../modules/security-zone.md) §1): **S1 (operational closure) → S2 → L1 → S4 → S3 → remaining Learning modules (L2–L9) → Subscription (P1–P5).**

| Milestone | Scope | Confirmed dependency |
|---|---|---|
| **S2** | SZ-03 role and permission management (permission tables, editable AcademicAdmin/Marketing mappings), SZ-07 audit log viewer and monitoring, SZ-08 mandatory SuperAdmin TOTP 2FA with recovery codes, full CSP, rate limiting. Then, **scheduled separately after S2 closure** (owner decision 2026-11-12), a minimal Zone 4 default-language settings page | S1. **Production go-live requires S2** |
| **L1** | LZ-01 Academic Structure: Class 5–12 → Subject → Chapter → Topic → Subtopic, bilingual translation tables, admin CRUD (student browsing and the Redis tree cache moved after S4 by decision B4); **formally closed 2026-11-18** | S2, F4 |
| **S4** | SZ-04 class and data-scope authorization: real `IClassAccessService`, `identity.user_class_access` → canonical `academic.classes`, student class assignment, 404 outside scope. **S4.0 decisions approved 2026-11-19** (security-zone §2e); implementation not started | **L1** (needs `academic.classes`; no duplicate Class entity, D4) |
| **S3** | SZ-05 marketing hierarchy: `MarketingProfile` Layer 1/2, referral codes, Marketing Layer 1 invitations, Layer 1 → Layer 2, Students invited into assigned classes, attribution | **S4** (marketers invite students only into assigned classes) |

**Conflict with the order in the pause request:** the request listed "S2, S3 (SZ-05), SZ-04 class and data-scope foundation, L1". The approved documents put SZ-04 **after** L1 and S3 **after** SZ-04. A "class-scope foundation" before L1 is not in any approved document. **Recommendation:** keep the approved order. Any change needs an explicit decision by the project owner.

**Separately scheduled, not in the ordered roadmap (each needs a decision):** Admin › Users frontend (excluded from S1.7); account deletion; role changes; profile editing; manual unlocking; production email provider and outbox; Dockerfiles, CI, Hangfire; retention and cleanup jobs.
