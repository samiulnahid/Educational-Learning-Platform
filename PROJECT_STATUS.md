# Project Status

_Last updated: 2026-12-27 (**L9a (2026-12-22, follow-ups 2026-12-23, PR #26 review fixes 2026-12-24): Student tools and learning dashboard (owner decisions 2026-12-22): bookmarks (lessons, practice quizzes, tests) and private lesson notes under `/api/v1/me/bookmarks` and `/api/v1/me/notes`, `GET /api/v1/me/tests/upcoming`, the `/student/bookmarks` and `/student/notes` pages and the updated `/student` dashboard; migration `20261222004144_StudentTools_BookmarksNotes` (tested on disposable databases only); implemented and verified on `feature/l9a-student-tools-dashboard` (worktree `Educational-Learning-Platform-l9a`, from `main` at `7632c73`); committed as `0e9de6c` with the review fixes in `880961c` and the status documentation in `9983191`; merged into `main` by PR #26 at `5595b2a` (2026-12-26); see "L9a" below.** Before that, **L8a merged into `main` by PR #25 at `7632c73`.** Earlier: **L8a (2026-12-20): My mistakes and revision practice (owner decisions 1–9): `GET /api/v1/me/mistakes/summary`, `/me/mistakes`, revision attempts under `/me/revision-attempts`; `/student/mistakes` and `/student/revision-attempts/{id}`; migration `20261220130718_Assessment_Revision` (tested on disposable databases only); implemented and verified on `feature/l8a-mistakes-revision` (worktree `Educational-Learning-Platform-l8a`, from `main` at `2cfb516`), committed locally, NOT pushed.** Before that, **L7a (2026-12-20): Student results and progress (D1–D6), merged into `main` by PR #24 at `2cfb516` (commits `19540e2`, `d7d0cc1`).** Before that: **L3.2b-1 (2026-12-19): Student video playback (owner decisions P1–P5): Students see published video lessons, never as a free preview; with an active entitlement `POST /api/v1/me/content/items/{itemId}/video-playback` gives a 10-minute address opened in a new tab; rate limits 5 per lesson and 20 per Student per minute; metadata-only audit; implemented and verified on `feature/l3-2b-1-student-video-playback` (worktree `Educational-Learning-Platform-l3-2b1`, from `main` at `35bb93a`); NOT committed; no migration; no Cloudflare call; see "L3.2b-1" below and `docs/modules/content-governance.md` §16.** Earlier, **Cloudflare Stream DEFERRED (2026-12-19): no paid Stream storage purchased, no real Cloudflare call, O3 not approved; development and tests use the fake provider; a Cloudflare token from an appsettings file now stops the host; committed on `feature/l3-2a-fake-provider-readiness` as `69a2754` and `3fc9b45` and merged into `main` by PR #22 at `35bb93a`; NOT deployed; see `docs/modules/content-governance.md` §15.12.** Earlier, **L3.2a B2 (2026-12-19): Worker video status synchronization (owner decisions D1–D4) and the backup-verification trigger fix, merged into `main` by PR #21 at `90822e5` (commits `85751be` and `f5aa689`); migration `20261219104252_Content_VideoStatusSync` applied to no persistent database; grant scripts PROPOSED, not deployed; no Cloudflare call; see "L3.2a" below and `docs/modules/content-governance.md` §15.11.** Earlier, B1 was merged into `main` by PR #20 at `f29ad44`. Earlier, **L3.2a (2026-12-19): Cloudflare Stream integration DESIGN approved (decisions A1–A11, provisional USD 10/month development and testing budget for planning only); batch B1 (Cloudflare provider and resumable tus upload, with the owner's five Cloudflare design corrections and `tus-js-client` 4.3.1) implemented and verified on `feature/l3-2a-b1-cloudflare-upload` (worktree `Educational-Learning-Platform-l3-2a`, from `origin/main` at `c7f00d7`) with stubbed Cloudflare answers and the fake provider; NOT committed, pushed or merged; no migration; no Cloudflare account, credential, resource or paid service created or used; see "L3.2a" below and `docs/modules/content-governance.md` §15.** Earlier, **L3.1 (2026-12-18): provider-independent video lessons (owner decisions D1–D3), committed as `24da48e` and merged into `main` by PR #19 on 2026-12-19 (merge commit `c7f00d7`); NOT deployed; migration `20261218124144_Content_Videos` NOT applied to any persistent database; `grant-m1-api.PROPOSED.sql` and `grant-g1-6-worker.PROPOSED.sql` NOT deployed; no Cloudflare integration; see "L3.1" below and `docs/modules/content-governance.md` §14.** Earlier, **L2.1 (2026-12-17): lesson kinds, audited lesson order and Student files, merged into `main` by PR #18 on 2026-12-18 (merge commit `92257b2`; commits `7bb9956` and `72ee7aa`); NOT deployed; migration `20261217172958_Content_LessonStructure` NOT applied to any persistent database; see "L2.1" below and `docs/modules/content-governance.md` §13.** Earlier, **L6.3 (2026-12-15): CQ Student answering and manual grading (owner decisions L6-D12, L6-D13, L6-D16 to L6-D20; L6-D14 deferred), implemented and verified on `feature/l6-3-cq-answering-grading` (worktree `Educational-Learning-Platform-l6-3`, from `origin/main` at `3d99a83`); NOT committed, pushed or merged; migration `20261215063011_Assessment_CqGrading` NOT applied to any persistent database; `grant-m1-api.PROPOSED.sql` NOT deployed; see "L6.3" below and `docs/modules/content-governance.md` §12.** Earlier, **L6.2 (2026-12-15): CQ authoring (owner decision L6-D11), merged into `main` by PR #16 (merge commit `3d99a83`); NOT deployed; see "L6.2" below and `docs/modules/content-governance.md` §11.** Earlier, **L6.1 (2026-12-15): timed and scheduled MCQ tests, merged into `main` by PR #15 (merge commit `7be6a6f`; commits `17f8076` and `0535a84`); NOT deployed; migration `20261214193351_Assessment_Tests` NOT applied to any persistent database; `grant-m1-api.PROPOSED.sql` NOT deployed; see "L6.1" below and `docs/modules/content-governance.md` §10.** Earlier, **L4 + L5 (2026-12-14): MCQ question bank and practice quizzes, implemented and verified on `feature/l4-l5-question-bank-practice` (worktree `Educational-Learning-Platform-l4-l5`, from `origin/main` at `c49d750`); NOT committed, pushed or merged; migration `20261214093204_Assessment_QuestionBank` NOT applied to any persistent database; see "L4 + L5" below and `docs/modules/content-governance.md` §9.** Earlier, **C.2 (2026-12-14): Student published-content reading with free preview lessons, implemented and verified on `feature/c2-student-content-preview` (worktree `Educational-Learning-Platform-c2-preview`, from `main` at `6096edc`); NOT committed, pushed or merged; migration `20261214065352_Content_Preview` NOT applied to any persistent database; see "C.2" below and `docs/modules/content-governance.md` §8.** Earlier, **OB-61 (2026-12-10): content-version files, the R2 store, object tracking and the hourly cleanup; PR #7 merged into `main` at `7366b6e` (feature commits `f10576d`, `f4bbba1`); verified 1877 passed, 0 failed, 6 skipped (the live R2 smoke tests L1–L6); merged but NOT deployed; see "OB-61" below and `backend-architecture.md` §8.1.16.** Earlier, **M1b (2026-12-05): the API's least-privilege database grants are implemented and verified as a **proposal** (`database/scripts/roles/grant-m1-api.PROPOSED.sql`, PROPOSED / NOT APPROVED FOR DEPLOYMENT) on `feature/m1-api-grants` (from `main` at `760f309`); the role and class row locks became transaction-scoped advisory locks (D2); later merged as PR #6 (`a030594`), not deployed; see `backend-architecture.md` §8.1.15.** Earlier, **G1-6a (2026-12-04): the Worker's least-privilege database grants are designed and tested as a **proposal** (`database/scripts/roles/grant-g1-6-worker.PROPOSED.sql`, PROPOSED / NOT APPROVED FOR DEPLOYMENT) on `feature/g1-6-worker-grants` (from `main` at `97b7830`); implemented, verified and committed (`f9ecdff`, status docs `af8c02a`), pushed to `origin/feature/g1-6-worker-grants` (the remote branch was last verified at `af8c02a` before this documentation update); PR #5 (base `main`) later merged (`760f309`), not deployed; final grants remain M2; see `backend-architecture.md` §8.1.14.** Earlier, **G1 finding N1 (2026-12-04): the Worker's localization refresh is read-only; implemented and verified on `feature/g1-n1-worker-localization-readonly` (created from `main` at `b89cb65`); committed as `1126686` (`fix(worker): make localization refresh read-only`); merged into `main` via PR #3 (merge commit `65fe8dc`); not deployed; see "G1 Email Outbox milestone, slice S4b-1" (N1).** Earlier: **G1 Email Outbox milestone, slice S4b-1 (Hangfire scheduling) implemented and verified 2026-12-04 under the owner's explicit authorization of the same day, in the separate worktree `D:\My Dream\Educational-Learning-Platform-g1-s4b` on `feature/g1-s4b-hangfire-integration` (created from `main` at `b248987`); committed as `1d5c341f4d31f826e772ecba44cae78c089d18d1` (`feat(worker): integrate Hangfire outbox dispatch`, parent `b248987`); feature branch pushed to `origin`; fast-forward merged into local `main` (no merge commit); the documentation commit `5e855bd` followed; `main` pushed to `origin/main` with a normal fast-forward push (`b248987..5e855bd`, no force); local `main` and `origin/main` both at `5e855bd` and in sync; disposable Testcontainers only; nothing run against the Development database; see "G1 Email Outbox milestone, slice S4b-1".** Earlier: **G1 Email Outbox milestone, slice S4a (Worker host hardening) implemented and verified 2026-12-03 on `feature/g1-s4-worker-host` under the owner's authorization of the same day; committed on that branch as `abc4c97220513da9a4120d5fa9fff8addd1e4d13` (`feat(notification): harden worker host for G1 S4a`, parent `f28d488`) with the status-documentation commit `ddaabe30113aec57187e03aae41d2d47e3d08dfc`; the branch was pushed to `origin` and then fast-forward merged into local `main` at `ddaabe3`; `main` was then pushed to `origin/main` on 2026-12-04 (GitHub `main` verified at `364c744` after the push); no migration; S4 not complete (S4b scheduling blocked); see "G1 Email Outbox milestone, slice S4a".** Earlier, 2026-12-03: **G1 Email Outbox milestone, slice S3 (full-jitter backoff, the two configurable retry delays within G1-4, in-process metrics) implemented and verified 2026-12-03 under the owner's authorization of the same day; committed as `0f8eba4b4b2026f2669591fdbfd18f3a176a03bc` (`feat(notification): implement G1 outbox S3`, parent `e55cb63`) and pushed to `origin/main` without force, local `main` and `origin/main` synchronized; S3 has no migration; see "G1 Email Outbox milestone, slice S3".** Earlier, 2026-12-03: **G1 Email Outbox milestone, slice S2 (dispatcher core) implemented 2026-12-03 under the owner's authorization of the same day; committed as `802838dd1842e1ffb444e61d53d0d368d483d02f` (`feat(notification): implement G1 outbox S2 dispatcher`, parent `12830d9`) and pushed to `origin/main` without force, local `main` and `origin/main` synchronized; its migration `20261203104514_Notification_Dispatch` applied only to disposable test containers, not to the local Development database; nothing schedules the dispatcher (S4); see "G1 Email Outbox milestone, slice S2".** Earlier, 2026-12-01: **G1 Email Outbox milestone, slice S1 (outbox persistence and payload protection) implemented 2026-12-01, committed as `8b56c76` and pushed to `origin/main`; its migration is not applied to the local Development database (only disposable test containers); review corrections M1, M2 and Option B applied; documentation committed and pushed on top of it; S2 not started and not authorized; see "G1 Email Outbox milestone, slice S1".** Earlier, 2026-11-30: **G1 Email Outbox milestone (not the S2.8 deployment decision G1): the owner approved the technical design directions (G1-1 and G1-5 to G1-7 updated, G1-9 to G1-18 added) and the dead-letter lifecycle (a dead letter keeps its encrypted payload only while re-drive is possible), at-least-once delivery with duplicates as a known residual risk, dispatch-time token validity and recipient lookup, a Worker recurring job with no production dashboard, a privileged Hangfire schema install, and read-only Worker key access. `EmailSent` keeps meaning "delivered" until a separate approval; no contract change and no implementation are authorized; open decisions and production dependencies are in `docs/architecture/backend-architecture.md` §8.1.5–8.1.6**). Earlier on 2026-11-30: (**G1 email outbox: owner design directions approved for documentation and planning only (encrypted token-only payloads with purge; Hangfire in the Worker with the outbox as the retry authority; 8 attempts, jittered backoff from 1 minute to 1 hour, never past expiry; audited SuperAdmin re-drive; a least-privilege Worker role; queued response semantics later; system audit actor with OB-60). Implementation is not approved; metadata retention (roadmap G4) and OB-60 stay open; further decisions are listed in `docs/architecture/backend-architecture.md` §8.1**). Earlier on 2026-11-30: (**C0 repository transaction guard: content writes now check for a transaction before any SQL starts (previously an `UPDATE` could commit before the guard threw); committed and pushed to GitHub `main` as `de48b9c` (`fix(content): enforce transaction guard before writes`); `ContentApiTests` 47 of 47**; see "C0: Content governance" → "Repository transaction guard"). Earlier on 2026-11-30: (**C0 frontend hardening: Defect B (request bodies hold only contract fields), Restore hidden on archived items, and the Defect A findings L1–L3, committed and pushed as `a20f2b3` (`fix(content): harden frontend content workflows`); content unit tests 33 of 33 and the mocked content-workflow spec 24 of 24; the C0 real-API spec was not rerun**; see "C0: Content governance" → "Frontend hardening"). Earlier on 2026-11-30: (**Full real-API E2E: `npm run test:e2e:api` passed 50 of 50 (0 failed, 0 skipped; one run, 1 worker, 0 retries) on a disposable stack with fake accounts, with the sign-in fix `0364e6f`, committed and pushed (local `main`, `origin/main` and GitHub `main` at `0364e6f`)**; see "C0: Content governance" → "Full real-API E2E suite"). Earlier on 2026-11-30: (**Shared real-API disposable-target guard: every authenticated real-API spec must pass it before sign-in or writes; guard unit tests 32 passed, 0 failed, 0 skipped; committed in `ecd2419`; the complete `test:e2e:api` suite has not been run after this change**; see "C0: Content governance" → "Shared real-API disposable-target guard"). Earlier on 2026-11-30: (**C0 L1-delete-versus-content-create race: a deterministic concurrency test (8 cases: Subject, Chapter, Topic and Subtopic, each lock order) passes with the whole `ContentApiTests` class, 37 passed, 0 failed, 0 skipped, on disposable Testcontainers; committed in `156e7fd`; the database-level delete-side guard is still an open owner decision**; see "C0: Content governance" → "L1 delete versus content create"). Earlier on 2026-11-30: (**C0 targeted backend coverage: two new `ContentApiTests` tests (Student and Marketing 403 on all 13 content endpoints; the retired-edition refusal of publish and restore) pass with the whole class, 29 passed, 0 failed, 0 skipped, on disposable Testcontainers; the tests are committed in `1605679`**; see "C0: Content governance" → "Targeted authorization and edition coverage"). Earlier on 2026-11-30: (**C0 real-API browser E2E: the isolated run of `frontend/tests/e2e/integration/real-api-content.spec.ts` passed 8 of 8 on a disposable stack; the spec is committed in `5bdda6a` (`test(content): add isolated real-api content coverage`)**; see "C0: Content governance" → "Real-API E2E, isolated"). Also recorded: the C0 Defect A fix, committed and pushed as `ce08f44` (2026-11-29), with its previously reported verification ("C0: Content governance" → "Defect A"). Previous update: 2026-11-29 (**C0 content governance committed and pushed (`52532ae`); its migration `Content_Initial` applied to the development database after the verified pre-C0 backup; the Development API starts and is healthy**; see "C0: Content governance"). Previous update: 2026-11-28 (**Student academic browsing, the first slice of workstream C, is implemented and verified: C.1a (backend API), C.1c (frontend) and C.1d (final verification). Committed on `feature/s4-student-class-access` (`052a6cc`, `97f13af`, `8a4c803`; PR #2) and merged into `main` through PR #2 on 2026-11-28 (merge commit `a7212dc`). C.1b (the Redis cache, decision B4) is implemented and verified on 2026-11-28, uncommitted, and off by default; free preview lessons are not started** (see "Student academic browsing" below). Earlier, 2026-11-23: **post-S4 reconciliation: S4 (SZ-04) is complete and, with OB-59 and the Next.js 16.4.6 upgrade, merged into `main` at `4ad8bc1`; migrations M2, M3, OB-59, M4a and M4b are applied to the local `learning_platform` database (9 migrations, 0 pending) after a verified backup; the full backend run before the merge and the targeted, frontend, mocked E2E and isolated real-API runs after the merge and migrations all passed** (see "Post-S4 merge" below); D-1 closed by the owner's waiver of the native-speaker review, not a native-speaker approval; **OB-56 approved on 2026-11-25 (Option B): the reconciled plan in roadmap §7 is the approved order; R (registration) and C (content) are the next workstreams** (see "OB-56" below); R has not started, and in C only Student academic browsing has been done (2026-11-25 to 2026-11-27). Milestone history: S4 ("S4" below), OB-59, L1 (closed 2026-11-18), S2 (closed 2026-11-13), S1 (operationally closed 2026-11-11), F4 and the Foundation, each in its section below)_

## Status Summary

This file records the **actual** state of the project, not the empty-folder template in Master Instruction §1.3 (see "Master Instruction saved" below).

| Area (Master Instruction §1.3 / Part 17) | Status |
|---|---|
| Project | Educational Learning Platform (`LearningPlatform`) |
| Master Instruction | Created and verified: `docs/MASTER_INSTRUCTION.md` |
| Current phase | **L9a Student tools and learning dashboard merged into `main` by PR #26 at `5595b2a` (2026-12-26; commits `0e9de6c`, review fixes `880961c`, status documentation `9983191`; implemented 2026-12-22, final verification 2026-12-23, review fixes 2026-12-24; branch `feature/l9a-student-tools-dashboard`); see "L9a" below.** Before that, **L8a My mistakes and revision practice merged into `main` by PR #25 at `7632c73`.** Earlier: **L8a My mistakes and revision practice implemented, verified and committed locally, NOT pushed (2026-12-20; branch `feature/l8a-mistakes-revision`); see "L8a" below.** Before that, **L7a Student results and progress merged into `main` by PR #24 at `2cfb516` (2026-12-20); see "L7a" below.** Before that, **L3.2b-1 Student video playback (2026-12-19).** Earlier, **L3.2a Cloudflare Stream integration: design approved (2026-12-19); batch B1 merged by PR #20 at `f29ad44`; batch B2 (Worker status synchronization) merged by PR #21 at `90822e5`; B3 not started; Cloudflare Stream itself deferred (no paid storage, O3 not approved; development uses the fake provider, §15.12); see "L3.2a" below.** Earlier, **L3.1 provider-independent video lessons merged, not deployed (2026-12-19): PR #19 merged into `main` at `c7f00d7`; see "L3.1" below.** Earlier, **L2.1 lesson kinds, lesson order and Student files merged, not deployed (2026-12-18): PR #18 merged into `main` at `92257b2`; see "L2.1" below.** Earlier, **L6.3 CQ answering and grading implemented, not committed (2026-12-15); see "L6.3" below.** Earlier, **L6.2 CQ authoring merged, not deployed (2026-12-15): PR #16 merged into `main` at `3d99a83`; see "L6.2" below.** Earlier, **L6.1 merged, not deployed (2026-12-15): PR #15 merged into `main` at `7be6a6f`; see "L6.1" below.** Earlier, **OB-61 merged, not deployed (2026-12-10): PR #7 merged into `main` at `7366b6e` (feature commits `f10576d`, `f4bbba1`); the deployment prerequisites are listed under "OB-61" below.** Earlier, **G1-6a (2026-12-04): the Worker's least-privilege database grants are designed and tested as a **proposal** (`database/scripts/roles/grant-g1-6-worker.PROPOSED.sql`, PROPOSED / NOT APPROVED FOR DEPLOYMENT) on `feature/g1-6-worker-grants` (from `main` at `97b7830`); implemented, verified and committed (`f9ecdff`, status docs `af8c02a`), pushed to `origin/feature/g1-6-worker-grants` (the remote branch was last verified at `af8c02a` before this documentation update); PR #5 (base `main`) later merged (`760f309`), not deployed; final grants remain M2; see `backend-architecture.md` §8.1.14.** **Done (2026-12-04): G1 finding N1: the Worker's localization refresh is read-only; implemented and verified on `feature/g1-n1-worker-localization-readonly` (created from `main` at `b89cb65`); committed as `1126686` (`fix(worker): make localization refresh read-only`); merged into `main` via PR #3 (merge commit `65fe8dc`); not deployed; see "G1 Email Outbox milestone, slice S4b-1" (N1).** **Current (2026-12-04): G1 Email Outbox slice S4b-1 (Hangfire scheduling of the outbox dispatch) is implemented and verified, committed as `1d5c341` on `feature/g1-s4b-hangfire-integration` (feature branch pushed), fast-forward merged into local `main`; `main` pushed; local `main` and `origin/main` now both at `65fe8dc` (after the N1 merge, PR #3) and in sync; see "G1 Email Outbox milestone, slice S4b-1".** **Earlier (2026-12-03): G1 Email Outbox slice S4a (Worker host hardening) is implemented, verified, committed as `abc4c97`, fast-forward merged into local `main` at `ddaabe3` (feature branch pushed and kept), `main` pushed to `origin/main` on 2026-12-04 (GitHub `main` verified at `364c744` after the push); S4b (scheduling) is blocked on G1-18 and G1-14; see "G1 Email Outbox milestone, slice S4a".** **Earlier (2026-12-03): G1 Email Outbox slice S3 (backoff, configuration and metrics) is implemented, verified, committed as `0f8eba4b4b2026f2669591fdbfd18f3a176a03bc` (parent `e55cb63`) and pushed to `origin/main` (local `main` and `origin/main` synchronized); S3 has no migration; see "G1 Email Outbox milestone, slice S3".** **Earlier (2026-12-03): G1 Email Outbox slice S2 (dispatcher core) is implemented, verified, committed as `802838dd1842e1ffb444e61d53d0d368d483d02f` (parent `12830d9`) and pushed to `origin/main` (local `main` and `origin/main` synchronized); its migration is not applied to the local Development database; see "G1 Email Outbox milestone, slice S2".** **Earlier (2026-12-01): before the S1 commits, HEAD and `origin/main` were `b285455` (`docs(email): finalize G1 outbox design decisions`), after `2ce5085` (`docs(email): record approved G1 outbox design`), `bba22fe` (`docs(content): record transaction guard push status`) and `5d8b62e` (`docs(content): record transaction guard hardening`), all documentation only. G1 Email Outbox slice S1 is committed as `8b56c76` (`feat(notification): implement G1 outbox S1`) with its documentation in the next commit (`docs(notification): record G1 outbox S1 completion`), both pushed to `origin/main`; its migration is not applied to the local Development database; see "G1 Email Outbox milestone, slice S1".** **Earlier (2026-11-30): the latest commit was `de48b9c` (`fix(content): enforce transaction guard before writes`; the backend content repository and its integration tests only; committed and pushed to GitHub `main`, followed by its documentation commit `5d8b62e`), after `d84d693` (`docs(content): record C0 frontend hardening`), `a20f2b3` (`fix(content): harden frontend content workflows`; frontend code, messages and tests only), `59c0a19` (`docs: reconcile full real API verification status`), `0364e6f` (`test(e2e): keep real API sign-ins within rate limits`; test code and the frontend README only), `0253ee1` (`docs: update project status and next steps`) and `ecd2419` (`test(e2e): guard authenticated real API specs`, the shared real-API disposable-target guard; test code and the frontend README only). The latest production code commit is `de48b9c` (backend repository only); before it, `a20f2b3` (frontend only) and `ce08f44` (`fix(content): prevent stale draft editor overwrites`, the C0 Defect A fix), followed only by test and documentation commits: the C0 real-API spec in `5bdda6a`, the C0 backend tests in `1605679` and `156e7fd`, the shared guard in `ecd2419`, the sign-in budget fix in `0364e6f`, and documentation commits (see "Source control"). C0 (content governance) was implemented, committed and pushed in `52532ae` (2026-11-29), and its migration is applied locally (10 migrations, 0 pending); C.1b (the Student browsing Redis cache) is committed and pushed as `5c039d0` (its parent) and off by default; see "C0: Content governance".** **As of 2026-11-27: Phase 0 (Foundation), S1, S2 and S4 (SZ-04, completed 2026-11-23) are complete and L1 is closed; all of them are in `main` (`4ad8bc1`; S4 and OB-59 merged on 2026-11-23); the approved order is the reconciled plan (OB-56, approved 2026-11-25). Student academic browsing, the first slice of workstream C (C.1a backend, C.1c frontend, C.1d verification), is implemented and verified. Committed on `feature/s4-student-class-access` (`052a6cc`, `97f13af`, `8a4c803`; PR #2) and merged into `main` through PR #2 on 2026-11-28 (merge commit `a7212dc`). C.1b (the Redis cache) is implemented and verified on 2026-11-28, since committed and pushed as `5c039d0`, and off by default; free preview lessons are not started; no other new module has started.** Dated record: **Phase 0 (Foundation) is completed, and the Phase 1 Security core milestone S1 is operationally closed (2026-11-11).** **S2 (SZ-03/07/08) was closed on 2026-11-13** (S2.1–S2.8 completed and accepted; Deployment Readiness is a separate milestone): S2.1a (permission catalog schema) completed and accepted 2026-11-11; S2.1b (stored permissions resolved on every request) accepted 2026-11-12; S2.1c (role-permission endpoints) accepted 2026-11-12; **S2.2 (Admin › Roles & Permissions, S2.2a–S2.2e) completed and accepted 2026-11-12**, including migration M1 applied locally and the real-API verification; **S2.3 (Audit Log Read API) completed and accepted 2026-11-12**; **S2.4 (Admin › Audit log page) completed and accepted 2026-11-12**, including the D6 real-API verification; **S2.5b (SuperAdmin TOTP 2FA backend) completed and accepted 2026-11-12**, with the security-review corrections H1, M1 and L1–L3; **S2.5c (the 2FA frontend, planned in security-zone §2d as S2.6 and pulled forward by the owner's instruction) completed and accepted 2026-11-13** (stub API only: not verified against the real API or a real SuperAdmin; M2 not applied locally; no real enrollment or rollout); S2.6 (as numbered in §2d) was delivered early through S2.5c, with no remaining implementation; **S2.7 (full CSP on API and frontend, security hardening) completed 2026-11-13** (steps 1–3 accepted, step 4 documentation and acceptance review done); S2.8 and the later milestones have not started. History: F0–F3, Step 5 and S1-00 (architecture) are done and approved. **F4 Localization Foundation completed (F4.1–F4.6, 2026-11-04):** all six phases reviewed, approved and committed. **S1 (Security Zone) implementation closed 2026-11-07** (S1.1–S1.8 approved; **S1 operationally closed 2026-11-11**, after S1.8b A1–A6, with the owner's approval): S1-00 readiness audit and decisions S1-A–S1-K approved (2026-11-05); **S1.1 (identity persistence and Data Protection) completed 2026-11-05:** implemented, verified, and its migration applied to the local database. **S1.2 (SuperAdmin bootstrap and audit write path) completed 2026-11-05** (reviewed and approved). **S1.3 (authentication API) completed 2026-11-05** (S1.3a–S1.3g; all verification passed). **S1.4 (account tokens, email, password reset, invitations) completed 2026-11-06** (S1.4a–S1.4e approved; S1.4f approved); **S1.5 (user management) completed 2026-11-06** (approved). **S1.6 (sessions and account security) completed 2026-11-06** (approved). **S1.7 (frontend authentication) completed 2026-11-07 (approved):** S1.7a (frontend authentication foundation), S1.7b (login, session resume, panel guards, user menu and sign-out), S1.7c (forgot password, password reset, invitation acceptance, with the shared request-time fix) and S1.7d (Profile › Security, with the 24-hour time format) all approved; the planned S1.7e/S1.7f were folded into them. **S1.8 (hardening) completed 2026-11-07 (approved):** database-ordered multi-session locking for sign-in and sign-out, minimal security headers, `application/problem+json` for every error, replaced session ids in `auth.sign_in`. **S1.8b** (verification against the real API): **A1 completed 2026-11-07** (verified backup and disposable restore test, migration SQL for review); **A2–A5 completed 2026-11-11** (local migration, SuperAdmin bootstrap, API checks with the T7 security-header fix, signed-in browser checks); **A6 completed 2026-11-11** (final verification and documentation; V1–V7 PASS). **S1 operationally closed 2026-11-11** (approved by the owner). |
| Monorepo foundation (F0) | **Completed.** `frontend/`, `backend/`, `database/`, `infrastructure/`, `docs/`, root files and architecture docs exist. |
| Backend foundation (F1) | **Completed.** 8 projects, Clean Architecture references, DI, EF Core + Npgsql wiring, error handling, logging, versioning, Swagger, health checks. |
| .NET 10 migration (F1.1) | **Completed.** net10.0, SDK 10.0.114 |
| Frontend | **Foundation (F2) + API integration (Step 5).** Next.js 16.4 (exactly 16.4.6 since 2026-11-19, committed as `9713af4` and in `main` since 2026-11-23; see "OB-59") + React 19.3 + TypeScript 6.0 + Tailwind 4.3 + shadcn/ui. Public home page, Student/Admin/Marketing panel shells, design system, shared states. API client with generated OpenAPI types (`npm run api:types`), `services/system.ts`, development-only `/dev/health` page that calls the API from the server and from the browser. **Bangla/English (F4):** `next-intl`, `/bn` and `/en` public/auth URLs, unprefixed panels (`lp_locale` cookie, written by page loads only), language switcher, all interface text in `messages/{bn,en}` (7 namespaces, 277 keys, identical in `bn` and `en`; 6 namespaces and 171 keys at the end of F4); reference: `docs/architecture/localization.md`. Bangla texts are drafts pending native-speaker review. **Authentication (S1.7):** sign-in with silent session resume, panel guards (`proxy.ts` redirect hint plus a request-time `GET /api/v1/me` check in each panel layout), user menu and sign-out, forgot password, password reset, invitation acceptance, and Profile › Security in each panel; `/register` is an invitation-only information page. The signed-in flow was verified against the real API in S1.8b A5 (2026-11-11). Not built: Admin › Users. No business features yet. See `frontend/README.md`. |
| Database | **2026-12-01 (G1 S1): the migration `20261201013733_Notification_Initial` (schema `notification`, table `outbox_messages`) is committed in `8b56c76`. It was applied only to disposable Testcontainers databases and has NOT been applied to the local Development database. The Development database was not inspected or connected to during G1 S1 (its PostgreSQL container stayed stopped from 2026-11-30 08:59 UTC, before the migration was created). The last recorded state, 10 migrations applied (2026-11-29, C0), was not re-verified; if it is still accurate, the S1 migration is the only one not applied there. Applying it needs a separate approval.** **2026-11-29 (C0): `20261128151522_Content_Initial` applied locally (10 migrations; schema `content`) after the verified backup `learning_platform-pre-C0-20261129T113312Z.dump`; see "C0: Content governance".** **PostgreSQL 18.6 runs in Docker** (host port 5433), the only local database for this project. The API connects to it, and `/health/ready` checks it. **First migration (F4.2):** `20261104040248_Platform_AddLanguagesAndSettings` (`platform.languages`, `platform.settings`), applied locally. **S1.1 migration** `20261105013537_Identity_Initial` (schemas `identity`, `audit`, table `platform.data_protection_keys`): verified in disposable containers, then **applied to the local database on 2026-11-05** after a verified backup. **S1.3 migration** `20261105062942_Identity_SessionSecurityStamp` (`identity.sessions.security_stamp_hash`): verified in disposable containers, then **applied to the local database on 2026-11-11** (S1.8b A2) after verified backups (`D:\My Dream\backups\learning-platform\`). **The three S1-era migrations were applied locally by 2026-11-11**, with no pending migration or model change at that time. **Local data (2026-11-11):** 1 SuperAdmin, created by the owner with the bootstrap command (S1.8b A3); the revoked sessions, consumed refresh tokens and audit rows from the S1.8b checks. **S2.1a migration** `20261111173147_Identity_RolePermissions` (`identity.permissions`, `identity.role_permissions`): verified on disposable databases, then **applied to the local database on 2026-11-12** (S2.2e) after verified backups; all four migrations were then applied locally. **2026-11-23 (post-S4 merge):** M2 `20261112115626_Identity_TwoFactor`, M3 `20261113091934_Academic_Initial`, OB-59 `20261119050312_Identity_PermissionRoleEligibility`, M4a `20261119111027_Identity_StudentDeclaredClass` and M4b `20261119114059_Identity_ClassAccess` were applied to the local database one at a time, after the verified backup `learning_platform-pre-M2-20261123T112654Z.dump`; all nine migrations were applied locally at that time (see "Post-S4 merge"); **since 2026-11-29, ten migrations are applied locally, with 0 pending** (C0, above). Migrations are applied with `npm run db:migrate`. |
| Infrastructure | **Local Docker Compose (F3):** `infrastructure/docker/compose.yaml` with PostgreSQL 18.6, Redis 8.10.3 and optional pgAdmin 9.19 (`tools` profile), bound to 127.0.0.1, named volumes. Redis is wired into the backend (shared connection + readiness check). **Not yet:** Dockerfiles (API, Worker, frontend), CI. **Hangfire (G1 S4b-1, uncommitted):** the schema is installed by the reviewed script `database/scripts/hangfire/install-hangfire-schema-v23.sql` after `database/scripts/roles/provision-g1-s4b-roles.sql`; both were run only in disposable Testcontainers, never against the Compose database. See `infrastructure/README.md`. |
| API | On **http://localhost:15080**. **Platform:** `/health/live`, `/health/ready`, `GET /api/v1/system/info`, `GET /api/v1/system/health` (typed, sanitized), `GET /api/v1/localization` (F4), Swagger (Development). **Identity and authentication (S1.3–S1.6):** `GET /api/v1/auth/csrf`; `POST /api/v1/auth/login`, `/refresh`, `/logout`, `/forgot-password`, `/reset-password`, `/accept-invitation`; `GET /api/v1/me`, `PUT /api/v1/me/language`, `GET /api/v1/me/sessions`, `DELETE /api/v1/me/sessions/{id}`, `POST /api/v1/me/sessions/revoke-others`, `PUT /api/v1/me/password`; user management, SuperAdmin only in S1: `GET /api/v1/users`, `GET /api/v1/users/{id}`, `POST /api/v1/users/{id}/status`, `POST /api/v1/users/invitations`, `POST /api/v1/users/{id}/invitations/resend`, `POST /api/v1/users/{id}/sessions/revoke`. **Security:** secure by default (fallback policy with an explicit anonymous list), JWT only from the `lp_at` cookie with a PostgreSQL session check on every request, Origin/Referer and anti-forgery checks on every state-changing request, per-instance rate limits, minimal security headers, `application/problem+json` errors. **Verified against the real API:** the anonymous endpoints in S1.8b A4 and the signed-in flow (sign-in, refresh, sign-out, `/me`, language, session list) in A5; the other endpoints are covered by the backend integration tests (disposable databases), not by S1.8b. Request localization (`Accept-Language` → platform default, `Content-Language`), localized ProblemDetails, NFC input. Global FluentValidation action filter; CORS restricted to explicit origins (dev 15300, e2e 15400). See `docs/api/README.md`. |
| Business modules | **G1 Email Outbox slice S4b-1 (2026-12-04, committed as `1d5c341` on `feature/g1-s4b-hangfire-integration` (pushed), fast-forward merged into local `main`, `main` pushed; local `main` and `origin/main` now both at `65fe8dc` (after the N1 merge, PR #3) and in sync):** the Worker hosts a Hangfire server (`WorkerCount = 1`) that runs the outbox dispatch every minute with no Hangfire retries; it refuses to start unless the `hangfire` schema is exactly version 23; the API has no Hangfire service. **G1 Email Outbox slice S4a (2026-12-03, committed as `abc4c97`, fast-forward merged into local `main` at `ddaabe3` (feature branch pushed and kept), `main` pushed to `origin/main` on 2026-12-04 (GitHub `main` verified at `364c744` after the push)):** the Worker host is hardened (no key generation, 150 s shutdown, validation, readiness checks, backlog gauges, per-cycle scope), but nothing schedules the dispatcher yet (see "G1 Email Outbox milestone, slice S4a"). **G1 Email Outbox slice S3 (2026-12-03, committed as `0f8eba4` and pushed):** retries follow a full-jitter backoff, the retry delays are configurable within G1-4 and the dispatcher records in-process metrics; still nothing schedules it (see "G1 Email Outbox milestone, slice S3"). **G1 Email Outbox slice S2 (2026-12-03, committed as `802838d` and pushed):** the dispatcher core exists and is tested, but nothing schedules it and no email flow enqueues yet (see "G1 Email Outbox milestone, slice S2"). **G1 Email Outbox slice S1 (2026-12-01, committed as `8b56c76`):** the outbox persistence and payload protection exist; no email flow uses them (see "G1 Email Outbox milestone, slice S1"). **L1 (LZ-01 Academic Structure, a Learning module) was formally closed on 2026-11-18**; **C0 (content governance) is implemented, committed (`52532ae`) and migrated locally (2026-11-29)**, after Student academic browsing (C.1a–C.1d, C.1b); no other Learning module (L2–L9) and no Subscription module has started. **S4 (SZ-04 Class and Data Scope Authorization, a Security milestone) is complete (2026-11-23) and merged into `main` at `4ad8bc1`.** S1 is not a business module: the **Security core milestone S1 (SZ-01/02/06) is completed** (operationally closed 2026-11-11), and **S2** (SZ-03/07/08) is **closed** (2026-11-13; S2.1, S2.2, S2.3 and S2.4 completed and accepted; S2.5b completed and accepted; S2.5c completed and accepted 2026-11-13; S2.6 delivered early through S2.5c (no remaining implementation); S2.7 completed 2026-11-13; S2.8 completed 2026-11-13 (local real-API verification); S2 closed 2026-11-13). Approved order (F4 done): S1 (SZ-01/02/06) → S2 (SZ-03/07/08) → L1 (LZ-01) → S4 (SZ-04) → S3 (SZ-05) → remaining L → P (history); **since 2026-11-25 the approved order is the reconciled plan in the roadmap's §7 (OB-56, Option B):** R (registration) and C (content) next, then D (Subscription), E (S3), F (Commission) and H (launch) by their dependencies. See `docs/modules/module-roadmap.md`. |
| Tests | **Latest (2026-12-04, G1 finding N1 fix, on `feature/g1-n1-worker-localization-readonly`, committed as `1126686`, merged into `main` via PR #3 (merge commit `65fe8dc`); separate runs):** `dotnet build -warnaserror` 0 warnings, 0 errors; localization tests (new and existing) 11/11; outage test 3 of 3 runs; unit 978/978; full integration suite **1399 passed, 0 failed, 0 skipped** (12 m 55 s, exit 0); disposable Testcontainers only. **Final verification before merge (local runs, not GitHub CI; PR #3 had no GitHub checks):** on the PR head `698db68`, `dotnet build -warnaserror` 0 warnings, 0 errors; full integration suite **1399 passed, 0 failed, 0 skipped** (13 m 6 s, exit 0); disposable Testcontainers only. **Earlier (2026-12-04, G1 S4b-1 after the pre-commit remediation, worktree; separate runs):** `dotnet build -warnaserror` 0 warnings, 0 errors; unit 978/978; installer and role provisioning 50/50; full integration suite **1392 passed, 0 failed, 0 skipped** (13 m 48 s, exit 0); API and Worker Release publish exit 0; no vulnerable package; disposable Testcontainers only (details: §8.1.13 "Verification after the remediation"). **Before the remediation (2026-12-04, G1 S4b-1; separate runs):** `dotnet build -warnaserror` 0 warnings, 0 errors; unit 978/978; installer 21/21; Worker Hangfire 16/16; Hangfire boundary and S4a Worker host 22/22; full integration suite **1357 passed, 0 failed, 0 skipped** (11 m 27 s, `dotnet test` exit 0, Ryuk enabled); disposable Testcontainers only. **Earlier (2026-12-03, G1 finding L2; separate runs):** `dotnet build -warnaserror` 0 warnings, 0 errors; unit 880/880 (9 new `TokenBearingTypeTests`); Notification and log-exposure integration 33/33; disposable Testcontainers only. **Earlier (2026-12-03, G1 S1 finding L1 after the review corrections; separate runs):** `dotnet build -warnaserror` 0 warnings, 0 errors; unit 871/871; focused L1 integration (`AccountTokenPayloadClassificationTests`) 14/14; Notification and Data Protection regression 79/79. **Before the corrections (same day):** unit 871/871; focused L1 integration 11/11; integration regression (Notification, Data Protection, log exposure, migration safety and schema, password reset, invitations, Worker, account email and tokens, email configuration) 267/267; disposable Testcontainers only. **Previous (2026-12-01, G1 S1 with M1, M2 and Option B; separate runs):** `dotnet build -warnaserror` 0 warnings, 0 errors; unit 870/870; focused integration 53/53; integration regression 173/173; final read-only audit (model drift, boundary, token format) 19/19; final run before the commit: build 0/0, unit 870/870, focused integration including model drift 56/56, regression 173/173; all integration tests on disposable Testcontainers. **Earlier (2026-11-30, C0 repository transaction guard; committed and pushed in `de48b9c`; details in "C0: Content governance" → "Repository transaction guard"):** before the fix the five new no-transaction tests failed (the defect reproduced) and the five positive controls passed; after it the filtered `ContentApiTests` class **47 passed, 0 failed, 0 skipped** (37 existing and 10 new, including the 8 L1 race cases), the layer-dependency architecture tests **7 of 7**, `dotnet build -warnaserror` 0 warnings, 0 errors; disposable Testcontainers only. Not rerun: the complete backend suite, the frontend suites and the real-API suite (backend repository change only). **Previous (2026-11-30, C0 frontend hardening; committed in `a20f2b3`; details in "C0: Content governance" → "Frontend hardening"):** targeted: `frontend/tests/unit/content.spec.ts` **33 passed, 0 failed, 0 skipped**; the mocked browser spec `content-workflow.spec.ts` (test-only stub API, desktop and mobile, run in an isolated copy of the frontend) **24 passed, 0 failed, 0 skipped**; `tsc --noEmit`, ESLint, Prettier and i18n passed. Full frontend unit suite **408 passed, 0 failed, 0 skipped**, run before the F1–F3 test hardening (test files only). Not rerun: the C0 real-API spec and the complete real-API suite (frontend-only change), the backend suites and the complete mocked E2E suite. **Previous (2026-11-30, full real-API E2E; with `0364e6f`; details in "C0: Content governance" → "Full real-API E2E suite"):** `npm run test:e2e:api` **50 passed, 0 failed, 0 skipped** (one run, 1 worker, 0 retries; `api-connection` 5/5, `real-api-academic` 15/15, `real-api-content` 8/8, `real-api-headers` 3/3, `real-api-roles` 6/6, `real-api-student-academic` 8/8, `real-api-superadmin` 5/5), on a disposable PostgreSQL/Redis stack with fake accounts. This is the real-API browser suite only; no backend unit or integration suite and no mocked E2E suite was run with it. **Previous (2026-11-30, shared real-API disposable-target guard; test code only; committed in `ecd2419`; details in "C0: Content governance" → "Shared real-API disposable-target guard"):** the guard unit tests `frontend/tests/unit/real-api-guard.spec.ts` **32 passed, 0 failed, 0 skipped**; `npx tsc --noEmit`, ESLint and Prettier passed; `git diff --check` clean. The complete `test:e2e:api` suite was not run for this change itself (it passed 50 of 50 later, with `0364e6f`, above), and no backend, mocked E2E or other frontend suite was run for it. **Previous (2026-11-30, C0 L1-delete-versus-content-create concurrency test; details in "C0: Content governance" → "L1 delete versus content create"; committed in `156e7fd`):** `dotnet build -warnaserror` 0 warnings, 0 errors; the filtered `ContentApiTests` class only **37 passed, 0 failed, 0 skipped** (disposable Testcontainers PostgreSQL): the 29 earlier tests and the 8 new race cases. This is not a run of the complete backend suite or of any E2E suite. **Previous (2026-11-30, C0 targeted backend integration tests; details in "C0: Content governance" → "Targeted authorization and edition coverage"; committed in `1605679`):** `dotnet build -warnaserror` 0 warnings, 0 errors; the filtered `ContentApiTests` class only **29 passed, 0 failed, 0 skipped** (disposable Testcontainers PostgreSQL), including the two new tests. This is not a run of the complete backend suite, the mocked E2E suite or the real-API E2E suite. **Previous (2026-11-29 18:18–18:20 UTC, i.e. 2026-11-30 00:18–00:20 local time (UTC+6); C0 real-API browser E2E, one spec only; details in "C0: Content governance" → "Real-API E2E, isolated"):** `real-api-content.spec.ts` **8 passed, 0 failed, 0 skipped** (1 worker, 0 retries) against a disposable stack; the Development API received no requests and the Development database snapshot was identical before and after. This is not a run of the complete `test:e2e:api` suite or of the mocked E2E suite. The spec was untracked when it ran and was committed afterwards, unchanged, in `5bdda6a`. **Defect A (`ce08f44`, 2026-11-29; previously reported results, not rerun since; details in "C0: Content governance" → "Defect A"):** mocked browser E2E `content-workflow.spec.ts` **72 passed, 0 failed, 0 skipped** (desktop and mobile, repeated three times); frontend unit **373 passed**; typecheck, ESLint, Prettier and i18n passed. **Previous (2026-11-29, C0 content governance; details in "C0: Content governance"):** backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **860 passed**; integration **1,131 passed** (disposable PostgreSQL 18.6 Testcontainers on 127.0.0.1, Ryuk disabled per run, containers removed); frontend typecheck, lint, Prettier and i18n (13 namespaces, 973 keys) clean; frontend unit **373 passed**; mocked E2E (desktop and proxy, 2 workers) **503 passed, 2 skipped, 2 failed**, then both failures rerun serially (see "C0: Content governance"); the content spec also on mobile (3 passed); `git diff --check` clean. **Earlier (2026-11-27, C.1d Student academic browsing; details in "Student academic browsing"):** **Backend:** `dotnet build -warnaserror` 0 warnings, 0 errors; unit **771 passed**. **Backend integration (complete suite):** **1,029 passed, 0 failed, 0 skipped**; disposable Testcontainers bound to `127.0.0.1`, Ryuk disabled for the run by an environment variable; this includes `StudentAcademicBrowsingTests`, 18 tests (24 cases with the theories), all passed. **Real API (`test:e2e:api`):** **42 passed, 0 failed, 0 skipped** (34 existing and 8 new), on a disposable stack. **Frontend:** `test:unit` **343 passed**; `student-academic-a11y.spec.ts` **30 passed, 0 failed, 2 designed skips** (after the focus-ring fix); `academic.spec.ts` and `student-academic.spec.ts` after the fix 77 passed, 1 designed skip; typecheck, ESLint, Prettier and i18n (12 namespaces, 817 keys, bn = en) passed. **Complete stub E2E suite:** run once, before the focus-ring fix; still **not green in one run: 920 passed, 4 failed, 6 skipped**. The failures were desktop `academic.spec.ts` timeouts under parallel load (the known D-5 timing fragility); that spec passed 34 of 34 on its own. The timeouts are not fixed. Earlier record, **2026-11-23 (details in "Post-S4 merge"):** **before** the merge into `main` and the local migrations, the full backend run passed **754 unit and 1,005 integration** (on `e43595e`, whose code is identical to `4ad8bc1`; it was not rerun afterwards); **after** the merge and the local migrations: targeted backend **639 unit and 837 integration passed**; frontend unit **247 passed** (13 targeted spec files); mocked E2E **638 passed** (14 targeted specs, stub API); isolated real-API E2E **34 passed** (disposable stack); 0 failed and 0 skipped in each. Earlier record: **S4.5 follow-ups, 2026-11-22 (uncommitted at the time, later committed in `e43595e`; frontend localization only):** format, i18n (11 namespaces, 781 keys, bn = en), ESLint and typecheck passed; `test:unit` **332 passed**; targeted e2e (class-access, Roles, audit-log, CSP and academic specs) **446 passed, 0 failed, 2 designed skips**; after the E13 English alignment the same static checks passed again, `test:unit` 332 passed, and `class-access.spec.ts` and `class-access-a11y.spec.ts` **64 passed, 0 failed** (desktop and mobile, bn and en). After the owner-approved D5 and English wording follow-up: the same static checks passed again, `test:unit` 332 passed, and the class-access, class-access accessibility, CSP and three Roles specs **308 passed, 0 failed** (desktop and mobile, bn and en). Not re-run on 2026-11-22: the backend suites, the real-API suite (no backend or API change) and the complete stub e2e suite, which has not passed as one green run (see the 2026-11-21 results). **S4.5, 2026-11-21 (uncommitted at the time; disposable infrastructure only):** backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **754 passed**; integration **1005 passed, 0 failed** (disposable Testcontainers); frontend format, i18n (11 namespaces, 781 keys, bn = en), ESLint and typecheck passed, `test:unit` **332 passed**; real API `test:e2e:api` **34 passed, 0 failed, 0 skipped** (32 before S4.5 plus the two new tests; throwaway PostgreSQL and Redis on tmpfs; afterwards no staff assignment and no approved Student class remained, all four fake accounts were Active, and the audit log shows each class-access and status change with its restore; the containers and throwaway secrets were removed). The complete stub e2e suite is **not green in one run**: run 1 **879 passed, 2 failed, 5 skipped**, run 2 **876 passed, 5 failed, 5 skipped**; every failure was a 30 s timeout in a spec S4.5 does not touch (the `smoke.spec.ts` link crawler in both runs, the `academic.spec.ts` subject lifecycle in run 1, four mobile `roles-permissions-editing.spec.ts` cases in run 2), and each passed when rerun on its own (academic + smoke 83 passed, 3 designed skips; `roles-permissions-editing` 76 passed; one rerun was cut by a system sleep and repeated). Known timing fragility, left outside S4.5 (D-5). Logs: the session's `s45/logs` folder. **S4.4, 2026-11-20 (committed `7542beb`):** final verification after the review follow-ups (2026-11-21): backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **754 passed**; integration **1005 passed, 0 failed** (disposable Testcontainers; a first run lost the connection to the `MigrationSafetyTests` container under parallel load, 2 failures in 1 ms each; that class passed alone, and the complete suite then passed with nothing else running); frontend format, i18n (11 namespaces, 781 keys, bn = en), ESLint and typecheck passed, `test:unit` **332 passed**; the complete stub e2e suite **880 passed, 1 failed, 5 skipped** (the designed device-specific skips; the failure was the unchanged `smoke.spec.ts` link crawler exceeding its 30 s timeout on a slow run, which then passed alone, 49 passed and 3 designed skips; the class-access and accessibility specs passed on desktop and mobile, including the invitation-pending, running-lockout, both-together and ended-lockout labels); real API `test:e2e:api` **32 passed, 0 failed, 0 skipped** (throwaway PostgreSQL and Redis; the page used against the real API, the server's scope checked; afterwards no staff assignment and no approved Student class remained, and the audit log shows exactly the page's changes and their restore). Logs: the session's `s44/final` folder. **S4.3, 2026-11-20 (committed `44d715d`):** backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **741 passed** (41 new; the layer tests included); integration **998 passed, 0 failed** (22 new cases; disposable Testcontainers); frontend format, i18n (692 keys, bn = en), ESLint and typecheck passed, `test:unit` **307 passed**; academic and Audit log e2e specs **166 passed, 2 skipped** (the designed mobile skips; stub API); real API `test:e2e:api` **31 passed, 0 failed, 0 skipped** (throwaway PostgreSQL and Redis; the AcademicAdmin's Class 9 assigned and restored through the API, D-G); `schema.ts` regenerated from the disposable API (205 lines added, none removed). **S4.2, 2026-11-19 (committed `0396248`; after the final review follow-ups):** backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **700 passed** (31 new); integration **976 passed, 0 failed** (18 new cases; disposable Testcontainers); frontend format, i18n, ESLint and typecheck passed, `test:unit` **307 passed**; academic and Roles e2e specs **216 passed** (stub API); real API `test:e2e:api` **31 passed, 0 failed, 0 skipped** (throwaway PostgreSQL and Redis, with the D3 fixture). The full frontend e2e suite was not rerun (no frontend source change). **S4.1b, 2026-11-19 (committed):** backend `dotnet build -warnaserror` 0 warnings; unit **669 passed** (667 plus the 2 review follow-up tests); integration: the relevant classes rerun after the follow-up **153 passed, 0 failed** (the complete integration suite was not rerun after the follow-up; its last complete run, before the follow-up, **956 passed, 0 failed**; disposable Testcontainers); frontend `test:unit` **307 passed**, format, i18n (690 keys, bn = en), ESLint and typecheck passed; full `test:e2e` **822 total: 816 passed, 1 failed, 5 skipped** (the known conditional skips). The failure is the pre-existing smoke test "internal links on every page": it needs 23.6 s of its 30 s limit even in the last passing run before S4.1, timed out under full parallel load (44.6 s, at `GET /marketing`, a page S4.1b does not touch), and passed 3 of 3 times alone (10–17 s); it is not changed. The first full run also showed 8 Roles presentation failures from expectations that assumed 10 permissions and a contiguous group order; they now derive from the catalog and pass. **S4.1a, 2026-11-19:** backend `dotnet build -warnaserror` 0 warnings; unit **647 passed**; integration **926 passed, 0 failed** (the first complete run had 23 `UserListTests` failures from one aborted Testcontainers connection during the fixture's migration; that class then passed 23/23 alone and the complete rerun passed). Frontend not run (no frontend change). **OB-59 + Next.js 16.4.6, 2026-11-19 (committed and pushed; disposable infrastructure only):** backend `dotnet build -warnaserror` 0 warnings; backend unit **644 passed**; backend integration **917 passed, 0 failed** (Testcontainers); frontend `test:unit` **306 passed**; production build passed (69/69 pages); full `test:e2e` **822 total: 817 passed, 0 failed, 5 skipped** (the known conditional skips); `test:e2e:csp-rollback` **6 passed**; real API `test:e2e:api` with disposable accounts **31 passed, 0 failed, 0 skipped** (throwaway PostgreSQL and Redis); root `npm run check` **exit 0**. **L1.4, 2026-11-18:** backend `dotnet test` **1,525 passed** (630 unit + 895 integration, 0 failed, 0 skipped, exit 0; disposable Testcontainers); real API `test:e2e:api` with the disposable accounts **31 passed** (14 new academic + 17 existing; exit 0; a back-to-back second run hit the real sign-in rate limit by design, see L1.4; repeated after the window: 31 passed); frontend `test:unit` **301 passed**; full `test:e2e` **818 total: 813 passed, 0 failed, 5 skipped** (the known conditional skips; exit 0); root `npm run check` **exit 0** (backend build 0 warnings, 0 errors; Prettier; i18n 686 keys identical in bn and en; ESLint; typecheck). **L1.3, 2026-11-18 (accepted):** frontend `test:unit` **301 passed**; `tests/e2e/academic.spec.ts` after the M1 correction **34 passed** (17 tests × desktop and mobile); full `test:e2e` before M1 **810 total: 805 passed, 0 failed, 5 skipped** (not rerun after M1); root `npm run check` **exit 0** (i18n 686 keys); backend: the new Rule A regression test **1 passed** (disposable Testcontainers; full backend suite not rerun, no production code change since L1.2b.1). **L1.2b.1, 2026-11-13 (backend):** `dotnet build -warnaserror` 0 warnings; `dotnet test` **1,524 passed** (630 unit + 894 integration, 0 failed, 0 skipped, exit code 0, no aborts in the log; disposable Testcontainers databases only); root `npm run check` exit 0. L1.2b: 1,520 passed; L1.2a: 1,487 passed. L1.1a (backend): 1,428 passed. L1.1 frontend (2026-11-13): `test:unit` 289 passed; Roles & Permissions e2e 178 passed; root `npm run check` exit 0 (i18n 498 keys). **S2.7 step 3, 2026-11-13 (frontend; CSP enforced):** `test:unit` **289 passed**; full `test:e2e` (2 workers, enforced CSP) **784 total: 779 passed, 0 failed, 5 skipped (the known conditional skips)**; `test:e2e:csp-rollback` **6 passed**; root `npm run check` **exit 0 (backend build 0 warnings, Prettier, i18n 493 keys, ESLint, typecheck)**; i18n 493 keys; documentation links 0 problems. **S2.7 step 2, final accepted results (2026-11-13):** `test:unit` **267 passed**; full `test:e2e` **774 total: 769 passed, 0 failed, 5 skipped**; root `npm run check` exit 0. **S2.7 step 1 (backend, accepted 2026-11-13):** `dotnet test` **1,348 passed, 0 failed, 0 skipped** (555 unit + 793 integration). **S2.5c final verification, 2026-11-12/13 (frontend; accepted 2026-11-13):** `test:unit` **205 passed**; final complete `test:e2e` run (2 workers, no source, test, configuration or documentation change) **722 total: 717 passed, 0 failed, 5 skipped** (the known conditional skips); root `npm run check` passed; i18n 493 keys, bn/en parity; documentation links 149 checked, 0 problems. **S2.5c review corrections, 2026-11-12:** `test:unit` **205 passed**, 0 failed (15 new); `test:e2e` full suite **716 passed, 1 failed, 5 skipped** (722; the failure was a load timeout, see the S2.5c section; that test then passed 12 of 12 times); root `npm run check` exit 0; i18n 493 keys identical in bn and en; documentation links 0 problems. **S2.5c, 2026-11-12 (frontend, before the corrections):** frontend `test:unit` **190 passed** (17 new); `test:e2e` (stub API) **669 passed, 0 failed, 5 skipped (the existing conditional skips); 52 of them new (`two-factor.spec.ts`: 13 tests, both languages, desktop and mobile)**; typecheck and ESLint clean; root `npm run check` **exit 0 (backend build 0 warnings, Prettier, i18n 490 keys, ESLint, typecheck)**. Backend unchanged since S2.5b. **S2.5b with review corrections, 2026-11-12 (backend):** `dotnet test` **1,331 passed, 0 failed, 0 skipped** (555 unit + 776 integration); build 0 warnings; root `npm run check` passed. **S2.4 with corrections C1–C4, 2026-11-12 (frontend):** frontend `test:unit` **173 passed**; `test:e2e` (stub API) **617 passed, 5 skipped** (3 existing conditional skips, 2 mobile variants of the partly-typed-date test), 132 of them S2.4; backend unchanged since S2.3. **S2.3, 2026-11-12:** backend `dotnet test` **1,278 passed, 0 skipped** (535 unit + 743 integration). **S2.1c, 2026-11-12:** 1,217 passed (501 unit + 716 integration). **S2.1b, 2026-11-12:** 1,142 passed (474 unit + 668 integration). **S2.1a, 2026-11-11:** 1,113 passed (464 unit + 649 integration). **S1.8b, 2026-11-11:** backend `dotnet test` **1,064 passed, 0 skipped** (442 unit + 622 integration, after the T7 fix); `test:e2e:api` **5 passed** against the real API (A4 re-run). **A6, 2026-11-11:** `npm run check` exit 0; frontend `test:unit` 115 passed; `test:e2e` 307 passed, 3 skipped (viewport-conditional by design). **S1.8, 2026-11-07:** backend `dotnet test` 1,063 passed (442 unit + 621 integration); `npm run check` passed; frontend `test:unit` 115 passed, `test:e2e` 307 passed, 3 skipped. Earlier: S1.3g, 2026-11-05: backend `dotnet test` **527 passed** (220 unit + 307 integration, Testcontainers included); `npm run check` passed; frontend `test:e2e` 120 passed, 3 skipped; `test:e2e:api` 5 passed. S1.2, 2026-11-05: backend `dotnet test` **259 passed** (163 unit + 96 integration, Testcontainers included); frontend `test:e2e` 120 passed, 3 skipped. S1.1, 2026-11-05: backend `npm run test:backend` **121 passed** (52 unit + 69 integration). F4.5, 2026-11-04 (frontend; unchanged and re-verified in S1.1): Frontend `npm run test:e2e` **120 passed, 3 skipped by design** (desktop, mobile, proxy) in each of 5 consecutive runs; `npm run test:e2e:api` **5 passed**. The formerly intermittent switcher test is fixed (root cause in `proxy.ts`, see "F4.5" below). |
| Source control | **Current (2026-12-04, G1 S4b-1):** implementation committed as `1d5c341f4d31f826e772ecba44cae78c089d18d1` (`feat(worker): integrate Hangfire outbox dispatch`, parent `b248987`, 30 files) on `feature/g1-s4b-hangfire-integration`; that feature branch is pushed to `origin` (remote branch verified at `1d5c341`) and kept; it is fast-forward merged into local `main` (local `main` at `1d5c341`, no merge commit); the documentation commit `5e855bd1321ac13406eee61bc24c9cfbc6240b4a` (`docs: update G1 S4b-1 merge status`, parent `1d5c341`) followed; `main` was pushed to `origin/main` with a normal fast-forward push (`b248987..5e855bd`, no force); the later documentation commit `b89cb65bd67f5d3b71e9479385a7dc67c40f6955` (`docs: sync G1 S4b-1 post-push status`, parent `5e855bd`) was then pushed as a fast-forward (`5e855bd..b89cb65`); N1 was then merged via PR #3 (merge commit `65fe8dc1af8de036beeec77fa8e045d268df45a6`, parents `b89cb65` and `698db68`); local `main` and `origin/main` are both at `65fe8dc` and in sync. The S2–S4a commits between the entry below and this one are recorded in their own sections. **Earlier (2026-12-01):** branch `main`. On top of `b285455`: `8b56c76` (`feat(notification): implement G1 outbox S1`; 27 backend source, migration and test files), then the documentation commit `docs(notification): record G1 outbox S1 completion` (6 Markdown files); both pushed to `origin/main` without force; the working tree was clean afterwards (verify with `git log --oneline -3` and `git status`). **Earlier (2026-11-30):** branch `main`. Since C0: `52532ae` (`feat(content): implement C0 content governance`, pushed 2026-11-29 as a fast-forward of `5c039d0`), then `c4766f1` (`docs: reconcile C0 and C.1b project status`), then `ce08f44150b1759de662685200edbbca39f9f8b2` (`ce08f44`, `fix(content): prevent stale draft editor overwrites`; pushed, `origin/main` last verified equal to `ce08f44`), then `5bdda6a063ebd18434cf4826f1041883d3a1dc53` (`5bdda6a`, `test(content): add isolated real-api content coverage`: commits `frontend/tests/e2e/integration/real-api-content.spec.ts` and the C0 documentation reconciliation), then `af0d2c42a6eb5a8dc2b1c2f8747dde4e289f2b88` (`af0d2c4`, `docs(content): reconcile real-api coverage commit status`). Both were pushed to GitHub on 2026-11-30 in one normal fast-forward push (`ce08f44..af0d2c4`); after the push, local `main` and GitHub `main` were verified equal at `af0d2c4`. Then `c63e58c`, `1605679`, `cc482e0`, `156e7fd` and `8368bbc` were pushed on 2026-11-30 (`origin/main` verified at `8368bbc` after that push). Then `ecd2419` (`test(e2e): guard authenticated real API specs`; test code and the frontend README only) and `0253ee1` (`docs: update project status and next steps`) were pushed on 2026-11-30 as a fast-forward `8368bbc..0253ee1`, and `0364e6f9411cc9c8d62d90a1fd86dab71f814d4d` (`0364e6f`, `test(e2e): keep real API sign-ins within rate limits`; parent `0253ee1`; test code and the frontend README only) as a fast-forward `0253ee1..0364e6f`. Then `59c0a19` (`docs: reconcile full real API verification status`) was pushed on 2026-11-30 as a fast-forward `0364e6f..59c0a19`, and `a20f2b36fcc47c3c66f9fe6ec8b6657a765e0b08` (`a20f2b3`, `fix(content): harden frontend content workflows`; parent `59c0a19`; frontend only) as a fast-forward `59c0a19..a20f2b3`. Then `d84d693` (`docs(content): record C0 frontend hardening`) was pushed as a fast-forward `a20f2b3..d84d693`. Then `de48b9c403e6e1c7400426fd5a09471e115d3a22` (`de48b9c`, `fix(content): enforce transaction guard before writes`; parent `d84d693`; backend repository and tests only) and `5d8b62eb023b17a22995abbd9c6c86686447dfbf` (`5d8b62e`, `docs(content): record transaction guard hardening`) were pushed on 2026-11-30 as a fast-forward `d84d693..5d8b62e`. **Latest verified (2026-11-30):** local `main`, `origin/main` and GitHub `main` all point to `5d8b62e`; the working tree was clean after the push. Later commits may follow; `git log` gives the current HEAD. Remote `origin` = `https://github.com/samiulnahid/Educational-Learning-Platform.git`. **All seven F4-era commits are pushed: `origin/main` is at `2c89caa`** (verified 2026-11-05 with `git ls-remote origin refs/heads/main`; pushed 2026-11-04 20:19 +0600): `16b5abf` S1-00 docs, `a72c130` F4.1 route moves, `7604ebe` F4.1–F4.4, `dd37f37` F4.5 (proxy fix + bilingual tests), `4803974` F4.6 (documentation), `46e2076` project checkpoint, `2c89caa` checkpoint correction. **S1 committed locally by the owner (2026-11-07):** `ec84724 feat(security): implement S1 identity and authentication` (354 files). **Committed and pushed (2026-11-11):** `9148263 fix(security): enforce DENY frame header on CSRF endpoint` and `129fb42 docs: record S1 security milestone closure`; `git push origin main` fast-forwarded `origin/main` from `2c89caa` to `129fb42` (verified with `git ls-remote`). **Uncommitted (as of 2026-11-12):** all S2.1a–S2.2 work (backend, the M1 migration source, frontend, tests, documentation); M1 is applied to the local database while its source is uncommitted. Commit and push only when the owner asks. **Current (2026-11-28):** `origin/main` = `a7212dc`, the merge commit of PR #2 (Student academic browsing; commits `780aef1`, `052a6cc`, `97f13af`, `8a4c803`, `785e713`); the branch `feature/s4-student-class-access` is kept, locally and on `origin`. **2026-11-23:** `main` = `origin/main` = `4ad8bc1`, a fast-forward of 8 commits (`9713af4` Next.js 16.4.6, `150b708` OB-59, S4.1–S4.5 and the S4 closure documentation `4ad8bc1`); OB-59 and Next.js 16.4.6 are no longer uncommitted; the branches `feature/s4-student-class-access` and `feature/ob59-role-delegation` are kept, locally and on `origin`. **As of 2026-11-19:** L1 was merged to `main` through PR #1 (merge commit `06ef573`, local `main` fast-forwarded); OB-59 and the Next.js 16.4.6 upgrade are uncommitted on the local branch `feature/ob59-role-delegation`, branched from `06ef573`. |
| F2 (Frontend Foundation, "Step 3") | **Done and reviewed (2026-11-03).** Commit `aa188bd feat(frontend): implement F2 frontend foundation`, pushed. Details in "F2: Frontend Foundation" below. |
| Step 5 (Frontend ↔ backend integration) | **Implemented, verified and approved (2026-11-04).** Committed as `c2fbb63 feat(integration): connect Next.js frontend with ASP.NET Core API` and pushed. Details in "Step 5: Frontend and Backend Integration" below. |
| F3 (Local Infrastructure, "Step 4") | **Implemented, verified and reviewed (2026-11-03).** Committed (`813a068`) and pushed. Approved scope: Compose (PostgreSQL, Redis, optional pgAdmin), backend Redis support, Testcontainers tests, docs. Out of scope by decision: Dockerfiles, frontend standalone output, CI, Hangfire, migrations. Details in "F3: Local Infrastructure" below. |
| Project root | `D:\My Dream\Educational-Learning-Platform` (renamed 2026-11-03, see below) |
| Known issues | **Panels require a session:** without the access cookie `proxy.ts` redirects to the login page, each panel layout checks the session with `GET /api/v1/me` at request time, and the API authorizes every request (verified in S1.8b A5: role mismatches redirect to the user's own panel, no panel access after sign-out). Open S1 concerns: `docs/handover/NEXT_STEPS.md` §2. Localization limitations (draft Bangla texts pending native-speaker review, the 404/`/dev/health`/panel title gaps, e2e coverage gaps): `docs/architecture/localization.md` §9. Windows reserves TCP port blocks below 15000 on this machine, so all app ports are above 15000 (note #12); the Docker ports 5433/6379/5050 are below it and could be reserved after a reboot (override in `.env`). |
| Next step | **2026-12-03:** the S1 finding **L1 is complete**: implemented (decryption failures classified as `KeyRingUnavailable`, `KeyUnavailable` or `Invalid` and never purged; backend-architecture.md §8.1.9) and independently security-reviewed, with every review finding corrected; no L1 implementation or review work remains open. Commit and push status: see the Git history and the owner's authorization. **G1 finding L2 (token equality and hash codes) is resolved (2026-12-03; backend-architecture.md §8.1.8).** **Superseded 2026-12-03:** the read-only G1 S2 (dispatcher core) design brief followed, and S2 is now implemented, committed as `802838dd1842e1ffb444e61d53d0d368d483d02f` and pushed (see "G1 Email Outbox milestone, slice S2"); applying its migration to the local Development database and every later slice (S3–S7) each need a separate approval. **Update 2026-12-03:** S3 was then authorized, implemented, verified, committed as `0f8eba4` and pushed (see "G1 Email Outbox milestone, slice S3"); every slice S4–S7 needs a separate approval. **Update 2026-12-03:** S4a (Worker host hardening) was then authorized, implemented and verified on `feature/g1-s4-worker-host` and committed there as `abc4c97`; the branch was pushed and fast-forward merged into local `main` at `ddaabe3`, and `main` was pushed to `origin/main` on 2026-12-04 (GitHub `main` verified at `364c744` after the push) (see "G1 Email Outbox milestone, slice S4a"); S4b and S5–S7 each need a separate approval. **Historical (2026-12-01, superseded by the line above):** G1 S1 was complete and pushed, and the recommended action then was to review and resolve the S1 findings L1 and L2, then prepare a read-only S2 readiness assessment for separate approval. Applying the S1 migration to the local Development database, S2 and any later slice each need a separate approval (restart point: `docs/handover/NEXT_STEPS.md` §0). The approved sequencing below is unchanged. **OB-56 approved on 2026-11-25 (Option B):** the reconciled plan in `docs/modules/module-roadmap.md` §7 is the approved order. The owner delegated the sequencing decision on the basis of the OB-56 decision brief and authorized its recommended option. S4 (milestone B) is complete and merged into `main` (`4ad8bc1`); the local database is migrated (9 migrations at that time; 10 since C0 on 2026-11-29). **Next workstreams:** R (Student registration, SZ-09; not started) and C (governed content: Student academic browsing first, now implemented and verified (C.1a, C.1c, C.1d; see below), then the C0 workflow framework and L2–L9), each subject to its dependencies and approval gates; G3 (backups, disaster recovery, monitoring): the approved backup restore-verification tool is committed as `f715c54` on `feature/g3-restore-verification`, and PR #9 is open and under review. It is not merged or deployed, and it has not been run against the local or any production database (see "G3: backup restore-verification tool"). Retention, RPO/RTO, drill cadence and off-site storage remain open owner decisions (OB-47, OB-48, OB-49). Any further G3 work needs its own approval. G4 (terms, privacy, legal review) may proceed independently where ready, after its own readiness assessment and approval. Then D (P1–P5 Subscription), E (S3 Marketing), F (Commission) and H (launch) by the documented dependencies. **Gates:** R is blocked by G1 (email outbox and provider, D6), OB-3, OB-9, OB-10, OB-17 and OB-57, and needs LG-1 before production (OB-3 and OB-17 are not worked on unless the owner lifts that restriction); C0's governance decisions OB-36–OB-40 were decided by the owner on 2026-11-28 (`docs/modules/content-governance.md` §6), and its database design directions G1–G8 were approved; **C0 was implemented and verified on 2026-11-28/29, committed and pushed as `52532ae`, and its migration was applied locally on 2026-11-29** (see "C0: Content governance"); L2 needs the file-storage decision OB-61, recorded as open on 2026-11-28 (no provider selected; L2 not authorized); OB-7 is recorded as "decided with L2/P3" and is a prerequisite for L2 Student lesson access, not for C0, and OB-6 (whether free content needs approved class access) is an open business decision, not tied to a milestone; E (S3) needs OB-11, OB-12, OB-13 and OB-32–OB-35. **Done (2026-11-25 to 2026-11-27; committed on `feature/s4-student-class-access` (`052a6cc`, `97f13af`, `8a4c803`; PR #2)):** Student academic browsing (L1 decision B4; scope and the free preview lessons requirement approved 2026-11-25): C.1a (backend API), C.1c (frontend) and C.1d (final verification), see "Student academic browsing". Merged into `main` through PR #2 on 2026-11-28 (merge commit `a7212dc`). It is not to be planned or implemented again. **C.1b (the Redis cache, decision B4): implemented and verified on 2026-11-28, committed and pushed as `5c039d0`, off by default** (see "C.1b" below). Enabling it in any environment needs the owner's approval. **Next, each only with its own approval:** the C0 follow-ups ("C0: Content governance": the outstanding browser E2E and real-API E2E coverage and the review's Low findings); then, by the approved plan, R, gated as above, and L2 only after OB-61 (and OB-7 for Student lesson access). Free preview lessons stay an approved future requirement of the Content workstream (C0, L2/L3), using backend-controlled, explicitly designated preview lessons; not started. The documented workflow requires the owner's explicit approval before a new roadmap step starts (CLAUDE.md §2) and a brief plan before implementation (CLAUDE.md §7, roadmap §6); a read-only readiness assessment first, as done for S4, is recommended, not a project rule. Also not started, each needing separate approval: the Deployment Readiness milestone (HTTPS edge, Cloudflare, trusted proxy, HSTS sources, single-host layout, `upgrade-insecure-requests`); enrolling the real SuperAdmin's 2FA (not enrolled as of 2026-11-23; done by the owner at the next sign-in); the Worker's connection strings (C2); a measured test-duration optimization; pushing the documentation commits and bringing them into `main`; any deployment or rollout (not approved; no production readiness claim). Open L1 follow-ups (carried forward, none completed by the L1 closure unless marked done): "L1 closure" below. Open concerns: `docs/handover/NEXT_STEPS.md` §2. |

### Folder rename (2026-11-03): completed

- The root folder was renamed outside VS Code from `D:\My Dream\Lreaning Platform` to `D:\My Dream\Educational-Learning-Platform`. (An earlier attempt from inside the session failed with "Access to the path is denied", because VS Code held files open.)
- **Verified after the rename:**
  - git: branch `main`, HEAD `cff27ca`, one commit, `git fsck --full` clean. The uncommitted `CLAUDE.md` and `PROJECT_STATUS.md` changes were preserved.
  - `dotnet restore`: succeeded. `dotnet build --no-incremental`: **0 warnings, 0 errors**; all outputs are under the new path in `bin/Debug/net10.0/`. No old-path references remain in `obj/`.
  - `dotnet test`: **21/21 unit + 7/7 integration passed**.
  - Folder-name references updated in `CLAUDE.md` §1, the structure tree and note #8. No other tracked file referenced the old name.
- **GitHub: done.** The tracked files were checked for secrets before the first push (none found; `.env.example` holds placeholders only). `origin` is `https://github.com/samiulnahid/Educational-Learning-Platform.git`, and `main` is pushed (`cff27ca`, then `30f27d1`).

### Completed / in progress / pending

| Completed | In progress | Pending |
|---|---|---|
| F0, F1, F1.1 (approved), Master Instruction, foundation audit and reconciliation (docs D1–D6, Decision I3, git init), folder rename, GitHub remote, F2 (reviewed), F3 (reviewed), Step 5, S1-00 (architecture), F4 (F4.1–F4.6), S1.1–S1.8 (approved), S1.8b A1–A6, **S1 operationally closed (2026-11-11)**, S2.1a–S2.1c, S2.2 (S2.2a–S2.2e), S2.3 (accepted 2026-11-12 after the independent review and the paging documentation correction), S2.4 (accepted 2026-11-12 with the C1–C4 corrections and the D6 real-API verification), S2.5b, S2.5c (S2.6), S2.7, S2.8, **S2 closed (2026-11-13)**, **L1 closed (2026-11-18)**, OB-59 (2026-11-19), **S4 complete (2026-11-23)**; S4, OB-59 and Next.js 16.4.6 merged into `main` at `4ad8bc1` (2026-11-23); all 9 migrations applied locally (2026-11-23) | G3 backup restore-verification tool: committed as `f715c54`; PR #9 open and under review (not merged or deployed; never run against the local or a production database). G1 Email Outbox slice S1 is complete (committed `8b56c76` and pushed 2026-12-01; migration not applied locally; S2 implemented, committed as 802838d and pushed 2026-12-03; S2 migration not applied locally; S3 implemented and verified 2026-12-03, committed as 0f8eba4 and pushed, no migration; S4a implemented and verified 2026-12-03, committed as abc4c97 on feature/g1-s4-worker-host, fast-forward merged into main at ddaabe3, main pushed 2026-12-04 with GitHub main verified at 364c744, no migration). Otherwise none (OB-56 approved 2026-11-25: R and C are the next workstreams, none started; Deployment Readiness is a separate milestone, not started) | Deferred from F3: Dockerfiles (API, Worker, frontend), CI, Hangfire. Modules, in the approved order (OB-56, 2026-11-25): R (SZ-09) and C (content governance, L2–L9), then D (P1–P5), E (S3) and F (Zone 7); Zones 4–6 later; Zones 7–9 future only |

## Completed Steps

| Step | Description | Status | Date |
|---|---|---|---|
| F0 | Monorepo folder structure, root files, architecture and convention docs, module roadmap | Done | 2026-11-03 |
| F1 | ASP.NET Core solution with 8 projects, cross-cutting API setup, EF Core/PostgreSQL wiring, tests | Done | 2026-11-03 |
| Audit | Context recovery and foundation audit (new session); `CLAUDE.md` created | Done | 2026-11-03 |
| F1.1 | Migrate the backend from net8.0 to net10.0 (.NET 10 LTS) | **Done and approved** (final verification below) | 2026-11-03 |
| Doc | Original Master Instruction saved verbatim as `docs/MASTER_INSTRUCTION.md`; `CLAUDE.md` references it as the primary specification | Done (verified) | 2026-11-03 |
| Recon | Foundation audit and reconciliation: documentation fixes D1–D6, Decision I3 (persistence via module-specific interfaces), git initialized | Done | 2026-11-03 |
| F2 | Frontend foundation ("Step 3"): Next.js app, design system, 5 route areas, shared components, API client foundation, Playwright smoke tests | **Done, verified and reviewed** | 2026-11-03 |
| Step 5 | Frontend ↔ backend integration: API on 15080, CORS, validation filter, `/api/v1/system/health`, generated API types, `/dev/health`, root scripts, `.vscode/` | **Done, verified and approved** | 2026-11-04 |
| F3 | Local infrastructure ("Step 4"): Docker Compose (PostgreSQL 18, Redis 8, optional pgAdmin), Redis connection + readiness check, Testcontainers integration tests | **Done, verified and reviewed** | 2026-11-03 |
| S1-00 | Security Zone and localization architecture (docs only) | **Approved** | 2026-11-04 |
| F4.1–F4.3 | Localization PoC, backend localization (first migration), frontend i18n infrastructure | **Approved** | 2026-11-04 |
| F4.4 | All interface text in Bangla and English, lint rule, content tests | **Completed and approved** | 2026-11-04 |
| F4.5 | Full tests in both languages; proxy fix for the language-cookie race | **Completed and approved** (committed `dd37f37`) | 2026-11-04 |
| F4.6 | Documentation and status for F4 | **Completed and approved** (committed `4803974`) | 2026-11-04 |

### F4: Localization Foundation (completed 2026-11-04)

| Phase | Scope | Status |
|---|---|---|
| F4.1 | Proof of concept: `[locale]` root layout, static rendering under Cache Components, locale-level loading boundary (so the 404 HTML has the correct `lang` and `noindex`) | Approved |
| F4.2 | Backend: `platform.languages`/`platform.settings`, first migration, request localization, localized ProblemDetails, NFC input, `GET /api/v1/localization` | Approved |
| F4.3 | Frontend infrastructure: `next-intl`, `proxy.ts` language routing, `lp_locale` cookie, switcher, SEO alternates, Bengali font, Western-digit formats, `i18n:check` | Approved |
| F4.4 | Interface text in both languages (below) | **Completed and approved** |
| F4.5 | Full tests in both languages, plus the approved `proxy.ts` cookie-race fix (below) | **Completed and approved** |
| F4.6 | Documentation and status (below) | **Completed and approved** |

#### F4.4: interface text (completed and approved 2026-11-04, after a correction pass)

- **Messages:** 6 namespaces (`common` 34, `navigation` 22, `public` 43, `auth` 37, `panels` 9, `dev` 26 = **171 keys**), identical in `bn` and `en`. There is no `validation` namespace (decision D3: deferred to S1). **All Bangla texts are drafts pending native-speaker review** (`frontend/messages/README.md`, with a glossary).
- **Coverage:** every page, layout, error/loading/empty state, the 404 page text, metadata (titles, description, `og:description`; for the 404 title see the known issues below), accessibility labels (skip link, navigation, breadcrumb, drawer close buttons), the mobile navigation and `/dev/health` (technical names unchanged, decision D5). Class labels: `5ম শ্রেণি` … `12শ শ্রেণি` (decision D2). `global-error.tsx` imports both catalogs and shows both languages. `siteConfig.description` was removed (it is now `common.site.description`).
- **UI primitives (decision D4):** `Dialog`/`Sheet` require `closeLabel` when they show a close button. `Breadcrumb` requires `aria-label`, and `BreadcrumbEllipsis` requires `label`. They are not coupled to next-intl.
- **Enforcement (decision D6):**
  - ESLint `react/jsx-no-literals` is enabled for `src/app` and `src/components`, excluding `src/components/ui`, exactly the approved scope. The rule ships with `eslint-config-next`, so there is no new dependency. `src/features` is not covered. The allow-list contains punctuation and `404` only.
  - New `tests/e2e/i18n-content.spec.ts` runs on every public, auth, panel, dev and 404 page **in both languages**. It checks that no text of the other language is left (no English on Bangla pages, no Bangla on English pages). The check covers visible and screen-reader text, `aria-label`/`title`/`alt`/`placeholder`, the document title, the meta description, `og:description`, and open mobile drawers.
  - The same spec checks the localized title, description and `og:description` of every page in both languages, Bangla and English class labels, and 390px layouts.
  - Allowed Latin text on Bangla pages: the brand names on every page; `MCQ` on `/bn` only; `API`, `CORS`, `UTC`, `Next.js` and `ms` on `/dev/health` only.
- **Inventory (reconciled 2026-11-04):** the planning inventory listed **36 files** (not 37), all changed in F4.4:
  - **Home:** `(public)/page.tsx`.
  - **Public layout:** `public-header`, `public-mobile-nav`, `public-footer`, `config/navigation.ts`, `config/site.ts`, `skip-link`.
  - **Auth:** the four auth pages, `(auth)/layout.tsx`, `auth-unavailable-notice`.
  - **Panels:** `page`/`layout`/`error` of `student`/`admin`/`marketing` (9 files), plus `panel-topbar`, `panel-nav`, `panel-breadcrumbs`.
  - **Shared states and UI:** `loading-state`, `loading-skeleton`, `error-state`, `ui/dialog`, `ui/sheet`, `ui/breadcrumb`.
  - **Dev:** `dev/health/page.tsx`, `dev/layout.tsx`, `api-check-result`, `browser-api-check`.
  - **Global error:** `global-error.tsx`.

  **Additional F4.4 files:**
  - Code: `panel-shell.tsx`, the root `[locale]/layout.tsx` (metadata), `i18n/request.ts`, `eslint.config.mjs`.
  - The four `loading.tsx` files (`[locale]`, `student`, `admin`, `marketing`).
  - The message catalogs, `messages/README.md` and `tests/e2e/i18n-content.spec.ts`.
  - Test updates: `smoke.spec.ts`, `i18n.spec.ts`, `integration/api-connection.spec.ts`.

  **Changed in F4.3, not in F4.4:** `site-logo.tsx`, `route-error.tsx`, `not-found.tsx`, `(public)/layout.tsx`. **Deleted in F4.1:** `src/app/loading.tsx`. F4.4 deleted no files.
- **Build fix found during verification:** translated labels in `loading.tsx` made every page fail static prerendering, because `loading.tsx` has no `params` and next-intl then read the request. The four `loading.tsx` files are now Client Components. `i18n/request.ts` also prefers an explicit `getTranslations({ locale })` locale. The static rendering profile is unchanged.
- **Final verification (after the correction pass):**
  - **Static checks:** `format:check`, `lint`, `typecheck` and `i18n:check` (171 keys) passed.
  - **Build:** the production build (`next build`) passed. Public, auth and panel pages are ○ static; `/dev/health` and the catch-all 404 are ◐ partial, as before.
  - **Full E2E:** `test:e2e` 85 passed, 1 skipped (by design).
  - **API integration:** `test:e2e:api` was last verified with 3 passed, with the API and Docker PostgreSQL/Redis running. It was **not re-run during the correction pass**, which did not change it.
  - **Dev mode** (bn/en, 1280px and 390px, 72 page loads): no console or hydration errors, correct `lang`, no Bengali digits, no horizontal overflow.
- **Intermittent F4.3 language-switcher test** (record as of F4.4; **root cause found and fixed in F4.5**, see "F4.5" below):
  - Test: `i18n.spec.ts` "panel: switches language but keeps the unprefixed URL". In 2 of 6 full runs, `/admin` still rendered in Bangla after switching to English.
  - Run history: **4 passes out of 6 full runs** (1 run before the two failures, 3 after them), plus 10/10 in isolation. The full run after the correction pass also passed.
  - **Cause unknown. F4.4 has not been ruled out as a contributing factor**: it changed the panel pages and made `loading.tsx` a Client Component. A `net::ERR_NETWORK_CHANGED` event happened on this machine during the same session, but it is not linked to the failures.
  - At the end of F4.4: not fixed; to be investigated.
- **Known, pre-existing (not changed by F4.4):**
  - The 404 page's document title is the site name in both languages. `not-found.tsx` exports `generateMetadata` (`common.notFound.metaTitle`), but it is not applied to the 404 rendered by the catch-all route. The page text is translated. This is an F4.3 gap; a fix needs approval.
  - `/dev/health` titles have no `| Educational Learning Platform` suffix, because the dev layout's plain-string title replaces the root title template.
  - Panel dashboard titles are `Dashboard | Educational Learning Platform`, without the panel name: by Next.js rules, a layout's `title.template` does not apply to the `page.tsx` in its own segment. This was the same before F4.4.
  - In dev mode, the catch-all 404 route logs a Next.js "Could not validate `instant`" diagnostic (approved F4.1 design, dev only).
- **Not changed in F4.4:** F4.4 introduced **no backend, database, migration, Docker, authentication or API-contract changes**, and no routing, proxy or cookie-configuration changes. The staged F4.1 renames and all other existing changes are preserved. Nothing committed or pushed. (Later committed locally as approved: see the Source control row.)

#### F4.5: full tests in both languages (completed and approved 2026-11-04)

- **Baseline (before any change):** `npm run check`, `npm run test:backend` (84 passed), `test:e2e` (85 passed, 1 skipped) and `test:e2e:api` (3 passed) all passed.
- **Language-cookie race, fixed (approved change in `frontend/src/proxy.ts`):**
  - **Root cause.** The proxy set `lp_locale` on every request to a prefixed path, background router prefetches included. A prefetch of `/bn` started before a switch to English finished after it and set the cookie back to `bn`; the next panel then rendered in Bangla, and the router re-requested it about 50 times.
  - **Evidence.** The switcher test failed 4 of 40 times when repeated 20× per project under load. All 4 traces show the same sequence.
  - **Fix.** The cookie is written only for page loads. Next.js strips its router headers (`rsc`, `next-router-prefetch`) before the proxy runs, so the proxy uses standard browser signals: `Sec-Fetch-Mode` (`navigate` = page load), and without it the `Accept` header (`text/html` with q > 0 = page load; router fetches send `*/*`). Redirects, rewrites, cookie attributes and language priority are unchanged.
  - **Regression tests** in `proxy.spec.ts`: page loads with and without Fetch Metadata still set the cookie; router fetches (`next-router-prefetch`, `rsc`, and older-browser `Accept: */*`) never set or overwrite it.
  - **After the fix:** the same repeated switcher test passed 40/40 three times, and every full E2E run passed.
- **New coverage:**
  - **Smoke tests in both languages** (`smoke.spec.ts`), with expected texts from the catalogs:
    - home sections; header navigation, and on mobile the drawer navigation and its close button;
    - disabled auth forms (submit buttons inside their labelled forms);
    - panel navigation `aria-current`, breadcrumbs (panel link and current page) and the panel drawer;
    - the 404 page and its home link.
  - **English anchors:** a small set of literal English assertions guards the catalogs against accidental changes.
  - **`/dev/health` error states in both languages** (`i18n-content.spec.ts`): the real `ErrorState` reached through real network failures, without the API. Checked: the server and browser error titles, the translated message, the error code and support reference marked `translate="no"`, retry, and no text of the other language. These tests skip themselves when the API is reachable.
  - **API integration in both languages** (`integration/api-connection.spec.ts`): the success state in Bangla and English (labels, `সচল`/Healthy badges, dependency list, CORS, no text of the other language), and the proxy's platform default matching `GET /api/v1/localization` (read-only).
  - **Bengali font** (`i18n.spec.ts`): Bangla headings use `Noto Sans Bengali`, and the font face is actually loaded.
  - **Drawer interactions** run with browser-error and hydration tracking in both languages.
- **Shared helpers:** `tests/e2e/support/i18n.ts` (catalogs, locale cookie, error tracking) and `tests/e2e/support/page-texts.ts` (page-text collection and the per-page allow-list), used by the content, smoke, i18n and integration specs.
- **Final verification:**
  - **Static checks:** `npm run check` passed (backend build with 0 warnings, then format, i18n, lint, typecheck).
  - **Backend:** `npm run test:backend` 84 passed.
  - **Switcher test:** 40/40 passed (20× per project under load).
  - **Full E2E:** `test:e2e` 120 passed, 3 skipped (by design) in each of 5 consecutive runs. The 3 skips: the desktop-only link crawl on mobile, and the mobile-only drawer-close test on desktop (bn, en).
  - **API integration:** `test:e2e:api` 5 passed.
  - **Build:** the production build passed with the same static profile.
- **Remaining limitations:**
  - **Older browsers** (no Fetch Metadata) are covered only by simulated proxy requests; Playwright's browsers all send Fetch Metadata.
  - **Non-browser clients** without `text/html` no longer receive the language cookie (deliberate).
  - **Not covered by e2e:** route-level `error.tsx` boundaries and `global-error.tsx` (no fault-injection page, decision D3); `loading.tsx` labels (too short-lived to assert).
  - **Unchanged known issues:** the 404 title, the `/dev/health` title and the panel titles (see F4.4); the Bangla texts still need native-speaker review.
- **Not changed in F4.5:** backend, database, migrations, Docker, authentication, API contracts and all other application code; the only application change is the approved `proxy.ts` fix. Nothing committed or pushed.

#### F4.6: documentation and status (completed and approved 2026-11-04)

- **Approach (decisions D1–D5):**
  - `docs/architecture/localization.md` is the single detailed reference, describing the implementation as built: routing and cookie (§3.1), the cookie-race fix and browser compatibility (§3.2), testing (§8) and known limitations (§9). Other documents summarize and link.
  - **Resources (D2):** the shared `ErrorMessages` resource is documented as built; module resources follow from S1.
  - No separate F4 module document (D3).
- **Updated:**
  - **Reference and READMEs:** `localization.md`, `frontend/README.md`, `backend/README.md`, root `README.md`, `docs/api/README.md` (`GET /api/v1/localization`, language conventions), `infrastructure/README.md` (`npm run db:migrate` after a reset).
  - **Other docs:** `frontend-architecture.md`, `backend-architecture.md` §7.9, `system-overview.md`, `database-design-principles.md`, `module-roadmap.md` (Phase 0 and F4 marked as done), `frontend/messages/README.md` (adding texts; corrected allow-list location).
  - **`CLAUDE.md`:** the stack row says "implemented in F4" (D4).
  - **This file:** the F4 status, plus corrected F3/Step 5 push status (both commits are on `origin/main`).
- **Corrected contradictions:**
  - "No migrations exist yet" (`backend/README.md`);
  - per-module `.en.resx` resources and per-locale fonts (the plan, not the build);
  - the pre-`[locale]` folder trees;
  - `proxy.ts` "(later, S1)";
  - the allow-list location in `messages/README.md`.
- **Verification:**
  - `npm run check` passed (backend build with 0 warnings, then format, i18n, lint, typecheck).
  - The relative-link and anchor check of all 17 Markdown files passed (74 links, none broken; the checker was confirmed to detect a broken anchor).
  - The final scan for "from F4", "added in F4", "no migrations", plan-era font and folder statements found nothing outside dated history entries of this file.
- **Not changed:** application code, tests, configuration, database, migrations, infrastructure and `MASTER_INSTRUCTION.md`. Known issues are carried over unchanged (`localization.md` §9). Nothing committed or pushed.

### L1: Academic Structure (LZ-01; formally closed 2026-11-18; L1.1–L1.2b.1 accepted 2026-11-13; L1.3 and L1.4 accepted 2026-11-18)

Binding design: the corrected L1-B report with the owner decisions B1–B4 (accepted 2026-11-13). **Status (2026-11-18):** L1.1, L1.2 (API) and L1.3 (admin frontend) are implemented and accepted; L1.4 (real-API verification and the module documentation) was accepted on 2026-11-18, and **L1 was formally closed on 2026-11-18** (see "L1 closure" below). (When this section was first written, only L1.1 was implemented.) Student browsing, the Redis tree cache (B4), class assignment (S4), subscriptions, academic sessions and the NCTB English Version are not part of L1.

**L1.1: Academic domain, persistence and migration M3 (2026-11-13; not committed; not applied to any local database):**
- **Domain (`Domain/Academic/`):** `Class` (fixed grades 5–12; groups only from Class 9), `CurriculumEdition`, the abstract `AcademicNode` (Draft → Published → Archived, restore to Draft, soft delete only for a never-published Draft, ordering from 1, `xmin` version) with `Subject` (edition, class, upper-case code, `subject_groups` via `SubjectGroupAssignment`), `Chapter`, `Topic`, `Subtopic`, their translations (trimmed, NFC, 1–200 / ≤ 2000 characters) and `AcademicReferenceData` (the fixed ids and the seed values, one source for the seed, the code and the tests).
- **Reference data:** classes `00000000-0000-7000-8000-000000001005` … `…001012` (the grade is in the id); one edition `…002001`, code `NCTB-BN-INITIAL`, label "NCTB Bangla Version — Initial Edition", board NCTB, stream BanglaVersion, primary language `bn`, Active, **provisional** (decision B1: an internal identifier, not an official NCTB edition name; `official_title` and `official_year` stay empty until verified details are recorded by a reviewed migration).
- **Persistence (`Infrastructure/Persistence/Configurations/Academic/`):** schema `academic` with exactly **11 tables**: `classes`, `curriculum_editions`, `subjects`, `subject_groups`, `chapters`, `topics`, `subtopics`, `subject_translations`, `chapter_translations`, `topic_translations`, `subtopic_translations`. Check constraints as in L1-B §3; partial indexes `WHERE is_deleted = false` (unique subject code per edition and class; sibling order); 15 foreign keys, all `ON DELETE RESTRICT`; `xmin` concurrency tokens on the node and translation tables; global soft-delete query filters on the four node types (the first in the codebase).
- **Permissions:** `academic.manage` (`…0109`) and `academic.publish` (`…0110`), both **delegable**, group `academic` (`PermissionGroups.Academic`); the catalog has **10** entries; no role mapping is seeded. The startup check (R5) is unchanged and now verifies 10 entries. Frontend: bn/en labels for the group and both permissions; both are marked "not effective yet" until their endpoints exist (L1.2/L1.3).
- **Migration M3 `20261113091934_Academic_Initial`**, directly after M2 `20261112115626_Identity_TwoFactor`: creates the schema and the 11 tables, seeds the 8 classes and the edition, inserts the 2 permission rows. Down removes role mappings of the two permissions first, then the permission rows, the tables and the schema (destroys academic data; development only). Generated and reviewed offline (connection strings pointed at an unreachable port); applied only to disposable Testcontainers databases.
- **Local database (as of L1; superseded on 2026-11-23, when M2 and M3 were applied, see "Post-S4 merge"):** **M2 and M3 are NOT applied** to the owner's `learning_platform` database. EF applies migrations in order, so M3 cannot be applied without M2: it needs M2's separate approval, its own approval and verified backups before and after. **Rollback note:** an older 8-entry API build refuses to start against an M3 database (startup check), so a binary rollback also needs M3's Down.
- **Tests (L1.1, before L1.1a):** backend `dotnet test` **1,416 passed** (593 unit + 823 integration, 0 skipped); `dotnet build -warnaserror` 0 warnings. New: `AcademicDomainTests` (unit) and `AcademicSchemaTests` (integration: 11 tables, seeds equal the constants, every check, partial unique index, restrict foreign keys, defaults, EF round trip with groups, translations and the soft-delete filter, `xmin` conflict, M3 Down/Up). Updated for M3: the permission catalog tests (10 entries), `RolePermissionSchemaTests` and `TwoFactorSchemaTests` (restore to the latest migration), `MigrationSafetyTests` (6 migrations, 10 permissions, 11 academic tables), `IdentityModelDriftTests` (reads the `xmin` system column), `PermissionCatalogStartupCheckTests` (an M2-only database stops startup naming both academic permissions). Frontend: `test:unit` 289 passed; Roles & Permissions e2e (3 specs, both projects) 178 passed; root `npm run check` exit 0 (i18n 498 keys, bn/en parity).

**L1.1a: correction after the independent L1.1 review (2026-11-13; accepted 2026-11-13 after the final independent review, H1 withdrawn; not committed; M2/M3 still not applied locally):**
- **H1 (removing required children) was measured on a disposable database and is NOT reproducible.** The review assumed that removing a translation or subject group from its collection fails to save under `DeleteBehavior.Restrict`. In fact EF Core 10 deletes such a removed row on save (orphan deletion for a required relationship); the database `RESTRICT` restricts deleting the parent, never the child. Two tests now pin this behavior.
- **Domain API (as requested):** `RemoveTranslation(languageCode)` on all four levels returns the removed translation (`null` when none), and `Subject.SetGroups` returns the removed assignments. Groups that stay keep their rows; a removed group can be added again. Add and update behavior is unchanged. No foreign key changed (all 15 stay `RESTRICT`), no cascade, no `ClientCascade`, no hard delete of an academic item.
- **Persistence responsibility (for L1.2):** no repository exists yet, so L1.1a adds no helper. The L1.2 repositories delete every row returned by `RemoveTranslation`/`SetGroups` explicitly (EF `Remove`/`RemoveRange` in the same unit of work), so deletion does not depend on EF's orphan handling and each removal can be audited.
- **M3 corrected in place** (same id `20261113091934_Academic_Initial`, still directly after M2): the four `ck_<level>_translations_name` checks are now `name ~ '[^[:space:]]'` (at least one non-whitespace character; rejects names of only spaces, tabs or line breaks), identically in the configuration, the migration, its Designer and the model snapshot. Nothing else in the schema changed (11 tables).
- **New disposable-database tests (`AcademicSchemaTests`):** explicit deletion of removed translations (all four levels) and re-adding the same language; group replacement leaving exactly the new set, re-adding a removed group, clearing all groups; the measured orphan deletion (translations, groups); a stale translation version is a `DbUpdateConcurrencyException` and the newer value is kept; soft-delete filters for Subject, Chapter, Topic and Subtopic; the five partial indexes in PostgreSQL (`WHERE (is_deleted = false)`); whitespace-only names (spaces, tab, line feed, mixed) rejected and a name with visible characters accepted on every translation table.
- **Notes for L1.2 (implementation rules):**
  - Never query `*_translations` or `subject_groups` on their own in a way that returns rows of soft-deleted items (the soft-delete query filters cover only the four item tables): read them through their filtered parent, or join on it.
  - `SetTranslation` decides between add and update from the loaded `Translations`: the `GetForUpdate` repository methods must load the translations (and, for subjects, the groups) with the item, and document it.
  - Delete the rows returned by `RemoveTranslation` and `SetGroups` explicitly (above).

**L1.2a: Subjects admin API (2026-11-13; accepted 2026-11-13 with follow-ups, all handled in L1.2b; not committed; M2/M3 still not applied locally):**
- **Endpoints** (`/api/v1/academic`, all `no-store`, all `academic.manage`; listed in `docs/api/README.md`): editions and classes (reference reads, subject counts, class scope applied), the subject list (`PagedResponse`, display order; filters edition, status, group, missing language), detail, create, update (code and groups; class and edition immutable), translation add, replace and remove, publish and unpublish (also `academic.publish`), archive (a Published subject also needs `academic.publish`, checked in the handler), restore, soft delete, reorder. No chapters, topics or subtopics (L1.2b).
- **Write path (`SubjectCommands`):** class scope through `IClassAccessService` (out of scope or unknown: 404), then one transaction: the class row lock (`SELECT … FOR UPDATE`; all subject writes of a class are serialized), the subject loaded WITH translations and groups, its class and edition (a retired edition refuses writes). Failures and "no change" roll back (nothing written, nothing audited). Versions are PostgreSQL `xmin` as opaque strings, compared under the lock; a group-only change still writes the subject row (`MarkChanged`), so its version changes. Removed translations and group assignments are deleted explicitly (`DeleteTranslation`, `DeleteGroupAssignments`). Nothing is hard-deleted; all foreign keys stay `RESTRICT`; no new migration.
- **Rules:** groups only for Classes 9–12 (none: common); subject code unique per class and edition among non-deleted subjects; at most 100 subjects; publishing needs the edition-primary and platform-default translations (today Bangla only; English optional); a required translation of a Published subject cannot be removed; delete only a never-published Draft without chapters and not referenced (`IAcademicReferenceCheck`, none registered yet).
- **Class scope:** the Security contract `IClassAccessService` (`Application/Identity/Authorization`) with the development implementation `UnscopedClassAccessService` (every authenticated session sees every class; no assignment or subscription logic); S4 replaces it (**done in S4.2**: `ClassAccessService`).
- **Audit:** `academic.node_created`, `node_updated`, `translation_saved`, `translation_removed`, `node_published`, `node_unpublished`, `node_archived`, `node_restored`, `node_deleted`, `children_reordered` (entity `subject`, or `class` for a reorder). Values are codes, groups, languages, names and statuses only; the subject code is stored as `subjectCode`, because the redactor treats a key named `code` as a secret.
- **Errors:** 17 `academic.*` codes, each with a title and detail in `ErrorMessages.resx` and `ErrorMessages.bn.resx`.
- **Deferred:** `IAcademicTreeReader` (no consumer yet; L1.2b with the lower levels); regenerating the frontend `schema.ts` and the audit labels of the new actions (L1.3); the Redis tree cache (B4).
- **Tests:** backend `dotnet test` **1,487 passed** (619 unit + 868 integration, 0 skipped); `dotnet build -warnaserror` 0 warnings. New: `AcademicSubjectsApiTests` (30 tests: 401 and 403 per role and permission, the publish and archive permission combination, create rules and validation, bilingual problems, every error code localized in bn and en, list paging, order and filters, classes and editions, update with versions, no change and archived, class and edition immutability, translations with versions, the required-translation rules, lifecycle transitions and audit, soft delete rules, reorder); `AcademicSchemaTests` +3 (removing and re-adding a translation and a group in one unit of work, F2; on a subject loaded without its translations a removal finds nothing and an update becomes a refused duplicate, F3); `AcademicSubjectRulesTests` (unit).

**L1.2b: Chapters, Topics and Subtopics admin API, plus the L1.2a review follow-ups (2026-11-13; accepted 2026-11-13 with follow-ups, handled in L1.2b.1; not committed; M2/M3 still not applied locally):**
- **Endpoints** (listed in `docs/api/README.md`; one `AcademicHierarchyController`): per level the child list and create under the parent, reorder, detail with `ancestors`, translation add/replace/remove, publish/unpublish/archive/restore and soft delete. Every endpoint requires `academic.manage`; publish and unpublish also `academic.publish`; archiving a Published item checks it in the handler. The response shape is the subjects' (nested `node`; `code` null, `groups` empty). No update of the item itself: chapters, topics and subtopics have no fields besides their translations, and the parent never changes.
- **Write path (`HierarchyCommands`):** the subjects' discipline: class scope through `IClassAccessService` (unknown, deleted or out of scope: the level's 404), then one transaction with the SAME single class lock as every subject write of the class, the item WITH its translations, its parent and its edition; every check on committed state (limit, order, parent status, versions) after the lock; failures and no-ops roll back without writes or audit; removed translations deleted explicitly. The domain got level-independent members (`GetTranslations`, `SetContentTranslation`, `RemoveContentTranslation`) and `AcademicHierarchy` (parent and child levels).
- **Rules:** no create, publish or restore under an Archived parent (`422 academic.node.parent_archived`); a Published item under a non-Published ancestor is `HiddenByAncestor`; no cascading status changes; delete only a never-published Draft without children; at most 100 children per parent; required translations as for subjects.
- **Review follow-ups:** **L1** the class lock is now `FOR NO KEY UPDATE` (still serializes academic writes; does not block foreign-key inserts that reference the class, e.g. S4 assignments), documented in the repository; **L3** the translation route language is validated as a request object (`AcademicLanguageRoute`), so every `validation.failed` has the `errors` map; **L4** `missingLanguage` must be an enabled language (400 otherwise; before, an unknown code matched everything). **M1, M2, L2** are tests (below).
- **New errors:** `academic.chapter.not_found`, `academic.topic.not_found`, `academic.subtopic.not_found`, `academic.node.parent_archived` (bn and en); 21 academic codes in total.
- **Deferred (accepted):** `IAcademicTreeReader` (no consumer yet); `schema.ts` and audit labels (L1.3).
- **Tests (new):** `AcademicHierarchyApiTests` (tree with ancestors and audit, level 404s, archived-parent rules, visibility, permissions, translations with versions and required languages on every level, delete and reorder, child paging, filters and limit, the `errors` map for body, query and route values in bn and en, the subject's `updated_at`, `updated_by` and version after a group-only change); `AcademicConcurrencyTests` (M1: a held class lock makes subject and chapter writes wait while another class proceeds, detected from `pg_stat_activity`; parallel same-code creates give one subject; parallel creates near the limit stop at exactly 100 for subjects and chapters; parallel reorders: one wins, positions stay 1..n; L1: an FK insert is not blocked under `FOR NO KEY UPDATE` and is under `FOR UPDATE`); `AcademicClassScopeTests` (M2: a test-only `IClassAccessService` for Class 6 only; the class list is filtered; every list, read, create, update, translation, lifecycle, delete and reorder route of all four levels on another class is the level's 404 and changes nothing and audits nothing; the same reads and creates inside the scope work); `AcademicAuditRollbackTests` (L2: with the academic audit insert failing, seven write paths answer 500 without internal details and leave no change and no audit row); `AcademicSchemaTests` +2 (automatic deletion of removed translations on chapters, topics and subtopics; remove and re-add in one unit of work on a lower level); `AcademicHierarchyRulesTests` (unit).

**L1.2b.1: owner Rules A and B, and the L1.2b review test gaps (2026-11-13; accepted 2026-11-13, PASS WITH FOLLOW-UPS; not committed; M2/M3 still not applied locally):**
- **Rule A (owner decision):** no chapter, topic or subtopic is created, published or restored when ANY ancestor in its chain is Archived (recursive; was the direct parent only): `422 academic.node.parent_archived`. Implemented with `IAcademicNodeRepository.IsSelfOrAncestorArchivedAsync`, read under the class lock. Visibility unchanged.
- **Rule B (owner decision):** reordering the DIRECT children of an Archived parent is refused with the same `422 academic.node.parent_archived`; a higher Archived ancestor does not prevent it. Subjects (ordered within a class, which has no status) are unaffected.
- **Recorded authoritatively** in the new [docs/modules/academic-structure.md](docs/modules/academic-structure.md) (the binding L1 rules, including B1–B4) and in `docs/api/README.md`.
- **Tests:** Rules A and B on every level (create below an archived parent and below an archived higher ancestor; publish and restore below an archived ancestor; reorder under an archived direct parent refused, under a Draft parent with an archived grandparent allowed; every refusal leaves the data, versions and audit count unchanged; allowed again after restoring); review **L1**: the lock-wait test now observes two waiting backends in `pg_stat_activity` (the chapter request itself waits); **L2**: an open transaction that inserted a row referencing the class (holding `KEY SHARE`, proven by a `FOR UPDATE` probe that times out) does not block subject and chapter writes through the real repository lock; **L3**: the audit rollback covers 18 write paths (subject create and update; create on all three lower levels; translation save on chapter and subtopic and translation removal on chapter and topic (corrected 2026-11-13: not both operations on all three levels); publish, unpublish, archive, restore; reorder on two levels; delete on two levels).
- **Results:** backend `dotnet test` **1,524 passed** (630 unit + 894 integration, 0 failed, 0 skipped, exit code 0, no aborts); academic subset 114 passed; `dotnet build -warnaserror` 0 warnings; root `npm run check` exit 0. The full integration run took 6 min 43 s this time (11 min in L1.2b; it varies with the machine and the parallel containers).
- **Not done here (separate decision):** test-duration optimization.

**Pause (2026-11-13 → planned resumption 2026-11-17):** development paused because the Claude session ended. **L1.3 has NOT started.** Handover checkpoint: [docs/handover/L1.3-RESUME-CHECKPOINT-2026-11-13.md](docs/handover/L1.3-RESUME-CHECKPOINT-2026-11-13.md) (state, decisions, follow-ups, environment, migration status, the L1.3 prompt and the resume instruction). All L1 work is uncommitted on `feature/l1-academic-structure` (HEAD `a89d1e5`); M2 and M3 remain NOT applied to the local `learning_platform` database.

**Open follow-ups after L1.2b.1 (none blocks L1.3):**
- Documentation correction (review L1, done in this file): the audit-rollback test covers translation **save on Chapter and Subtopic** and translation **removal on Chapter and Topic**; the total of 18 write paths is correct.
- Optional Rule A tests: publish a Subtopic, restore a Chapter, restore a Topic under an Archived ancestor (**done in L1.3; passed 2026-11-18**, see L1.3).
- Test-duration optimization (separate measured decision).
- `IAcademicTreeReader` with its first consumer; `schema.ts` and the academic audit labels in L1.3 (**done in L1.3**); native review of the Bangla class labels.

#### L1.3: Academic administration frontend (accepted and closed 2026-11-18; PASS WITH FOLLOW-UPS)

- **Scope:** Admin › Academic structure for the NCTB Bangla Version (provisional edition `NCTB-BN-INITIAL`): the edition and Classes 5–12; subjects, chapters, topics and subtopics; translations (Bangla required, English optional); the Draft/Published/Archived lifecycle with publish, unpublish, archive, restore and soft delete; keyboard reordering; filters; visibility including `HiddenByAncestor`; Rules A and B in the interface; all 21 `academic.*` errors; bn/en; responsive and accessible. Design and files: [frontend-architecture.md §5.9](docs/architecture/frontend-architecture.md#59-admin--academic-structure-l13). Not included: L1.4, student browsing, Redis caching, subscriptions, the English Version and other boards.
- **Contract:** `frontend/src/lib/api/schema.ts` was regenerated from a temporary API's OpenAPI document; the diff contains additions only. No database was used: Development environment, Swagger on, the API on `localhost:15581`, deliberately unreachable PostgreSQL and Redis connection strings, and a throwaway JWT key and certificate in the session scratchpad. After generation the API was stopped, the port confirmed free and the key material deleted.
- **Wiring:** an `academic` namespace (bn/en); the navigation item "Academic structure" (`academic.manage`); `PERMISSIONS.academicManage`/`academicPublish`; the two academic permissions are no longer marked "not effective yet" on Roles & Permissions; audit labels for the 10 `academic.*` actions and the entity types `subject`, `chapter`, `topic`, `subtopic`, `class` (30 known actions). The test-only stub API gained `tests/e2e/support/stub-academic.mjs`.
- **Backend:** no production code changed. One integration test was added to `AcademicHierarchyApiTests` (`RuleA_SubtopicPublish_AndChapterAndTopicRestore_AreRefused_BelowAnArchivedAncestor`), covering the optional L1.2b.1 follow-up. It builds with 0 warnings. **Run alone on 2026-11-18 with the owner's approval: 1 passed, 0 failed** (`dotnet test --filter` on this test only; disposable Testcontainers PostgreSQL `postgres:18.6-alpine` with the database `learning_platform_tests`, Redis `redis:8.10.3-alpine` and the Ryuk helper, random names and ports, no named volumes). Afterwards no `org.testcontainers` container remained. The project containers, volumes and network were identical to the baseline taken before the run (ids, start and finish times, restart policies, volume creation times): not started, changed or removed. The full backend suite was not rerun; no production code changed since L1.2b.1 (1,524 passed).
- **Verification (2026-11-18):** frontend `test:unit` **301 passed** (12 new); `tests/e2e/academic.spec.ts` **26 passed** (13 tests × desktop and mobile); full `test:e2e` **810 total: 805 passed, 0 failed, 5 skipped (the known conditional skips)**; root `npm run check` **exit 0** (backend build 0 warnings, Prettier, i18n 10 namespaces and 683 keys with bn/en parity, ESLint, typecheck).
- **Recommendation, not executed:** `next build` reported known vulnerabilities in the installed Next.js version and recommended `next upgrade --agent=security`. The upgrade was not run because it changes dependencies, which is outside L1.3, and it needs the owner's decision. The check sometimes fails the build start; a retry passed.
- **Safety:** no Git command was run; the local `learning_platform` database was not touched; M2 and M3 remain NOT applied locally; no project container or volume was used, started or removed.
- **Review correction M1 (2026-11-18; the first independent review's verdict was NEEDS CORRECTIONS):**
  - **Problem:** the subject settings form treated a class list that was loading or had failed as "no groups" and saved `groups: []`. The API replaces the whole group set, so this would erase a Class 9–12 subject's groups.
  - **Fix:** the form now saves only once the subject's class is known. While loading it shows a status message; on failure (or a class missing from the list) it shows an error with "Load the class again". In both cases the code field and Save are disabled. New bn/en keys: `settings.classLoading`, `settings.classLoadError`, `settings.classRetry`.
  - **Unchanged:** the backend, the API contract and the Classes 5–8 behaviour.
  - **Tests:** 4 new e2e tests × desktop and mobile, covering class loading, a failed class list with retry, a Class 9 code change that keeps the groups and group changes that send the complete set, and Classes 5–8. With the old fallback restored, the loading and failure tests fail.
  - **Results:** `tests/e2e/academic.spec.ts` **34 passed**; `test:unit` **301 passed**; root `npm run check` **exit 0** (i18n 686 keys). The full `test:e2e` suite was not rerun after M1.
  - **Re-review (read-only, 2026-11-18):** PASS WITH FOLLOW-UPS; M1 fully resolved (no save is possible while the class is unknown; a class's group support is fixed by its grade, so a stale class list cannot enable an unsafe save).
- **Acceptance (owner, 2026-11-18): L1.3 formally accepted and closed.** Final review verdict: PASS WITH FOLLOW-UPS. M1 resolved. Accepted evidence: `test:unit` 301 passed; academic e2e after M1 34 passed; full `test:e2e` before M1 805 passed, 5 skipped (not rerun after M1); root `npm run check` exit 0; the new backend Rule A regression test 1 passed.
- **Deferred follow-ups (accepted, not blockers; not implemented):**
  - **M2:** an academic accessibility spec like `roles-permissions-a11y.spec.ts` and `audit-log-a11y.spec.ts` (contrast in light and dark, target size, keyboard focus, reduced motion), plus browser tests for: load error with retry, a malformed answer, an unknown id or non-GUID URL, a settings conflict, and read-only settings of an archived subject.
  - **L1:** the create dialog silently drops an English description when the English name is empty (`create-node-dialog.tsx`).
  - **L2:** API field errors about the English translation are shown at the Bangla name field (`create-node-dialog.tsx`).
  - **L3 (reorder accessibility):**
    - the move announcement is `aria-live="assertive"`, but frontend-architecture §5.9 says "polite";
    - focus is lost when a moved item reaches the first or last position, after reorder Save or Cancel, and when lifecycle buttons swap (`node-list.tsx`, `lifecycle-actions.tsx`).
  - **L4:** after a delete, the reload of the deleted item (404) runs before navigating away, so "not found" flashes briefly (`queries.ts`, `lifecycle-actions.tsx`).
  - **L5:** "Change order" depends on the filtered total; a page beyond the last one shows the empty state without paging (`node-list.tsx`).
  - **L6:** inaccurate wording:
    - `frontend/src/features/audit/labels.ts` says "the 30 action codes the backend writes today", but the backend writes 37 (the 7 two-factor actions are still unlabelled, a known S2.5b limitation);
    - frontend-architecture §5.9 says the API refuses archiving a Published item "with its own message", but the interface hides that action and the API would answer with the generic 403.
  - **L7:** the `academic_node_parent_archived` message (bn/en) says reordering is impossible "below an archived item"; Rule B refuses it only under an Archived direct parent.
  - **L8:** the comment at `AcademicAuditRollbackTests.cs:60` says "save and removal, chapter and topic"; the code saves on Chapter and Subtopic and removes on Chapter and Topic.
  - **I1:** unknown language, group or status codes from the API would show as message keys instead of raw codes.
  - **I3:** after a translation 409 the typed values stay and the version refreshes, so a second Save overwrites the other change without showing it.
  - **M1 re-review:**
    - **N1:** no progress indication while the class list is being reloaded;
    - **N2:** a loaded class list without the subject's class shows "could not be loaded" with a retry that cannot help (not reachable today);
    - **N3:** the Enter-key assertion presses a disabled input, and the "no save sent" check runs immediately;
    - **N4:** the loading and error tests detect the old behaviour through the screen, not through a group-less PUT, and no test reloads to check the saved groups;
    - **N5:** the failure test depends on `QUERY_MAX_RETRIES = 2`;
    - **N6:** the loading test's 4-second delay may be timing-sensitive under heavy load.
  - **Also still open:**
    - the Next.js security-upgrade recommendation (needs an owner decision; dependency change);
    - native review of the Bangla class labels;
    - the test-duration optimization;
    - `IAcademicTreeReader`.

#### L1.4: real-API verification and module documentation (accepted 2026-11-18; PASS WITH FOLLOW-UPS)

- **Scope (approved 2026-11-18):** verify the L1.3 pages against the real API on DISPOSABLE infrastructure; complete `docs/modules/academic-structure.md`; cross-check `docs/api/README.md`; update the status documents. No feature, endpoint or production code was added or changed. The deferred follow-ups were not implemented.
- **Docker baseline (before):** `learning-platform-postgres-1`, `learning-platform-redis-1`, `learning-platform-pgadmin-1` and `naughty_elion`, all stopped (`learning-platform-redis-1` stopped since 08:32:22 UTC; restart policy `unless-stopped`); volumes `learning-platform_postgres-data`, `_redis-data`, `_pgadmin-data`; networks `bridge`, `host`, `none`, `learning-platform_default`. Ids, start and finish times, restart counts and volume creation times recorded.
- **Disposable infrastructure:**
  - Containers: `lp-l14-verify-postgres` (`postgres:18.6-alpine`, `127.0.0.1:55442`, database `lp_l14_verify`, tmpfs storage) and `lp-l14-verify-redis` (`redis:8.10.3-alpine`, `127.0.0.1:56389`, tmpfs, no persistence, password). Both labelled `lp.purpose=l14-verify-disposable`; no volume created, no mounts.
  - API: Development, `http://localhost:15080`. All five user-secret keys (`ConnectionStrings:Postgres`, `ConnectionStrings:Redis`, `Jwt:SigningKey`, `DataProtection:Certificate:Path` and `:Password`) were overridden by environment variables with throwaway values (a generated JWT key and an openssl certificate in the session scratchpad). The API process's TCP connections were checked: only `127.0.0.1:55442` and `127.0.0.1:56389`.
- **Migrations (disposable database only):** all **six** repository migrations, `20261104040248_Platform_AddLanguagesAndSettings` … `20261112115626_Identity_TwoFactor` (M2) and `20261113091934_Academic_Initial` (M3); verified in `public.__ef_migrations_history`, with 8 classes, the edition `NCTB-BN-INITIAL` and 10 permissions seeded. (The approval said "seven"; the repository has six, and all of them were applied. Nothing is missing.) **M2 and M3 remain NOT applied to the local `learning_platform` database**, which was never connected to: its server on port 5433 was not running.
- **Fake accounts (disposable database only):**
  - a SuperAdmin from the bootstrap command, with 2FA enrolled through the real `202 setup` → setup → enable flow;
  - an AcademicAdmin, a Student and a Marketing account through real invitations, with links read from the disposable API's Development email log. The Student and Marketing roles were then set as test data, as in S2.8.

  No real person, credential, email or authenticator was involved.
- **New permanent spec:** `frontend/tests/e2e/integration/real-api-academic.spec.ts`, 14 serial tests, one SuperAdmin and one AcademicAdmin sign-in. Coverage is listed in [academic-structure.md §8](docs/modules/academic-structure.md#8-verification). It distinguishes the HTTP statuses the spec asserts on the API from refusals checked only through their localized message in the interface. Such a message proves the API's error code, but the statuses of those cases come from the API contract and the backend integration tests.
- **Rate limits:** the API's sign-in limits are fixed windows: 5 per account per 5 minutes, and 10 per IP per minute. Both answer with the same "Too many attempts" message, so which one refused run B is not proven. **A complete real-API run should start at least 5 minutes after the previous run ended.**
- **Results:**
  - Academic spec: **14 passed**.
  - Complete real-API suite: **31 passed** (run A, exit 0).
  - Run B started right after run A: 30 passed, 1 failed. The existing `real-api-roles.spec.ts` sessions test was refused with "Too many attempts", the API's per-account sign-in limit (5 per 5 minutes) working as designed; it is not a defect.
  - Run B2 after the window: **31 passed** (exit 0). AcademicAdmin's stored permissions were restored to the initial empty set after every run.
- **Test-only corrections during L1.4 (in the new spec only; before the passing runs):**
  - a 2-minute per-test timeout for the long real-API flows;
  - the translation-removal dialog's own confirmation label (`translations.removeConfirm`);
  - expected English headings once items have English names;
  - waiting until the Audit log has loaded before filtering, since a selection made before hydration is reset (the existing S2.8 spec waits the same way), and polling until the filtered rows have replaced the previous ones.

  After the last passing run, Prettier only reformatted the spec.
- **Product defects found:** none.
- **Final evidence (2026-11-18):**
  - backend `dotnet test` **1,525 passed** (630 unit + 895 integration), 0 failed, 0 skipped, exit 0;
  - frontend `test:unit` **301 passed**;
  - full `test:e2e` **818 total: 813 passed, 0 failed, 5 skipped** (the known conditional skips; exit 0);
  - root `npm run check` **exit 0** (backend build 0 warnings, 0 errors; Prettier; i18n 686 keys identical in bn and en; ESLint; typecheck).
- **Cleanup:**
  - The API was stopped (port 15080 free).
  - Only `lp-l14-verify-postgres` and `lp-l14-verify-redis` were removed, checked by name and label first.
  - The Testcontainers containers of the backend run removed themselves (none left).
  - The throwaway key, certificate, passwords, accounts file and the API log with invitation links were deleted from the scratchpad.
  - **After:** the project containers, volumes and `learning-platform_default` network are identical to the baseline (same ids, start and finish times, no restarts).
  - **Unexpected (reported):** the built-in default `bridge` network has a new id; it was created at 12:28:45 UTC, about when the first disposable container started. This **indicates a possible** Docker engine (re)start at that time (Docker recreates the default bridge network when its engine starts); **the cause is unproven**. No command of this task stops or restarts Docker; one possible explanation is Docker Desktop resuming its engine on demand. No project resource changed.
- **Documentation:**
  - `docs/modules/academic-structure.md`: the module description is complete (§6 implementation, §7 API surface, §8 verification, §9 out of scope and follow-ups); the binding rules §1–§4 are unchanged.
  - `docs/api/README.md`: a cross-check note (all 47 routes listed; the real API answered as documented; no contract change).
  - `docs/architecture/frontend-architecture.md` §5.9, `frontend/README.md` (the academic real-API spec and the 5-minute spacing), the roadmap, `docs/handover/NEXT_STEPS.md` and this file.
- **Carried forward unchanged (deferred, not implemented):**
  - the L1.3 review follow-ups M2, L1–L8, I1, I3 and N1–N6 (listed under L1.3);
  - the Next.js security-upgrade decision;
  - native review of the Bangla class labels;
  - the test-duration optimization;
  - `IAcademicTreeReader`;
  - the S4 composition-test note;
  - applying M2 and M3 locally (separate approval with verified backups);
  - committing the uncommitted L1 work (Git, owner's decision).
- **Independent review (read-only, 2026-11-18): PASS WITH FOLLOW-UPS.** No Critical, High or Medium finding. Every approved scenario is exercised against the real API. The saved evidence agrees with the reported results: the Docker baseline and after captures, the run logs (academic-only 14 passed; full A 31, B 30 passed and 1 failed, B2 31), backend 630 + 895 passed with exit 0, `test:e2e` 813 passed and 5 skipped with exit 0, and the root check. Some points were not provable read-only: the Prettier-only claim, which rate limiter refused run B, and the TCP-connection and migration-history evidence, which exists only in the session transcript.
- **Review findings (open; carried forward; not resolved):**
  - **L1 (Low):** several refusals are asserted through the localized message (that is, the error code), not the HTTP status: the taken code, the required language of a Published item, the translation conflict, `has_children`, and the Rule A create, publish and restore. The Rule A refusals also don't re-read the item's state. Follow-up: assert the API statuses and states, or keep the documentation's distinction (done in this closure).
  - **L2 (Low):** the audit check confirms that the API holds at least one event for each of the 10 academic actions (filtered by action only, so events from earlier runs also count). Only 2 English labels are verified explicitly in the Audit log UI (`academic.node_created`, `academic.children_reordered`), plus the `subject` entity type. Bangla labels are not checked against the real API. Follow-up: filter by this run's entity ids; check more labels, including bn.
  - **L3 (Low):** the AcademicAdmin's "no Academic structure menu link" check can pass before the menu renders. Follow-up: wait for a known menu item first.
  - **L4 (Low):** the concurrent-change test depends on the first tab not refetching on focus (TanStack's default is kept). Follow-up: a deterministic stale write, or also assert the 409 response.
  - **L5 (Low):** the rate-limit spacing wording was imprecise. **Corrected in this closure:** a complete real-API run should start at least 5 minutes after the previous run ended.
  - **I1 (Info):** class scope can only be tested with the unscoped development implementation; the real scope arrives in S4.
  - **I2 (Info):** `Visible` is not verified against the real API (only `HiddenByAncestor`).
  - **I3 (Info):** archiving a Published item with `academic.publish` is not exercised against the real API.
  - **I4 (Info):** that the final change to the spec was Prettier formatting only cannot be proven read-only. Optional: rerun the spec once on new disposable infrastructure (needs approval).
  - **I5 (Info):** the TCP-connection and migration evidence was not saved as artifacts. Follow-up: save sanitized evidence files in future verifications.
  - **I6 (Info):** the bridge-network wording said the id change "shows" an engine restart. **Corrected in this closure** to "indicates a possible" restart, with the cause unproven.
- **Acceptance (owner, 2026-11-18): L1.4 accepted** (PASS WITH FOLLOW-UPS).

#### L1 closure (formally closed 2026-11-18)

- **Closed:** L1 (LZ-01, Academic Structure) by the owner's approval on 2026-11-18, based on the L1.4 review: no Critical, High or Medium finding blocks closure. Milestones: L1-A and L1-B (design B1–B4), L1.1, L1.1a, L1.2a, L1.2b and L1.2b.1 (accepted 2026-11-13); L1.3 with M1 (accepted 2026-11-18); L1.4 (accepted 2026-11-18).
- **Final evidence:**
  - backend `dotnet test` 1,525 passed;
  - frontend `test:unit` 301 passed;
  - full `test:e2e` 818 total: 813 passed, 0 failed, 5 skipped;
  - real-API `test:e2e:api` 31 passed (disposable infrastructure);
  - root `npm run check` exit 0.
- **Open follow-ups carried forward (none completed by the closure):**
  - **L1.3 review:** M2, L1–L8, I1, I3, N1–N6 (details under "L1.3");
  - **L1.4 review:** L1–L5, I1–I6 (details above; the L5 and I6 wording is corrected in the documentation, and the findings stay recorded);
  - the Next.js security-upgrade recommendation (owner decision; dependency change) (**done:** Next.js 16.4.6, `9713af4`, in `main` since 2026-11-23);
  - native review of the Bangla class labels;
  - the test-duration optimization;
  - `IAcademicTreeReader` (with its first consumer);
  - the S4 composition test (the registered `IClassAccessService` is no longer the unscoped development implementation) (**done in S4.2**);
  - the decision on applying M2 and M3 to the local `learning_platform` database (**done 2026-11-23:** applied with OB-59, M4a and M4b after a verified backup; see "Post-S4 merge");
  - the Git commit of the uncommitted L1 work on `feature/l1-academic-structure` (owner's decision) (**done:** merged into `main` through PR #1, `06ef573`).
- **Not part of L1 (unchanged):** student browsing and its Redis tree cache (after S4, decision B4), S4 class assignment, subscriptions, academic sessions, the NCTB English Version, Cambridge and Edexcel.
- **Next:** S4 by the approved order, only after separate explicit approval.

### OB-59: per-role permission delegation policy (implemented and validated 2026-11-19; committed as `150b708` with the Next.js upgrade `9713af4`; merged into `main` with S4 on 2026-11-23; migration applied locally on 2026-11-23)

**Status at a glance:**

| | State |
|---|---|
| **Current (2026-11-23)** | Committed (`9713af4`, `150b708`), merged into `main` (`4ad8bc1`) and its migration applied locally; the rows below record the state of 2026-11-19 |
| Implemented | OB-59 (code, database rule, migration, API, frontend, tests, documentation) and the Next.js 16.4.6 upgrade |
| Validated | Every check below passed (2026-11-19), on disposable infrastructure only |
| Uncommitted | All of it: nothing committed, pushed or merged; local branch `feature/ob59-role-delegation` |
| Not yet approved | The commit itself; applying the migration to the local `learning_platform` database (needs separate approval with verified backups, as M2 and M3); the S4.0 re-approval and S4.1 |

- **Decision (owner, 2026-11-19):** academic structure permissions are delegable only to AcademicAdmin, never to Marketing; future content author, review and publish permissions are also unavailable to Marketing; Marketing keeps only its explicitly defined marketing permissions; SuperAdmin's authority is unchanged. A clear per-role policy, not a broad exception.
- **Follow-up decisions (owner, 2026-11-19):**
  - `users.read` and `users.manage-status` go to AcademicAdmin only;
  - `marketing.manage` goes to Marketing only;
  - existing forbidden grants make the migration **fail and stop** (nothing is removed silently);
  - the change is standalone, before S4.1, on a new feature branch.
- **Implementation:**
  - **Catalog:** `PermissionDefinition.Delegable(…, roles)` names the eligible roles; `IsDelegable` is derived; `RolePermissions.Resolve` honours the policy.
  - **Database and startup:** the new table `identity.permission_role_eligibility` (5 seeded rows) with a composite foreign key from `role_permissions`; migration `20261119050312_Identity_PermissionRoleEligibility` with a guard naming forbidden grants; the startup check compares the stored policy.
  - **API:** `PermissionResponse.delegableTo` (additive); the new error `422 identity.role.permission_not_delegable_to_role` (bn and en); `schema.ts` regenerated with a temporary database-less API (doc comments plus the new field only).
  - **Frontend:** the Roles page shows "Not for this role" (bn and en) and never sends such codes; the test-only stub mirrors the policy.
- **Tests:**
  - **Backend unit:** the exact matrix, policy invariants (academic never to Marketing; Marketing only marketing permissions), factory validation, per-role resolution, the new refusal.
  - **Backend integration:** seed, foreign-key refusals, eligibility constraints, the migration guard (fails and names a stored forbidden grant, applies nothing; succeeds after removal), startup-check policy differences, migration lists.
  - **Updated tests:** existing tests that granted users permissions to Marketing or `marketing.manage` to AcademicAdmin now use eligible codes or roles, keeping their purpose.
  - **Frontend:** unit tests, and the Roles e2e specs.
  - **Also adjusted:** `AcademicSchemaTests` down/up now measures at M3 (the later OB-59 migration is rolled back first and restored after); `AuditLogApiTests` grants each role only its eligible permissions.
- **Next.js security upgrade (owner-approved 2026-11-19, done on the same branch):**
  - **Why:** `next` 16.4.4 was affected by GHSA-mfr8-8qww-v76h and GHSA-vc7v-qv4w-wrv8 (moderate; cache data across root-param values with `'use cache'`), and its build stopped with `SecurityFatalError`, which blocked the full e2e suite.
  - **Change:** `next` 16.4.4 → **exactly 16.4.6** (`frontend/package.json`, one line); `frontend/package-lock.json` changes only `next`, `@next/env` and the eight `@next/swc-*` binaries. No source, configuration or codemod change.
  - **Unchanged:** `react` and `react-dom` **19.3.0**; `eslint-config-next` and `@next/eslint-plugin-next` 16.4.4 (no dependency on `next`; aligning them is optional); every other dependency.
  - `npm audit`: the two Next.js advisories are gone (11 → 10 moderate findings); the remaining 10 are development tooling (minimatch through typescript-eslint and shadcn), outside this change.
- **Results (2026-11-19; disposable infrastructure only):**
  - Backend: `dotnet build -warnaserror` 0 warnings; unit **644 passed**; integration **917 passed, 0 failed** (Testcontainers).
  - Frontend: `test:unit` **306 passed**; production build passed (69/69 pages, Next.js 16.4.6); root `npm run check` **exit 0**.
  - Full `test:e2e`: **817 passed, 0 failed, 5 skipped** (the known viewport-conditional skips); `test:e2e:csp-rollback` **6 passed**.
  - Real API `test:e2e:api`: **31 passed, 0 failed, 0 skipped** (api-connection 5, academic 14, headers 3, roles 5, SuperAdmin 4).
    - Infrastructure: throwaway containers `lp-ob59-verify-postgres` (`postgres:18.6-alpine`, `127.0.0.1:55452`, tmpfs) and `lp-ob59-verify-redis` (`redis:8.10.3-alpine`, `127.0.0.1:56399`, tmpfs, no persistence); no volume.
    - All seven migrations were applied with an explicit `--connection` to the throwaway database only; the API started with the startup policy check passing, and its TCP connections went only to ports 55452 and 56399.
    - Fake `@example.test` accounts (bootstrap SuperAdmin with real 2FA enrollment; invited AcademicAdmin, Student and Marketing). The suite's five role-permission changes all succeeded under OB-59, and the mappings were restored.
    - Afterwards the API was stopped, both containers removed, and the throwaway secrets, certificate, accounts file and API log deleted.
- **Not applied** to the local `learning_platform` database, which was never connected to. The four project containers and three volumes were not changed (checked against a saved baseline). No commit, push or merge.

### L9a: Student tools and learning dashboard (merged into `main` by PR #26 at `5595b2a`)

Branch `feature/l9a-student-tools-dashboard` (worktree `Educational-Learning-Platform-l9a`, from `main` at `7632c73`).
Implemented and verified 2026-12-22, final verification 2026-12-23. Commits: `0e9de6c` (the implementation,
2026-12-23), `880961c` (the PR #26 review fixes, 2026-12-24) and `9983191` (the status documentation). PR #26 was merged
into `main` on 2026-12-26 (merge commit `5595b2a`, parents `7632c73` and `9983191`) and is closed; the merged tree is
identical to the reviewed PR head. NOT deployed: the migration is applied to no persistent database and the grant
script stays PROPOSED.
Owner decisions (2026-12-22): bookmarks of lessons, practice quizzes and tests visible in an approved class (a Locked
one too; opening it keeps every access rule), idempotent, at most 1,000 per Student, an Unavailable target listed without
its title; private plain-text lesson notes (NFC, 1–5,000 characters, one per lesson, at most 1,000, optimistic
versions, never logged or audited, no staff endpoint); upcoming tests across the approved classes (open now or opening
within 14 days, by opening time, at most 5 on the dashboard); the `/student` dashboard with progress (L7a), upcoming
tests, the mistakes summary (L8a), recent bookmarks and notes; no continue-watching. Full record:
`docs/modules/student-tools.md`. API: `docs/api/README.md` → "Student tools: bookmarks and notes (L9a)".

- **APIs (`StudentOnly`, `no-store` on success and errors, the Student from the session):**
  - `GET /api/v1/me/bookmarks?classId=&kind=&page=&pageSize=`; `GET|PUT|DELETE /api/v1/me/bookmarks/{lessons|quizzes|tests}/{id}`;
  - `GET /api/v1/me/notes?classId=&page=&pageSize=`; `GET|PUT|DELETE /api/v1/me/notes/{itemId}` (`GET` answers `204`
    when there is no note the Student may read, so lesson pages log no failed request);
  - `GET /api/v1/me/tests/upcoming?page=&pageSize=`.
- **Database:** migration `20261222004144_StudentTools_BookmarksNotes`, schema `student_tools` (`bookmarks` as an
  exclusive arc of three real foreign keys, `notes`; triggers repeat the per-Student lock, the class and target checks
  and the limits; `Down` refuses while any bookmark or note exists). Applied only to disposable Testcontainers
  databases, NOT to any persistent database. `grant-m1-api.PROPOSED.sql` gains the schema and its column grants
  (PROPOSED, not deployed). No package added.
- **Frontend:** bookmark toggle on lesson pages (also Locked), practice-quiz and test rows; note panel on lesson pages;
  `/student/bookmarks`, `/student/notes`; the dashboard sections; navigation "My bookmarks" and "My notes"; all text in
  Bangla and English. `schema.ts` regenerated from the real Swagger document (the diff only adds lines).
- **Tests:** backend build 0 errors, only the 24 known NU1902/NU1903 advisories.
  - **Backend unit:** 1427/1427 (including `StudentToolsTests` and the architecture tests).
  - **Backend integration (disposable Testcontainers):** final full run 2175 passed, 0 failed, 6 skipped (the opt-in
    `R2LiveSmokeTests`). The first full run (before the last fixes) was 2173 passed, 2 failed: the known
    `VideoStatusSyncTests.Claim_IsBounded…` flake, and `AnonymousEndpointAllowlistTests`, whose route filler did not
    satisfy the new `{kind:regex(...)}` constraint (the endpoint already answered 401; the test now fills the first
    alternative). `StudentToolsApiTests` 7/7; `MigrationSafetyTests` and `ApiGrantsTests` pass with the new schema.
  - **Frontend (isolated copy):** typecheck, ESLint, `i18n:check` (18 namespaces, 1858 keys) and Prettier pass for
    every L9a file. Frontend unit: 501 pass, 1 fails (the known `quiz.spec.ts:220`, also failing on `main`).
  - **Mocked E2E:** `student-tools` 22/22 (desktop and mobile, bn and en). Full run: 1104 passed, 38 failed, 8 skipped.
    20 failures came from L9a and are fixed (the note read's `404` logged on every lesson page, now `204`; locked quiz
    and test rows now carry the bookmark button, asserted as their only button). 10 are the known deterministic
    baseline failures (`audit-log:743`, `roles-permissions:252` and `:417`, `i18n:72`). The other 8 were timeouts under
    load. The affected and timed-out specs were rerun (328 passed, 12 failed, again timeouts plus one fixed L9a 403
    assertion), then every remaining failure with one worker: 46 passed, 1 failed (`content-video:298` on mobile, which
    also failed in a full run before L9a).
  - The API was not started against a persistent database, and no migration was applied to one.
- **Review follow-up (2026-12-22/23, owner decisions after the independent review; in `0e9de6c`):**
  - The 1,000-bookmark limit still counts every persisted row (revoked classes and unavailable targets included).
    The unfiltered list now shows a revoked-class bookmark as a bare placeholder (no target, class, grade or content
    fields), and the new `DELETE /api/v1/me/bookmarks/{bookmarkId}` removes the Student's own row by id (session
    `student_id`, always `204`, never reads the target). No access-control rule changed.
  - Whitespace: no PostgreSQL-only whitespace exists (checked on a disposable database), so there was no real failure.
    A regression test was added.
  - Note conflicts keep the unsaved text (reload after a `409`; "keep as a new note" after a deletion elsewhere).
  - The note validation message is localized (bn and en) through the error code `student_tools.note.invalid`.
  - The unreachable handler paths are corrected.
  - An `lp_api` role test covers the trigger SQL.
  - Start/resume absence is asserted on the bookmark-only quiz and test rows.
  - Quiz and test destinations were verified against the existing routes.
  - `TestDatabase.Execute` gains an optional command timeout; the 1,000-row seed uses 120 s after two load timeouts.
  - **Tests:**
    - backend build 0 errors (24 known advisories);
    - unit 1430/1430;
    - full integration 2177 passed, 0 failed, 6 skipped (an earlier full run under load had 2 seeding timeouts, fixed
      above; the focused StudentTools/ApiGrants/allowlist set then passed 204/204);
    - frontend typecheck, ESLint, `i18n:check` (18 namespaces, 1864 keys) and Prettier pass for every changed file;
      2 Prettier warnings are in untouched files, unchanged since base;
    - frontend unit 503 passed, 1 failed (the known `quiz.spec.ts:220`);
    - full mocked E2E 1137 passed, 11 failed, 8 skipped. The same 11 fail at base `7632c73` (4 specs run there: 183
      passed, the identical 11 failed), so they are verified baseline failures.
    - `schema.ts` was regenerated; the diff adds only the new DELETE path and nullable placeholder fields.
  - **Remaining findings:**
    - the frontend/backend trimming difference (U+FEFF) is unchanged;
    - the upcoming-tests query is not optimized;
    - the bookmark toggle's aria-label still changes with its state.
- **Revoked-class note deletion (owner decision 2026-12-23; in `0e9de6c`):** the 1,000-note limit still counts every note.
  The new `DELETE /api/v1/me/notes/by-id/{noteId}` deletes the Student's own note by id (session `student_id` in the
  query, hard delete, always `204`, never reads the lesson). The unfiltered note list shows a revoked-class note as a
  bare placeholder, and every note now carries its `id`. Read, update and delete-by-lesson rules are unchanged. No
  migration or grant change. Design: `docs/modules/student-tools.md` §5b.
  - **Earlier full-suite results (2026-12-23, before the two privacy fixes below; the full suites were not rerun after
    them):**
    - backend build 0 errors (24 known advisories);
    - backend unit 1434/1434;
    - full integration 2179 passed, 0 failed, 6 skipped;
    - the focused StudentTools/ApiGrants/allowlist/CSRF/Origin set passed 289/289 before the last two tests were added
      (StudentTools then 10/10, the `lp_api` trigger test 1/1);
    - frontend typecheck, ESLint, `i18n:check` (18 namespaces, 1865 keys) and Prettier pass for the changed files (2
      warnings in untouched files, unchanged since base);
    - frontend unit 504 passed, 1 failed (the known `quiz.spec.ts:220`);
    - full mocked E2E 1135 passed, 17 failed, 8 skipped. 11 are the verified baseline set (the same 11 fail at
      `7632c73`). The other 6 (`academic:222`, `account-security:70`, `audit-log:498`, `auth:151` ×2,
      `class-access:444`, none in Student tools) passed when rerun with one worker (14/14), so they were load failures.
      In the focused run, 3 mobile Student-tools tests timed out; they then passed with one worker (4/4).
    - `schema.ts` was regenerated; the diff only adds the new path and the note `id` and nullable placeholder fields.
  - **Independent read-only review:** APPROVE WITH NON-BLOCKING FINDINGS. It verified ownership, privacy, revoked-class
    deletion and unchanged access rules. One misplaced doc comment was fixed afterwards (comment only). Open: the Bangla
    bookmark placeholder text uses the formal "আপনি" tone.
  - **Pre-PR fix (2026-12-23):** the note list no longer loads a placeholder's text. The query selects `body` only for
    the approved classes (a SQL `CASE`), and a new integration test checks the rows and the generated SQL. Focused
    re-runs:
    - backend unit 1434/1434 (StudentTools and architecture 80/80);
    - integration (StudentTools, ApiGrants, allowlist, CSRF, Origin, MigrationSafety) 300/300;
    - frontend Student-tools unit 10/10;
    - Student-tools E2E 32/32.
    The full E2E was not rerun (backend-only change).
  - **Single-note privacy fix (2026-12-23):** reading a note and deleting it by lesson no longer load a hidden note's
    text: the single-note query selects `body` only for readable classes, the same SQL `CASE` as the list. Answers
    are unchanged (approved: the text and `204`; revoked: an empty `204` and `404 student_tools.note.not_found`). Unit
    and integration regression tests were added.
  - **Final focused verification (2026-12-23, after both privacy fixes; focused runs only, the full suites were not
    rerun):**
    - backend unit 1435/1435;
    - focused backend integration (StudentTools, ApiGrants, allowlist, CSRF, Origin, MigrationSafety) 301/301;
    - Student Tools frontend unit 10/10;
    - Student Tools E2E 32/32 (desktop and mobile, bn and en).
  - **Later independent read-only reviews (2026-12-23):** the pre-PR review and the review of the final diff both found
    APPROVE WITH NON-BLOCKING FINDINGS. Showing a bookmark placeholder's kind (Lesson, Quiz or Test) is intentional and
    accepted; the other findings are recorded in the PR description.
- **PR #26 review fixes (2026-12-24, commit `880961c`, pushed):** the independent read-only review of PR #26 (APPROVE
  WITH NON-BLOCKING FINDINGS) found two defects, both fixed. Design and details: `docs/modules/student-tools.md` §5c.
  - Bookmark kinds: `lessons`, `quizzes` and `tests` now map to their own kind in any letter case (route constraints
    already matched case-insensitively), and any other value is refused with `404`; nothing falls back to Test. The
    route, OpenAPI and `schema.ts` are unchanged.
  - Paging: deleting the last row of a later page of `/student/bookmarks` or `/student/notes` now steps back to the last
    page with rows (or page 1), keeping the filters, instead of a false empty state without paging.
  - The roadmap's L9a status was corrected.
  - **Tests (focused; the full integration, frontend unit and E2E suites were not rerun):**
    - backend build 0 errors (24 known advisories); backend unit 1435/1435;
    - integration StudentTools 15/15 and the API conventions/OpenAPI/allowlist/CSRF/Origin set 97/97 (disposable
      Testcontainers);
    - frontend typecheck, ESLint, `i18n:check` (1865 keys) and Prettier on the changed files pass; Student Tools unit
      11/11;
    - Student Tools E2E final run 39 passed, 1 failed, 0 skipped: the unchanged mobile test "deleting a note asks
      first and removes it for good" timed out (no failed assertion); rerun alone it passed 10/10. The final full spec
      run was not completely green.
- **Not changed:** the PR #25 revision-start race (unmapped 23514 returned as 500); L9a does not touch revision start or
  reservations.
- **Final independent review before merge (2026-12-26, read-only, the whole PR at `9983191`):** APPROVE WITH NON-BLOCKING
  FINDINGS; no defect in authorization, ownership, class scope or data exposure. Nits left open: the controller's
  unknown-kind `404` branch is not reached by a test (every unknown kind tested is already refused by the route); the
  paging step-back can act on a stale cached empty page one page early (cosmetic); the U+FEFF trimming difference
  (§6 of `docs/modules/student-tools.md`). No GitHub CI is configured; all verification was local.
- **Merged** (2026-12-26): PR #26 closed and merged at `5595b2a`; local `main` fast-forwarded to it.

### L8a: My mistakes and revision practice (merged into `main` by PR #25 at `7632c73`)

Branch `feature/l8a-mistakes-revision` (worktree `Educational-Learning-Platform-l8a`, from `main` at `2cfb516`).
Owner decisions 1–9 (2026-12-20): a wrong MCQ answer in any eligible attempt is a mistake; tracked per question version;
resolved by a later correct answer to that version, one record however often it was wrong; test mistakes hidden until
the results are released; reserved test questions never revised; the practice access rules (approved class,
entitlement, free-preview exception); log and revision both; no spaced scheduling; MCQ only. Full record:
`docs/modules/content-governance.md` §18. API: `docs/api/README.md` → "Student mistakes and revision practice (L8a)".

- **APIs (`StudentOnly`, `no-store`):**
  - `GET /api/v1/me/mistakes/summary`;
  - `GET /api/v1/me/mistakes?classId=&status=&page=&pageSize=`;
  - `POST /api/v1/me/revision-attempts`, `GET /api/v1/me/revision-attempts/{id}`,
    `POST /api/v1/me/revision-attempts/{id}/submit`.
- **Design:** mistakes are derived on every read from the immutable graded answers (no mistake table, no backfill);
  revision attempts are stored, with database triggers guarding every rule.
- **Database:** migration `20261220130718_Assessment_Revision` (`assessment.revision_attempts`,
  `assessment.revision_attempt_questions`, triggers). Applied only to disposable Testcontainers databases, NOT to any
  persistent database. `grant-m1-api.PROPOSED.sql` gains their column grants (PROPOSED, not deployed). No package added.
- **Frontend:** `/student/mistakes` (counts, revision starter, mistake log) and `/student/revision-attempts/[attemptId]`;
  navigation has "My mistakes"; all text in Bangla and English. The practice-quiz answering form and result are shared
  components now (identical markup).
- **Tests:** backend build passes with 0 new warnings (only the 24 known NU1902/NU1903 advisories).
  - **Backend unit:** 1363/1363 pass, including `MistakeRulesTests` and the architecture tests.
  - **Backend integration (disposable Testcontainers):** full run 2156 passed, 3 failed, 6 skipped (the opt-in
    `R2LiveSmokeTests`). One failure was the stale migration and table counts in `MigrationSafetyTests`, since fixed
    (the class then passed 8/8). The other two pass on rerun: `StudentAcademicCacheTests` (one case, under load) and
    `VideoStatusSyncTests.Claim_IsBounded…`, which also fails intermittently on an unmodified `main` (2 of 6 runs).
    The new `StudentMistakesApiTests` pass 3/3; `ApiGrantsTests` pass with the new tables. That run was before the
    commit; the full suite on commit `9450f78` then passed 2159, failed 0, skipped 6 (2026-12-20).
  - **Frontend (isolated copy):** typecheck, ESLint, `i18n:check` (17 namespaces) and Prettier pass for every L8a file.
    `schema.ts` was regenerated; the diff only adds lines.
  - **Frontend unit:** 494 pass, 1 fails: the known `quiz.spec.ts:220` failure, which also fails on an unmodified
    `main`.
  - **Mocked E2E:** `student-mistakes`, `quiz` and `student-progress` 48/48 (desktop and mobile, bn and en). In the
    full run 1108 passed and 12 failed: the 11 known baseline failures, plus one dark-theme contrast check in
    `student-academic-a11y` that then passed 90/90 when repeated.
  - The API was not started against a persistent database, and no migration was applied to one.
- **Independent review of `9450f78` (2026-12-21):** REQUEST CHANGES for one Major finding. Fixed, uncommitted:
  starting a revision again now applies the same access check as reading it (finding 1); the free-preview exception
  counts only a Published quiz or test (finding 4, defence in depth: the database already refuses the flag otherwise);
  the mistake query is per version and class (finding 5). Accepted by the owner: an inaccessible InProgress revision
  blocks a new one in its class until access returns (known limitation, finding 2); questions are fixed at start
  (finding 3). See §18.4 of the module doc. The path after losing a concurrent start has no dedicated race test; it
  uses the same access-check helper as the tested resume path. A second independent review of the fixes: APPROVE WITH
  NON-BLOCKING FINDINGS (test name and assertion, a comment, this status; all addressed).
  - **Verification of the fixes (disposable Testcontainers):** backend unit 1363/1363; focused integration
    (`StudentMistakesApiTests`, `MigrationSafetyTests`, `ApiGrantsTests`) 198/198; full integration 2160 passed,
    0 failed, 6 skipped (the opt-in `R2LiveSmokeTests`); `StudentMistakesApiTests` 4/4 (rerun after the final test,
    comment and documentation cleanup).
- **Remaining:** the review fixes are implemented and independently reviewed but NOT committed; committing them, push
  and PR each need the owner's approval. The owner confirmed the four interpretations in §18.4 of the module doc
  (2026-12-20).

### L7a: Student results and progress (merged into `main` by PR #24 at `2cfb516`, 2026-12-20)

Branch `feature/l7a-student-progress` (worktree `Educational-Learning-Platform-l7a`, from `main` at `6cc4b81`),
committed as `19540e2` and `d7d0cc1` (review findings 1, 3 and 4) and merged into `main` by PR #24 on 2026-12-20
(merge commit `2cfb516`); not deployed.
Owner decisions D1–D6 (2026-12-20): quizzes and tests only; the latest counted attempt; MCQ and CQ apart; coverage and
accuracy only; no subscription needed; EF Core `AsNoTracking`, no Dapper. Full record:
`docs/modules/content-governance.md` §17. API: `docs/api/README.md` → "Student results and progress (L7a)".

- **APIs (`StudentOnly`, `no-store`):**
  - `GET /api/v1/me/progress`;
  - `GET /api/v1/me/progress/classes/{classId}`;
  - `GET /api/v1/me/attempts?kind=&classId=&page=&pageSize=`.
- **Frontend:**
  - the Student dashboard shows progress per approved class;
  - the new page `/student/progress` has the subject → chapter → topic breakdown and the attempt history;
  - navigation has "My progress";
  - all text exists in Bangla and English.
- **Database:** no migration; existing indexes. No package added.
- **Tests:** backend build passes with 0 new warnings (only the 24 known NU1902/NU1903 advisories).
  - **Backend unit:** 1337/1337 pass, including `StudentProgressCalculatorTests` and the architecture tests.
  - **Backend integration (disposable Testcontainers):** 2153 pass, 0 fail, 6 skipped. This includes the 3 new
    `StudentProgressApiTests`, rerun with the API convention and OpenAPI tests after a rename (15/15).
  - **Frontend (isolated copy):** typecheck, ESLint, `i18n:check` (16 namespaces) and Prettier pass for every L7a file.
    `schema.ts` was regenerated; the diff only adds lines.
  - **Frontend unit:** 492 pass, 1 fails. The failure (`quiz.spec.ts:220`, which expects `"Video"` to be rejected) also
    fails on an unmodified `main`.
  - **Mocked E2E:** `student-progress` 16/16 (desktop and mobile, bn and en). In the full run 1088 passed; the other
    11 failures (audit-log and roles-permissions language checks, i18n SEO canonical, a mobile content-video timeout)
    fail the same way on an unmodified `main`.
  - The API was not started against the local database: no Docker or database changes were authorized.
- **Remaining:** the three interpretations to confirm in §17.4 of the module doc; the final review's non-blocking findings
  (progress visibility stricter than quiz and test eligibility; the class chooser does not update `?class=`).

### L3.2b-1: Student video playback (implemented and verified 2026-12-19; NOT committed)

- **Branch and scope:** `feature/l3-2b-1-student-video-playback` (worktree `Educational-Learning-Platform-l3-2b1`) from
  `main` at `35bb93a` (PR #22 merged). Not committed, pushed, merged or deployed. No migration, no grant change, no
  Cloudflare call, nothing purchased. Details: `docs/modules/content-governance.md` §16; API: `docs/api/README.md`.
- **Owner decisions (2026-12-19):** P1 the existing provider interface and Cloudflare's token endpoint, no signing
  keys, the fake provider for development and tests; P2 a 10-minute address (a constant, like the staff preview's);
  P3 a new tab, no iframe or `frame-src`; P4 OB-7 (b) kept, a video is never a preview and
  `NoSubscriptionEntitlements` is unchanged; P5 5 per Student per lesson and 20 per Student per minute through the
  existing limiter, metadata-only audit of each issued address, rate-limit violations recorded as security events,
  `no-store`, the address never stored or logged.
- **Backend:** Student list and reader include published video lessons (`Subscribed` or `Locked`, never `Preview`);
  `StudentVideoPlaybackHandlers` (C.2 chain → entitlement → the published version's Ready video → provider);
  `422 content.video.playback_not_ready` (Bangla and English); audit actions `content.video_playback_issued` and
  `content.video_playback_rate_limited`; `VideoPlaybackRateLimiter` and settings
  `RateLimiting:VideoPlaybackPerVideo` / `VideoPlaybackPerStudent`; Contracts `StudentVideoPlaybackResponse`.
- **PR #22 review Low 1:** host-level Worker startup tests (an appsettings Cloudflare token stops `StartAsync`, also
  when overridden; a token from another source passes).
- **Frontend:** Video lesson group; the video page (description, Play video, loading, locked, not ready, too many
  requests, service unavailable, error; the address as a new-tab link, the fake's as a placeholder); messages in
  both languages; regenerated `schema.ts` (only the new path and response added); the stub API mirrors the endpoint.
- **Verification (2026-12-19; disposable Testcontainers and isolated frontend copies only; Docker services untouched):**
  - `dotnet build` 0 errors, 0 code warnings (24 NU1902/NU1903 advisories, pre-existing).
  - Unit 1321/1321 (after updating the content audit-action count 19 → 21).
  - Full integration: 2149 passed, 1 failed, 6 skipped (the opt-in R2 live smoke tests). The failure,
    `ChangePasswordTests.Success_…IssuesNewCookies`, was a cookie `max-age` one second short under load; that class
    passes 10/10 alone and is not touched by this batch. `VideoContentApiTests` 21/21; the Worker startup tests 6/6
    (a mutation of the guard failed the 5 refusal cases).
  - Frontend: typecheck, lint and `i18n:check` pass; Prettier passes except two files already unformatted on `main`
    (`version-files.tsx`, `content-files.spec.ts`); unit 480 passed, 1 failed: `quiz.spec.ts:268` expects the admin
    schema to reject `Video`, stale since L3.1 (`24da48e`); reproduced on base `35bb93a` too.
  - Mocked E2E: `student-video` + `student-content` 32/32 (one worker); full suite (2 workers) 1072 passed, 12 failed,
    8 skipped. The 12 (audit-log and roles-permissions language leftovers, i18n SEO, roles "not effective yet",
    content-video status-check stop on mobile, Student dark-mode contrast) fail on `main` at `35bb93a` as well
    (rerun there: 13 failed).
  - The API was not started (it would use the persistent Development database).
- **Remaining:** no Student plays a video until milestone D (entitlements); real playback needs O3/O2 and Stream
  storage (§15.12); signing keys, an embedded player and its CSP, OB-43 and OB-44 stay open; the limiter is per API
  instance.

### L3.2a: Cloudflare Stream integration (design approved 2026-12-19; batch B1 merged by PR #20 at `f29ad44`; batch B2 merged by PR #21 at `90822e5`; Cloudflare use deferred)

- **Cloudflare Stream deferred (owner, 2026-12-19; `docs/modules/content-governance.md` §15.12):** the $0/month
  Images & Stream plan is active, no Stream storage is purchased, no real Cloudflare upload or API call is made, and
  O3 needs its own approval. Development and automated tests use the fake provider. On
  `feature/l3-2a-fake-provider-readiness` (from `main` at `90822e5`; commits `69a2754` and `3fc9b45`, the latter the
  review's Low 1 fix), merged into `main` by PR #22 at `35bb93a` (not deployed): a non-empty Cloudflare token from any
  `appsettings*.json` file stops the host, even when another source overrides it; tests for
  that guard, for the shipped API and Worker configuration (Development is Fake without Cloudflare settings, the
  Worker never polls) and for a provider-reported failure through the API refresh; `.env.example` lists the real
  `Video__*` keys; the "Stream Edit" wording corrected to Stream Write. Migrations and PROPOSED grants are still not
  deployed to any persistent database.

- **Batch B2 (Worker status synchronization; owner decisions D1–D4, 2026-12-19; details in
  `docs/modules/content-governance.md` §15.11):**
  - Branch `feature/l3-2a-b2-video-status-sync` (worktree `Educational-Learning-Platform-l3-2b2`) from `origin/main` at
    `f29ad44`; committed as `85751be`, with the review's M2 test as `f5aa689`, and merged into `main` by PR #21
    (merge commit `90822e5`). No Cloudflare call; no migration or grant script run against a persistent database.
  - Migration `20261219104252_Content_VideoStatusSync` (SQL only): `content.video_status_checks` (claim, lease, fencing),
    two indexes, `content.claim_video_status_checks(integer)` (1–10, `SKIP LOCKED`, 5-minute lease) and
    `content.record_video_status_check(...)` (fenced by the claim id; status and audit row atomically; the audit row
    matches the API's, against the reservation version, D4).
  - Worker: minute job `content-video-status-sync`, registered only with `Video:Provider = CloudflareStream` (D1);
    mass-Missing safeguard (D2); 40 s run, 5 s calls, stop at the first provider failure, fixed failure categories (D3).
  - Grants (PROPOSED): `lp_worker` gets EXECUTE on the two new functions only, never on `content.record_video_status`
    and no table privilege; `lp_api` gets nothing new; fourteen approved definer functions.
  - Backup verification fix: `inventory.sql` applies its varchar IN-list rewrite to trigger WHEN conditions too (the
    baseline `BackupRestoreVerificationTests` failures on `main`, caused by L3.1's `trg_versions_video_ready`), with a
    regression test proven to fail on the old script.
  - Verification (2026-12-19): `dotnet build` 0 warnings, 0 errors (NU1902/NU1903 advisories pre-existing); unit
    1321/1321; full integration 2126 passed, 2 failed, 6 skipped (the opt-in R2 live smoke tests); the 2 failures were
    `MigrationSafetyTests` expectations not yet listing the new migration and table, corrected, then that class 7/7.
    The backup tests pass (28/28). The API was not started (it would use the persistent Development database).
  - Limitation: a video that never reaches a terminal state at the provider is checked every minute indefinitely (no
    timeout invented).

- **Design only:** owner decisions A1–A11 (2026-12-19), recorded in `docs/modules/content-governance.md` §15: tus
  uploads with the 2 GiB limit kept (A1) through `tus-js-client` (A2; 4.3.1, MIT, approved 2026-12-19); Worker polling only,
  webhooks deferred (A3); status and audit written atomically by one database function (A4); cleanup in dry-run only
  until retention and grace periods are approved (A5); videos referenced by any version are never deleted (A6); a
  separate production Cloudflare account, the fake provider kept for Development (A7); signed URLs from the start and a
  server-side staff preview token (A8); separate, scoped API and Worker tokens (A9); one shared `HttpClient`, no new
  backend package (A10); polling every minute, at most 10 videos, Missing only after the upload link's expiry plus 15
  minutes (A11).
- **Budget:** USD 10 per month as a provisional development and testing ceiling, for planning only (about USD 5 per
  1,000 stored and USD 1 per 1,000 delivered minutes, to be verified). Nothing purchased or activated. The production
  budget needs its own approval.
- **Prerequisites:** met for B1: `tus-js-client` approval and the verification of the Cloudflare facts (2026-12-19,
  with five corrections). Not met: Cloudflare account setup by the owner; scoped API (Stream Write) and Worker (Stream
  Read) tokens in the secret manager; production budget approval.
- **Open owner decisions:** O1 retention and deletion grace periods; O2 production budget and plan; O3 a non-production
  Cloudflare account for opt-in manual checks. O4 (`tus-js-client`) resolved 2026-12-19. Webhooks, OB-43 and OB-44
  stay later; Student playback is L3.2b-1 (see "L3.2b-1" above).
- **Sequence:** B1 Cloudflare provider and resumable upload (with the stale L3.1 status corrections of this file) →
  B2 Worker status synchronization → B3 cleanup dry-run; each its own approval and PR (§15.8).
- **Design record:** the design edits were made uncommitted in worktree `Educational-Learning-Platform-l3` (tree equal
  to `main` at `c7f00d7`) and were carried, byte-identical, into the B1 worktree; they go into the B1 pull request.
- **B1 (owner approval 2026-12-19; implemented and verified; NOT committed, pushed or merged):**
  - Branch `feature/l3-2a-b1-cloudflare-upload` (worktree `Educational-Learning-Platform-l3-2a`), from a freshly
    fetched `origin/main` at `c7f00d7`. Details: `docs/modules/content-governance.md` §15.10.
  - The five design corrections: the permission is Stream **Write**; the reservation id goes in tus metadata `name`;
    50 MiB (52,428,800-byte) browser chunks; the preview address
    `https://customer-<CODE>.cloudflarestream.com/<TOKEN>/iframe`; the key `maxDurationSeconds`.
  - Backend: `ReserveVideoUploadRequest { version, sizeBytes }` (`400 content.video.too_large` before the provider is
    called); `CloudflareStreamVideoProvider` with one shared `HttpClient` and fail-closed error mapping; the A11
    grace in `ChangeOf`; the fake provider and its endpoint speak tus 1.0.0 (`HEAD`/`PATCH`, Cloudflare's chunk rules);
    `CloudflareStreamOptions` validated at startup; CORS exposes the tus headers; three new error codes with Bangla
    and English text.
  - Frontend: `tus-js-client` 4.3.1 (pinned exactly; `url-parse` resolves to 1.5.10). The lockfile adds 20 package
    entries (`tus-js-client` and 19 transitive ones, including six `lodash._*` internals and nested copies of
    `is-stream` and `signal-exit`) and moves one existing package, `graceful-fs`, from development to production; npm's
    advisory database lists none for these 21 (2026-12-19). Licences: MIT, ISC or BSD-3-Clause; `combine-errors`
    3.0.4 declares no licence in its package metadata, but its published tarball (integrity equal to the lockfile's)
    contains an MIT `License.md`, byte-identical to the upstream repository's at the published commit (`gitHead`
    `c309e33`) and at tag `3.0.4`. The tus uploader (session and CSRF only for the API's own path, nothing of ours to a provider's
    `https` address, no stored address); the reservation sends the size; the e2e stub API speaks tus.
  - **Not changed:** no migration, grant or persistent database; no CSP entry (the Cloudflare upload host is not
    guessed); no Cloudflare contact, account, credential or resource; no Docker or service change.
  - **Unresolved real-account checks:** the upload host for the CSP; the token endpoint's permission; Cloudflare's
    report for an expired upload; any plan requirement; an end-to-end check in a non-production account (O3).
  - **B1 verification (2026-12-19; disposable Testcontainers only; frontend in an isolated copy):**
    - Backend build: 0 errors; the only warnings are the known NU1902/NU1903 package advisories.
    - Unit: 1303/1303.
    - Full integration suite: 2098 passed, 4 failed, 6 skipped (the live R2 smoke tests). The same 4 also fail on
      `main`'s tree (`c7f00d7`, run in the l3 worktree): `ContentSchemaTests` (a stale table count from L3.1, fixed
      here: 15), `AnonymousEndpointAllowlistTests` (it filled the fake upload token with a GUID, so the route never
      matched and the check never reached authorization; fixed here: anonymous `HEAD` and `PATCH` answer 401), and the
      two `BackupRestoreVerificationTests` (operations scripts; not changed by B1, open). After the two fixes both
      classes pass, 43/43.
    - Video focused: `CloudflareStreamVideoProviderTests`, `VideoOptionsTests` and `VideoContentApiTests` passed
      (provider and options 76/76 after a fix the stub tests found: two `stream-media-id` headers threw instead of
      failing closed).
    - Frontend: typecheck, ESLint and Prettier passed; API types regenerated from the test host's OpenAPI document
      (only the B1 contract changed); unit 473/474, the one failure (`quiz.spec.ts`: `Video` expected to be an unknown
      content type) also fails on the B1 base commit `c7f00d7` (L3.1) and is not changed by B1; npm advisories for the 21
      new or newly production packages: none.
    - Mocked e2e (`content-video`, `content-files`, desktop and mobile): 15/16; the tus upload passes in both
      languages on both. The failure is L3.1's "leaving the page stops the checks" on mobile only (3 of 3 reruns): the
      upload and processing succeed, then the dashboard link is behind the collapsed mobile navigation, so the click
      times out. L3.1 ran it on desktop only; not changed by B1; reproduced on the B1 base commit `c7f00d7` (same failure).
  - **Deferred technical notes (independent review, 2026-12-19; not fixed in B1):** the fake provider does not enforce
    Cloudflare's 209,715,200-byte maximum chunk (the browser sends 50 MiB); `VideoUploadLimits.UpperBytes` (30 GiB) is
    above Cloudflare's "under 30 GB" (a limit set near it would be refused by Cloudflare, failing closed); the
    Cloudflare provider logs no safe failure category (**resolved in B2:** every provider failure now carries a
    detail-free `VideoProviderFailure` category, which the Worker logs) and reads its JSON answers without a size cap
    (still open); no test drives the browser through more than one 50 MiB chunk. Baseline (L3.1, not B1): the two
    `BackupRestoreVerificationTests` fail because the trigger `trg_versions_video_ready` does not match the backup
    inventory after a restore (**resolved in B2:** `inventory.sql` normalizes trigger WHEN conditions; regression test
    added; the class passes 28/28).

### L3.1: Provider-independent video lessons (implemented and verified 2026-12-18; merged into `main` by PR #19 at `c7f00d7`; not deployed)

- **Scope:** owner decisions D1–D3 (2026-12-18), which authorize L3.1 only (no Cloudflare integration, deployment or
  persistent database change).
  - D1: Video is a C0-governed content type (same lifecycle, versioning, authorization, class scope, audit and
    database-enforced governance).
  - D2: Topic and Subtopic anchors only.
  - D3: 2 GiB and 60 minutes per video, configurable (`Video:MaxUploadBytes`, `Video:MaxDurationSeconds`).
  - Also in this batch: the stale L2.1 post-merge corrections in this file (L2.1 is merged by PR #18, not deployed).
  - Design and rules: `docs/modules/content-governance.md` §14. Endpoints: `docs/api/README.md` ("Video lessons").
- **Branch:** `feature/l3-1-video-content` (worktree `Educational-Learning-Platform-l3`), from `main` at `92257b2`.
  Committed as `24da48e`, pushed, and merged into `main` by PR #19 on 2026-12-19 (merge commit `c7f00d7`). NOT deployed.
- **Migration:** `20261218124144_Content_Videos`, NOT applied to any persistent database (disposable Testcontainers
  only).
  - Adds `content.videos` and `content.version_videos`, the `ck_items_video_anchor` constraint, the reservation,
    status-machine and link triggers, `trg_versions_video_ready` (no Submitted or Published without a Ready video) and
    the `SECURITY DEFINER` function `content.record_video_status`.
  - `Down` refuses while any Video item or video row exists; rollback, refused rollback and re-apply are tested.
- **Grants (proposals, NOT deployed):** `grant-m1-api.PROPOSED.sql` gives `lp_api` column-level SELECT/INSERT on
  `content.videos`, SELECT/INSERT/DELETE on `content.version_videos` and EXECUTE on the status function.
  `grant-g1-6-worker.PROPOSED.sql` lists the function as an approved definer function, with no Worker EXECUTE until
  L3.2.
- **Backend:**
  - `ContentType.Video`; `IVideoProvider` in Application; `FakeVideoProvider` (Development and Testing only) and the
    default unavailable provider in Infrastructure; `VideoOptions` validated at start-up;
  - `POST /api/v1/content/videos`, `PUT`, `.../upload`, `.../refresh`, `DELETE .../video`, `.../preview`;
  - the development fake upload endpoint (hidden from OpenAPI);
  - Submit, approve-and-publish and restore need a Ready video (`422 content.video.not_ready`), in Application and in
    the database;
  - five error codes and three audit actions, with Bangla and English texts.
- **Frontend (admin):**
  - "New video" on Topic and Subtopic pages;
  - the video panel: status, upload with progress and cancel, status check and polling, remove, reviewer preview;
  - uploads go only to the API's own upload path;
  - the generated API types were regenerated from the API's OpenAPI document (the API was started with dummy
    connection strings);
  - all new text is in Bangla and English; the audit labels are added.
- **Tests (disposable Testcontainers only; frontend in an isolated copy):**
  - Backend: build 0 errors (the only warnings are the known NU1902/NU1903 package advisories); unit 1292/1292.
  - Video integration (`VideoContentApiTests`, `VideoOptionsTests`): 23/23. As the restricted `lp_api` role:
    10/10 (including the endpoint inventory).
  - Grants (`ApiGrantsTests`, `WorkerGrantsTests`): 351/351. Migrations (`VideoMigrationTests`,
    `MigrationSafetyTests`, `LessonStructureMigrationTests`): 10/10. Content regression (the
    `LearningPlatform.IntegrationTests.Content` namespace and `CqQuestionApiTests`): 131/131.
  - Frontend: typecheck, ESLint, i18n check (1655 keys, identical in bn and en) and Prettier passed; focused unit
    specs (`content-videos`, `audit-log`, `lesson-structure`, `content-assets`) passed.
  - Mocked e2e (desktop): `content-video.spec.ts` 2/2 (bn and en). Content regression (`content`,
    `content-workflow`, `lesson-structure`, `content-files`, `student-content`, `i18n-content`): 47 passed and 3
    `i18n-content` tests timed out at 30 s in the parallel run; that spec then passed 11/11 alone with one worker (it
    covers general pages this change does not touch).
- **Pre-commit review fixes (2026-12-19; independent review verdict READY WITH NON-BLOCKING NOTES; only M1 and L1
  fixed, L2–L7 recorded for L3.2):**
  - **M1, status polling:** automatic checks stopped after the first one. Each automatic check now re-arms the next
    when it settles (5 s later; never two at once; at most 60 per video; cleared on unmount or a hidden page, another
    video or another status). New mocked e2e tests with a fake clock: repeated checks, stop at Ready, the 60 limit
    (then the manual check still works), and no check after leaving the page; 6/6 over two repeats.
  - **L1, fake upload token in logs:** `[SensitiveRouteValue("token")]` with `SensitiveRouteValueMiddleware`
    (redacted request path for the request log, CSRF/Origin and exception logs and ProblemDetails `instance`) and
    `SensitiveRouteValueLogEnricher` (removes the token from every log property of the request, including the
    ASP.NET Core hosting scope's `RequestPath`, which the first version of the test showed was leaking). New
    integration test with every Serilog event captured at the configured levels.
  - **F1 (final review), unhandled exceptions:** the exception handler clears the endpoint and route values before
    `GlobalExceptionHandler` logs, so the enricher found no marked endpoint and the error event's `RequestPath` still
    carried the token. `SensitiveRouteValues.Of` now falls back to `IExceptionHandlerFeature` (the failed endpoint and
    its route values). New integration test: a test-only action filter throws in the fake upload action (after every
    check, with the real token received), and neither the logs nor the 500 ProblemDetails carry the token; it failed
    before the fix and passes after it. The video integration tests now run in their own non-parallel collection
    (`VideoLogCapture`): the API's `AddSerilog` points the process-wide `Log.Logger` at the host built last, so a host
    built in parallel took the video host's log events (the log tests passed or failed by ordering). Focused
    regression (video, `LogExposureTests`, CSRF, security headers, content assets) 113/113.
  - Tests: backend build 0 errors (NU1902/NU1903 only); video integration 12/12; focused regression (video,
    `LogExposureTests`, CSRF, security headers, content assets) 113/113; frontend typecheck, ESLint and Prettier
    passed; video unit spec 7/7; `content-video.spec.ts` (desktop) 5/5.
- **Remaining (L3.2 and later, each needs approval):** a real provider (Cloudflare Stream: credentials, webhooks), the
  Worker status job and its EXECUTE grant, deleting abandoned or replaced provider videos, a CSP for an embedded
  player, Student playback, signed playback tokens, watch progress, watermarking and concurrent playback limits.

### L2.1: Lesson kinds, audited lesson order and Student files (implemented and verified 2026-12-17; merged into `main` by PR #18 on 2026-12-18; not deployed)

- **Scope:**
  - a kind for every TextNote version (eleven fixed kinds; existing content is Note);
  - an audited, unreviewed lesson order per anchor (full id list plus an order token);
  - Student lessons grouped by kind in the authors' order;
  - Student file downloads of the published version, for subscribers only (OB-61 + OB-7).
  - Owner decisions (2026-12-17): A (kinds) and B (reordering) approved; C (formula rendering) deferred, so no math
    rendering dependency was added.
  - Design and rules: `docs/modules/content-governance.md` §13. Endpoints: `docs/api/README.md` ("Lesson order",
    "Student published content").
- **Branch:** `feature/l2-chapter-content` (worktree `Educational-Learning-Platform-l2`), from `main` at `2766bdd`.
  - Committed as `7bb9956760d3ed6fec424be3565fa555866c636d` (parent `2766bdd`, 61 files) and pushed on 2026-12-18 as a
    new branch, `origin/feature/l2-chapter-content` at `7bb9956`.
  - The post-review follow-up fixes below were committed as `72ee7aa57b1f186adfcd618e8bbd3bb684a850df` (parent
    `7bb9956`) and pushed.
  - **Merged (2026-12-18):** PR #18 merged into `main` at `92257b2e68c2aac9de036619ff3f064b9010301b` (parents
    `2766bdd` and `72ee7aa`). NOT deployed: the migration is not applied to any persistent database and the proposed
    grants are not deployed.
- **Migration:** `20261217172958_Content_LessonStructure`, NOT applied to any persistent database (disposable
  Testcontainers only).
  - It adds `content.versions.kind` (check constraint plus trigger rules) and `content.items.sort_order` (set by
    trigger, backfilled per anchor).
  - `Down` refuses while any version has a kind other than Note; rollback and re-apply are tested.
- **Grants:** `database/scripts/roles/grant-m1-api.PROPOSED.sql` gains `items.sort_order` (SELECT, UPDATE) and
  `versions.kind` (SELECT, INSERT, UPDATE). It remains a proposal and is NOT deployed.
- **Backend:**
  - kind on create, save and new version (inherited), plus a list kind filter;
  - `GET`/`PUT /api/v1/content/anchors/{anchorKind}/{anchorId}/lessons[/order]` (class lock, then lesson locks;
    `409 content.order.conflict`, `422 content.order.items_mismatch`; audit `content.items_reordered`, entity type
    `content_anchor`);
  - the Student list in sort order, with `kind`; the Student detail with `kind` and, for subscribers, `files`;
  - `GET /api/v1/me/content/items/{itemId}/files/{assetId}`;
  - error texts in Bangla and English.
- **Frontend:**
  - Admin: a kind select in the TextNote editor, kind badges, a kind filter, the lesson-order panel and a "How
    students see it" preview.
  - Students: lessons grouped by kind; the kind badge and, for subscribers, the files with downloads.
  - The generated API types (`src/lib/api/schema.ts`) were regenerated from the API's OpenAPI document (the API was
    started with dummy connection strings).
  - All new text is in Bangla and English; the audit labels are added.
- **Post-review follow-up fixes (2026-12-18, owner-approved; committed as `72ee7aa`, merged by PR #18):**
  - **Rollback keeps a custom order:** the migration's rollback guard also refuses while any anchor's Active items
    are not in creation order (`created_at`, then `id`, the backfill's order). It compares the relative order, not the
    numbers, so the gaps an archive leaves do not block a rollback. A new migration test covers an allowed rollback
    after an archive gap, a refused rollback with a custom order (nothing changes), and an allowed rollback once the
    creation order is back, each followed by a re-apply.
  - **200-lesson order limit:** above `LESSON_ORDER_MAX_ITEMS` (200) lessons, the order panel lists every lesson,
    explains in Bangla and English that the order cannot be saved, and disables Save; no request is sent. New tests
    at exactly 200 (saved) and 201 (refused, both languages).
- **Tests (disposable Testcontainers only; frontend in an isolated copy):**
  - **Before the commit (2026-12-17):**
    - Backend: build 0 errors (the only warnings are the known NU1902/NU1903 package advisories); unit 1258/1258.
    - L2.1 integration 10/10. The content, assessment, grant and migration regression set passed after the fixes
      (MigrationSafety and ApiGrants rerun 189/189). Content and assessment as the restricted `lp_api` role 144/144.
    - Frontend: typecheck, ESLint, i18n check and Prettier passed (one existing warning in an untouched file);
      unit 461/461.
    - Mocked e2e (desktop and mobile; lesson-structure, content, student-content, content-files, content-workflow,
      i18n-content and audit-log): 102 passed, 2 skipped, 96 failed. All content and L2.1 specs passed.
  - **The 96 failures are all in `audit-log.spec.ts`:** its pages stay on "Loading…" past the spec's wait.
    - The same tests fail the same way on unmodified `main` (`2766bdd`) in this environment, so they are not
      attributed to L2.1.
    - The spec passed in earlier runs (for example S2.5c), and the cause is unknown. This is an unresolved
      follow-up, not an L2.1 result.
  - **Final review (2026-12-18, on `7bb9956`):** content unit tests 262/262; L2.1 integration 10/10.
  - **Follow-up fixes (2026-12-18):**
    - Backend: build 0 errors; L2.1 and MigrationSafety integration 18/18, including both migration tests (rollback
      and re-apply).
    - Frontend: typecheck, ESLint, i18n check (1602 keys, identical in bn and en) and Prettier passed; unit 462/462.
    - Mocked e2e for lesson-structure and content (desktop and mobile): 26/26, including the 200 and 201 tests.
- **Remaining:** nothing blocking in L2.1. Until milestone D, `ISubscriptionEntitlements` grants nothing, so no Student
  can download files yet. Known limitations: `docs/modules/content-governance.md` §13.

### L6.3: CQ Student answering and manual grading (implemented and verified 2026-12-15; not committed)

- **Scope:** CQs in timed tests (mixed with MCQs; quizzes stay MCQ-only), typed plain-text answers with autosave,
  blind manual grading by one assigned grader, an explicit release once every CQ answer is graded, and separate MCQ
  and CQ results with model answers (never marking guides). MCQ-only tests keep the L6.1 release.
  - Owner decisions: L6-D12, L6-D13, L6-D16 to L6-D20; L6-D14 (previous exam papers) deferred.
  - Design, rules and the changed L6.1 rules: `docs/modules/content-governance.md` §12.
  - Endpoints: `docs/api/README.md` ("CQ answering, grading and release").
- **Branch:** `feature/l6-3-cq-answering-grading` (worktree `Educational-Learning-Platform-l6-3`), from `origin/main`
  at `3d99a83`. Not committed, pushed or merged.
- **Migration** `20261215063011_Assessment_CqGrading`: three tables, triggers and
  `assessment.released_cq_model_answers`; applied only to disposable Testcontainers.
- **Grants:** `grant-m1-api.PROPOSED.sql` gains the column grants for the three tables, with no DELETE. It remains a
  proposal, NOT deployed.
- **Verification (2026-12-15):**
  - backend build: 0 errors;
  - backend unit tests: 1254 passed, 0 failed;
  - affected integration tests (`Assessment.*`, `MigrationSafetyTests`, `ApiGrantsTests`, `ContentSchemaTests`):
    269 passed, 0 failed;
  - the CQ, test and grants classes as `lp_api` (`LP_TESTS_API_DATABASE_ROLE=lp_api`): 204 passed, 0 failed;
  - frontend (isolated copy): lint, typecheck and i18n check clean; unit tests 453 passed;
  - focused mocked E2E (`test-cq`, `test` and `cq-question`, desktop and mobile): 12 passed. The run used one worker,
    after a four-worker run timed out launching the browser.
- **Verification of the request-size and grading-race fixes (2026-12-17):**
  - backend unit tests: 1254 passed, 0 failed;
  - focused integration tests (`Assessment.*` including L4, L5 and L6.1, content uploads, `Platform.*`, CSRF,
    `ContentApiTests`): 352 passed, 0 failed;
  - grading and size classes (`CqGradingApiTests`, `TestAnswerSaveLimitTests`, `AnswerSaveHttpBoundaryTests` over a real
    Kestrel socket): 7 passed in normal mode and 7 passed as `lp_api`;
  - negative controls:
    - without `RequestBodyLimitMiddleware`, the in-memory oversized save got the old 400 (Kestrel still answered 413
      natively);
    - without the test-row `FOR SHARE` lock, a regrade racing a release got `500 server.error`; with it, the race test
      gets `422 assessment.grading.released` (1 passed).
- **Open:**
  - none for the request-size caps: enforced and tested over a real Kestrel socket (`413 request.too_large`);
  - L6-D14 is deferred.

### L6.2: CQ authoring (implemented 2026-12-15; merged into `main` by PR #16 at `3d99a83`)

- **Merge status:** PR #16 merged on 2026-12-15 (merge commit `3d99a834841a5077011b73ee017d4043b8492402`). Not deployed.
- **Scope:** owner decision L6-D11 (1–10 sub-questions of 1–20 whole marks; prompt and model answer in the platform
  default language at submission; optional marking guide; limits 2,000 / 10,000 / 5,000; MCQ difficulty and tags;
  OB-41 stays MCQ-only). L6-D12 to L6-D14 were outside L6.2 (L6-D12 and L6-D13 are implemented in L6.3).
  Design and rules: `docs/modules/content-governance.md` §11; endpoints: `docs/api/README.md` ("CQs").
- **Branch:** `feature/l6-2-cq-authoring` (worktree `Educational-Learning-Platform-l6-2`), created from the local
  documentation branch `docs/l6-1-post-merge-status-sync` (`9bab40d`, which it contains). Not committed, pushed or
  merged at the time; later merged by PR #16.
- **Migration** `20261215035605_Content_CqQuestions`: applied only to disposable Testcontainers. `grant-m1-api.PROPOSED.sql`
  gains the CQ column grants and DELETE on the three CQ tables; it remains a proposal, NOT deployed.
- **Verification:** see the L6.2 completion report (backend build, unit and integration tests; frontend lint,
  typecheck, i18n, unit tests and the focused mocked E2E in an isolated copy).
- **Open:** Student CQ answering and grading, and the `lp_api` trigger tests, are covered by L6.3 above.

### L6.1: Timed and scheduled MCQ tests (implemented 2026-12-15; merged into `main` by PR #15 at `7be6a6f`)

- **Merge status:** PR #15 merged on 2026-12-15 with merge commit `7be6a6fff20264ec6dcf235f471a7066f0229daa`, containing
  `17f8076` (feat(assessment): add timed and scheduled MCQ tests) and `0535a84` (fix(assessment): finalize expired
  attempts safely, the review fixes M1 and M2). **Not deployed:** migration `20261214193351_Assessment_Tests` is NOT
  applied to any persistent database, and `grant-m1-api.PROPOSED.sql` remains a proposal, NOT deployed. Both need
  separate deployment approval (milestone M2, not the review finding M2).

Approved 2026-12-15 with owner decisions (`docs/modules/content-governance.md` §10). Endpoints: `docs/api/README.md`
("Timed tests").

- **Tests:**
  - a fixed question set, with exact `(item_id, version_id)` pins at publication;
  - per-Student random question and option order;
  - server time authority: deadline = min(start + duration, close), no grace period;
  - an attempt whose test is archived, hidden or locked, or whose class access was revoked, is refused until its
    original deadline, then finished as `Expired` with its saved answers (PR #15 review fix M1);
  - attempts 1–10 (default 1);
  - results, key and explanations only after the window closes;
  - marking: 1 mark per question, all-or-nothing, no negative marking;
  - approved class access first; until milestone D only free-preview tests can be started.
- **Reservations:** reserved questions leave practice quizzes until they are released. A release is refused while an
  open published test uses the question.
- **Permissions:** `exam.manage` and `exam.grade` (AcademicAdmin only, OB-59). `exam.grade` is used by the L6.3 grading endpoints.
  Reviewer ≠ author.
- **Backend:**
  - six `assessment` tables, triggers and the `ck_tests_publisher_not_author` constraint;
  - a per-(test, Student) advisory lock on start;
  - lazy expiry;
  - 12 audit actions;
  - API grants in `grant-m1-api.PROPOSED.sql` (a proposal, NOT deployed).
- **Migration** `20261214193351_Assessment_Tests` (with `.Sql.cs`), applied only to disposable Testcontainers, NOT to
  any persistent database. Rollback and re-apply are tested.
- **Frontend:**
  - Admin: a timed-tests section on the anchor page (schedule in the labelled local time zone, question picker with
    exact questions, reserve and release, lifecycle with the reviewer rules).
  - Student: a "Tests" toggle at every level, instructions, `/student/test-attempts/{attemptId}` (display-only
    countdown, per-question autosave, finished state without a score, result after release).
  - `test` namespace (bn/en), audit and role labels, regenerated `schema.ts`.
- **Verification (2026-12-15):**
  - `dotnet build`: 0 errors; the only warnings are the existing NU1902/NU1903 advisories.
  - Unit: 1210 passed.
  - Full integration: 1976 passed, 1 failed, 6 skipped (the live R2 smoke tests). The failure was
    `AnonymousEndpointAllowlistTests`: its route filler put a GUID into the new `{position:int}` segment, so the request
    never reached the endpoint. Fixed in the test helper; the class now passes 2 of 2 (the answer endpoint answers 401
    without a session). The full suite was not rerun after this test-only fix.
  - Frontend: typecheck and ESLint clean; Prettier clean except the two pre-existing files (`version-files.tsx`,
    `content-files.spec.ts`); i18n parity OK (15 namespaces, 1420 keys); unit 444 passed.
  - `test.spec.ts` E2E: 14 of 14 before the last two UI corrections (the exam-only description and the autosaver
    remount).
  - Full mocked E2E (run once, after those corrections): 1036 passed, 2 failed, 8 skipped (1046 tests). Both failures
    are `i18n.spec.ts:72` (SEO x-default, desktop and mobile), which already failed in the C.2 and L4/L5 runs and is
    unrelated to L6.1. An earlier full run was cut off by a machine shutdown and is discarded.
  - Follow-up `0535a84`: `TestApiTests` 12 of 12 (4 new tests: archived test, hidden anchor, revoked class access with
    the Student-wide sweep, list after archive; including concurrent finalization) and unit 1210 passed. The full
    integration and E2E suites were not rerun after it.
- **Known risks:**
  - **Reservation race:** a quiz attempt that started just before a reservation keeps the question.
  - **Earlier exposure:** questions that were practised before being reserved may be known to Students.
  - **No autosave rate limit:** autosave currently has no dedicated rate limit. The existing named rate-limit
    policies (sign-in, CSRF, token refresh and similar) protect only their own endpoints, not authenticated endpoints
    in general. A platform-wide per-user rate limiter is a follow-up requirement before public launch.
  - **No Worker finalization:** expired attempts are finalized lazily, never by a Worker job.
  - **`lp_api` triggers untested:** no trigger test runs under the `lp_api` role for L6.1.
  - **`exam.grade` has no effect yet.**

### L4 + L5: MCQ question bank and practice quizzes (implemented 2026-12-14; merged into `main` by PR #14 at `2f678b0`)

Owner decisions (2026-12-14): MCQ only (CQ deferred to L6); question and option order shuffled per attempt; historical
attempts are never re-graded; exact-duplicate warning only (OB-41: no similarity detection, no merging); quizzes are
subscription-locked by default, with explicitly designated free-preview quizzes (OB-42). Design:
`docs/modules/content-governance.md` §9; endpoints: `docs/api/README.md` ("MCQ questions", "Practice quizzes");
grants: `backend-architecture.md` (L4/L5 note after §8.1.15).

- **Backend:** questions are content items (`McqQuestion`) with version-scoped, Draft-only question tables; new
  `assessment` schema (quizzes, translations, rules, attempts, attempt questions); permission `quiz.manage`
  (AcademicAdmin-eligible, OB-59 row 10); one in-progress attempt per Student and quiz (partial unique index); each
  attempt pins `(item_id, version_id)`; answer key and explanations only after submission; 7 audited quiz actions.
- **Migration** `20261214093204_Assessment_QuestionBank` (with `.Sql.cs`), applied only to disposable Testcontainers.
  The option-order check constraint is written in PostgreSQL's own deparsed form so the G3 backup verifier's
  constraint manifest survives dump/restore (the `BETWEEN` form did not).
- **Frontend:** question editor, view and duplicate warning in the content item page; admin quiz section on the class
  anchor page; Student quiz list and attempt page (`/student/quiz-attempts/{attemptId}`); `quiz` message namespace
  (bn/en); OpenAPI types regenerated.
- **Verification (2026-12-14):** `dotnet build` 0 errors (only the existing NU1902/NU1903 advisories); unit 1178
  passed; full integration 1952 passed, 0 failed, 6 skipped (live R2 smoke tests); frontend typecheck clean, unit 435
  passed, ESLint clean, Prettier clean on changed files (the pre-existing `version-files.tsx` and
  `content-files.spec.ts` warnings are untouched), i18n parity OK (14 namespaces, 1213 keys). Full mocked E2E: 1004
  passed, 20 failed, 8 skipped; the 4 genuine L4/L5 failures (spec locators and an expected 422) were fixed and
  `quiz.spec.ts` passes 12 of 12; every other failing spec passed on rerun except `i18n.spec.ts:72` (SEO x-default),
  which already failed in the C.2 runs and is unrelated to L4/L5.
- **Review correction L-3 (2026-12-14, PR #14, uncommitted):** reviewer ≠ author now applies to quizzes. Only a
  quiz's author edits its Draft (`403 assessment.quiz.author_only`); publishing needs another `quiz.manage` holder,
  SuperAdmin included (`422 assessment.quiz.self_publish_forbidden`); `quizzes.published_by` records the reviewer
  and `ck_quizzes_publisher_not_author` enforces it in the database (folded into the unmerged migration
  `20261214093204_Assessment_QuestionBank`; never applied to a persistent database). `QuizResponse` gains
  `createdBy` and `publishedBy`; the admin UI offers Edit only to the author and Publish only to others. Verified:
  build 0 errors; unit 1178 passed; focused integration (quiz, question bank, migration safety, role permissions,
  backup/restore, API grants) all passed; frontend typecheck, unit 435, ESLint, Prettier, i18n parity (1216 keys)
  and `quiz.spec.ts` 12 of 12 passed. The full backend and E2E suites were not rerun for this correction.
  Follow-up of its read-only review (2026-12-15, uncommitted): `published_by` is held exactly while Published
  (unpublish and archive clear it; `ck_quizzes_status_fields` and the trigger enforce it), so every republish records
  a newly assigned reviewer; the cleared publisher is kept in the audit event (`publisherCleared`); the
  `QuizzesController` API descriptions document the author-only and reviewer rules; `schema.ts` regenerated.
- **Follow-up (outside L4/L5, needs approval):** the C.2 migration `20261214065352_Content_Preview` `Down` does not
  delete `identity.role_permissions` grants of `content.preview` before removing the permission (FK RESTRICT), so a
  rollback fails once the permission is granted. L4/L5's own `Down` removes `quiz.manage` grants first.

### C.2: Student published content and free preview lessons (implemented and verified 2026-12-14; not committed)

Owner decisions of 2026-12-14: OB-7 (a locked lesson is `403 content.subscription_required`, no partial content);
a preview covers only the designated item's published text (files stay locked); no numeric preview cap, but the
designation is permission-gated (`content.preview`, AcademicAdmin only) and audited. Details:
`docs/modules/content-governance.md` §8; endpoints: `docs/api/README.md` ("Student published content").

- **Backend:** permission `content.preview`; `content.items.is_preview` with migration
  `20261214065352_Content_Preview` (reversible; not applied to any persistent database); `PUT
  /api/v1/content/items/{itemId}/preview`; `GET /api/v1/me/content` and `GET /api/v1/me/content/items/{itemId}`
  (Student only, class scope first, then the fail-closed `ISubscriptionEntitlements`); audit actions
  `content.item_preview_set` and `content.item_preview_cleared` (the frontend now knows 47 audit actions);
  error codes `content.preview.not_published` (422) and `content.subscription_required` (403).
- **Frontend:** admin preview badge and set/clear control; Student lessons on every academic level (on demand), the
  lesson reader `/student/content/{itemId}`, locked and not-available states; generated API types refreshed; bn and en.
- **Tests:** backend integration `StudentContentApiTests` (designation, refusals, list, read, 403/404, entitlement as a
  second independent check, language fallback, fixed query count), migration rollback/reapply, grants, catalog pins;
  frontend unit `student-content.spec.ts` and content preview cases; mocked E2E `student-content.spec.ts` (bn and en,
  desktop and mobile).
- **Remaining:** commit/PR on the owner's approval; applying the migration; milestone D replaces
  `NoSubscriptionEntitlements`.

### G3: backup restore-verification tool (implemented and verified 2026-12-10; committed as `f715c54`; PR #9 open and under review; not merged or deployed)

Approved by the owner on 2026-12-10 as a focused, provider-neutral operator tool. Branch `feature/g3-restore-verification`
(worktree `D:\My Dream\Educational-Learning-Platform-g3-restore`, base `origin/main` `7f0d6a5`). No application runtime
code, migration or package change.

- **Status:**
  - committed as `f715c54` and pushed;
  - PR #9 is open and under review;
  - not merged or deployed;
  - no persistent database was used, and no production backup or restore has been deployed or run with it.
- **PR #9 review corrections (2026-12-14, owner-approved):**
  - M-A: both scripts set `umask 077`, so backups, manifests and reports are private (0600 on Linux).
  - M-B: the restore container has a bounded tmpfs (default 2048 MiB) and memory limit (default 4096 MiB, no swap).
    The limits can be adjusted with strictly validated `--tmpfs-mib` and `--memory-mib`, and are confirmed with
    `docker inspect` before the restore. A restore that does not fit fails closed.
  - L-A: these status statements were corrected.

- **Added:**
  - `database/scripts/backup/backup-with-manifest.sh`: the backup and its manifest from one exported snapshot.
  - `database/scripts/backup/verify-backup.sh`: signature and SHA-256 checks, a disposable `--network none` PG 18.6
    restore, the comparison, and JSON and text reports.
  - `database/scripts/backup/inventory.sql`: the read-only inventory of migrations, objects, row counts and content
    hashes.
  - `backend/tests/LearningPlatform.IntegrationTests/Operations/BackupRestoreVerificationTests.cs`: 26 tests (20 at
    `f715c54`; the PR #9 corrections add 6 refusal cases for invalid resource limits and extend 2 existing tests).
- **Test helpers:**
  - `ContainersApiFactory.PublishOnLoopbackOnly` is now `internal`.
  - `HangfireTestSupport.BackupScripts` was added.
- **Usage, design and limits:** `docs/handover/DOCKER_AND_LOCAL_ENVIRONMENT.md` §10.2.1. Context:
  `docs/architecture/operations-governance.md` §3.
- **Review corrections (2026-12-10, owner-approved), after a read-only security review:**
  - M1: an interrupted backup (SIGINT, SIGTERM or SIGHUP) now removes its partial files; cleanup uses an explicit
    completion flag.
  - M2: CHECK constraints and partial indexes are no longer compared with casts, brackets and whitespace stripped.
    Only PostgreSQL's own array-cast rewrite is applied; it was verified against every definition of the migrated
    schema.
  - L3: a container that was created but never started is removed by its run label.
  - L4: the archive is checked and restored from one private copy.
  - L6: duplicate inventory keys are rejected.
  - L9: JSON escaping is complete; the report shows the observed network mode; the test runner kills the process tree
    on timeout.
  - Documented: L1 (the per-table 1 GB text limit), L2 (no backup during migrations: schema definitions are not
    snapshot-isolated), L5 (manifest binding) and L8 (reports are confidential operational records).
- **PR #9 corrections, verification (2026-12-14):**
  - the build passed (0 errors);
  - the shell syntax checks passed;
  - the focused `BackupRestoreVerificationTests` class passed **26 of 26**, using disposable Testcontainers sources
    only. This covers the default and custom resource limits observed on the container with `docker inspect`, and the
    six invalid limit values refused before any report or container;
  - the 0600 file-mode assertion runs only on Linux, so it was not exercised on this Windows host;
  - no tool container remained;
  - the project containers, databases, volumes and networks were not used.
- **Verified 2026-12-10 (at `f715c54`):** the build passed; the 20 focused tests passed, using disposable Testcontainers sources only.
  The tests cover:
  - a successful restore and comparison;
  - a missing signature;
  - a changed archive (wrong hash);
  - a corrupt archive with a matching hash;
  - a missing migration;
  - schema and data drift;
  - a changed CHECK grouping, string literal, or cast type, and a changed partial-index literal (each fails);
  - a duplicate manifest key;
  - a backup interrupted by SIGTERM (no partial files remain);
  - a container created but never started (found and removed);
  - restore-only mode;
  - refusal of any restore-target option;
  - no overwriting of an existing backup or report;
  - removal of its own partial outputs;
  - report privacy;
  - container cleanup on success and failure.

  No tool container remained. The local `learning_platform` database, the project containers and the Docker volumes
  were not used.
- **Not decided here:** RPO/RTO (OB-47), retention (OB-48), drill cadence and off-site storage (OB-49), the backup
  provider, encryption and monitoring. No real backup has been taken with the tool yet. Running it against the local
  database needs separate approval.

### OB-61 part 1: secure file storage for content versions (implemented and verified 2026-12-05/10; merged by PR #7 at `7366b6e`; not deployed)

Branch `feature/ob61-file-storage` (base `main` `a030594`), merged by PR #7 (merge commit `7366b6e`; feature commits
`f10576d`, parts 1–3, and `f4bbba1`, parts 4–5). Owner
decisions of 2026-12-05 in content-governance.md (OB-61 row).

- **Scope:** files on a content **version**, under the C0 rules. Upload and delete only by the version's author, only
  while it is a Draft (`content.author`); list and download for anyone with a content permission who may see the
  version (C0 read rule). Outside the class scope, a missing item and an existing one both answer 404
  `content.item.not_found`. Student access is not included (OB-7).
- **API:** `POST|GET /api/v1/content/items/{itemId}/versions/{versionId}/assets` and
  `GET|DELETE .../assets/{assetId}`. Upload is `multipart/form-data` with one `file` part, streamed (the form value
  providers are removed, so nothing is buffered). Download is always an attachment with `nosniff`, a sandbox CSP and
  `no-store`. Errors: `content.asset.not_found`, `invalid_upload`, `unsupported_type`, `too_large` (400) and
  `storage_unavailable` (503), and since part 3 `limit_reached` (422), in Bangla and English.
- **File checks:** the extension and the leading bytes must name the same accepted type. The size is checked as bytes
  arrive (cut off at 25 MB + 1 byte), empty files are refused, SHA-256 is computed on the way, and the display name is
  sanitized (last path segment, NFC, control, format and bidi characters replaced, 200 characters). The storage key is
  server-generated (`content-assets/<32 hex>`) and never derived from the name.
- **Storage:** `IFileStore` (Application) with `LocalFileStore` and a fail-closed `UnavailableFileStore`
  (Infrastructure). Configuration `FileStorage:Provider` is empty by default, so every file operation returns 503; set it
  to `Local` with an absolute `FileStorage:Local:RootPath` outside the app and content directories. Bad values stop the
  host. Writes go to a temporary file, then an atomic move with no overwrite; a refused or failed upload leaves no row,
  object or temporary file.
- **Database:** migration `20261205174603_Content_Assets` creates `content.version_assets` with CHECKs on kind, size
  (1..26214400), digest length, key format and file name. A trigger refuses INSERT and DELETE unless the version is a
  Draft, and every UPDATE. The proposed `lp_api` grants are SELECT and INSERT on its columns plus DELETE; the
  `ApiGrantsTests` inventory is updated.
- **Hardening found on the way:**
  - `CsrfValidationMiddleware` now refuses a missing `X-CSRF-TOKEN` header before antiforgery can fall back to
    reading (buffering) a form body.
  - `FileStorageOptions.IsSafeRoot` no longer accepts a drive root that contains the application.
- **Audit:** `content.asset_uploaded` and `content.asset_deleted`, in the same transaction. Frontend audit labels are
  added in bn and en (45 actions).
- **Tests:** unit `ContentAssetFilesTests`; integration `ContentAssetApiTests`, `ContentAssetStorageUnavailableTests`
  and `LocalFileStoreTests`; `ContentApiTests` covers all 17 content endpoints for Student and Marketing (403);
  `ApiGrantsTests` covers eleven DELETEs. Results are in the session report.
- **Part 2 (2026-12-06):**
  - **Version copy:** a new version copies its source's files to new objects of its own, so each row still owns
    exactly one object and deleting a file from the Draft never touches the source. The copy runs in three phases:
    1. A locked check reads the source's files and writes nothing.
    2. The files are streamed to new objects outside any lock, each verified against its recorded size and SHA-256
       (`VerifiedCopyStream`).
    3. A locked recheck (the source's files must be unchanged) inserts the version, translations, file rows and the
       `content.version_created` event with `assetCount`.
  - **Copy failures** remove every copied object:
    - a storage failure or a recorded-but-missing source object returns 503;
    - an integrity mismatch returns a generic 500;
    - a conflict in the final transaction returns its usual 409 or 404.
  - A source without files keeps the single-transaction path.
  - **Item detail:** each version in `ContentItemDetailResponse` now carries `assets` (metadata only: id, kind, name,
    size, SHA-256, creator, time; never storage keys or paths). They come from the visible versions only, in one
    query. The frontend schema mirrors this (`assets` defaults to empty).
  - **Tests:** `ContentAssetCopyTests` (8) and `VerifiedCopyStreamTests` (5).
- **Part 3 (2026-12-06):**
  - **Limit:** at most 20 files per version (owner decision; `ContentAssetFiles.MaxPerVersion`). It is checked under
    the item lock in both upload transactions and in the copy's locked check, so concurrent uploads cannot exceed
    it. Over the limit returns 422 `content.asset.limit_reached`, in bn and en.
  - **Frontend:** a `VersionFiles` section on each version card on the item page. It lists name, type, size and
    upload time from the item's `assets`, and offers Download to every viewer. Download re-checks the item, then the
    browser fetches the file from the API straight to disk. Add (with progress and cancel) and Remove (after
    confirmation) appear only for the author's own Draft with `content.author`. The client-side checks (type by name
    and signature, 25 MB, empty, limit) only explain problems early; the API decides. Uploads use XHR for progress,
    with the same CSRF header and refresh retry as `apiClient`. `schema.ts` was regenerated.
  - **Tests:**
    - backend: limit (exactly 20, the 21st refused, room after a delete, Bangla message), concurrent uploads (never
      more than 20, no orphan object) and copy (20 copied, over 20 refused);
    - frontend: unit `content-assets.spec.ts`;
    - E2E: `content-files.spec.ts` against the TEST-ONLY stub, which now mirrors the asset routes.
- **Part 4 (2026-12-06): the R2 store. Implemented; R2 compatibility NOT yet verified live.**
  - `AWSSDK.S3` 4.1.4 (owner-approved; Infrastructure only; licences in dependency-licences.md §1a).
  - `R2FileStore` behind the unchanged `IFileStore`. `FileStorage:Provider = R2` with `R2:AccountId`, `Bucket`,
    `AccessKeyId`, `SecretAccessKey` and optional `TemporaryPath`. The endpoint is derived from the account id only.
    Credentials that come from an `appsettings` file stop the host.
  - A write spools to a private temporary file (owner-only, deleted on close), then sends ONE unchunked PUT with
    `Content-Length`, `Content-MD5` and `If-None-Match: *`, with payload signing and SDK checksums off. Reads stream.
    Failures become 503 and are logged without endpoint, bucket or credentials. The version copy stays streamed and
    SHA-256 verified.
  - **Ambiguous failures (2026-12-07/10):** a failed PUT may still have been stored (a lost response; an SDK retry
    then meets its own object with 412). After any storage failure the store reads the object back, streamed, and
    compares exact length and SHA-256: identical means success; absent keeps the original failure; different content
    fails closed and is never deleted or overwritten. The read-back has its own 60 s deadline linked to the caller's
    token, which also releases a stalled response; a failed or timed-out check keeps the original failure, and the
    caller's cancellation stays a cancellation.
  - **Known limits (addressed by part 5's object tracking):** an attempt stored after the read-back found nothing, or a
    PUT the caller cancelled, leaves an unreferenced private object (never served). R2's 409 answer to concurrent conditional
    writes and real lost-response behaviour are untested live. A duplicate write of identical bytes succeeds on R2
    but fails on the local store (today's callers always use a new key).
  - Tests: `R2FileStoreTests` and `R2ContentAssetFlowTests` against an in-memory fake R2 (`FakeR2`).
    `R2LiveSmokeTests` (L1–L6) is skipped unless the owner runs `Storage/Run-R2LiveSmoke.ps1` against a dedicated test
    bucket.
- **Part 5 (2026-12-10; migration not applied to any real database): object tracking and the hourly
  cleanup.** Owner decisions of 2026-12-10. Full record: backend-architecture.md §8.1.16.
  - **Tracking:** migration `20261209192503_Content_AssetObjects` adds `content.asset_objects` (outside the EF model)
    and backfills every existing file as `Attached`, under `LOCK TABLE content.version_assets IN SHARE ROW
    EXCLUSIVE MODE` held for the whole migration transaction (review fix M2). Every new key is reserved (`Pending`, with an expiry) in its own
    committed statement BEFORE its object is written. Inserting an asset row attaches the key, but only while the
    reservation is live; otherwise the transaction fails with `LPA01` (503). Deleting an asset row releases it. A
    store reporting different content quarantines the key. A quarantined row is permanent and never deleted
    automatically. An upload refused before `IFileStore.WriteAsync` is called (empty body, wrong signature, or a
    failed, timed-out or cancelled read of the leading 12 bytes) retires its reservation at once (`Pending` →
    `Deleted` tombstone, review fix M1); from that call on, nothing is ever retired.
  - **Deployment order (M2):** stop every old API instance, apply the migration, then deploy and start the API that
    reserves keys. Not zero-downtime.
  - **Deadlines:** upload 45 minutes, version copy 3 h 30 min, each with enforced per-stage limits
    (`ContentOperationBudget`); a reservation expires at its operation's deadline. The R2 PUT has a 360 s deadline
    (Standard retry mode, pinned) and the read-back 60 s. A timeout answers 503, except a body that arrives too
    slowly (400). Cleanup deletes after a refused or failed operation are bounded to 10 s each. When a commit's outcome
    is unknown, nothing is deleted inline.
  - **Cleanup:** the Worker's second recurring job `content-asset-object-cleanup` runs hourly (UTC) with no automatic
    retry. Each run: a consistency check (at most 10 s), then at most ONE batch of at most 10 rows, started only when
    the worst-case batch (160 s) still fits the 180 s run deadline; each delete is limited to 10 s, each completion to
    5 s. Claims use `FOR UPDATE SKIP LOCKED`, claim ids and a 15-minute lease. Every object is deleted twice (the
    second time 24 hours later, from a tombstone) before its row is removed. Throughput: at most 10 rows an hour, 240
    a day, so about 120 orphans a day are fully removed. There is no bucket listing. `WorkerCount` stays 1, and the
    outbox job is unchanged.
  - **Privileges (PROPOSED / NOT APPROVED FOR DEPLOYMENT):** eleven SECURITY DEFINER functions owned by
    `lp_schema_owner`, with `search_path=pg_catalog, pg_temp`, schema-qualified references and no PUBLIC EXECUTE.
    `lp_api` may EXECUTE four of them and `lp_worker` five (plus `USAGE` on `content`). Neither role has any
    privilege on the tracking table. Both grant scripts now accept exactly this allowlist and refuse any other
    SECURITY DEFINER function.
  - **Remaining limits:** A1 (unverified Cloudflare behaviour: R2 stores an aborted upload within 30 minutes or never;
    if not, the tombstone's second delete covers 24 hours, and beyond that only a stray private object remains);
    A6 (a Cloudflare proxy's origin timeout may cut long copies; a separate production-readiness decision).
  - **Docker verification (2026-12-10, disposable Testcontainers databases only):** the full backend integration
    suite passed, 1877 passed, 0 failed, 6 skipped (1883). The six skips are the live R2 smoke tests L1–L6
    (`LP_R2_LIVE` not set). Four stale test expectations were corrected first: migration history count 14 → 15,
    `content` table count 5 → 6, SQL boolean text `t` → `true`, and the Worker schema check now expects the intended
    `USAGE` on `content` (no `CREATE`; every `content` table stays refused). No Docker end-to-end test covers the M1
    retirement through the API or the M2 lock against a concurrent writer: those rest on unit tests, the migration
    SQL test and a throwaway local PostgreSQL 18 cluster. The migration has not been applied to any real database.
- **Merged, NOT deployed (2026-12-10):** PR #7 (merge commit `7366b6e`). Nothing was applied to any persistent
  database or production environment. Before any deployment:
  - the live R2 smoke test L1–L6 (owner-run; postponed until a Cloudflare account exists): real R2 compatibility is
    unverified, and A1 and A6 remain unresolved;
  - the migration runner (`lp_migrator` with `SET ROLE lp_schema_owner`, M2) and a verified backup and deployment
    procedure;
  - owner approval of both grant scripts, which remain PROPOSED / NOT APPROVED FOR DEPLOYMENT;
  - the mandatory order: stop every old API instance, apply the migration, then start the API that reserves keys.
- **Remaining OB-61 work:**
  - enabling R2 in an environment after the smoke test passes (separate approval);
  - Student access (OB-7);
  - backup and lifecycle; the deferred, report-only bucket-listing reconciliation (A1 backstop; not approved).

### M1b: the API's least-privilege database grants (PROPOSED / NOT APPROVED FOR DEPLOYMENT; implemented and verified 2026-12-05; not committed)

The full record is [backend-architecture.md](docs/architecture/backend-architecture.md) §8.1.15.

- **Authorization:** the owner approved M1b on 2026-12-05 with decisions D1–D7 and D9. Worktree
  `D:\My Dream\Educational-Learning-Platform-m1-api-grants`, branch `feature/m1-api-grants`, from `main` at
  `760f309360c42af6bfcf27635cbd3f908ef91528`.
- **Created:**
  - `database/scripts/roles/grant-m1-api.PROPOSED.sql`: column-level grants for `lp_api`, table-level DELETE on
    exactly ten tables (eleven since OB-61 part 1 added `content.version_assets`), `USAGE` on six schemas, and `CONNECT`; fail-closed checks before and after granting; one
    transaction; idempotent; no revokes, no PUBLIC changes, no deployment instructions;
  - `Infrastructure/Persistence/AdvisoryLocks.cs` (D2);
  - `Security/ApiGrantsTests.cs` and `Security/AdvisoryLockTests.cs`, plus the test helper `TestAdvisoryLocks.cs`.
- **Changed:**
  - the four role and class lock sites now take advisory locks (`UserAccountService`, `RolePermissionRepository`,
    `AcademicNodeRepository`), with callers and lock order unchanged;
  - the three concurrency tests hold the advisory lock;
  - the test factories can run the API as `lp_api` (`LP_TESTS_API_DATABASE_ROLE=lp_api`);
  - two role-script header comments were updated.
- **No migration**, no new table, no project or package.
- **D1:** a column-level `SELECT (xmin)` works, so no table-level fallback was needed.
- **Found by running the whole suite as `lp_api`, and fixed:**
  - SELECT on `platform.settings.updated_at`: PostgreSQL requires SELECT on target columns read through `EXCLUDED` in
    `ON CONFLICT … DO UPDATE`;
  - UPDATE on `academic.subjects.code`: the subject rename.
- **Verified:**
  - `dotnet build -warnaserror`: 0 warnings, 0 errors;
  - unit tests: 978 of 978 passed;
  - integration tests, normal mode: 1709 of 1709 passed. This run predates the final additions: the UPDATE grant on
    `academic.subjects.code` and 8 new `ApiGrantsTests` tests. Those additions were covered by the focused run below and
    by the final full run as `lp_api`;
  - focused tests as `lp_api`: 193 of 193 passed;
  - the whole integration suite as `lp_api`: 1657 of 1717 passed. The 60 failures are all non-API work done through
    the host's connection (the Worker's dispatcher, migrations, direct student-profile inserts, one translation
    re-added in one unit of work, a direct settings delete), and they fail with 42501 by design. They are classified
    in §8.1.15.
- **Open / limits:**
  - not approved for deployment, and Compose still connects as `lp_app`;
  - column grants cannot restrict rows (D3);
  - PUBLIC defaults are unchanged (D7);
  - the operator tools need their own identity (D6);
  - future API migrations need matching grant reviews.
- **Not applied** to the Development or Production database. No commit, push or merge.

### G1-6a: the Worker's least-privilege database grants (PROPOSED / NOT APPROVED FOR DEPLOYMENT; implemented and verified 2026-12-04; committed as `f9ecdff` and pushed to `origin/feature/g1-6-worker-grants`; PR #5 open and awaiting review, not merged)

The full record is [backend-architecture.md](docs/architecture/backend-architecture.md) §8.1.14.

- **Authorization:** the owner approved G1-6a on 2026-12-04: design and test the Worker's minimum grants as a
  proposal. Worktree `D:\My Dream\Educational-Learning-Platform-g1-6-grants`, branch `feature/g1-6-worker-grants`,
  from `main` at `97b78302bf66b685f3c5a5e883007aff7ccf859a`.
- **Created:**
  - `database/scripts/roles/grant-g1-6-worker.PROPOSED.sql`: column-level grants on six tables plus `USAGE` on
    `platform`, `identity`, `notification` and `CONNECT`; fail-closed pre- and post-checks; one transaction;
    idempotent;
  - a test-only ownership adoption script (the proposed model: the NOLOGIN `lp_schema_owner` owns everything); unused
    after the hardening and removed in the PR #5 review follow-up (2026-12-05);
  - `WorkerGrantsTests` (134 tests: inventory, positive paths, the necessity of every grant, fail-closed Worker
    behaviour, 55 refused statements, no access to academic, content, audit or API-only data, script refusals).
- **Changed:** both Worker test fixtures use the proposed grants; the N1 privilege test is column-exact (stricter);
  the NON-FINAL test grants are marked superseded (kept, not deleted).
- **Measured finding:** the Data Protection key-ring load reads `id`, `friendly_name` and `xml` (whole entities), so
  all three are granted.
- **Security hardening (owner-approved 2026-12-04; implemented and verified; included in commit `f9ecdff`):**
  - migration `20261204150903_Identity_HasPassword`: the stored generated column `identity.users.has_password`
    (`password_hash IS NOT NULL AND password_hash <> ''`), an EF Core shadow property; `AccountTokenDispatchCheck`
    reads it; the proposed script grants `SELECT (has_password)`, and the Worker has **no** access to `password_hash`;
    the eligibility rules are unchanged;
  - the roles script header comment now names the proposed script;
  - the Worker test fixtures migrate as `lp_migrator` with `SET ROLE lp_schema_owner` (no ownership transfer; the
    test-only adoption script became unused and was removed in the PR #5 review follow-up);
  - the proposed per-database PUBLIC-defaults policy and its four open questions are recorded in §8.1.14 (not applied
    anywhere).
- **Open (owner / M2):** the PUBLIC-defaults policy and its open questions; no row-level restriction; Hangfire grants
  not narrowed; a real deployment's migration runner and credentials; superuser-only scripts; audit grants (OB-60);
  `lp_api` grants (M1), which will need at least `SELECT (has_password)` (EF Core reads it back after saves).
- **Verification:** see §8.1.14. Before the hardening: build 0 warnings; `WorkerGrantsTests` 134/134; targeted
  230/230; unit 978/978; full integration 1533/1533. After the hardening: build 0 warnings, 0 errors; focused suites
  529/529; `WorkerGrantsTests` 153; unit 978/978; full integration **1552/1552**.
- **PR #5 security-review follow-up (owner-approved 2026-12-05; implemented and verified; not committed):**
  - L1: the deployment order in `database/scripts/hangfire/README.md` and `infrastructure/README.md` now follows the
    executable test evidence (roles; `CREATE` for the schema owner; migrations as `lp_migrator` with `SET ROLE
    lp_schema_owner`; Hangfire installer; proposed grant script; then the API and the Worker, still blocked);
  - L3: the proposed grant script sets the transaction-local `search_path` to `pg_catalog` right after `BEGIN`; a new
    regression test proves a hostile session `search_path` cannot redirect its unqualified references;
  - L2: the unused draft `test-only-adopt-application-ownership.sql` and its helper `HangfireScripts.TestOnlyAdoptOwnership`
    are removed, not replaced; a future ownership transfer needs a separately reviewed, guarded deployment procedure;
  - verification (disposable Testcontainers only): `WorkerGrantsTests` **154 passed**, 0 failed (153 + 1); the Notification, WorkerHost, MigrationSafety and
    Hangfire suites **388 passed**, 0 failed, 0 skipped; `dotnet build -warnaserror` 0 warnings, 0 errors. **The full
    integration suite and the unit tests were not rerun after these changes**; the 1552/1552 result verifies the earlier
    state only.
  - no Development or Production database change; the grant script remains PROPOSED / NOT APPROVED FOR DEPLOYMENT; no
    deployment authorization is implied.
- **Source control (2026-12-04):** committed on `feature/g1-6-worker-grants` as
  `f9ecdff39042ba99d71eff7729a83af097542f41` (`feat(security): enforce least-privilege worker database access`, parent
  `97b7830`, 21 files), followed by the status documentation commit `af8c02a56df67472e5caef1aed1c9a4fea4001f3`
  (`docs: record G1-6a local commit status`, parent `f9ecdff`), each with the owner's authorization. Both commits are
  **pushed** to `origin/feature/g1-6-worker-grants` (a new remote branch, normal push, upstream set; remote HEAD
  verified at `af8c02a`). **PR #5 (base `main`, head `feature/g1-6-worker-grants`) is open and awaiting review (as of 2026-12-05); not approved, not merged into `main`, not deployed.** The
  proposed Worker grant script remains PROPOSED / NOT APPROVED FOR DEPLOYMENT; the migration `Identity_HasPassword` is
  not applied to the Development database. Still open: the `lp_api` grants (M1), a production migration runner and the
  remaining deployment decisions (M2 / Deployment Readiness).
- **Not done (not authorized):** no PR #5 approval or merge; no Development database, persistent Docker, secret, package or
  configuration change; the new migration ran only in disposable Testcontainers; nothing deployed.

### G1 Email Outbox milestone, slice S4b-1 (Hangfire scheduling; implemented and verified 2026-12-04; committed as `1d5c341`, feature branch pushed, fast-forward merged into local `main`, `main` pushed (local `main` and `origin/main` now both at `65fe8dc` (after the N1 merge, PR #3) and in sync); no migration)

The full technical record is [backend-architecture.md](docs/architecture/backend-architecture.md) §8.1.13.

- **Authorization:** "Explicit Owner Authorization — G1 S4b-1 Implementation" (2026-12-04), owner decisions D-1 … D-12.
- **Where:** a separate worktree, `D:\My Dream\Educational-Learning-Platform-g1-s4b`, on branch
  `feature/g1-s4b-hangfire-integration`, created from `main` at `b248987`. The original working directory stays on
  `spike/g1-18-hangfire-compat` with its three uncommitted spike changes unchanged.
- **Implemented:**
  - Hangfire.Core 1.8.25, Hangfire.NetCore 1.8.25 and Hangfire.PostgreSql 1.20.13, plus Newtonsoft.Json 13.0.4, in
    Infrastructure (Option A);
  - the Worker's Hangfire server (`WorkerCount = 1`, 120 s shutdown) with one recurring job, the outbox dispatch every
    minute, `AutomaticRetry(Attempts = 0)`;
  - a startup gate and a readiness check that refuse anything but schema version 23 with the exact objects (exit
    code 1);
  - sanitized job failures (exception type only in the log);
  - the last-success gauge;
  - the reviewed installer and role scripts under `database/scripts/`;
  - `THIRD-PARTY-NOTICES.md` and `docs/architecture/dependency-licences.md`.
- **Not done (not authorized):**
  - the role script, installer or grants on the Development database (D-11) or any real environment;
  - the final G1-6 grants;
  - alerting (OB-55);
  - S4b-2, S5–S7.
- **Git state:**
  - **implementation committed:** `1d5c341f4d31f826e772ecba44cae78c089d18d1`
    (`feat(worker): integrate Hangfire outbox dispatch`, parent `b248987`, 30 files);
  - **feature branch pushed:** `origin/feature/g1-s4b-hangfire-integration` verified at `1d5c341`; the branch is kept;
  - **locally merged into `main`:** fast-forward only, no merge commit; local `main` moved from `b248987` to `1d5c341`;
  - **`main` pushed to GitHub:** the documentation commit `5e855bd` (parent `1d5c341`) followed, and `main` was pushed
    with a normal fast-forward push (`b248987..5e855bd`, no force); the later documentation commit `b89cb65` (parent
    `5e855bd`) was then pushed as a fast-forward (`5e855bd..b89cb65`); N1 was then merged via PR #3
    (merge commit `65fe8dc`), so local `main` and `origin/main` are both at `65fe8dc` and in sync.
- **Verification:** see the Tests row above and §8.1.13. Disposable Testcontainers only; no persistent Docker
  service was used.
- **Fixed pre-existing defect:** the Worker's fatal startup log was lost (Serilog static logger disposed); fixed with
  `preserveStaticLogger: true` and tested.
- **Pre-commit review and remediation (2026-12-04, included in commit `1d5c341`):** an independent read-only review returned
  PASS WITH FINDINGS (no Critical or High). The owner authorized a remediation pass on the same branch. Per finding:
  §8.1.13 "Pre-commit review remediation".
  - L2–L6, I2 are fixed in code and tests: the installer header and hash, `lp_worker` SELECT-only on the version table,
    a fail-closed role script, a Hangfire logging boundary (log provider, job performer, storage description, EF Core
    error events), a deterministic Worker executable test, a pinned sequential start.
  - M1, M3, L1, L7, I1, I4 are documentation corrections.
  - **Blockers recorded:**
    - **M1:** the API's database isolation from Hangfire is **not established**. The API and the Worker connect as
      `lp_app` (a superuser in the Compose image). Isolation needs the API to run as `lp_api` or a similar identity
      without `USAGE` on `hangfire`; this is a Deployment Readiness / G1-6 prerequisite.
    - **M2:** deploying the API and the Worker under the role model is **blocked** until the G1-6 application-schema
      grants and the ownership and migration responsibilities are defined.
    - **M3:** the full dependency licence inventory is an **open G1-18 condition and a production deployment gate**;
      the current record is partial (five packages).
  - **New findings (reported, not fixed):**
    - **N1:** the Worker's localization refresh seeds `platform.settings` (an INSERT), which the final G1-6 grants must
      cover or the code must stop doing. **Fixed in code on `feature/g1-n1-worker-localization-readonly` (2026-12-04;
      implemented and verified; committed as `1126686`; merged into `main` via PR #3 (merge commit `65fe8dc`); not deployed):**
      - the Worker's refresh is read-only; its localization-specific permissions are `USAGE` on schema `platform` and
        `SELECT` on `platform.settings` and `platform.languages` (not the complete Worker grant set);
      - the API still seeds the setting, unchanged;
      - the Worker's refresh failures log only the exception summary;
      - the N1 grant question is resolved; the final G1-6 grants remain part of M2 / Deployment Readiness;
      - verification: localization tests 11/11, outage test 3 of 3 runs, unit 978/978, full integration suite
        **1399/1399**;
      - details: `backend-architecture.md` §8.1.13 "N1 fix".
    - **N2:** raw-exception logging outside Hangfire remains (localization store, Data Protection, unexpected startup
      exception); a Worker-wide boundary is a separate logging-architecture decision. **Partly open:** the localization
      path is sanitized for the Worker by the N1 fix (merged into `main` via PR #3). Data Protection's framework logs and
      `Program.cs:47` still need review and remediation.

### G1 Email Outbox milestone, slice S4a (Worker host hardening; implemented and verified 2026-12-03; committed as `abc4c97`, fast-forward merged into `main` at `ddaabe3`, `main` pushed (GitHub `main` verified at `364c744`); no migration; S4 not complete)

The first part of the G1 slice S4 ("S4" is the milestone's fourth slice, not the Security Zone S4). The full technical
record is [backend-architecture.md](docs/architecture/backend-architecture.md) §8.1.12.

- **Authorization:** the owner authorized S4a on 2026-12-03 on branch `feature/g1-s4-worker-host` (created from
  `f28d488`) and, during implementation, approved a `Microsoft.Extensions.Hosting` package reference in Infrastructure
  (already pinned centrally at 10.0.14; `Directory.Packages.props` unchanged) so that the real Worker composition is
  testable.
- **Implemented and tested:** one Worker composition (`WorkerHost.AddLearningPlatformWorker`) used by `Program.cs` and
  by the integration tests; provider validation in every environment; a fixed 150-second shutdown timeout; Data
  Protection without key generation in the Worker only (the API still generates keys); fail-closed, detail-free
  readiness checks for PostgreSQL, Redis and the key ring (approved probe purpose); the clock skew as a measurement and
  gauge only (no threshold); the backlog and oldest-due gauges, computed once per cycle and read from memory; one DI
  scope per dispatch cycle (`OutboxDispatchCycleRunner`); startup validation of the S3 settings in both environments;
  the stale F3 comment removed.
- **Availability dependency:** until the API has created a usable key, the Worker's key-ring readiness fails (an empty
  ring and an expired-only ring both tested; the Worker creates no replacement key). With an empty ring, dispatch stops
  safely as `KeyRingUnavailable` (no key, payload or attempt lost; the expiry sweep keeps running).
- **Review corrections (2026-12-03, owner-approved, low findings L1–L4):** L1 the key-ring comments now match the
  tested behaviour (an expired-only ring fails closed on .NET 10; no fallback key is used for protecting), with a new
  integration test; L2 a cancellation during the backlog read is no longer counted as a read failure (cycle result
  unchanged, new unit test); L3 the two clock-skew measurements' precision and the oldest-due age's clock dependency are
  documented separately; L4 the gauge snapshot can be stale and is observability-only (documented; no snapshot-age
  metric added).
- **Verification (2026-12-03; separate runs, never added together):** `dotnet build -warnaserror` (whole solution) 0 warnings, 0 errors, exit 0; unit suite **977 passed, 0 failed, 0 skipped**, exit 0 (Notification unit tests 117/117); the 17 new Worker host integration tests passed 17/17 (`--filter FullyQualifiedName~WorkerHost`); full integration suite **1315 passed, 0 failed, 0 skipped** (8 m 1 s), from `backend/` with `TESTCONTAINERS_RYUK_DISABLED=true dotnet test tests/LearningPlatform.IntegrationTests --no-build`, `dotnet test` exit code 0 (captured directly), including the S2/S3 dispatcher, concurrency, configuration, Data Protection, model-drift and migration-safety tests. Integration tests ran only on disposable Testcontainers or unreachable ports; the Worker was never connected to the Development database, and no persistent Docker service, secret, certificate, Data Protection key, `.env` file or `.next` was touched. **After the review corrections L1–L4 (2026-12-03):** `dotnet build -warnaserror` 0 warnings, 0 errors, exit 0; unit suite **978 passed, 0 failed, 0 skipped**, exit 0 (Notification unit tests 118/118); the Worker host integration tests **18 passed, 0 failed** (the 17 earlier plus the expired-only key-ring test), exit 0; focused integration tests (`--filter` Notification, WorkerComposition, DataProtection) **159 passed, 0 failed**, exit 0. The full integration suite was **not** rerun after the corrections; its 1315/1315 result predates them.
- **Deferred owner decisions:** the clock-skew threshold; the external health-reporting transport (no HTTP listener or
  heartbeat file; G1-16's signals are not yet exposed).
- **Still blocked:** S4b scheduling (Hangfire packages G1-18 and schema install G1-14, or an approved alternative to
  G1-3 and CLAUDE.md §3).
- **Deployment Readiness:** the Worker database identity and grants (G1-6); a container stop grace period of at least
  150 seconds; the readiness transport.
- **Source control:** committed locally on branch `feature/g1-s4-worker-host` as `abc4c97220513da9a4120d5fa9fff8addd1e4d13` (`feat(notification): harden worker host for G1 S4a`, parent `f28d48849c563d0c0c24e572356fe1bb1313965a`, 16 files: 12 modified, 4 new) with the owner's approval, followed by the status-documentation commit `ddaabe30113aec57187e03aae41d2d47e3d08dfc` (`docs(notification): record G1 S4a commit status`, parent `abc4c97`). The feature branch was pushed to `origin/feature/g1-s4-worker-host` (normal push, at `ddaabe3`) and is kept locally and remotely. With the owner's approval it was then **fast-forward merged** into local `main` (`git merge --ff-only`, no merge commit), so `ddaabe3` is the G1 S4a merge point on local `main`; the local merge-status documentation commit `f0947cf383c3cc52b32f7b342b736953995b6216` (`docs(notification): record G1 S4a local merge status`, parent `ddaabe3`) followed on local `main`. The clarification commit `364c74439505ce05979dc9e864dfc3a392e01edb` (`docs(notification): clarify G1 S4a merge status`, parent `f0947cf`) followed. With the owner's approval, `main` was then **pushed** to `origin/main` on 2026-12-04 with a normal fast-forward push (`f28d488..364c744`, exactly those four commits, no force); a read-only `git ls-remote` then verified GitHub `main` at `364c744`. The feature branch stayed at `ddaabe3` locally and remotely. No migration or schema install was applied anywhere, the Development database was not touched, and nothing was deployed.
- **Not authorized (each needs its own approval):** S4b–S7; applying the S1 or S2 migration to the local Development
  database; OB-3, OB-17.

### G1 Email Outbox milestone, slice S3 (implemented and verified 2026-12-03; committed as `0f8eba4` and pushed; no migration)

Backoff, configuration and metrics for the G1 dispatcher ("S3" is the milestone's third slice, not the Security Zone
S3 or roadmap workstream E). The full technical record is
[backend-architecture.md](docs/architecture/backend-architecture.md) §8.1.11.

- **Authorization:** the owner approved D-S3-1 (no message claimed twice in one cycle), D-S3-2 (a retry that would
  end at or after the expiry is parked at `expires_at` and swept; not a re-drive candidate), D-S3-3 (only
  `Notification:Dispatch:RetryBaseDelaySeconds`, default 60, and `RetryMaxDelaySeconds`, default 3600, both within
  the G1-4 limits of 1 minute to 1 hour), D-S3-3a (the attempt limit stays fixed at 8), D-S3-4 (in-process counters
  and histograms only; gauges to S4, alerts and monitoring to OB-55) and D-S3-5 (provider configuration and
  authentication failures handled in S7 with D6, mandatory before production), and authorized the implementation on
  2026-12-03.
- **Delivered:** full-jitter backoff (`OutboxRetryBackoff`, delay in [0, min(max, base × 2^(n−1))), overflow-safe);
  parking at the expiry; per-cycle exclusion in the claim query; strict startup validation of `Notification:Dispatch`
  in the API and the Worker (invalid values and unknown keys stop the host; a missing section uses the defaults); the
  meter `LearningPlatform.Notification.Outbox` with fixed-value tags only, isolated so a failing metric never changes
  a dispatch outcome.
- **Unchanged:** no migration or schema change, no package, no contract, API, frontend, Worker job or
  `appsettings*.json` change; S2's leases, fencing, timeouts, give-back, holds, Data Protection classification and
  sweep are untouched.
- **Verification (2026-12-03; separate runs, never added together):** `dotnet build -warnaserror` (whole solution) 0 warnings, 0 errors, exit 0; unit suite **970 passed, 0 failed, 0 skipped**, exit 0; full integration suite **1298 passed, 0 failed, 0 skipped** (15 m), run **before** the pre-commit review corrections F1/F2, from `backend/` with `TESTCONTAINERS_RYUK_DISABLED=true dotnet test tests/LearningPlatform.IntegrationTests --no-build`, `dotnet test` exit code 0 (captured directly). **After F1/F2:** the focused dispatcher and configuration integration tests (`--filter FullyQualifiedName~Notification.OutboxDispatch`) **52 passed, 0 failed**, exit 0; the full integration suite was **not** rerun after F1/F2. The run includes the model-drift tests (`IdentityModelDriftTests`), `MigrationSafetyTests` and the S2 crash, takeover, stale-worker and concurrency tests. Integration tests ran only on disposable Testcontainers; the Development database, the project's Docker containers and volumes, secrets, certificates, Data Protection keys, `.env` files and `.next` were not touched.
- **Source control:** committed on `main` as `0f8eba4b4b2026f2669591fdbfd18f3a176a03bc` (`feat(notification): implement G1 outbox S3`, parent `e55cb6340a8beafdff855abbef15a26a66c35e06`, 22 files) and pushed to `origin/main` with a normal (non-force) push on 2026-12-03; local `main` and `origin/main` synchronized. S3 has no migration, so nothing was applied to any database.
- **Not authorized (each needs its own approval):** S4–S7; applying the S1 or S2 migration to the local Development
  database; OB-3, OB-17.

### G1 Email Outbox milestone, slice S2 (implemented 2026-12-03; committed as `802838d` and pushed; migration not applied locally)

The dispatcher core of the G1 Email Outbox milestone ("S2" is the milestone's second slice, not the Security Zone
S2). The full technical record is [backend-architecture.md](docs/architecture/backend-architecture.md) §8.1.10.

- **Authorization:** the owner approved R-1 (leases on the PostgreSQL clock, the pre-send budget on the monotonic
  clock) and authorized the complete S2 scope on 2026-12-03, after the read-only design brief, the correctness
  assessment (decisions A and B) and the freeze validation.
- **Scope delivered:** the active-message invariant over `Pending` and `Claimed` (decision A); the enqueue cancels
  both; `claim_id` fencing; lease-based claim and takeover; Identity's read-only dispatch check (token current,
  account still eligible, current address and language); every payload outcome; the provider call with a 60 s
  timeout, an abandoned-send continuation and a separate 30 s result-write token; attempt give-back; dead letters at
  8 attempts (decision B); the expiry sweep; fixed delays (retry 1 min, hold 5 min); one migration
  (`20261203104514_Notification_Dispatch`); tests; documentation.
- **Not done and not authorized:** applying the migration to the local Development database; scheduling (S4);
  backoff with jitter, configurable limits, metrics (S3); moving the invitation and reset flows (S5); re-drive (S6);
  production provider and idempotency (S7); OB-3, OB-17, Content L2.
- **Verification (2026-12-03):** separate runs, never added together: `dotnet build -warnaserror` (whole solution) 0 warnings, 0 errors; unit 903/903; full integration suite, final run after the migration-inventory tests in `MigrationSafetyTests` were updated for the S2 migration (with new checks for `claim_id` and the active index): **1275 passed, 0 failed, 0 skipped** (duration 6 m 47 s), from `backend/` with `TESTCONTAINERS_RYUK_DISABLED=true dotnet test tests/LearningPlatform.IntegrationTests --no-build -nologo`; the result is taken from the test run's summary line (the process exit code of `dotnet test` was not captured separately). Integration tests ran only on disposable Testcontainers (`TESTCONTAINERS_RYUK_DISABLED=true` for the test process only); the Development database, the project's Docker containers and volumes, secrets and `.next` were not touched.
- **Findings:** see backend-architecture.md §8.1.10 ("Implementation notes", "Known limitations and residual
  risks").
- **Source control:** committed on `main` as `802838dd1842e1ffb444e61d53d0d368d483d02f`
  (`feat(notification): implement G1 outbox S2 dispatcher`, parent `12830d9`; 31 files: code, migration, tests and
  documentation) and pushed to `origin/main` on 2026-12-03 with a normal, non-force push, each step with the owner's
  explicit approval; local `main` and `origin/main` are synchronized. The migration is not applied to the local
  Development database.

### G1 Email Outbox milestone, slice S1 (implemented 2026-12-01; committed as `8b56c76` and pushed; migration not applied locally)

"G1" here is the roadmap milestone G1 Email Outbox, not the S2.8 deployment decision G1; "S1" is the milestone's
first slice, not the Security Zone S1. The full technical record is
[backend-architecture.md](docs/architecture/backend-architecture.md) §8.1.8.

- **Scope:** outbox persistence and payload protection only, as approved: the `notification.outbox_messages` table
  (six statuses, the payload, timestamp, lease and attempt rules as check constraints, one `Pending` message per
  recipient and kind, a due index, and a `RESTRICT` foreign key to `identity.users`); the transactional enqueue
  (`INotificationOutbox`), which locks the recipient's row, reads the time, protects the token, cancels and purges the
  earlier `Pending` message of the same kind and inserts the new one; and the encrypted 68-byte token envelope
  (purpose-bound Data Protection, the kind as a sub-purpose, fail-closed opening). No email flow uses the outbox; no
  dispatcher, Hangfire, contract, frontend, Worker, Data Protection configuration or package change.
- **Review corrections (2026-12-01, all approved and applied):** **M1:** the enqueue reads the time only after the
  recipient's row lock, and cancelling uses `status_changed_at = GREATEST(at, created_at)`, with lock-wait and
  clock-skew regression tests. **M2:** the row lock is Identity's (`IAccountRowLock`, implemented in Identity's
  Infrastructure); Notification no longer queries `identity.users`. **Option B:** the token format check is
  Identity's (`IAccountTokenFormat`, implemented in Identity's Infrastructure); `OpaqueToken` stays internal to
  Identity's Infrastructure, and an integration test scans Notification's Infrastructure types for any use of Identity's
  Infrastructure types. The recipient foreign key in the EF configuration is shared persistence mapping, not a
  feature-module dependency.
- **Verification (2026-12-01; separate runs, not one combined run):** `dotnet build -warnaserror` 0 warnings,
  0 errors; unit 870/870; focused integration 53/53; integration regression 173/173; final read-only audit (model drift,
  boundary, token format) 19/19. Integration tests ran only on disposable Testcontainers
  (`TESTCONTAINERS_RYUK_DISABLED=true` for the test process only); Docker containers and volumes, the Development
  database and `.next` were unchanged. Final independent review: **PASS WITH FINDINGS** (no Critical, High or Medium).
  Final run before the commit (same day, separate runs): build 0 warnings, 0 errors; unit 870/870; focused
  integration including the model-drift tests 56/56; integration regression 173/173.
- **Open findings:** **L1** (S2 prerequisite): **resolved 2026-12-03; implementation and independent security
  review complete, no L1 work remains open** (commit and push status: see the Git history and the owner's
  authorization). Owner decisions D1–D4 with Option A: a decryption failure is classified without detail as
  `KeyRingUnavailable`, `KeyUnavailable` or `Invalid` (the last only for a positively identified, usable key after a
  failed retry and a working key-ring probe) and never purges the payload, which is kept until `expires_at`; G1-9 and
  the §8.1.2 purge rule are corrected; the S2/S4 requirements, including non-destructive handling of unknown outcomes,
  are recorded in backend-architecture.md §8.1.9. Tests: unit 871/871, focused 11/11, regression 267/267. Independent
  review: PASS WITH FINDINGS (no Critical, High or Medium); its Low corrections were applied the same day (encryptor no
  longer disposed; long-running-host key-refresh test; retry and unexpected-exception tests; documentation), then
  focused 14/14, unit 871/871, Notification and Data Protection regression 79/79. Final independent security review:
  no Critical, High or Medium findings; its two Low documentation findings were corrected.
  **L2** (S2 prerequisite): **resolved 2026-12-03** (G1 finding L2): `AccountTokenEmail` is a sealed class with
  reference equality and identity hashing; `TokenPayloadResult.Valid` keeps its record shape with intentional reference
  equality and an identity hash; the token never takes part in equality or hashing (backend-architecture.md §8.1.8).
  Tests: 9 new unit tests (`TokenBearingTypeTests`); build 0/0, unit 880/880, Notification and log-exposure
  integration 33/33. A separate Low follow-up observation is recorded there for `IssuedAccountToken` and
  `EmailMessage` (not authorized). **Low:** the boundary scan does not cover every possible dependency form
  (attributes, local variable types, generic constraints, events, some generic method arguments, `calli`). Informational
  items are listed in §8.1.8.
- **Source control:** the code and tests are `8b56c76` (`feat(notification): implement G1 outbox S1`, parent
  `b285455`); this documentation is the next commit (`docs(notification): record G1 outbox S1 completion`); both
  pushed to `origin/main` on 2026-12-01 without force.
- **Not done and not authorized:** applying the migration to the local Development database, S2 and later slices,
  and moving the invitation and reset flows (S5, which also needs the G1-7 approval).
- **Next recommended action (superseded 2026-12-03):** L1 and G1 finding L2 are complete (2026-12-03); the G1 S2
  design brief followed and S2 is now implemented (see "G1 Email Outbox milestone, slice S2"). Restart instructions:
  [NEXT_STEPS.md](docs/handover/NEXT_STEPS.md) §0.

### C0: Content governance (implemented and verified 2026-11-28/29; committed and pushed as `52532ae`; migration applied locally 2026-11-29)

Approved scope: the C0 implementation authorization of 2026-11-28 (decisions OB-36–OB-40, G1–G8, C1–C5, the
corrected decision model, the §6 read rules, `react-markdown@10.1.0`). Module record:
[content-governance.md](docs/modules/content-governance.md) §7; files, schema and limitations:
[content-governance-c0-implementation.md](docs/modules/content-governance-c0-implementation.md); API: `docs/api/README.md` "Content governance";
the database-enforcement convention: backend-architecture.md §6.3.

- **Delivered:** the `content` module end to end: Domain, Contracts, Application, Infrastructure, the admin API under
  `/api/v1/content/items` (13 endpoints), bn/en error texts, the admin frontend (`/admin/content/…`, a TextNote
  editor with a safe live Markdown preview, the version and review actions, entry links on the academic pages), bn/en
  messages, permission and audit labels, and the L1 deletion reference check (`academic.node.referenced`).
- **Permissions:** `content.author` (…112), `content.review` (…113), `content.withdraw` (…114), group `content`,
  delegable to AcademicAdmin only (OB-59 matrix extended); SuperAdmin implicitly, still bound by reviewer ≠ author.
- **Migration:** `20261128151522_Content_Initial` (schema `content`, 4 tables, the 3 permissions and eligibility rows;
  composite keys, partial unique indexes, row triggers, a deferred published-pointer key and deferred constraint
  triggers). Verified first on disposable PostgreSQL 18.6: up, down to F4, up again, and the idempotent script
  twice. **Applied to the development database on 2026-11-29** ("Operations" below).
- **Dependency:** `react-markdown` exactly `10.1.0` (78 new MIT/ISC packages; nothing changed or removed; `npm audit`
  unchanged at the same 10 moderate dev-tooling advisories).
- **Fixed during verification:** a missing "one Published version per item" index (EF merged two unnamed indexes); a
  draft save that did not change the version token (lost update); archiving an item the caller could not see; a
  second page `h1` from author Markdown headings.
- **Results:** backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **860 passed**; integration **1,131 passed** (disposable PostgreSQL 18.6 Testcontainers on 127.0.0.1, Ryuk disabled per run, containers removed); frontend typecheck, lint, Prettier and i18n (13 namespaces, 973 keys) clean; frontend unit **373 passed**; mocked E2E (desktop and proxy, 2 workers) **503 passed, 2 skipped, 2 failed**, then both failures rerun serially (next bullet); the content spec also on mobile (3 passed); `git diff --check` clean.
- **E2E failures, targeted serial reruns (2026-11-29):** `academic.spec.ts` "Rule A … Rule B" (a timeout in the parallel
  run): **3 of 3 passed** serially; not reproduced. `student-academic-a11y.spec.ts` "every text reaches the AA contrast
  minimum (dark, en|bn)": **5 of 20 runs failed** serially (light theme always passed). Every failure is the same element
  (the subject link "Physics" / "পদার্থবিজ্ঞান" on a class page measured after navigation, line 216) with the same ratio
  1.021, consistent with the element being measured before it took the dark theme. Classified as an **intermittent
  test flake unrelated to C0**: C0 changes no Student page, component or style, and the assertions were not changed.
  These runs were made with the C0 changes still uncommitted on top of the pre-C0 base `5c039d0`; no run has been
  made on a clean `5c039d0` checkout or on the committed C0 HEAD `52532ae`, so the behaviour there is not
  established, and neither is the root cause. Follow-up, separately approved: find the race
  (theme class versus measurement) and fix the test or the page.
- **Open:** OB-61 and OB-7 (unchanged); OB-41–OB-44; free preview lessons not implemented; no Student content endpoint
  or lesson access. Follow-ups: navigation for content-only roles; the L1 soft-delete guard is application-only.
- **Results scope:** the results above are from the working tree before the commit. The commit contains exactly that
  reviewed change set plus a one-line documentation correction (the endpoint count, 12 → 13).
- **Operations (2026-11-29), each separately approved by the owner:**
  - **Final read-only review:** PASS WITH FINDINGS; no Critical, High or Medium findings; 5 Low (below).
  - **Commit:** `52532ae21a7980db693f6a91e7348d6451790699`, `feat(content): implement C0 content governance` (79 files, 14,250 insertions, 129
    deletions), pushed to `origin/main` as a fast-forward of `5c039d0`; verified with `git ls-remote`.
  - **Pre-C0 backup:** `D:\My Dream\backups\learning-platform\learning_platform-pre-C0-20261129T113312Z.dump` (92,308 bytes, SHA-256
    `1bb8625b8b2154534539138e6a37c9c71130ab25163f3788502b399adb312dd7`), by the procedure of DOCKER_AND_LOCAL_ENVIRONMENT.md §10.1; `pg_dump` exit 0,
    `PGDMP` signature, `pg_restore --list` exit 0 (201 TOC entries, data for 32 tables, no `content` schema). Not
    restored into a test database.
  - **Read-only check before the migration:** 9 migrations applied (`public.__ef_migrations_history`, the history table
    of this project's snake_case naming), `Content_Initial` the only pending one; port 5433 held by Docker.
  - **Migration:** `npm run db:migrate`, exit 0. Read-only verification: 10 migrations, `Content_Initial` once; the
    `content` schema with `items`, `versions`, `text_note_translations` and `version_decisions`; the 3 permissions
    eligible for AcademicAdmin only (14 permissions, 8 eligibility rows, 0 role grants); the pointer key deferrable
    and initially deferred; both deferred consistency triggers; a schema signature before and after: 0 objects
    removed or changed, 181 added, all in `content`.
  - **Redis:** its start failed because Windows had reserved TCP 6286–6385 (WinNAT); after the owner restarted WinNAT
    the existing container started (not recreated), healthy, `PING` → `PONG`. A later reboot or WinNAT restart can
    reserve the port again.
  - **API:** `dotnet run --project src/LearningPlatform.API --launch-profile http` (Development): "Permission catalog
    verified: 14 permissions match the database", listening on `http://localhost:15080`, no warnings or errors;
    `/health/live` 200, `/health/ready` 200 (postgres and redis Healthy), `/api/v1/system/health` 200. (This API has
    no `/health` route.)
- **Test coverage, verified:** backend unit (`ContentRulesTests`) and integration (`ContentSchemaTests`,
  `ContentApiTests`, migration safety, role-permission eligibility) cover the workflow, reviewer ≠ author for
  AcademicAdmin and SuperAdmin, the read rules, class scope, permissions, tokens, concurrency, translations, the
  anchor rules, CSRF/Origin, no-store and the audit sequence; frontend unit (`tests/unit/content.spec.ts`) covers
  hostile Markdown, schemas and messages; mocked E2E (`tests/e2e/content.spec.ts`, 3 tests) covers the permission
  404 and entry link, draft → submit → independent approve and publish, and draft invisibility in Bangla.
- **Defect A: stale draft editor overwrites (fixed and committed 2026-11-29):**
  - **Commit:** `ce08f44150b1759de662685200edbbca39f9f8b2`, `fix(content): prevent stale draft editor overwrites`,
    pushed to `origin/main`. Scope (5 files): `frontend/src/features/content/components/item-page.tsx` (the version
    card's editing session keeps the version token it started from), `frontend/src/features/content/queries.ts`
    (`useSaveDraft` writes the saved answer into the item cache), `frontend/messages/{bn,en}/content.json`
    (`editor.conflict`), and the new mocked browser spec `frontend/tests/e2e/content-workflow.spec.ts`. Frontend
    only; no backend, contract or migration change.
  - **Previously reported verification (2026-11-29, before the commit; not rerun during later documentation
    work):** `content-workflow.spec.ts` **72 passed, 0 failed, 0 skipped** across desktop and mobile, repeated three
    times (mocked browser E2E against the test-only stub API, not the real API); frontend unit **373 passed**;
    typecheck, ESLint, Prettier and i18n passed. The regression test checks that a background refetch cannot replace
    the editing session's original version token, so a stale save is still rejected with `409`.
  - **Read-only review:** PASS WITH FINDINGS; three Low findings were deferred (L1 test context cleanup, L2 conflict
    wording, L3 unsaved text when a version leaves Draft) and are fixed in `a20f2b3` ("Frontend hardening" below).
- **Real-API E2E, isolated (2026-11-29 18:18:44–18:20:28 UTC, i.e. 2026-11-30 00:18–00:20 local time (UTC+6); owner-approved single run):**
  - **Spec:** `frontend/tests/e2e/integration/real-api-content.spec.ts`, **committed in `5bdda6a`**
    (`test(content): add isolated real-api content coverage`); it was untracked when it ran, and the committed file
    is the one that ran (SHA-256 `1464afb745345daf7c232b246d4a674d5859cd621fec9669f228ad900301d049`). It refuses to run unless `LP_IT_DISPOSABLE=1`,
    `NEXT_PUBLIC_API_BASE_URL` is set explicitly and uses neither Development API port (15080, 15443) on any
    hostname, Next.js resolves the same origin (and `API_INTERNAL_URL` is unset or the same), and the frontend's
    enforced CSP `connect-src` contains that origin and no Development API origin.
  - **Result:** **8 passed, 0 failed, 0 skipped**; 1 worker, 0 retries; only this spec was run (no other real-API
    spec, no mocked E2E). The disposable API handled 243 requests during the run.
  - **Scenarios (one test each):** (1) sign-in; no content permission → page 404 and API `403 auth.forbidden`;
    granted → the page opens; a class outside the AcademicAdmin's scope → `404 content.anchor.not_found` and the
    not-found page; (2) a write without the anti-forgery token → `403 auth.csrf_invalid`, a foreign Origin →
    `403 auth.origin_invalid`, the frontend's CORS preflight allowed, nothing created; (3) draft, edit and submit;
    self-review refused for the AcademicAdmin and for the SuperAdmin (`422 content.review.self_review_forbidden`),
    the other role approves; (4) approve v1, request revision on v2 with a comment, v3 approved supersedes v1;
    (5) withdraw v3 with a category and reason, a different reviewer restores v1, decision history recorded;
    (6) item archive refused with an open draft, then retract, archive the version, archive the item; (7) two tabs of
    one session: the newer save wins, the stale save gets the real `409` and overwrites nothing; (8) the audit log
    has the submission, publication and restoration of v1, and the Audit log page shows the label.
  - **Disposable stack:** PostgreSQL `lp-c0-e2e-postgres` (`postgres:18.6-alpine`, `127.0.0.1:55470`, database
    `lp_c0_e2e`, tmpfs, no volume) and Redis `lp-c0-e2e-redis` (`redis:8.10.3-alpine`, `127.0.0.1:56420`,
    password, tmpfs, no persistence); all 10 migrations applied there only (EF target checked first: `lp_c0_e2e` at
    `127.0.0.1:55470`); a separate API on `http://localhost:15580` (Development, the existing HEAD build, no launch
    profile, all five User Secrets keys overridden by environment variables and User Secrets made unreachable);
    the frontend under test on `http://localhost:15400`, built with `NEXT_PUBLIC_API_BASE_URL=http://localhost:15580`
    (compiled CSP `connect-src 'self' http://localhost:15580`; no production build file refers to 15080).
  - **Test accounts:** two fake `@example.test` accounts in the disposable database only: a SuperAdmin from the
    bootstrap command with real TOTP enrollment, and an AcademicAdmin invited and accepted through the real API. No
    Student or Marketing account. A throwaway JWT key and Data Protection certificate. The last provisioning
    sign-in was more than 5 minutes before the run.
  - **Isolation evidence:** the disposable API's TCP connections went only to 55470 and 56420, and it saw exactly
    the two fake users (the Development database has one user). The Development API (15080) logged no request
    during the run, and a connection monitor sampling every 1–3 s saw none. The Development database snapshot
    (all 36 tables: row counts and content hashes, migration history, permissions, audit log) was **byte-identical
    before and after**: 10 migrations, 14 permissions, 12 audit rows, 0 content rows.
  - **Cleanup:** the spec restored the AcademicAdmin's permissions and classes itself (0 and 0, as before; no manual
    restore). The disposable API and both containers were removed; the accounts file, key, certificate, passwords
    and logs were overwritten and deleted. Docker containers, volumes and networks match the baseline.
    `frontend/.next` was backed up and restored: the production build is byte-identical (1,559 files), but 586
    stale files (`.next/dev`, the 2026-11-11/12 `next dev` output, and 9 build-cache files) were lost from the backup
    after it was verified, cause not established; they are regenerated by the next `next dev` or build.
  - **Not covered by this run:** the procedural limit of the guard (it proves the API origin, not the API's
    database; the run's own checks did that); the complete `test:e2e:api` suite with this spec; the open items below.
- **Targeted authorization and edition coverage (2026-11-30; committed in `1605679`, `test(content): cover role denial and retired edition`):** two tests added to
  `backend/tests/LearningPlatform.IntegrationTests/Content/ContentApiTests.cs` (test code only; no production code,
  contract or migration change).
  - **`StudentAndMarketing_AreForbiddenOnEveryContentEndpoint_AndNothingChanges`** (Student and Marketing): real
    sessions call all 13 content endpoints through the real HTTP pipeline, with valid requests and real ids of
    records in the state each endpoint acts on; every call answers `403 auth.forbidden`. The test asserts that its
    13 calls are exactly the content endpoints the running API maps. `/api/v1/me` shows the resolved permissions:
    none for Student, only `marketing.manage` for Marketing. The content snapshot (items, versions, decision counts,
    translation text) and the total audit count are unchanged.
  - **`PublishAndRestore_UnderARetiredEdition_Are422EditionNotActive_AndChangeNothing`:** an isolated test edition
    with its own published subject (the seeded edition is not changed). After the edition is retired, the
    published-content reader hides the item; Approve & Publish of a submitted version and Restore of a Superseded
    version both answer `422 content.anchor.edition_not_active`; the content snapshot and audit count, taken just
    before each refused request, are unchanged, and the version states and published pointer stay as they were.
  - **Verification:** `dotnet build -warnaserror` 0 warnings, 0 errors; the filtered `ContentApiTests` class **29
    passed, 0 failed, 0 skipped**, on disposable Testcontainers PostgreSQL only (Ryuk disabled for that process
    only; no test container left afterwards). The Development database was not used by the tests. The Development API was
    stopped for the build (it locked the build output) and restarted with the `http` profile; `/health/live` and
    `/health/ready` are Healthy on port 15080. This targeted backend result is separate from the isolated real-API
    E2E run (8 of 8) above; the complete backend suite and the E2E suites were not rerun.
- **L1 delete versus content create (2026-11-30; committed in `156e7fd`, `test(content): verify concurrent academic deletion safety`):** after a read-only review of both transaction paths
  (both take the same `FOR NO KEY UPDATE` class-row lock first and re-read on committed state. Isolation: READ COMMITTED, PostgreSQL's default,
  which the transaction code uses because it sets no isolation level (inferred from the code and the repository's
  configuration; the live server's setting was not queried); no defect found), a deterministic concurrency test was added to `ContentApiTests.cs` (test code only):
  `Concurrent_L1DeleteAndContentCreate_TheLockOrderDecides_AndNoContentIsLeftOnADeletedAnchor`, 8 cases (Subject,
  Chapter, Topic, Subtopic × create first / delete first).
  - **Synchronization:** a separate connection holds the class lock; the first request is started and seen waiting on
    the class row (`WaitForLockWaiterAsync`), then the second (two waiters); neither has completed; the holder commits,
    so PostgreSQL's lock queue decides the order. No sleep decides anything; the holder is released in `finally`.
  - **Create first:** `201`; the delete answers `422 academic.node.referenced`; the node is not deleted; exactly one
    item references it, with one `content.item_created` event and no `academic.node_deleted` event.
  - **Delete first:** `204`; the create answers `404 content.anchor.not_found`; the node is soft-deleted; no item
    references it; one `academic.node_deleted` event for it and no new `content.item_created` event.
  - **Both:** exactly one operation took effect, once (item and audit counts); and over every item,
    `content.anchor_class_id` finds a live anchor chain (no content on a soft-deleted anchor or ancestor).
  - **Verification:** `dotnet build -warnaserror` 0 warnings, 0 errors; the filtered `ContentApiTests` class **37
    passed, 0 failed, 0 skipped** (all 8 race cases passed; after the cleanup follow-up, which awaits both requests
    within a bound, fails the test if one is still running and disposes every response, the 8 race cases passed
    in 3 consecutive separate runs, 8 of 8 each, and the whole class again 37 of 37), on disposable Testcontainers PostgreSQL only (Ryuk
    disabled for that process only; no test container left afterwards). The Development database was not used by the
    tests. The Development API was stopped for the build and restarted with the `http` profile; `/health/live` and
    `/health/ready` are Healthy on port 15080. The complete backend suite and the E2E suites were not rerun.
  - **Still open:** the database does not guard the delete side (the application-only L1 soft-delete guard): direct
    SQL, or a future path that skips the class lock or the reference check, could still leave content on a deleted
    anchor. A database-level guard (delete-side triggers plus a locking read in `content.anchor_class_id`) is an open
    owner decision with trade-offs (module coupling, ancestor coverage, a migration on four L1 tables); not started.
- **Shared real-API disposable-target guard (2026-11-30; committed in `ecd2419`, `test(e2e): guard authenticated real API specs`; test code only):**
  every authenticated real-API spec (`frontend/tests/e2e/integration`, run with `LP_IT_ACCOUNTS`) must pass the shared
  guard in `support/real-api.ts` before its first sign-in or write: `accounts()` refuses to run unless
  `LP_IT_DISPOSABLE=1`, `NEXT_PUBLIC_API_BASE_URL` is set explicitly as an absolute http(s) URL that is not a
  Development API port (15080 or 15443) on any hostname, and Next.js resolves the same public origin (`API_INTERNAL_URL`
  unset or the same origin). Anonymous-only tests (no `LP_IT_ACCOUNTS`) remain usable without any of this. The C0 spec
  `real-api-content.spec.ts` keeps its additional CSP `connect-src` check, now through the shared
  `assertDisposableTarget`. Verification: the guard unit tests `frontend/tests/unit/real-api-guard.spec.ts` 32 passed,
  0 failed, 0 skipped; `npx tsc --noEmit`, ESLint, Prettier and `git diff --check` passed. **Later (2026-11-30):** the
  complete `test:e2e:api` suite passed 50 of 50 with this guard and the sign-in fix `0364e6f` (see "Full real-API
  E2E suite" below). **Review finding L2 resolved (2026-11-30):** the runtime check of repeated per-test environment
  resolution passed during that 50/50 run: the guard resolved the environment for every authenticated spec without a
  false refusal. This verifies the suite and configuration that were exercised, not every possible environment
  configuration. **Limitation (procedural, unchanged):** the guard verifies the API origin only, not the actual
  database behind that API; running against disposable infrastructure only stays a documented procedure. It also cannot
  detect a Development API running on a non-standard port: only 15080 and 15443 are blocked. The non-C0 real-API specs
  do not perform the CSP `connect-src` check themselves; only the C0 spec keeps that additional check. OB-3 and OB-17
  were not touched.
- **Full real-API E2E suite (2026-11-30; with `0364e6f`, `test(e2e): keep real API sign-ins within rate limits`):**
  `npm run test:e2e:api`, exactly one run, 1 worker, 0 retries: **50 passed, 0 failed, 0 skipped**
  (`api-connection` 5/5, `real-api-academic` 15/15, `real-api-content` 8/8, `real-api-headers` 3/3, `real-api-roles`
  6/6, `real-api-student-academic` 8/8, `real-api-superadmin` 5/5). The sessions test in `real-api-roles.spec.ts`
  uses the fake Marketing account, which spreads the sign-ins without raising any API rate limit: per run SuperAdmin 4,
  AcademicAdmin 4, Student 2 and Marketing 4 sign-ins, within the unchanged limit of 5 per account per 300 seconds
  (`frontend/README.md`). **Isolation:** a disposable PostgreSQL/Redis stack with fake accounts only; the Development
  API ports 15080/15443 had no listener or connection during the run; the Development containers stayed stopped and
  the Development database was not accessed or modified. The shared guard still verifies only the API origin; the
  disposable database behind that API comes from the run procedure, not from the guard. **Cleanup:** the disposable
  resources and temporary secrets were removed, and `frontend/.next` was restored byte-identically to its pre-run
  manifest. This is the real-API browser suite only: no backend unit or integration suite and no mocked E2E suite
  was run with it, and their counts are not combined.
  **Superseded first attempt (historical, 2026-11-30):** the first full `npm run test:e2e:api` attempt on a
  disposable stack ended 48 passed, 1 failed, 1 did not run: the fake AcademicAdmin's sign-in got a `429` from the
  API's per-account sign-in limit in `real-api-student-academic.spec.ts`, and the next test in that serial spec did
  not run. The sessions test in `real-api-roles.spec.ts` was then moved to the Marketing account to distribute the
  sign-ins (`0364e6f`); the existing API rate limits were not raised or weakened. The subsequent full run above passed
  50 of 50; the first attempt is not a current result and not an open failure.
- **Test coverage and what is still not verified:** (a) the targeted backend gaps found in the C0 audit are now
  covered: explicit Student and Marketing 403 calls and the "edition not active" refusal by the tests above,
  committed in `1605679`, and the L1-delete-versus-create race by the concurrency test above, committed in `156e7fd`; (b) the
  real-API browser run (8 of 8, one isolated spec) is a separate result; (c) the complete
  `test:e2e:api` suite including the C0 spec passed 50 of 50 on 2026-11-30 ("Full real-API E2E suite" above); (d) the complete backend suite and the complete E2E suites were not rerun
  for this coverage. The database-level delete-side guard stays an open owner decision (see "L1 delete versus
  content create" above). (Request revision, retract, withdraw, restore, supersede, archive and the stale-save conflict are now covered in the browser against the real API by the isolated run above, from the spec now committed in `5bdda6a`. They are also covered by the mocked browser spec `frontend/tests/e2e/content-workflow.spec.ts`, committed in `ce08f44`, with the previously reported results under "Defect A" above. The two are separate test categories, and so are the backend Testcontainers tests; their counts are not combined.)
- **Frontend hardening (2026-11-30; committed and pushed in `a20f2b36fcc47c3c66f9fe6ec8b6657a765e0b08`, `fix(content): harden frontend content workflows`; frontend only, no backend, database or migration change):**
  - **Defect B** (the extra `itemId`/`versionId` fields the browser sent in request bodies): every content mutation
    body now carries only its request contract's fields (`ContentContracts.cs`), built field by field in
    `frontend/src/features/content/api.ts`, including each translation (`languageCode`, `title`, `body`); the item and
    version ids stay in the URL path only. The API already took resource identity from the route; it still ignores
    unknown JSON fields (rejecting them on the backend was **not** implemented).
  - **Restore on an archived item:** the Restore action, and an already-open Restore form, are offered only while the
    client-known conditions of the API's restore check hold (item not archived, nothing published, version Superseded,
    reviewer not its author). The anchor's publishability is checked by the API only; the API stays the authority and
    its refusals are shown.
  - **Defect A L1:** the mocked spec closes every browser context after each test, also after a failure, and attaches
    a failed test's browser errors to its report.
  - **Defect A L2:** the conflict message (Bangla and English) no longer says that someone else changed the version:
    it was changed elsewhere (possibly in another tab of the same user), and it keeps the next step (cancel, then open
    the editor again).
  - **Defect A L3:** when a version leaves Draft (submitted or archived elsewhere) while its editor is open, the editor
    closes with a dismissible notice (Bangla and English) that the text was not saved; the unsaved text is not shown as
    saved content.
  - **Tests (including the review's test hardening F1–F3):** unit `frontend/tests/unit/content.spec.ts`: each of the
    eight content mutations sends exactly its contract's fields with their values unchanged (translations in order,
    the version token, comment, category, reason) and no route id; the L2 and L3 messages in both languages. Mocked
    E2E `frontend/tests/e2e/content-workflow.spec.ts`: the exact request bodies on the wire; Restore offered before and
    hidden after the item is archived, in English and Bangla; the left-draft notice after the draft is submitted
    elsewhere and after it is archived elsewhere, with the unsaved text shown nowhere. Each new test was confirmed to
    fail against the code without its fix.
  - **Verification, targeted:** `tests/unit/content.spec.ts` **33 passed, 0 failed, 0 skipped**; the mocked browser
    spec `content-workflow.spec.ts` against the test-only stub API **24 passed, 0 failed, 0 skipped** (desktop and
    mobile; run in an isolated copy of the frontend, so `frontend/.next` was not overwritten); `tsc --noEmit`, ESLint,
    Prettier and the i18n check passed. **Full frontend unit suite:** **408 passed, 0 failed, 0 skipped**, run before
    the F1–F3 test hardening (which changed test files only and was verified by the targeted runs above). **Not
    rerun:** the C0 real-API spec and the complete real-API suite (a frontend-only change), the backend suites and the
    complete mocked E2E suite.
- **Repository transaction guard (2026-11-30; committed and pushed to GitHub `main` in `de48b9c403e6e1c7400426fd5a09471e115d3a22`, `fix(content): enforce transaction guard before writes`; backend repository and its integration tests only, no migration, schema, API or frontend change):**
  - **Defect:** in `ContentItemRepository`, the helper `Update(Task<int> statement, …)` received an `ExecuteSqlAsync`
    task that had already started and only then called `RequireTransaction()`. Called outside a transaction, the
    `UPDATE` could therefore commit on its own before the guard threw. Every caller ran inside `ITransactionRunner`, so
    nothing was exposed; it was a fail-open defence-in-depth gap.
  - **Fix:** `Update` now takes a statement factory (`Func<Task<int>>`) and calls `RequireTransaction()` before invoking
    it, so outside a transaction no SQL is sent. The 11 call sites only gained `() =>`; every SQL statement, parameter,
    `WHERE` condition, exactly-one-row check and the lock order are unchanged. Protected: `SubmitAsync`,
    `RetractAsync`, `RequestRevisionAsync`, `ArchiveVersionAsync` and `ArchiveItemAsync` (the writes whose only check was
    inside `Update`; the other writes already checked first).
  - **Regression evidence (`ContentApiTests`, disposable Testcontainers):** five no-transaction cases (one per
    operation; state prepared through the real API; the repository resolved through DI) expect the guard's
    `InvalidOperationException` and an unchanged target row and content snapshot after a settling window. Before the
    fix all five **failed** (the exception was thrown but the row had changed: the defect reproduced); after it all
    five pass. Five positive controls (the same writes inside `ITransactionRunner`) pass before and after. After the
    fix: the filtered `ContentApiTests` class **47 passed, 0 failed, 0 skipped** (37 existing and 10 new), including the
    8 L1 race cases **8 of 8**; the layer-dependency architecture tests **7 of 7**; `dotnet build -warnaserror` **0
    warnings, 0 errors**. The complete backend suite was not rerun.
  - **Independent review:** PASS WITH FINDINGS, no Critical, High or Medium findings. The Low observation that the
    "unchanged" check is time-bounded (a 2-second settling window; a lock-holder or command-interceptor check would be
    deterministic) is informational and does not block the fix.
- **Follow-ups (review Low findings and limitations):** item reads loaded every version's text. **Read path implemented
  (2026-12-14, `feature/c0-version-text-on-demand`, Option 2 hybrid approved by the owner; uncommitted):** the item detail
  and every write response keep the metadata of every visible version, add an always-present `languages` list, and carry
  `translations` only for the visible open (Draft/Submitted) and the Published version (`null` for the others); the new
  `GET /api/v1/content/items/{itemId}/versions/{versionId}` (same permission, class scope, item ownership and visibility
  rules, `404` otherwise, `no-store`) serves one version's full text, which the item page loads on demand ("Show text").
  The number of queries is fixed whatever the number of versions
  (`ContentApiTests.ItemAndVersionReads_UseAFixedNumberOfQueries_WhateverTheNumberOfVersions`). **Write path completed
  (2026-12-14, `feature/c0-lock-without-version-texts`, implemented and committed):** content writes lock the item without
  loading any version's title or body (the lock carries each version's languages only); only a new version's source
  translations are read, in the same transaction and under the same item lock (`IContentItemRepository.GetTranslationsAsync`;
  `ContentApiTests.ItemLock_CarriesLanguagesOnly_AndANewVersionStillCopiesItsSourcesTexts`). Also open: navigation for content-only roles; the
  L1 soft-delete guard is application-only; the contrast flake above (unrelated to C0). (Resolved 2026-12-14 on
  `feature/c0-reject-unknown-json-fields`, implemented and committed: the API rejects unknown JSON fields in the 9 content request
  bodies, nested translations included, as an unreadable body, `400 validation.failed`, before any handler runs;
  `ContentRequestContractsTests` and `ContentApiTests.Writes_WithAnUnknownJsonField_Are400ValidationFailed_AndChangeNothing`.
  Fixed in `de48b9c` (pushed) and no
  longer open: the repository's transaction check that ran after its statement started; see "Repository transaction
  guard" above. Fixed in `a20f2b3` and no longer open: Defect B, the
  Restore offer on an archived item and the three Defect A Low findings L1–L3; see "Frontend hardening" above. The guard's review finding L2, the runtime check of its per-test environment resolution, was
  resolved by the 50/50 full run; see the guard bullet above.)
- **Next, each with its own approval:** the follow-ups above; L2 only after OB-61 (and OB-7 for Student lesson access).

### Student academic browsing and free preview lessons: owner scope decisions (2026-11-25)

Recorded from the owner's instruction of 2026-11-25. **Nothing is implemented**; implementation needs its own approval.

- **A. Browsing the published academic tree:** an eligible Student may browse the published academic tree of their approved classes **without a subscription**. It covers the structure, names and metadata only, never lesson content, videos, notes, PDFs, questions or other protected learning material. The existing rules stay mandatory: account status, a verified email, approved class access (S4), publication visibility (an item and every ancestor Published) and fail-closed behaviour.
- **B. Free preview lessons (business requirement):** a Student without a subscription can watch selected early lessons to evaluate a course before buying.
  1. No subscription is needed for lessons explicitly configured as free previews.
  2. Authorized academic administrators control preview availability from the backend.
  3. They designate individual lessons as preview-enabled, or disable preview access.
  4. Only a limited set of early lessons, never the whole course.
  5. Only published lessons whose required ancestors are also published.
  6. Enforced by backend authorization and API logic, never only by hiding or locking the interface.
  7. A designation never grants access to other lessons or the complete course.
  8. Every non-preview lesson keeps the normal subscription entitlement check.
  9. Previews never bypass approved class access, an active account, a verified email or any other security requirement.
  10. The Student interface clearly separates free preview lessons from subscription-locked ones, with a clear subscription call to action.

  This is a deliberate exception to the subscription entitlement for explicitly configured preview content only, **not** an exception to class access or account security. Lessons belong to the content modules (L2/L3 within C, with C0's workflow); the entitlement check comes with P3. **Not decided:** whether a preview covers a whole lesson or only explicitly designated assets (the safe default: only designated assets); how many lessons may be previews; the permission that controls the designation; where the call to action leads before Subscription (D) exists.
- **C. Staff access:** the Student browsing pages and APIs are for the **Student role only**. SuperAdmin, AcademicAdmin and Marketing keep their administrative interfaces; the Student role policy is not broadened.
- **D. A Student without approved class access** sees a safe, helpful empty state (no approved class access yet; contact an Academic Admin) and no academic data of unapproved classes.
- **OB-6 and OB-7:** OB-6 is decided only for free preview lessons and for browsing the published structure (both need approved class access); it stays open for any other designated free or public content. OB-7 stays open: the answer when a locked lesson's content is requested is not decided; requirement B10 only requires listings to show locked lessons as locked. Recorded in `docs/architecture/student-access-and-registration.md` §3 and §8.
- **Unchanged:** OB-56 (Option B) and the OB-15 reconciliation; the restriction on OB-3 and OB-17; C0 needs OB-36–OB-40; L2 needs a recorded and approved file-storage provider decision.
- **C.1a (backend browsing API), implemented 2026-11-25; committed on `feature/s4-student-class-access` (`052a6cc`, `97f13af`, `8a4c803`; PR #2):** six read-only routes under `/api/v1/me/academic/` (`StudentAcademicController`, `[Authorize(Policy = StudentOnly)]`): `classes`, `classes/{classId}/subjects`, `subjects/{subjectId}`, `subjects/{subjectId}/chapters`, `chapters/{chapterId}` and `chapters/{chapterId}/topics` (topics with their subtopics). `IAcademicTreeReader` (Application) with its EF Core implementation `AcademicTreeReader`: no tracking, projected; the approved classes, the Published chain, an Active edition and a translation in the Student fallback chain are all decided inside each query, so counts are exact and nothing outside the scope is read. The handlers in `Application/Academic/StudentBrowsing/`, whose `StudentClassScope` takes the class scope from Security on every request and gives nothing for any other role or an all-classes scope; contracts in `Contracts/Academic/StudentAcademicContracts.cs`. **Audit follow-up (2026-11-25):** the unbounded whole-subject tree (finding M1) was replaced by level-by-level loading (pages of at most 100; at most 100 subtopics per topic, capped in SQL); exact `totalCount` (L1); the scope applied in SQL (L2); no version column read (L3); the class grade in the subject and chapter details (L4). The current Active edition only (no edition selection). No migration, no new role or permission, no cache, no frontend, no lessons, previews or entitlements. Tests: 17 unit tests (`StudentBrowsingTests`) and 18 integration tests (`StudentAcademicBrowsingTests`, 24 cases with the theories, disposable Testcontainers). API reference: `docs/api/README.md`. Not done: C.1b (cache). C.1c (frontend) and C.1d (verification): see the next entries.
- **C.1c (Student browsing frontend), implemented 2026-11-25; committed on `feature/s4-student-class-access` (`052a6cc`, `97f13af`, `8a4c803`; PR #2):** Student › My classes: `/student/classes` (approved classes; without any, the approved message to contact an Academic Admin), `/student/classes/[classId]` (published subjects, paged, with groups) and `/student/subjects/[subjectId]` (chapters, paged; each chapter opens its topics and their subtopics in place, loaded only for that chapter). `frontend/src/features/student-academic/` (API layer on the generated types, Zod runtime checks, TanStack Query hooks, links and error helpers, page components), a new `studentAcademic` message namespace (bn and en), the **My classes** entry in the Student navigation (also active on subject pages), breadcrumbs from the class grade and subject, the fallback note when `isFallback`, `lang` on content names, loading, empty, not-available (404), forbidden (403), error-with-retry states; a 401 that survives the refresh returns to sign-in (existing query-client behaviour), and staff are sent to their own panel by the existing server-side guard. Small shared changes: `PageHeader.title` accepts a node; the academic `Paging`, `pageOf` and `parseOrThrow` are exported for reuse; nav items may declare extra `matches` prefixes. `schema.ts` regenerated with `npm run api:types` from the OpenAPI document of the in-memory test host (no API process started); 603 lines added, nothing removed. Stub API: the six `/api/v1/me/academic/…` routes mirroring C.1a, and the test-only `POST /__stub/worlds/{world}/academic-tree` seed. Tests: `tests/unit/student-academic.spec.ts` (11) and `tests/e2e/student-academic.spec.ts` (43 passed, 1 designed skip; desktop and mobile). The chapter-detail route (`GET /me/academic/chapters/{id}`) is not used by the three pages yet. Free preview lessons stay a future requirement of the Content workstream (C0, L2/L3) and are not implemented.
- **C.1d (verification of C.1a and C.1c), completed 2026-11-27; committed on `feature/s4-student-class-access` (`052a6cc`, `97f13af`, `8a4c803`; PR #2); disposable infrastructure only:**
  - **Contract:** the six routes in the OpenAPI document of the in-memory test host match the source, and `schema.ts` is byte-identical to the types generated from it.
  - **Student integration tests:** `StudentAcademicBrowsingTests`, 18 tests (24 cases with the theories): **24 passed, 0 failed, 0 skipped**. They cover 401 and 403, approved-only classes, declared, revoked and other Students' classes, an unconfirmed email and non-Active accounts, revocation between requests, published-only and Active-edition visibility, the fallback chain, paging, exact counts, the 100-subtopic limit and the chapter-detail route.
  - **Complete backend integration suite:** **1,029 passed, 0 failed, 0 skipped** (8 min 4 s). Backend unit tests: 771 passed. `dotnet build -warnaserror`: 0 warnings, 0 errors.
  - **Testcontainers loopback-only (approved test-only change):** `ContainersApiFactory` publishes every PostgreSQL and Redis port on `127.0.0.1` through `WithCreateParameterModifier`, because Testcontainers 4.16.0's port API has no host-IP parameter. Its cleanup helper Ryuk cannot be bound to loopback in this version, so the run used `TESTCONTAINERS_RYUK_DISABLED=true` (an environment variable, not a repository change); each factory's `DisposeAsync` removes its containers. Inspected during the complete run: 131 containers, 131 port bindings, all `HostIp 127.0.0.1`, none on another interface; afterwards no test container and no volume other than the three project volumes remained.
  - **Real API (`test:e2e:api`): 42 passed, 0 failed, 0 skipped** (34 existing and 8 new), against throwaway PostgreSQL and Redis (tmpfs, loopback ports, no volumes), a throwaway-secret API on localhost:15081 and fake accounts. New spec `frontend/tests/e2e/integration/real-api-student-academic.spec.ts` covers:
    - the fixture, created through the real admin API;
    - 401 on every route without a session;
    - approved-only and published-only answers, the exact count against the admin API, the chapter detail, `no-store`, the fallback in English and none in Bangla, and paging;
    - 404 for an unapproved class and its items, Draft items and unknown ids;
    - the pages in English and Bangla, with topics loaded per chapter;
    - 403 for AcademicAdmin and Marketing, who are redirected to their own panel;
    - revocation on the next request, and sign-out (401, then the sign-in page).

    It waits one 60 s sign-in window before signing in, so the suite stays within the real per-IP sign-in limit. The containers, the API process and the throwaway secrets were removed afterwards.
  - **Accessibility:** new `frontend/tests/e2e/student-academic-a11y.spec.ts` (stub API; the project's own helpers, no new dependency). It covers:
    - focus-indicator and text contrast, light and dark, in both languages;
    - WCAG 2.5.8 target size, including its spacing exception;
    - landmarks, labels and heading order;
    - the chapter disclosure;
    - the loading and error states;
    - the layout at 360, 768 and 1280 px.

    It found focus rings below 3:1 on the shared academic `Paging` buttons (2.25:1 light, 2.61:1 dark) and the shared `ErrorState` retry button (2.59:1). The fix, approved by the owner, adds the project's `focus-visible:ring-ring` to these three buttons; this also improves the admin academic pages and every error state. Before the fix: 27 passed, 3 failed, 2 skipped. After: **30 passed, 0 failed, 2 skipped** (the designed mobile skips).
  - **Frontend:** `test:unit` 343 passed. `academic.spec.ts` and `student-academic.spec.ts` after the fix: 77 passed, 1 designed skip. Typecheck, ESLint, Prettier and `i18n:check` (12 namespaces, 817 keys, bn = en) passed.
  - **Full stub E2E suite** (before the fix): **920 passed, 4 failed, 6 skipped**. The 4 failures were desktop `academic.spec.ts` timeouts under parallel load; that spec passed 34 of 34 on its own. This is the known timing fragility (D-5), unrelated to C.1, and the 28-minute suite was not rerun.
  - **Untouched:** the project database (Docker, 5433), the project Docker services and the persistent volumes; the Docker state after each run was identical to the baseline taken before it.
  - **Not done at the time:** C.1b (cache), since implemented (next entry); Free Preview stays a future requirement of C0 and L2/L3.
- **C.1b (Student browsing Redis cache), implemented and verified 2026-11-28, committed and pushed as `5c039d0`; off by default (`StudentAcademicCache:Enabled = false`):**
  - **Owner decisions (2026-11-28):**
    - a PostgreSQL generation token, a global random GUID in `platform.settings` (`academic.student_cache_generation`), behind the Platform-owned `ICacheGenerationStore`, with no migration;
    - read on every applicable request, never kept in memory;
    - rotated inside each of the six academic write transactions and at API startup;
    - TTL 5 minutes for memory cleanup only; page size 20 only; enablement explicit per environment after measurement.
  - **Design:** `docs/modules/academic-structure.md` §10 ("Cache (C.1b)") and `docs/architecture/backend-architecture.md` §6.2 (the caching convention).
  - **Code:**
    - Application: `StudentAcademicCachePolicy` (the pure rules) and `ICacheGenerationStore`.
    - Infrastructure: `CachedAcademicTreeReader` (the decorator), `StudentAcademicCache` (Redis, 250 ms timeout, 512 KB limit), `StudentAcademicCacheOptions` (validated), `CacheGenerationStore` and `CacheGenerationStartupRotation`.
    - The generation token is rotated inside the same transaction, before commit, in `SubjectCommands`, `HierarchyCommands`, `CreateSubjectHandler`, `ReorderSubjectsHandler`, `CreateNodeHandler` and `ReorderNodesHandler`.
    - No API contract, frontend, migration or package change.
  - **Tests:** unit 786 passed (15 new: `StudentAcademicCachePolicyTests`). New integration tests, 17 passed:
    - **`StudentAcademicCacheTests`** (13 tests, 15 cases):
      - same answers as the database, under the current token only, with no Student in any key;
      - cross-Student and cross-class isolation, language and fallback isolation, revocation after warm-up;
      - publish, unpublish and delete, and translation edit and reorder, visible on the next read;
      - every committed write rotates the token, and a rejected or unchanged one does not;
      - Redis paused during a successful write, then recovery with the old entry still present but unreachable;
      - malformed or unreadable entries, a missing token, non-cacheable pages;
      - concurrent reads and writes, concurrent token initialization and rotation.
    - **`StudentAcademicCacheDisabledTests`:** no Redis keys, and the token still rotates.
    - **`StudentAcademicCacheRedisUnavailableTests`:** answers from the database and writes commit.

    The academic integration group (Student browsing 24, admin and the new cache tests) passed 101 of 101 on loopback-only Testcontainers.
  - **Measurement** (`tests/perf/`; disposable stack, Release build, 80,000-subtopic dataset; medians of 3 runs):
    - **Warm cache against cache off:**
      - topics p50 at concurrency 1: 9.2 ms against 42.9 ms;
      - topics p95 at concurrency 8: 37.1 ms against 139.3 ms;
      - throughput at concurrency 8: 335 against 118 requests per second;
      - 0 academic table scans against about 1.5 million per run.

      All differences are well above the run-to-run spread.
    - **Cold pass:** 61–80% Redis hit rate within a run.
    - **Write overhead:** about 5–7 ms per translation save is possible but not established (one run per build).
    - **Full table:** `academic-structure.md` §10.
  - **Default:** the cache stays off. Enabling it is an owner decision per environment, after that environment's own measurement.
  - **Runbook:** manual SQL changes to academic data need a token rotation (`backend/README.md`).
  - **Cleanup:** the disposable stack (containers, API process, throwaway secrets and accounts) was removed afterwards, and Docker was identical to its baseline. The project database and volumes were not touched.

### OB-56: reconciled roadmap approved (2026-11-25)

- **Decision:** **OB-56 approved on 2026-11-25 (Option B):** the reconciled plan in `docs/modules/module-roadmap.md` §7 is the approved order. The owner delegated the sequencing decision on the basis of the OB-56 decision brief and authorized its recommended option (Option B). The earlier order, F4 → S1 → S2 → L1 → S4 → S3 → remaining Learning → Subscription (approved 2026-11-04), is kept as history.
- **Approved order (roadmap §7):** B (S4) is complete. **R** (Student registration, SZ-09) and **C** (governed content, in slices) are the next workstreams, in parallel, each subject to its dependencies and approval gates; G1 (email outbox and provider) comes before R. G3 (backups, disaster recovery, monitoring) and G4 (terms, privacy, legal review) may proceed independently where ready, each after its own readiness assessment and approval. **D** (P1–P5 Subscription) follows B, R, C and G1; **E** (S3 Marketing) follows B, and comes before D's go-live if OB-11 locks attribution at registration; **F** (Zone 7 Commission) follows D and E, both approved; **H** (launch readiness) follows B–G. Critical path: B → R → D → F → H.
- **OB-15 (registration's placement):** resolved by this approval. Registration is milestone R, after S4, in parallel with C and before D and E. The earlier recommendation (a), "after S4 and S3, before P1", is superseded; it stays recorded in `docs/architecture/student-access-and-registration.md` §8.
- **Not decided by this approval (still open):** OB-3 and OB-17 (not worked on unless the owner lifts that restriction), OB-6, OB-7, OB-9, OB-10, OB-11, OB-12, OB-13, OB-32–OB-35, OB-36–OB-44, OB-57, the email provider (D6), LG-1, a file-storage provider decision (not yet in the decision register), and every other open decision.
- **Gates that still apply:** R is not started (blocked by G1 and D6, OB-3, OB-9, OB-10, OB-17 and OB-57; LG-1 before production); C0 does not start before OB-36–OB-40 are decided; L2 does not start before a file-storage provider decision is recorded and approved; S3, Subscription, Commission and launch work do not start before their dependencies and approvals. G3 and G4 are not approved implementation work by this decision.
- **First actionable work, subject to explicit approval:** Student academic browsing (L1 decision B4, the first slice of C); its scope was approved on 2026-11-25 ("Student academic browsing" below). (Later: implemented and verified from 2026-11-25 to 2026-11-27 as C.1a, C.1c and C.1d; committed on `feature/s4-student-class-access` (`052a6cc`, `97f13af`, `8a4c803`; PR #2).)

### Post-S4 merge, local migrations and verification (2026-11-23)

Each step below was separately approved by the owner on 2026-11-23. **At that time the next module was not decided; OB-56 was approved on 2026-11-25 (see "OB-56" above).**

- **Merge:** after S4.5 was complete and verified (owner decision D-F satisfied), `main` was fast-forwarded from `06ef573` to `4ad8bc1` (no merge commit) and pushed normally to `origin/main`. The 8 commits: `9713af4` (Next.js 16.4.6), `150b708` (OB-59, including the Business Vision Expansion documentation), `eb4a5ac`, `0396248`, `44d715d`, `7542beb`, `e43595e` (S4.1–S4.5) and `4ad8bc1` (S4 closure documentation). The branches `feature/s4-student-class-access` and `feature/ob59-role-delegation` are kept, locally and on `origin`.
- **Backup before the migrations:** `D:\My Dream\backups\learning-platform\learning_platform-pre-M2-20261123T112654Z.dump` (41,007 bytes, SHA-256 `DB0291E25BEF9EDCCAAB74AABE6A623E9D65E7713A066FC74FC3E1DC8D7B0AEC`), written by the container's `pg_dump` 18.6 (exit 0). Verified: `PGDMP` signature; `pg_restore --list` (95 entries); restored into a disposable PostgreSQL 18.6 container without network, where the migration history (4 entries) and all 16 tables' row counts and content hashes matched the original, and the schema matched apart from the known CHECK-expression rendering (NEXT_STEPS C8).
- **Local migrations:** M2 `20261112115626_Identity_TwoFactor`, M3 `20261113091934_Academic_Initial`, OB-59 `20261119050312_Identity_PermissionRoleEligibility`, M4a `20261119111027_Identity_StudentDeclaredClass` and M4b `20261119114059_Identity_ClassAccess` were applied to `learning_platform` (Docker, `127.0.0.1:5433`; target confirmed with `dotnet ef dbcontext info`) one at a time with `dotnet ef database update <MigrationId>` (the `db:migrate` command with an explicit target). Each exited 0 and was checked with a read-only snapshot (migration history, schema objects, seed data, row counts and content hashes) before the next. OB-59's precondition (0 stored role grants) held before and after. **Result: 9 migrations, 0 pending.** Existing data unchanged (1 user, 4 roles, 12 audit rows; the 8 original permissions byte-identical). The Windows PostgreSQL on port 5432 was not used.
- **API on the migrated database:** started with `--launch-profile http` (`http://localhost:15080`); the startup check logged "Permission catalog verified: 11 permissions match the database"; after the existing Redis container was started, `/health/live`, `/health/ready` and `/api/v1/system/health` answered 200 with PostgreSQL and Redis healthy. Startup made no effective database change: the only write it attempts, the idempotent default-language insert (`ON CONFLICT DO NOTHING`), was a no-op because the setting already existed (read-only snapshots before and after were identical).
- **Verification results (2026-11-23):**

| Run | Result | Notes |
|---|---|---|
| Backend, full | 754 unit and 1,005 integration passed, 0 failed | Closure audit on `e43595e`, **before** the merge and the local migrations (code identical to `4ad8bc1`; not rerun afterwards); integration tests use disposable Testcontainers |
| Backend, targeted | 639 unit and 837 integration passed, 0 failed, 0 skipped | After the migrations: identity, authentication, sessions, 2FA, permissions and delegation, class scope and access, audit; integration groups Security, Identity, Academic, the audit API and Persistence |
| Frontend unit, targeted | 247 passed | 13 spec files (auth, refresh, CSRF, 2FA, roles, class access, audit log, academic and others) |
| Mocked E2E, targeted | 638 passed, 0 failed, 0 skipped | 14 specs, desktop, mobile and proxy projects; test-only stub API |
| Real-API E2E, isolated | 34 passed, 0 failed, 0 skipped (34 total) | `npm run test:e2e:api` against a disposable stack (below) |

- **Isolation of the real-API run:** disposable containers `lp-p5-e2e-postgres` (`127.0.0.1:55470`, database `lp_p5_e2e`, tmpfs, no volume) and `lp-p5-e2e-redis` (`127.0.0.1:56420`, tmpfs, no persistence); a separate API on `http://localhost:15580` (`--no-launch-profile`, `Development`, all five User Secrets keys overridden by environment variables; EF resolved `lp_p5_e2e` at `127.0.0.1:55470`); its TCP connections went only to 55470 and 56420 (none to 5433, 6379, 5432 or 15080); the frontend under test was built with `NEXT_PUBLIC_API_BASE_URL=http://localhost:15580` (no reference to 15080 in the build). The four fake `@example.test` accounts existed only in the disposable database (two role updates there, after the role IDs were read from that database). The isolated API handled 556 requests; the development API received none. Afterwards the development database snapshot, the development Redis key count (0), the project containers and the volumes were identical, and the isolated API, both containers and the temporary secrets, certificate, accounts file and logs were removed.
- **The development database was not changed by any test run:** read-only snapshots before and after each phase were identical.
- **Not verified or still open:** the Worker was not started (C2: its User Secrets lack the connection strings); the owner's SuperAdmin has no 2FA enrolled yet (enrollment at the next sign-in, by the owner); the full stub E2E suite was not re-run (known 30 s timeouts, C19); the E13 text and the F1 empty state have no rendered assertion; no test targets the age-appropriate Student UI specifically; no deployment. The S4 limitations, deferred items (the Student "My class" card, primary-class selection) and the L1 follow-ups are unchanged.

### S4: Class and Data Scope Authorization (SZ-04; S4.0 decisions approved 2026-11-19, revised by the Business Vision Expansion and re-approved the same day; S4.1 committed and pushed; S4.2 committed and pushed (`0396248`); S4.3 committed and pushed (`44d715d`); S4.4 committed and pushed (`7542beb`); S4.5 committed and pushed (`e43595e`); **implementation complete 2026-11-23**; D-1 closed by owner waiver; merged into `main` at `4ad8bc1` and migrated locally on 2026-11-23)

#### S4.5: final verification and closure (approved 2026-11-21; committed as `e43595e` and pushed on `feature/s4-student-class-access` 2026-11-23; closed)

- **Owner approval (2026-11-21):** the S4.5 readiness assessment (READY WITH DECISIONS) and decisions D-1 (the Bangla and English wording corrections; a native Bangla speaker's review stays mandatory before S4 closes), D-2 (only the S4.3 class-access message says «সুপার অ্যাডমিন»; the S1/S2 messages are unchanged), D-3 (the academic `noClasses` text explains that a SuperAdmin assigns classes), D-4 (the real-API roles and SuperAdmin specs extended), D-5 (the smoke crawler's timeout left unchanged, outside S4.5) and D-6 (the merge into `main` and the local migrations keep their own approvals).
- **Wording (no logic change):** `classAccess` (bn: the account notes as complete sentences, the lockout labels and note, the declared and primary hints, the saved message; en: the saved message said "next action" instead of "next request"; **superseded on 2026-11-22** by "The server stored the new classes. They take effect from the account's next request; the account does not need to sign in again.", see the AI-assisted corrections below), `roles` (bn: the `users.manage-class-access` description), `academic` (bn and en: `noClasses`), and `ErrorMessages.bn.resx` (`identity.class_access.superadmin_implicit.detail`, with its integration test).
- **Real-API specs (test code only):** `real-api-roles.spec.ts`: an anonymous class-access request is `401`; the Student's own `studentClassAccess` from `/me` (nothing approved, no primary class), and `403 auth.forbidden` for reading and replacing class access; Marketing: `studentClassAccess` is `null`, the same `403`s, and `/admin/class-access` sends it to its own panel; no extra sign-in. `real-api-superadmin.spec.ts` (runs last): a Marketing class assigned on the page, effective while Active; suspended through `POST /api/v1/users/{id}/status`: the stored classes stay, the server's `effectiveClassIds` is empty and the page shows the suspension note; reactivated: effective again; the audit log shows exactly the assignment, both status changes and the restore; restored in `finally`.
- **Covered only by the Testcontainers tests (the real API cannot inject faults):** audit rollback, concurrent replacement, and a Student without a verified email (a real accepted invitation always confirms the email).
- **Results (2026-11-21):** backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **754 passed**; integration **1005 passed, 0 failed** (disposable Testcontainers); frontend format, i18n (11 namespaces, 781 keys, bn = en), ESLint and typecheck passed, `test:unit` **332 passed**; real API `test:e2e:api` **34 passed, 0 failed, 0 skipped** (32 before S4.5 plus the two new tests; throwaway PostgreSQL and Redis on tmpfs; afterwards no staff assignment and no approved Student class remained, all four fake accounts were Active, and the audit log shows each class-access and status change with its restore; the containers and throwaway secrets were removed). The complete stub e2e suite is **not green in one run**: run 1 **879 passed, 2 failed, 5 skipped**, run 2 **876 passed, 5 failed, 5 skipped**; every failure was a 30 s timeout in a spec S4.5 does not touch (the `smoke.spec.ts` link crawler in both runs, the `academic.spec.ts` subject lifecycle in run 1, four mobile `roles-permissions-editing.spec.ts` cases in run 2), and each passed when rerun on its own (academic + smoke 83 passed, 3 designed skips; `roles-permissions-editing` 76 passed; one rerun was cut by a system sleep and repeated). Known timing fragility, left outside S4.5 (D-5). Logs: the session's `s45/logs` folder.
- **AI-assisted Bangla corrections (2026-11-22; not a native-speaker approval):** 13 Bangla values received AI-assisted language corrections and were applied: `roles` `permissions.users_manage_class_access.description` (A5); `classAccess` `page.description` (B3), `picker.resultsLabel` (B17), `account.reloadFailedTitle` (C5), `account.notes.invitationPending` (C17), `access.effectiveAfterLockout` (D5), `access.primaryHint` (D15), `editor.savedTitle` (E12), `editor.savedDescription` (E13), `editor.confirmStudentTitle` (E21), `editor.confirmPrimaryCleared` (E24), `editor.confirmStudent` (E26); `academic` `overview.noClasses` (F1). Only the Bangla values changed (keys, placeholders and behaviour unchanged); D15 and E24 now say that only the primary-class *selection* is cleared, never the class. **E13:** the Bangla and the English (`editor.savedDescription`, now "The server stored the new classes. They take effect from the account's next request; the account does not need to sign in again.", replacing the "next action" wording above) both say the change takes effect from the account's next request, with no new sign-in; neither claims that a request already running uses it (S4-D8). **Targeted frontend verification passed:** format, i18n (781 keys, bn = en), ESLint, typecheck, `test:unit` 332 passed, and the class-access, Roles, audit-log, CSP and academic e2e specs (446 passed, 0 failed, 2 designed skips; desktop and mobile, bn and en); after the E13 English alignment, format, i18n, ESLint and typecheck passed again, `test:unit` 332 passed, and `class-access.spec.ts` and `class-access-a11y.spec.ts` **64 passed, 0 failed** (desktop and mobile, bn and en); the E13 description is displayed after every successful save in these specs, but its exact text is not asserted by any e2e test; it is covered by the localization (i18n) and type checks only. **F1 (`overview.noClasses`) has no automated rendered-state test:** the academic stub always returns classes (D-6) and no real-API spec checks the empty state, so F1's empty state is not verified by e2e. The complete stub e2e suite's timing instability ("Results" above) is a separate, pre-existing limitation and was not re-run. **D-1 was still outstanding at this point (closed 2026-11-23 by the owner's waiver, below):** these corrections are not evidence of native-speaker approval; the native Bangla review and sign-off remain open until the owner completes them and records the decision (review copy with the applied wording: the owner's "LearningPlatform-S4-Bengali-Review" folder).
- **Owner-approved wording follow-up (2026-11-22; AI-assisted owner review, not a native-speaker sign-off):** Bangla D5 (`access.effectiveAfterLockout`) word order revised from «সাইন ইন চালু হলে এই অ্যাকাউন্ট যে শ্রেণিগুলো আবার ব্যবহার করতে পারবে» to «সাইন ইন আবার চালু হলে এই অ্যাকাউন্ট যে শ্রেণিগুলো ব্যবহার করতে পারবে» (consistent with D6; meaning unchanged). E13 intentionally kept with «পরবর্তী অনুরোধ থেকে» (the proposed «থেকেই» only added emphasis and was not adopted). English consistency corrections: `classAccess` `editor.confirmStudentTitle` "Revoke class approvals?", `editor.confirmStudent` "Revoke approvals and save", `editor.confirmPrimaryCleared` "The revoked classes include the primary class, so the primary-class selection is cleared.", `access.primaryHint` "Chosen from the approved classes. Revoking this class's approval also clears the primary-class selection.", `editor.confirmStaffTitle` "Remove class assignments?"; `roles` `permissions.users_manage_class_access.description` "Assign classes to academic admin and marketing accounts, and approve or revoke students' classes." (adds `frontend/messages/en/roles.json` to the change set). Text only: no behaviour, contract or authorization change; the tests read these strings from the catalogs, so no test changed. Verification: format, i18n (781 keys, bn = en), ESLint and typecheck passed, `test:unit` 332 passed, and the class-access, class-access accessibility, CSP and three Roles specs **308 passed, 0 failed** (desktop and mobile, bn and en). **D-1 was still outstanding at this point** (closed 2026-11-23 by the owner's waiver, below).
- **Commit and push (2026-11-23):** the 17-file change set committed as `e43595e` ("feat(academic): complete student class access milestone") and pushed (`7542beb..e43595e`); independent final review PASS WITH FOLLOW-UPS.
- **D-1:** closed on 2026-11-23 by the project owner's waiver of the native-speaker review requirement (the 98 S4 Bangla entries received an AI-assisted review only; no native Bengali speaker reviewed or signed; not a native-speaker approval or certification). The review copy (the owner's "LearningPlatform-S4-Bengali-Review" folder) records the waiver; its native-reviewer fields and sign-off are intentionally blank. Its Bengali and English reference lines match `e43595e` for all 98 entries (six English reference lines were brought in line on 2026-11-23).
- **Verification:** closure audit 2026-11-23 on `e43595e`: backend `dotnet build -warnaserror` 0 warnings, 0 errors, unit **754 passed**, integration **1005 passed, 0 failed** (disposable Testcontainers); frontend format, i18n (781 keys, bn = en), ESLint and typecheck passed, `test:unit` **332 passed**; and, in a separate run after the push the same day, real API `test:e2e:api` **34 passed, 0 failed, 0 skipped** (fresh throwaway PostgreSQL and Redis on tmpfs, removed afterwards). Not re-run in the closure audit: the full stub e2e suite (never green in one run; pre-existing 30 s timeouts in specs S4 does not touch, D-5) and the targeted class-access e2e specs (308 passed on 2026-11-22 on the same committed text).
- **Known limitations (accepted, not S4 blockers):** E13's text is not asserted by e2e (i18n and type checks only); F1 (`overview.noClasses`) has no rendered empty-state test (the academic stub always returns classes, D-6); audit rollback, concurrent replacement and an unverified-email Student are covered only by the Testcontainers tests. Deferred: the Student "My class" card (S4.4 D-3) and primary-class selection (D-E); registration, change requests and entitlements are later milestones.
- **Merge and local migrations (2026-11-23, each separately approved by the owner):** done; see "Post-S4 merge" below. (Until then this bullet listed them as still requiring approval.)
- No migration was added in S4.5.

#### S4.4: SuperAdmin Class access page (implemented 2026-11-20; review PASS WITH FOLLOW-UPS, follow-ups fixed; committed as `7542beb` and pushed on `feature/s4-student-class-access` 2026-11-21)

- **Owner approval (2026-11-20):** the S4.4 readiness assessment (READY WITH DECISIONS) and decisions D-1 the class-access response adds a nullable `student { declaredClassId, primaryClassId }` (GET and PUT; `null` for staff); D-2 `effectiveClassIds`, decided by the server with the S4.2 class-scope rules (the frontend never decides); D-3 the Student "My class" card deferred; D-4 the Bangla terms «শ্রেণির প্রবেশাধিকার», «নির্ধারিত শ্রেণি», «অনুমোদিত শ্রেণি», «উল্লেখ করা শ্রেণি», «প্রধান শ্রেণি» and the staff audit label renamed (en "Class access changed"); D-5 confirmation only when a save removes or revokes classes; D-6 the academic stub's missing class scope deferred as a known test limitation.
- **As implemented:** details in [security-zone.md §2e](docs/modules/security-zone.md) ("S4.4 as implemented").
  - **Backend (S4.4a):** `UserClassAccessResponse` gains `effectiveClassIds` (the S4.2 `ClassScopeRules` applied to the account state read under the target lock for `PUT`, or with the stored read for `GET`) and `student` (declared and primary class as stored; a primary class cleared by the save shows as `null`). No new endpoint, no new rule, no migration. Follow-up L1: a targeted Swashbuckle schema filter (`NullableReferencePropertySchemaFilter`) marks nullable reference properties nullable (`allOf` + `nullable`), so `schema.ts` now says `| null` for `MeResponse.studentClassAccess` and `UserClassAccessResponse.student`; nothing else in the document changed.
  - **Frontend (S4.4b, S4.4c):** `/admin/class-access` (`users.manage-class-access`; everyone else the localized 404 page, nothing fetched) with the navigation item; `features/class-access` (API with runtime response checks, TanStack Query, display helpers); the account picker (role, search on submit, 20 per page, status badges); the account panel (stored versus effective classes from the server, account notes from the stored status fields, the Student's declared and primary class); the editor (React Hook Form + Zod, Save / Discard / Clear all, confirmation only for removals with the primary-class note, reload after every save, uncertain outcomes, changed-elsewhere warning, `beforeunload`). Bangla and English catalogs (`classAccess`), the navigation label and the renamed audit label.
  - **Stub (follow-up L2):** the stub API's `/me` returns `studentClassAccess` (`null` for non-Students); new `stub-class-access.mjs` (user list, user details, class access with the server's response fields, test setup like SQL).
- **Known test limitation (D-6):** the academic stub applies no class scope (any AcademicAdmin sees every class), unlike the real API since S4.2; stub specs make no class-scope security claims. The server-side scope is verified by the backend tests and by the real-API academic spec (the AcademicAdmin's own class list is exactly its assignments; an unassigned class answers `404 academic.class.not_found`).
- **Deferred (D-3):** the Student "My class" card.
- **Results (2026-11-20):** final verification after the review follow-ups (2026-11-21): backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **754 passed**; integration **1005 passed, 0 failed** (disposable Testcontainers; a first run lost the connection to the `MigrationSafetyTests` container under parallel load, 2 failures in 1 ms each; that class passed alone, and the complete suite then passed with nothing else running); frontend format, i18n (11 namespaces, 781 keys, bn = en), ESLint and typecheck passed, `test:unit` **332 passed**; the complete stub e2e suite **880 passed, 1 failed, 5 skipped** (the designed device-specific skips; the failure was the unchanged `smoke.spec.ts` link crawler exceeding its 30 s timeout on a slow run, which then passed alone, 49 passed and 3 designed skips; the class-access and accessibility specs passed on desktop and mobile, including the invitation-pending, running-lockout, both-together and ended-lockout labels); real API `test:e2e:api` **32 passed, 0 failed, 0 skipped** (throwaway PostgreSQL and Redis; the page used against the real API, the server's scope checked; afterwards no staff assignment and no approved Student class remained, and the audit log shows exactly the page's changes and their restore). Logs: the session's `s44/final` folder.
- **Review follow-ups (2026-11-21):** the independent S4.4 review (PASS WITH FOLLOW-UPS) found M1, L1 and L2; all three are fixed. M1: an invitation-pending account's effective classes are labelled "Classes this account gets once it signs in", not "can use now", and the D-D statement in security-zone.md §2e is corrected (invitation-pending staff do have class scope under the S4.2 staff rule, but cannot use it before signing in; the Student email rule is unchanged). L1: while `lockedOutUntil` is in the future the label says the classes apply again once the lockout ends, with a lockout note and its end time; both restrictions together have their own wording; an ended lockout shows the normal label. L2: a comment documents the schema filter's camelCase assumption. Display only: the server's `effectiveClassIds`, the access rules and the authorization are unchanged. Still pending before S4.5 closes: the native Bangla review.
- **Next:** S4.5 (the final real-API verification and closure), which needs approval. S4 is not merged into `main` before S4.5 is complete and verified (D-F).
- **Not applied** to the local `learning_platform` database; no migration in S4.4. Committed as `7542beb` and pushed.

#### S4.3: class-access management API, audit and `/me` fields (implemented 2026-11-20; final review PASS WITH FOLLOW-UPS; committed as `44d715d` and pushed on `feature/s4-student-class-access` 2026-11-20)

- **Owner approval (2026-11-20):** the S4.3 readiness assessment (READY WITH DECISIONS) and decisions D-A–D-G: D-A the complete planned scope (staff assignments, Student approval and revocation, `/me` fields); D-B one shared `GET`/`PUT /users/{id}/class-access` with full-set replacement; D-C a nullable `studentClassAccess` in `/me` for Students only, with the effective approved classes; D-D assignments to existing but ineligible accounts are allowed and give no scope until every condition holds, deleted accounts are `404`; D-E no primary-class API (revocation still clears it); D-F S4 is not merged into `main` before S4.5 is complete and verified; D-G the real-API fixture sets classes through the new API.
- **As implemented:** details in [security-zone.md §2e](docs/modules/security-zone.md) ("S4.3 as implemented").
  - `GET /api/v1/users/{id}/class-access` and `PUT /api/v1/users/{id}/class-access` (`users.manage-class-access`, SuperAdmin only, non-delegable; the handlers check the role again). The target's role is read under the target's row lock, never from the request. Full-set replacement in one transaction with one audit event (`identity.class_access_changed` for AcademicAdmin and Marketing, `identity.student_class_access_changed` for Students); a no-op writes nothing. Students: approve (new or reused row), revoke (row kept; the primary class cleared in the same transaction).
  - `400 validation.failed`, `403 auth.forbidden`, `404 identity.user.not_found` (unknown, deleted), `422 identity.class_access.superadmin_implicit`, `422 identity.class_access.role_not_eligible`; Bangla and English messages.
  - `MeResponse.studentClassAccess` (`GET /me`, sign-in, the second sign-in step): `null` for every role but Student, without a further query; for a Student one statement, and the approved classes pass through `ClassScopeRules` (effective only).
  - **No migration**, no snapshot change.
- **Files:**
  - **Added:** `Contracts/Identity/ClassAccessContracts.cs`; `Application/Identity/ClassAccess/ClassAccessPersistence.cs`, `ClassAccessHandlers.cs`, `StudentClassAccessReader.cs`; `Infrastructure/Identity/Authorization/ClassAccessRepository.cs`, `ClassAccessManagementReadQueries.cs`; tests `UnitTests/Application/Identity/ClassAccessManagementTests.cs`, `IntegrationTests/Security/ClassAccessManagementApiTests.cs`.
  - **Changed:** `Contracts/Identity/MeResponse.cs`; `Application/DependencyInjection.cs`, `Identity/IdentityErrorCodes.cs`, `Me/GetCurrentUser/GetCurrentUserHandler.cs`; `Infrastructure/DependencyInjection.cs`; `API/Controllers/V1/Identity/UsersController.cs`, `MeController.cs`, `MeResponses.cs`, `AuthController.cs`, `TwoFactorController.cs`; `API/Resources/ErrorMessages.resx`, `ErrorMessages.bn.resx`; tests `MeHandlerTests.cs`, `MeTests.cs`; frontend `src/lib/api/schema.ts`, `src/features/audit/labels.ts`, `messages/{bn,en}/audit.json`, `tests/unit/audit-log.spec.ts`, `tests/e2e/integration/real-api-academic.spec.ts`, `README.md`; docs.
- **Tests:**
  - **Unit (new `ClassAccessManagementTests`, `MeHandlerTests` extended):** the validator; only SuperAdmin manages (403 without a transaction); 404, 422 SuperAdmin (also self), role eligibility; staff add/remove with the stored role, `granted_by`, one audit event, no-op, empty list; Student approve, re-approve (same row), revoke, primary class cleared or kept, no-op without a profile read; `GET`; the `/me` reader for every role and every ineligible Student state.
  - **Integration (new `ClassAccessManagementApiTests`, own container; `MeTests` updated):** the authorization matrix (anonymous 401; AcademicAdmin, Marketing, Student 403, also for themselves and with every permission they may hold; the permission cannot be mapped to another role); anti-forgery and Origin; unknown, deleted, SuperAdmin and own account; invalid bodies; staff full-set replacement with the audit event in the same transaction (`xmin`) and no-ops; next-request effect on the academic endpoints with the level-specific 404s; Student approve/revoke/re-approve with the primary class, `/me` and the scope; sign-in for a Student; ineligible accounts (D-D); a failed audit write rolls back; a waiting update on the target's row lock; concurrent updates replay exactly to the final state; `/me` and sign-in for every other role keep one query and `null`.
  - **Frontend:** the two action labels (bn, en) and the 32-action unit test; the real-API academic spec sets and restores the AcademicAdmin's classes through the API (D-G).
- **Results (2026-11-20):** backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **741 passed** (41 new; the layer tests included); integration **998 passed, 0 failed** (22 new cases; disposable Testcontainers); frontend format, i18n (692 keys, bn = en), ESLint and typecheck passed, `test:unit` **307 passed**; academic and Audit log e2e specs **166 passed, 2 skipped** (the designed mobile skips; stub API); real API `test:e2e:api` **31 passed, 0 failed, 0 skipped** (throwaway PostgreSQL and Redis; the AcademicAdmin's Class 9 assigned and restored through the API, D-G); `schema.ts` regenerated from the disposable API (205 lines added, none removed).
- **Not applied** to the local `learning_platform` database; no migration in S4.3. Committed as `44d715d` and pushed.

#### S4.2: the real class scope (implemented 2026-11-19; final review PASS WITH FOLLOW-UPS, follow-ups completed 2026-11-20; committed as `0396248` and pushed on `feature/s4-student-class-access` 2026-11-20)

- **Owner approval (2026-11-19):** the S4.2 plan and decisions D1–D5: D1 the AcademicAdmin access gap until S4.3 is intended default deny, and S4 is not merged into `main` before S4.3 (**superseded 2026-11-20 by owner decision D-F:** S4 is not merged into `main` until S4.5 is complete and verified); D2 the Student conditions (`email_confirmed`, active, not deleted) live in the purpose-built read query, `CurrentUserProfile` is unchanged; D3 the real-API fixtures are updated now; D4 `AcademicClassScopeTests` uses real data; D5 `StudentDeclaredClassTests` uses real sessions. Deleting `UnscopedClassAccessService.cs` was authorized.
- **S4.2 as implemented (2026-11-19; reviewed; committed `0396248`; owner decisions D1–D5):**
  - **The real `IClassAccessService`:** `ClassAccessService` (Application) replaces the development `UnscopedClassAccessService`, which is deleted (constraint 10). It reads identity and role from the database-checked `ICurrentUserProfile` of the request, never from token claims alone.
    - SuperAdmin: every class, without rows and without a query.
    - AcademicAdmin and Marketing: exactly their `user_class_access` classes; none without rows (default deny, S4-D4).
    - Student: exactly its **Approved** `student_class_access` classes; never revoked rows, the declared class or the primary class.
    - No profile (anonymous, the Worker), an unknown role, or an account that is not eligible: no class (fail closed, constraint 8).
  - **Pure rules:** `ClassScopeRules` (role → basis; account state → scope), unit-tested for every role and state.
  - **Purpose-built reads (decision I3, owner decision D2):** `IClassAccessReadQueries` (Application) with `ClassAccessReadQueries` (Infrastructure, EF Core): one SQL statement per read; the statement itself requires the stated role, a not-deleted account usable now (`Active`, or `Suspended` with an ended suspension, as `AccountAccess`) and, for a Student, a confirmed email. `ClassScopeRules` applies the same conditions again. `CurrentUserProfile` is unchanged.
  - **Once per request:** the scope is read at most once per request (scoped service, result kept for the request only; no cross-request or Redis cache, S4-D9); a grant or revocation applies from the next request (S4-D8).
  - **Registration:** `AddApplication` registers `IClassAccessService` → `ClassAccessService` for the API and the Worker; `AddInfrastructure` registers the reads. No migration.
  - **Consequence (owner decision D1, approved):** an AcademicAdmin sees no class until it is assigned classes, and S4.3 provides the assignment API; until then assignments are test data. S4 is not merged into `main` before S4.3 is complete and approved (**superseded 2026-11-20 by owner decision D-F:** S4 is not merged into `main` until S4.5 is complete and verified).
  - **Unchanged:** the `IClassAccessService` contract and its academic consumers, permissions (checked independently), the level-specific 404s (S4-D6), the API contract and the frontend. Subscriptions are not involved (S4-D17).
- **Files:**
  - **Added:** `Application/Identity/Authorization/ClassScopeRules.cs`, `IClassAccessReadQueries.cs`, `ClassAccessService.cs`; `Infrastructure/Identity/Authorization/ClassAccessReadQueries.cs`.
  - **Changed:** `Application/DependencyInjection.cs`, `Infrastructure/DependencyInjection.cs`.
  - **Deleted:** `Infrastructure/Identity/Authorization/UnscopedClassAccessService.cs` (it had no other reference).
- **Tests:**
  - **Unit (31 new, `ClassScopeTests`):** the basis of every role (unknown and missing roles none), every account state, the confirmed-email rule for Students, the service with a fake read (no profile, SuperAdmin without a query, staff and Student reads for their own user and role, an unknown role, one read per request, a new read on the next request, a failed read that keeps no scope).
  - **Integration (new `ClassScopeIntegrationTests`, own container with a query counter):** the API host resolves the real service and the development type no longer exists; no request means no class; real sessions for every role (SuperAdmin without rows or query; staff default deny and exact assignments; a Student's exact approved classes, never revoked, declared or primary ones; an unconfirmed email); the read query's account conditions compared with the domain rule `AccountAccess.IsAllowed` for every `AccountStatus`, deleted or not, and a suspension end before, exactly at and after a fixed time (32 combinations, for the staff and the Student read), plus role and email (with the rows retained, S4-D11); one class-access query per request scope and per API request; a grant and a revocation apply from the next request (staff through the API, Students through the scope).
  - **Worker:** `WorkerCompositionTests` (the Worker's registrations, no database) resolves `ClassAccessService` and gets no class.
  - **Updated (S4.2c):** the three L1 AcademicAdmin tests (`AcademicSubjectsApiTests` ×2, `AcademicHierarchyApiTests` ×1) assign the class they edit; `AcademicClassScopeTests` uses real assignments instead of the `OnlyClass6Access` double (class list, SuperAdmin all classes without rows, no assignment = no class and 404 on every class, an assignment without the permission = 403, every operation outside the scope 404 without changes or audit, the out-of-scope answer identical to a missing item on every level in English and Bangla, inside the scope works); `StudentDeclaredClassTests` uses real sessions (a declared class alone gives no class; with approved access exactly the approved classes); new helper `TestClassAccess`.
  - **Real-API e2e (D3):** the disposable fixture assigns the fake AcademicAdmin Class 9 (`frontend/README.md`; header of `real-api-academic.spec.ts`).
- **Results (2026-11-19, after the final review follow-ups):** backend `dotnet build -warnaserror` 0 warnings, 0 errors; unit **700 passed** (31 new); integration **976 passed, 0 failed** (18 new cases; disposable Testcontainers); frontend format, i18n, ESLint and typecheck passed, `test:unit` **307 passed**; academic and Roles e2e specs **216 passed** (stub API); real API `test:e2e:api` **31 passed, 0 failed, 0 skipped** (throwaway PostgreSQL and Redis, with the D3 fixture). The full frontend e2e suite was not rerun (no frontend source change).
- **Final review follow-ups (2026-11-20):** The S4.2 final review (PASS WITH FOLLOW-UPS) follow-ups M1, L1, L2, L3, L5 and the optional L4 are completed (the read-query account conditions are now checked against `AccountAccess.IsAllowed` for every status, deletion and a suspension end before, at and after a fixed time; a failed read keeps no scope; documentation, a test name and the using order corrected). Files: `Application/DependencyInjection.cs`, `Identity/Authorization/IClassAccessService.cs`, `docs/modules/module-roadmap.md`, `ClassScopeIntegrationTests.cs`, `ClassScopeTests.cs`. Format: whitespace clean.
- **Not applied** to the local `learning_platform` database; no migration in S4.2. Committed as `0396248` and pushed on 2026-11-20 (owner approval).

#### S4.1: domain, persistence and M4, delivered as S4.1a and S4.1b (implemented 2026-11-19; committed as `eb4a5ac` and pushed on `feature/s4-student-class-access`)

S4.1 was accepted, committed (`eb4a5ac`) and pushed. **S4.1a** (below) is the declared class with migration M4a `20261119111027_Identity_StudentDeclaredClass`; **S4.1b** is the rest of the planned M4 with migration M4b `20261119114059_Identity_ClassAccess`. The two migrations stay separate (the reviewed sequence: M4a, then M4b).

##### S4.1b: class-access persistence (implemented 2026-11-19; committed)

- **Owner decisions (2026-11-19):**
  - permission `users.manage-class-access`, id `…0111`, SuperAdmin-only, covering staff and Student class access; no eligibility row (OB-59);
  - the primary class is built now: always one of the Student's currently approved classes, never an access or entitlement source, enforced in the database with the generated-constant / composite-key pattern; revoking the primary class clears it in the same transaction;
  - a Student may hold approved access without a profile (no primary class then); a profile created later may set only an already approved class; profiles are never created automatically.
- **Domain:** `UserClassAccess`; `StudentClassAccess` (`Approved`/`Revoked`, `Revoke(by, at, profile)`, `Approve(by, at)` reusing the row); `StudentProfile.PrimaryClassId`, `SetPrimaryClass`, `ClearPrimaryClass`.
- **Database (M4b):**
  - the alternate key `ux_users_id_role_id`;
  - `identity.user_class_access`: check (AcademicAdmin or Marketing) plus the composite FK (`user_id`, `role_id`) → `users (id, role_id)`; FKs to `academic.classes` and the granter; index on `class_id`;
  - `identity.student_class_access`: generated Student `role_id` plus the composite FK; PK (`student_user_id`, `class_id`); status and revocation checks; unique (`student_user_id`, `class_id`, `status`); index on `class_id`;
  - `student_profiles.primary_class_id` with the generated `primary_class_access_status` and the deferred composite FK `fk_student_profiles_student_class_access_primary_class` (created by SQL; not in the EF model, so the snapshot does not show it);
  - every FK `RESTRICT` (the deferred key `NO ACTION`); both tables start empty; the permission seed.
  - Down removes exactly these objects and only the permission it added (tested: the schema after Down equals the M4a schema).
- **Permission:** catalog 11; startup check (R5) covers it; the Roles page shows it with bn/en labels ("Manage class access" / "ক্লাসের প্রবেশাধিকার পরিচালনা") as SuperAdmin-only, never offered or sent for AcademicAdmin or Marketing.
- **Not in S4.1:** S4.2 (the real `IClassAccessService`; the development `UnscopedClassAccessService` still gives every signed-in session every class and is not production-ready), S4.3 (management API, audit, `/me`), S4.4 (`/admin/class-access`), S4.5.
- **Tests:**
  - **Unit (22 new: 20 in S4.1b plus 2 in the review follow-up, the handler refusal of `users.manage-class-access` for AcademicAdmin and Marketing):** class-access entities and transitions, the primary class, the declared class's independence, and the permission (SuperAdmin-only for every role); updated catalog tests.
  - **Integration (28 new: 26 in S4.1b plus 2 in the review follow-up, the API refusal for AcademicAdmin in English and Bangla):** `ClassAccessSchemaTests` (own container; every critical rule also through direct SQL: roles, Students only, generated columns, duplicates, status and revocation checks, restricted deletes, a role change refused while assigned, the primary class (approved, own, deferred, either order in one transaction, a later profile), the permission seed and its refusal for every role, migration down to M4a and up again with an exact schema comparison) and a startup-check case for a database without M4b.
  - **Updated:** `MigrationSafetyTests` (9 migrations, 11 permissions, empty tables, the deferred key), `AcademicSchemaTests` (the permission count follows the catalog), `StudentDeclaredClassTests` (the history check no longer assumes M4a is last).
  - **Frontend:** unit (1 new; fixtures with the 11th entry), the stub API and e2e fixtures.
- **Results (2026-11-19):** backend `dotnet build -warnaserror` 0 warnings; unit **669 passed** (667 plus the 2 review follow-up tests); integration: the relevant classes rerun after the follow-up **153 passed, 0 failed** (the complete integration suite was not rerun after the follow-up; its last complete run, before the follow-up, **956 passed, 0 failed**; disposable Testcontainers); frontend `test:unit` **307 passed**, format, i18n (690 keys, bn = en), ESLint and typecheck passed; full `test:e2e` **822 total: 816 passed, 1 failed, 5 skipped** (the known conditional skips). The failure is the pre-existing smoke test "internal links on every page": it needs 23.6 s of its 30 s limit even in the last passing run before S4.1, timed out under full parallel load (44.6 s, at `GET /marketing`, a page S4.1b does not touch), and passed 3 of 3 times alone (10–17 s); it is not changed. The first full run also showed 8 Roles presentation failures from expectations that assumed 10 permissions and a contiguous group order; they now derive from the catalog and pass.
- **Not applied** to the local `learning_platform` database (its container stayed stopped). Nothing committed or pushed.

##### S4.1a: the Student declared class (implemented 2026-11-19; committed)

- **Owner approval (2026-11-19):** the revised S4.0 (S4-D3R, S4-D13R, S4-D15–S4-D18, constraints 2R and 6R) with OB-1 (separate `identity.student_class_access`), OB-2 (SuperAdmin only during S4), OB-4 (a nullable primary/current class that must reference a currently approved class and never grants access) and OB-16 (Admin grant and revoke only). OB-3, OB-17 and OB-56 remain open. (OB-56 was approved on 2026-11-25; OB-3 and OB-17 are still open.)
- **Scope of this step (as instructed):** only the declared class. The rest of the planned S4.1 (`student_class_access`, `user_class_access`, the `users.manage-class-access` permission, the stored primary class) is **not** implemented yet and needs approval.
- **Implemented:**
  - **Domain:** `StudentProfile.DeclaredClassId` (nullable) and `DeclareClass(Guid?)` (an empty id is refused). Descriptive only.
  - **Persistence:** `identity.student_profiles.declared_class_id`, a nullable `uuid` with foreign key `fk_student_profiles_classes_declared_class_id` → the canonical `academic.classes` (`ON DELETE RESTRICT`) and index `ix_student_profiles_declared_class_id`. No duplicate class entity.
  - **Migration:** `20261119111027_Identity_StudentDeclaredClass` (with Designer and snapshot). Additive; existing profiles keep `NULL`; Down removes only the column, key and index.
  - **Authorization unchanged:** nothing reads the declared class. `IClassAccessService` is still the development `UnscopedClassAccessService` until S4.2; Students still get `403` on academic endpoints (they cannot hold academic permissions, OB-59).
- **Tests:**
  - **Unit (3 new):** no declared class by default; declare and clear; an empty id refused.
  - **Integration (9 new, `StudentDeclaredClassTests`, own container):** `NULL` by default; a canonical class stored and cleared; an unknown class refused by the foreign key (through EF and through direct SQL) with nothing stored; the column type, nullability, `RESTRICT` key to `academic.classes` and index; deleting a declared class refused (`23001`); a profile written before the migration gets `NULL`, and the migration history is correct; a Student with a declared class gets `403` on academic endpoints like one without; the class scope is identical with and without a declared class.
  - **Updated:** `MigrationSafetyTests` (the new migration in the list; the idempotent script now creates 8 migrations and the nullable column).
- **Results:** `dotnet build -warnaserror` 0 warnings; unit 647 passed; integration 926 passed, 0 failed (complete rerun; the first run's 23 `UserListTests` fixture failures were an aborted Testcontainers connection, not a code fault).
- **Not run:** frontend checks (no frontend file changed); starting the API locally (it would connect to the local database; the API host is started by the integration tests against disposable containers instead).
- **Not applied** to the local `learning_platform` database (its container stayed stopped). Nothing committed or pushed.

- **S4-A (read-only readiness assessment, 2026-11-19):** accepted by the owner, verdict **READY AFTER DECISIONS**. Baseline `main` at `06ef573` (L1 merged through PR #1).
- **S4.0 (design record, 2026-11-19, documentation only):** the 14 decisions S4-D1–S4-D14 and 13 mandatory constraints are recorded in [security-zone.md §2e](docs/modules/security-zone.md#2e-s4-decisions-sz-04-class-and-data-scope-approved-2026-11-19-design-only). Summary:
  - `/admin/class-access`, not the full Admin › Users;
  - a new SuperAdmin-only, non-delegable permission seeded by M4;
  - SuperAdmin assigns or changes a Student's class (S3 reuses the rules; student self-selection deferred);
  - default deny for existing AcademicAdmins;
  - Marketing assignments built now and tested with test data until S3 (no Layer 1 → Layer 2 delegation);
  - L1's level-specific 404s kept;
  - database-level eligibility via a composite foreign key (verified compatible: the S2.1a pattern);
  - next-request semantics (an in-flight request may complete; documented limitation);
  - request-scoped memoization only;
  - full-set replace with a user-row lock and no audit for a no-op;
  - assignments retained for inactive accounts but never effective while inactive or deleted;
  - no classes in AcademicAdmin invitations;
  - `GET /me` gains the Student's `classId`;
  - M4 on disposable infrastructure only.

  §5.5, §6, §7, §10 and §12 of security-zone.md are updated to match.
- **Planned phases:**
  - S4.1: domain, persistence, M4 (delivered as S4.1a, the declared class with M4a, and S4.1b, the rest with M4b; 2026-11-19, committed `eb4a5ac`);
  - S4.2: the real `IClassAccessService`, the registration swap and the API/Worker composition test (committed `0396248`);
  - S4.3: the management API, audit, `/me` fields and authorization matrix (committed `44d715d`);
  - S4.4: the frontend: the SuperAdmin page `/admin/class-access` (committed `7542beb`; the Student "My class" card deferred, D-3);
  - S4.5: real-API verification on disposable infrastructure, documentation and closure.

  Each phase needs approval.
- **L1 follow-ups S4 takes on:** replacing `UnscopedClassAccessService`, the S4 composition test, and the L1.4 finding I1 (class scope only testable unscoped) — all three done in S4.2. All other L1 follow-ups stay deferred and are not part of S4 ("L1 closure").
- **Open design details for S4.1 (within the approved decisions):** the new endpoints' error codes (S4.3). Settled 2026-11-19: the permission code (`users.manage-class-access`) and a Student account without a `student_profiles` row (access without a profile, no primary class). Superseded: whether SuperAdmin may clear a Student's class (replaced by revoking approved access, S4-D3R).
- **Business Vision Expansion and Master Plan Reconciliation (2026-11-19, documentation only):**
  - **Approved business decisions BV-1–BV-6:**
    - open Student self-registration, with mandatory email verification and risk-based abuse controls;
    - minors' data minimization and a guardian workflow behind legal gate LG-1 (qualified Bangladeshi legal review; no compliance claim);
    - declared class ≠ approved class access ≠ subscription entitlement, and Admin-reviewed class changes;
    - multi-class subscriptions, with premium content needing approved class access **and** an active entitlement;
    - referral links and coupons, immutable attribution, and no commission for registration or recruitment;
    - an update of the Master Instruction.
  - **Recorded in:** MASTER_INSTRUCTION.md (new Part 22 and three cross-references), the new [student-access-and-registration.md](docs/architecture/student-access-and-registration.md), security-zone.md (D11, D18 and S1-E marked superseded; §2e S4.0 revision; §3.3; new §5.5a; §6, §7, §10, §12; SZ-09 proposed), S1_SECURITY_DECISIONS.md, system-overview.md, frontend-architecture.md, module-roadmap.md (SZ-09 proposed, S3, P3, §4), academic-structure.md §9, CLAUDE.md §4a, NEXT_STEPS.md and this file.
  - **Superseded decisions are marked in place, not deleted.**
- **S4.0 after the reconciliation:**
  - **Still valid:** S4-D1, D2, D4, D6–D12 and D14; constraints 1, 3, 4, 5 and 7–13.
  - **Valid with a clarification:** S4-D5. Marketing never changes a Student's approved class.
  - **Superseded:** S4-D3, S4-D13, constraints 2 and 6.
  - **Revised (proposed):**
    - S4-D3R: approved Student class access, possibly several classes, granted and revoked by an Admin;
    - S4-D13R: `/me` with the declared and the approved classes;
    - S4-D15: the data model, with `student_profiles.declared_class_id` and a separate `identity.student_class_access`;
    - S4-D16: the Student scope rule (approved, active, not deleted, email verified);
    - S4-D17: entitlements checked separately (P3);
    - S4-D18: S4's Student scope;
    - constraints 2R and 6R.
  - **Re-approval of the revised S4.0 is required before S4.1.** (Re-approved by the owner on 2026-11-19 with OB-1, OB-2, OB-4 and OB-16; see "S4.1" above.)
- **Open business choices for the owner (OB-1–OB-16 in [student-access-and-registration.md](docs/architecture/student-access-and-registration.md) §8):**
  - storage of approved Student access;
  - who approves;
  - how a Student first gets approved access;
  - a primary class;
  - the old class after a change;
  - free content and class access;
  - the answer for in-scope content without an entitlement;
  - entitlements during class changes;
  - mobile verification and its SMS provider;
  - abuse thresholds and the CAPTCHA provider;
  - the attribution policy;
  - Layer 2 creation;
  - Student invitations;
  - data retention;
  - the registration milestone's placement (proposed SZ-09);
  - S4's Student scope.
- **Complete Business Vision prompt reconciled (2026-11-19, documentation only):** after an audit showed that only six sections had been received, the complete prompt was provided and reconciled.
  - **Master Instruction:** Part 22 now also has the mission and status labels (intro), subscription and payment (§22.7), referral, commission and payout (§22.8), content approval (§22.9), further capabilities (§22.10), module boundaries (§22.11), the 16 invariants (§22.12), the roadmap direction (§22.13) and the decisions still required (§22.14).
  - **New design documents:** [business-modules.md](docs/architecture/business-modules.md) (boundaries, content-access rule, invariants with enforcement and test designs, threats, decision index), [subscription-payment.md](docs/modules/subscription-payment.md), [marketing-commission.md](docs/modules/marketing-commission.md), [content-governance.md](docs/modules/content-governance.md), [operations-governance.md](docs/architecture/operations-governance.md).
  - **Roadmap §7:** a proposed reconciled plan with milestones A–H and G1–G7 (decision OB-56).
  - **Corrections:** the seven remaining invitation-only statements are marked superseded.
  - **New open decision OB-17:** a conflict between "email mandatory" and "email or mobile" verification.
  - **Open decisions now total OB-1–OB-56.**
- **Legal gate LG-1:** the guardian-consent policy needs qualified legal review before the guardian workflow is finalized and before open registration is enabled in production. Registration design and implementation may proceed meanwhile.
- **Not defined, on purpose:** prices, commission percentages, refund periods, payout schedules, device limits, abuse threshold values, and any legal-compliance claim.
- **State (2026-11-21):** S4.1 (S4.1a and S4.1b: the declared class, both class-access tables, the primary class and the permission) is committed and pushed (`eb4a5ac`); S4.2 (the real class scope) is committed and pushed (`0396248`); S4.3 (the management API, audit, `/me`) is committed and pushed (`44d715d`); S4.4 (the page `/admin/class-access`) is committed and pushed (`7542beb`); the closure (S4.5) is in progress, uncommitted. S4 is not merged into `main` before S4.5 (D-F). The local `learning_platform` database is untouched (M2, M3, the OB-59 migration, M4a and M4b not applied locally).

### S2: Permissions, Audit Viewer & Advanced Security (in progress, from 2026-11-11)

Design: `docs/modules/security-zone.md` (S2 decisions in §2c; data model §6). Order SZ-03 → SZ-07 → SZ-08; each sub-step is reviewed and approved before the next.

| Phase | Scope | Status |
|---|---|---|
| **S2.1a** | SZ-03 permission catalog schema | **Completed and accepted 2026-11-11.** Migration verified on disposable databases; **applied locally on 2026-11-12** (S2.2e, with verified backups before and after) |
| **S2.1b** | Stored permissions resolved on every request, startup catalog check | **Completed and accepted 2026-11-12** |
| **S2.1c** | `GET /roles`, `GET /permissions`, `PUT /roles/{id}/permissions` | **Completed and accepted 2026-11-12** (with `identity.role.not_editable`) |
| **S2.2** | Admin › Roles & Permissions | **Completed and accepted 2026-11-12** (S2.2a–S2.2e; real-API verification passed) |
| **S2.3** | Audit Log Read API (SZ-07) | **Completed and accepted 2026-11-12** (after an independent review; paging documentation corrected) |
| **S2.4** | Admin › Audit log page (SZ-07) | **Completed and accepted 2026-11-12** (C1–C4 corrections; real-API verification D6 passed) |
| S2.5 | SuperAdmin TOTP 2FA backend (SZ-08) | **S2.5b completed and accepted 2026-11-12** (with review corrections H1, M1, L1–L3). **S2.5c (2FA frontend, see the S2.6 row) completed and accepted 2026-11-13** (stub API only: not verified against the real API or a real SuperAdmin; M2 not applied locally; no real enrollment or rollout). M2 not applied locally (only after a separately approved rollout) |
| S2.6 | 2FA frontend: QR enrollment, recovery-code presentation, 2FA challenge (SZ-08) | **Delivered early through S2.5c — no remaining implementation** (owner clarification, 2026-11-13). Its whole original scope, the SuperAdmin 2FA frontend, was pulled forward by owner instruction (2026-11-12) and delivered as S2.5c (accepted 2026-11-13). The S2.6 number and the §2d table are kept as historical record |
| S2.7 | Full CSP (API and frontend) and security hardening, including the recorded `no-store` gap (SZ-08) | **Completed 2026-11-13:** step 1 (API headers, central `no-store`, HSTS, Swagger exception, CORP), step 2 (frontend CSP Report-Only) and step 3 (frontend CSP enforcement) accepted; step 4 (documentation and acceptance review) done. Carry-over to S2.8: HTTPS/`upgrade-insecure-requests`, real headers through Cloudflare, real API origin |
| S2.8 | Real-API verification and S2 closure | **Completed 2026-11-13 (S2 closed):** step 1 (readiness assessment) done and decisions G1, G3, G4 recorded, documentation corrected; step 2 (local real-API verification on disposable infrastructure, 17/17; global error option A 6/6) accepted. Edge, Cloudflare, staging and production checks moved to the separate **Deployment Readiness** milestone |
| (after S2) | Minimal Zone 4 default-language settings page | Scheduled separately after S2 closure (owner decision 2026-11-12); not part of S2.5–S2.8 |

### S2 closure (SZ-03, SZ-07, SZ-08; closed 2026-11-13 by the owner's acceptance of S2.8 step 2)

**Closure checklist:**

| Phase | Scope | Status |
|---|---|---|
| S2.1 | Backend permissions and role management (catalog schema, stored permissions resolved per request, role-permission endpoints) | Completed and accepted (S2.1a 2026-11-11; S2.1b, S2.1c 2026-11-12); M1 applied locally with verified backups |
| S2.2 | Admin › Roles & Permissions frontend | Completed and accepted 2026-11-12 (real-API verification passed) |
| S2.3 | Audit Log Read API | Completed and accepted 2026-11-12 |
| S2.4 | Admin › Audit log UI | Completed and accepted 2026-11-12 (D6 real-API verification) |
| S2.5 | SuperAdmin TOTP 2FA backend | S2.5b completed and accepted 2026-11-12 (review corrections H1, M1, L1–L3) |
| S2.6 | 2FA frontend | Delivered early through S2.5c, accepted 2026-11-13; no remaining implementation |
| S2.7 | Security headers and CSP | Completed 2026-11-13: API headers (step 1), frontend CSP Report-Only (step 2), enforced frontend CSP (step 3), documentation review (step 4) |
| S2.8 | Real-API verification | Completed 2026-11-13: readiness assessment and decisions G1/G3/G4 (step 1); local real-API verification on disposable infrastructure, 17/17, and the global-error check option A, 6/6 (step 2) |

**Permanent real-API integration tests (reviewed for the closure):** `frontend/tests/e2e/integration/real-api-*.spec.ts` and `support/real-api.ts`.
- **Isolated:** they run only against disposable test infrastructure (a throwaway database with fake accounts, a throwaway JWT key and Data Protection certificate), documented in `frontend/README.md` and in the support module.
- **Repeatable:** a second complete run passed (the role mapping is restored; each TOTP time step is used once, also across runs; at most one wrong code per run, so the lockout is never reached).
- **No secrets in source or documentation:** account data come only from the file named by `LP_IT_ACCOUNTS` at run time; no credential, TOTP secret, recovery code, token or temporary account data is in the repository (the only literals are a deliberately unknown address and a dummy password for the generic-failure test). The temporary files of the S2.8 run were deleted.
- **Skips:** without `LP_IT_ACCOUNTS` the 9 authenticated tests skip by design and the 8 anonymous checks run (`frontend/README.md`).
- **One worker:** `playwright.api.config.ts` (`workers: 1`) and `frontend/README.md`: the real API's rate limits and TOTP replay protection stay on.
- **Known limitation (not closure-blocking):** the session test ends the first other session in the list and relies on the list showing the newest session first; on a long-lived disposable database with many earlier sessions it could pick an older one. Giving the second browser context a distinct user agent and selecting by it would remove that dependency (a future test hardening).

**Final evidence (accepted):** backend `dotnet test` 1,348 passed (S2.7 step 1; no backend code change since, `dotnet build -warnaserror` 0 warnings); frontend `test:unit` 289 passed; full `test:e2e` 784 total, 779 passed, 0 failed, 5 known conditional skips (S2.7 step 3, enforced CSP); `test:e2e:csp-rollback` 6 passed; real-API `test:e2e:api` 17 passed (8 passed, 9 skipped without accounts); global error option A 6/6; root `npm run check` exit 0; documentation links 0 problems.

**Outstanding after the S2 closure (explicitly preserved):**
- M2 (`20261112115626_Identity_TwoFactor`) has **NOT** been applied to the owner's original local `learning_platform` database (only to disposable test databases). Applying it needs a separate explicit approval with verified backups before and after (S2.5-12).
- **No real SuperAdmin 2FA enrollment** has occurred (only fake test SuperAdmins in disposable databases). Enrollment needs M2 locally, a separate approval, and is done by the owner.
- **Production deployment and rollout are NOT approved.**
- HTTPS at the edge, Cloudflare compatibility, the trusted-proxy model (G3), HSTS sources (G4), the single-host same-origin layout (G1), `upgrade-insecure-requests`, every header exactly once through the edge and the real client IP remain in the separate **Deployment Readiness** milestone (not started; separate approval).
- **No production readiness claim may be made.**

#### S2.8: real-API verification and S2 closure (SZ-08; completed 2026-11-13; S2 closed)

- **Step 1 (2026-11-13):** read-only production-readiness assessment and verification plan (prioritized checklist, evidence, local/staging/production split, approval gates). Findings: no deployment artifacts or staging exist; the production URL layout was described inconsistently (G1); client IP behind Cloudflare (G3); HSTS source (G4); no production configuration checklist (G6).
- **Approved architectural decisions (owner, 2026-11-13):**
  - **G1:** single host: frontend `https://<domain>`, API `https://<domain>/api/...` (confirms S1.7 and D-D); the domain stays undecided until deployment; cookies host-only.
  - **G3:** Cloudflare → origin reverse proxy → API; the origin proxy accepts only Cloudflare sources and overwrites `X-Forwarded-For` from the verified `CF-Connecting-IP`; the API trusts only the origin proxy; direct origin access blocked or securely controlled.
  - **G4:** one HSTS source per response: `/api/*` keeps the API's HSTS, the edge supplies HSTS for frontend routes, never duplicated; value `max-age=31536000` without `includeSubDomains` or `preload`.
  - **Global-error verification:** option A (a disposable copy of the frontend source with a temporary root-layout failure, production build, stub API; the real source is never modified or deployed).
  - **S2 closure:** S2 may close after successful local real-API verification and the required local checks; HTTPS edge, Cloudflare, staging and production verification move to a separate **Deployment Readiness** milestone; production deployment stays unapproved until those checks pass and the owner explicitly approves it.
- **Documentation corrections (G1, G3, G4, G6; done 2026-11-13; no runtime change):** `docs/architecture/system-overview.md` §7.1 (single host instead of `www.`/`api.`; the stale local API port 5080 corrected to 15080) and new §7.6 (decisions, production configuration checklist, not-yet-implemented deployment requirements, checks that need staging or production); the `AuthCookieOptions.Domain` comment (`backend/src/LearningPlatform.API/Common/Security/Authentication/AuthCookieOptions.cs`, comment only); frontend-architecture §5.1; security-zone §5.7 and §5.12; NEXT_STEPS C16; this file.
- **Not implemented (Deployment Readiness milestone, separate approval):** Dockerfiles, the origin reverse proxy (routing, Cloudflare-only ingress, forwarding-header rules, edge HSTS for frontend routes), staging, blocking direct origin access.
- **Still requires staging or production (Deployment Readiness):** HTTPS at the edge, HSTS exactly once, Cloudflare features and headers, real client IP, every header exactly once, the deployed CSP and the rollback drill (staging only), then `upgrade-insecure-requests`.
- **Unchanged:** M2 is not applied to the local database; no real SuperAdmin enrollment; deployment and rollout not approved. M2 needs a separate explicit approval with verified backups before and after (S2.5-12); enrollment needs a separate approval and is done by the owner.
- **Next (awaiting approval):** step 2, local real-API verification without 2FA and the global-error check (option A).
- **Step 2 (2026-11-13): local real-API verification on DISPOSABLE infrastructure (accepted 2026-11-13; S2 closed).**
  - **Infrastructure:** new throwaway containers only: `lp-s28-verify-postgres` (`postgres:18.6-alpine`, `127.0.0.1:55432`, database `lp_s28_verify`, in-memory storage) and `lp-s28-verify-redis` (`redis:8.10.3-alpine`, `127.0.0.1:56379`, in-memory, no persistence); no Docker volume created. The original `learning_platform` database and the existing project containers and volumes were never used, changed or removed.
  - **Migrations (disposable database only, approved):** `20261104040248_Platform_AddLanguagesAndSettings`, `20261105013537_Identity_Initial`, `20261105062942_Identity_SessionSecurityStamp`, `20261111173147_Identity_RolePermissions`, `20261112115626_Identity_TwoFactor` (M2). M2 is required by the current API (`identity.users.two_factor_last_time_step` is mapped and read on every sign-in). M2 is still NOT applied to the owner's local database.
  - **API:** Development environment (local HTTP), every user-secret key overridden by environment variables (throwaway JWT key and Data Protection certificate, disposable connection strings); the API process's TCP connections were checked: only ports 55432 and 56379.
  - **Fake test accounts (disposable database only):** a test SuperAdmin (bootstrap command; 2FA enrolled through the real `202 setup` → setup → enable flow with a generated secret; signed in through `verify`), one AcademicAdmin (real invitation and acceptance), and a Student and a Marketing account (invited as AcademicAdmin, role then set as test data, because Student and Marketing invitations arrive in S3/S4). No real account, credential, email, authenticator or recovery code was used; no break-glass operation.
  - **Backend:** `dotnet build -warnaserror` 0 warnings, 0 errors (the `AuthCookieOptions` comment is valid XML documentation).
  - **New permanent real-API specs:** `frontend/tests/e2e/integration/real-api-headers.spec.ts`, `real-api-roles.spec.ts`, `real-api-superadmin.spec.ts` and `support/real-api.ts`; `playwright.api.config.ts` runs one worker. Results: **17 passed** with the disposable accounts (5 existing anonymous + 12 new; a second complete run also passed, so the suite is repeatable); without `LP_IT_ACCOUNTS`: 8 passed, 9 skipped by design.
  - **Covered:** the generic invalid-credentials answer; Student, Marketing and AcademicAdmin panels and panel guards; `403 auth.forbidden` on admin APIs for Student and AcademicAdmin (API headers checked on the 403s); the localized 404 page on permission-gated pages (HTTP 200 with streaming, decision P1); session listing and ending another device's session (that device must sign in again); the SuperAdmin second step (no session before it; one wrong code refused; a correct code signs in); Roles & Permissions editing through the real API (restored afterwards); the Audit log with the action filter and the detail sheet on real events; the Security page with sessions and the recovery-codes card; API headers exactly once (200, 401, 403 Origin, 403 CSRF, 404, health, CSRF endpoint; no HSTS over HTTP in Development, as designed); frontend headers exactly once with the enforced CSP and the real API origin (`connect-src 'self' http://localhost:15080`), no Report-Only header; zero CSP violations in every flow.
  - **Not covered here (and why):** 429 and 500 on the real API (they would disturb the shared rate limits or need a fault; covered by the backend integration tests); recovery-code sign-in and regeneration and password changes (they would change the disposable credentials between runs; covered by the stub e2e and backend tests); HSTS (needs HTTPS outside Development); the production single-host layout (the local setup is cross-origin; Deployment Readiness).
  - **Global error (option A):** 6/6 passed earlier in this step (reported separately).


#### S2.7 step 4: documentation and acceptance review; S2.7 completed (2026-11-13)

- **Acceptance:** step 1 (API security headers, CORP follow-up) accepted 2026-11-13; step 2 (frontend CSP Report-Only, with its review corrections) accepted 2026-11-13; step 3 (frontend CSP enforcement) accepted 2026-11-13 on the reported results (`test:unit` 289 passed; full `test:e2e` 784 total, 779 passed, 0 failed, 5 skipped; `test:e2e:csp-rollback` 6 passed; root `npm run check` exit 0).
- **S2.7 scope (security-zone §2d) satisfied:** full Content-Security-Policy on the API (step 1, §5.12) and the frontend (enforced since step 3, frontend-architecture §5.8); security hardening (API `Permissions-Policy`, CORP `same-site`, explicit HSTS, Development-only Swagger exception); the recorded `Cache-Control: no-store` gap on responses produced before the controller action closed (step 1).
- **Documentation review (step 4):** the documented policies were compared with the code and match verbatim: the enforced and the rollback/Report-Only frontend policies (`frontend/src/config/security-headers.ts`) in frontend-architecture §5.8 and this file; the API CSP, `Permissions-Policy` and CORP (`SecurityHeadersMiddleware.cs`) in security-zone §5.12. Development behaviour (Report-Only, `'unsafe-eval'` only for the development server phase), the rollback procedure (`FRONTEND_CSP_MODE=report-only`, rebuild and redeploy; `.env.example`), the accepted residual risks (`'unsafe-inline'` scripts and styles, D1/D2) and the S2.8 carry-over items are documented in frontend-architecture §5.8, security-zone §5.12 and this file. Inconsistencies found and corrected (documentation only): stale "in progress / awaiting / later step" status lines (security-zone status header, §5.11, §5.12, §8, §2d open items; module-roadmap; NEXT_STEPS; frontend-architecture §5.8; this file), the step 2 test description of `csp.spec.ts` (it tests enforcement since step 3), and the missing `npm run test:e2e:csp-rollback` entry in `frontend/README.md`. No application code or security policy was changed in step 4.
- **Carried over to S2.8 (not S2.7 blockers):** verify HTTPS at the deployment edge, then reassess `upgrade-insecure-requests`; verify the real production response headers through Cloudflare (no script injection or HTML rewriting such as Rocket Loader, Zaraz or Web Analytics auto-injection; no CSP header added at the edge; every header exactly once); verify the real same-origin API origin (D-D); frontend HSTS at the edge (D4); the root `app/global-error.tsx` under a real root failure (functional check); no production CSP violation telemetry (D3, a later decision).
- **S2.7 is completed (2026-11-13).** S2 is not complete: S2.8 (real-API verification and S2 closure) has not started and needs separate explicit approval. M2 is still not applied locally; no real SuperAdmin enrollment; nothing deployed.

#### S2.7 step 3: frontend CSP enforcement (SZ-08; accepted 2026-11-13)

- **Owner decisions (2026-11-13):** D-A one complete enforced CSP replaces the frame-ancestors-only header, no Report-Only header when enforcing; D-B build-time, server-only rollback switch `FRONTEND_CSP_MODE` (default enforce; `report-only`; anything else fails the build); D-C the development server stays Report-Only; D-D same-origin production topology (one public host, API under `/api`), no hard-coded domain.
- **Production header (enforced, the only CSP):** `default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self'; font-src 'self'; connect-src 'self' <API origin>; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'; manifest-src 'self'; worker-src 'none'`; plus `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`. No Report-Only header, no nonce, no `upgrade-insecure-requests`.
- **Rollback (`FRONTEND_CSP_MODE=report-only`, rebuild and redeploy):** exactly the accepted step 2 headers: `Content-Security-Policy: frame-ancestors 'none'` and the full policy (without `frame-ancestors`) as `Content-Security-Policy-Report-Only`. Documented in `.env.example` (commented out) and frontend-architecture §5.8.
- **Carry-over L1/L2:** `tests/unit/next-config.spec.ts` tests the real `next.config.ts` default export per phase (no `'unsafe-eval'` for `PHASE_PRODUCTION_BUILD` with `NODE_ENV=development`; `PHASE_DEVELOPMENT_SERVER` Report-Only with `'unsafe-eval'`); the Tests summary row updated and the earlier step 2 counts labelled as pre-correction results.
- **Enforcement proven to block:** a `data:` image (not loaded), `eval` (`EvalError`), a `fetch` to another origin (`TypeError`, no request sent), an `<object>`, a `<base>` (base URL unchanged), a form post to another origin (no navigation, no request) and framing by another origin (the framed document never loads) are all blocked and reported with disposition `enforce`. Every legitimate flow from step 2 runs under enforcement without violations (bn/en, desktop/mobile), and the whole e2e suite runs with the policy enforced.
- **Files:** `frontend/src/config/security-headers.ts`, `frontend/next.config.ts`, `frontend/tests/unit/security-headers.spec.ts`, new `frontend/tests/unit/next-config.spec.ts`, `frontend/tests/e2e/csp.spec.ts`, `frontend/tests/e2e/proxy.spec.ts`, new `frontend/playwright.csp-rollback.config.ts` and `frontend/tests/e2e-csp-rollback/csp-rollback.spec.ts`, `frontend/scripts/ports.mjs` (rollback test ports 15410/15490), `frontend/package.json` (script `test:e2e:csp-rollback`; no dependency change), `.env.example` (documented switch); docs frontend-architecture §5.8, security-zone §5.12, this file.
- **Verification (accepted 2026-11-13):** `test:unit` **289 passed**; CSP and proxy specs under enforcement; full `test:e2e` (2 workers) **784 total: 779 passed, 0 failed, 5 skipped (the known conditional skips)**; `test:e2e:csp-rollback` **6 passed** (desktop and mobile); root `npm run check` **exit 0 (backend build 0 warnings, Prettier, i18n 493 keys, ESLint, typecheck)**; documentation links checked.
- **Open for S2.8 (deployment assumptions):** HTTPS at the edge and then `upgrade-insecure-requests`; the real production response headers through Cloudflare (no script injection or HTML rewriting, no CSP added at the edge, no duplicates); the real same-origin API origin; no production violation telemetry (no report endpoint, D3). Accepted residual risks: `'unsafe-inline'` scripts and styles (D1, D2).

#### S2.7 step 2: frontend CSP in Report-Only (SZ-08; accepted 2026-11-13; the final accepted results are those after the review corrections below)

- **Scope (approved 2026-11-13):** the frontend Content Security Policy as `Content-Security-Policy-Report-Only` only (D1 option B, D2, D3). Not enforced; the enforced frontend CSP stays `frame-ancestors 'none'`. No backend change.
- **Policy (production build):** `default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self'; font-src 'self'; connect-src 'self' <API origin>; object-src 'none'; base-uri 'none'; form-action 'self'; manifest-src 'self'; worker-src 'none'`. `frame-ancestors` is left out of Report-Only (browsers ignore it there); `upgrade-insecure-requests` is in no form (review M1). `connect-src`: the origin of `NEXT_PUBLIC_API_BASE_URL` (`'self'` only without a valid one); development adds `'unsafe-eval'`. Details: frontend-architecture §5.8.
- **Violation found and fixed:** Zod 4's `new Function` capability probe and JIT parsers caused `script-src` `eval` reports on the login page, the panels and every page parsing API data. Fixed without weakening the policy: `src/lib/zod.ts` sets `z.config({ jitless: true })` before any schema exists, and every module imports `z` from it (10 files switched; guarded by a unit test). No other violation was found.
- **Static rendering unchanged:** 33 prerendered routes; the prerendered `bn.html` still carries the same 26 inline Next.js scripts and no nonce; `cacheComponents` untouched.
- **Files:** new `frontend/src/config/security-headers.ts`, `frontend/src/lib/zod.ts`, `frontend/tests/unit/security-headers.spec.ts`, `frontend/tests/unit/zod-jitless.spec.ts`, `frontend/tests/e2e/csp.spec.ts`; changed `frontend/next.config.ts` (builder; the outdated "same set as the API" comment corrected) and the `zod` import in `src/config/env.ts`, `src/config/env.server.ts`, `src/features/account/schemas.ts`, `src/features/account/components/recovery-codes-form.tsx`, `src/features/audit/schemas.ts`, `src/features/auth/schemas/{login,password,two-factor}.ts`, `src/features/roles/schemas.ts`, `src/services/two-factor.ts`; docs frontend-architecture §5.8, security-zone §5.12, this file.
- **Verification (pre-correction results, before the step 2 review corrections):** `test:unit` **226 passed** (21 new); CSP e2e spec 24 of 24 (bn/en × desktop/mobile) with zero violations and zero CSP console messages; full `test:e2e` (2 workers) **746 total: 741 passed, 0 failed, 5 skipped (the known conditional skips)**; root `npm run check` **exit 0 (backend build 0 warnings, Prettier, i18n 493 keys, ESLint, typecheck)**.
- **Risks / open:** `'unsafe-inline'` scripts and styles remain (accepted D1/D2); a Next.js or library upgrade can add new inline/eval behavior (the CSP e2e spec catches it); Cloudflare must not inject scripts or rewrite HTML (S2.8); the real API origin is checked only in S2.8.

- **Independent review (2026-11-13) and approved corrections (done 2026-11-13; accepted with step 2 on 2026-11-13; final independent review PASS WITH NON-BLOCKING FINDINGS, its L1/L2 fixed in step 3):** no Critical or High findings.
  - **M1:** `upgrade-insecure-requests` removed from every form of the policy (owner decision: HTTPS at the edge and API HSTS; reassess in S2.8).
  - **L1:** strict API URL validation (http/https, no credentials/query/fragment, DNS hostname or bracketed IPv6, optional port; no separators, quotes, commas, wildcards, whitespace or control characters, also not percent-encoded); a configured but invalid `NEXT_PUBLIC_API_BASE_URL` fails the build (`InvalidApiBaseUrlError`, verified by loading `next.config.ts`); `'self'` fallback only when unset or empty.
  - **L2:** `next.config.ts` exports a function of the Next.js phase; `'unsafe-eval'` only for `PHASE_DEVELOPMENT_SERVER`, never by `NODE_ENV`.
  - **L3:** permanent `script-src` `eval` positive control (a same-origin probe script loaded by the page; scripts injected by Playwright itself are exempt from the page CSP) next to the `img-src` control; the Report-Only policy pinned literally in the unit and e2e tests.
  - **L4:** the Zod guard also catches side-effect and dynamic imports, `require`, `zod/compile`, `z.compile`, `z.withParser` (bracket and destructured forms included), with regression cases.
  - **`base-uri 'none'`** (was `'self'`).
  - **I2 coverage:** forgot password, password reset, invitation acceptance, language switching, sign-out, session-ended login state, sessions confirmation dialog, roles editing and saving, audit filters, `/dev/health`, the root global-error document; bn and en, desktop and mobile. Zero violations.
  - **Limitation:** the bilingual `app/global-error.tsx` cannot be rendered by a test without a hook in application code (none added); the test loads this build's prerendered root-error document (`_global-error.html`, Next.js's own) under the real headers instead.
  - **Files (corrections):** `frontend/src/config/security-headers.ts`, `frontend/next.config.ts`, `frontend/tests/unit/security-headers.spec.ts`, `frontend/tests/unit/zod-jitless.spec.ts`, `frontend/tests/e2e/csp.spec.ts`; docs frontend-architecture §5.8, security-zone §5.12, this file.
  - **Verification:** `test:unit` **267 passed**; CSP e2e spec **52 of 52** (desktop and mobile); full `test:e2e` (2 workers) **774 total: 769 passed, 0 failed, 5 skipped (the known conditional skips)**; root `npm run check` **exit 0 (backend build 0 warnings, Prettier, i18n 493 keys, ESLint, typecheck)**; documentation links checked.

#### S2.7 step 1: API security headers (SZ-08; accepted 2026-11-13, including the CORP follow-up)

- **Approved decisions (2026-11-13):** D1 option B for the later frontend step; D2 inline styles accepted; D3 browser-test Report-Only verification, no report endpoint; D4 API HSTS one year, no `includeSubDomains`/`preload`, frontend HSTS at the edge (S2.8); D5 `Permissions-Policy` for camera, microphone, geolocation and USB (payment not restricted), COOP/CORP only after an inspection; D6 Development-only Swagger exception; D7 default `no-store` on all API responses; D8 controller-level `no-store` kept.
- **Implemented (API only):** the strict API CSP, `Permissions-Policy`, the central default `Cache-Control: no-store` (closes the S2.3 gap on responses produced before the controller action), explicit HSTS options, and the Development-only Swagger UI policy. Values and rules: security-zone §5.12.
- **Files:** `backend/src/LearningPlatform.API/Common/Security/SecurityHeadersMiddleware.cs`, `Common/Extensions/WebApplicationExtensions.cs`, `Common/Extensions/ServiceCollectionExtensions.cs`; tests `backend/tests/LearningPlatform.IntegrationTests/Platform/SecurityHeadersTests.cs` (rewritten and extended) and `Security/SecurityHeadersWithSessionTests.cs` (new).
- **COOP/CORP (inspected, not implemented):** `Cross-Origin-Opener-Policy` only affects documents opened in a browsing context; the API serves JSON (and Swagger UI in Development only), so it would protect nothing. `Cross-Origin-Resource-Policy: same-site` is compatible with every current caller (the frontend's credentialed CORS `fetch` is not subject to CORP; the Next.js server is not a browser; local development uses `localhost` ports, which are same-site; production is planned as one host), but its only effect would be to block other sites from embedding API responses as `no-cors` resources. Recommendation: add `Cross-Origin-Resource-Policy: same-site` as low-risk defence in depth after the owner approves it; leave COOP to the frontend step. Uncertainty: a future deployment on a different site would need `cross-origin` or CORS-only access.
- **Verification:** backend build 0 warnings, 0 errors; `dotnet test` **1,348 passed, 0 failed, 0 skipped** (555 unit + 793 integration; 17 new). No frontend, database, Worker or Git operation.
- **CORP follow-up (approved and done 2026-11-13):** `Cross-Origin-Resource-Policy: same-site` added centrally in `SecurityHeadersMiddleware`, exactly once on every response type already covered (200, 204, both automatic 400s, 401, Origin/CSRF/authorization 403, 404, 429, 500, 503, CSRF token endpoint) and on every Development Swagger UI asset. Deployment constraint recorded in security-zone §5.12: reassess it if the frontend and the API move to different sites. The Swagger UI page keeps `Cache-Control: max-age=0, private` (Swagger documentation resources only, never Production; ordinary API responses are `no-store`). Backend build 0 warnings; `dotnet test` **1,348 passed, 0 failed, 0 skipped** (555 unit + 793 integration).
- **Remaining:** the owner's review; the frontend steps of S2.7 (separate approval); `frontend/next.config.ts` still documents "the same set as the API" for its 4 minimal headers, which is corrected in the frontend step.

#### S2.5c: SuperAdmin 2FA frontend (SZ-08; completed and accepted 2026-11-13)

- **Naming:** S2.5c is the 2FA frontend that security-zone §2d plans as **S2.6**, pulled forward by the owner's instruction (2026-11-12); the §2d table is kept as approved. It also covers the regenerated `schema.ts` that S2.5b had left to S2.5c.
- **Status, precisely:** **completed and accepted by the owner on 2026-11-13**, on frontend verification against the **test-only stub API** (which mirrors the S2.5b contract). **Not tested with the real API or a real SuperAdmin.** **M2 is not applied to the owner's local database.** **No real enrollment, no rollout.** Backend, database, Worker and Git untouched.
- **Contracts used (S2.5b, unchanged):** `POST /auth/login` (`200` `/me` or `202 {step: verify|setup, expiresAt}` + HttpOnly `lp_2fa`), `POST /auth/2fa/verify {code | recoveryCode}`, `POST /me/2fa/setup`, `POST /me/2fa/enable {code}`, `POST /me/2fa/recovery-codes {password, code}`; errors `auth.two_factor_invalid`, `auth.two_factor_challenge_invalid`, `auth.password_incorrect`, `429 rate_limit.exceeded`, `validation.failed`.
- **Flows:** second sign-in step (TOTP or recovery code) and the mandatory enrollment (QR + key → first code → recovery codes shown once → sign in again) inside the login page, in component state only (nothing in the URL); local and server-side expiry with "Back to log in"; recovery-code regeneration on `/admin/security` for SuperAdmin (password + code; old codes invalidated). Details: [frontend-architecture.md §5.7](docs/architecture/frontend-architecture.md#57-superadmin-two-factor-authentication-s25c).
- **QR:** `qrcode-generator` **1.4.4** (MIT, zero dependencies, own typings), the only new dependency; the matrix is computed in the browser and drawn by React as one SVG path (no network, image service, data URL or `innerHTML`).
- **Schema:** `frontend/src/lib/api/schema.ts` regenerated with the isolated procedure (Development API with process-only overrides pointing PostgreSQL and Redis at unreachable addresses; 0 database/Redis connections; stopped immediately, port free). Limitation: the previous `schema.ts` was not copied first, so "additions only" is checked by review of the 2FA paths and schemas, not by a hash-proven diff.
- **Files (frontend only):** new `services/two-factor.ts`, `features/auth/schemas/two-factor.ts`, `features/auth/lib/two-factor-error.ts`, `features/auth/components/two-factor/{qr-code, recovery-codes-list, two-factor-expired, two-factor-verify, two-factor-setup}.tsx`, `features/account/components/recovery-codes-form.tsx`, `tests/unit/two-factor.spec.ts`, `tests/e2e/two-factor.spec.ts`, `tests/e2e/support/totp.ts`; changed `services/auth.ts` (`LoginOutcome`), `lib/auth/constants.ts`, `lib/auth/browser-auth.ts` (token dropped after verify and enable), `features/auth/components/login-form.tsx`, `features/account/components/security-page.tsx`, `lib/api/schema.ts`, `messages/{bn,en}/{auth,account}.json`, `package.json`/`package-lock.json`, the stub API and its helpers (`stub-api.mjs`, `stub.ts`), `tests/e2e/auth.spec.ts` (SuperAdmin completes the second step).
- **Verification:** frontend `test:unit` **190 passed** (17 new); `test:e2e` **669 passed, 0 failed, 5 skipped (the existing conditional skips); 52 of them new (`two-factor.spec.ts`: 13 tests, both languages, desktop and mobile)**; typecheck, ESLint and Prettier clean; root `npm run check` **exit 0 (backend build 0 warnings, Prettier, i18n 490 keys, ESLint, typecheck)**. Accessibility and layout checked in the e2e tests: focus at every stage and back to the field after a rejected code, keyboard-only enrollment, `role` alert/status/note, 360 px without horizontal scrolling, no text of the other language, no secrets in URL, history state, storage, script-readable cookies, console or other hosts.
- **Known limitations:** the stub is a mirror, not the API (cookie `Secure`, the real lockout duration and audit events are not exercised); no real authenticator app was used (codes computed in the tests); the copy-to-clipboard button is not exercised in the browser tests; the S2.4 audit page still shows the new 2FA audit actions as raw codes (labels not part of this step); the rate limit stays the interim S2.5 policy.

- **Independent read-only review (2026-11-12) and corrections (approved, done 2026-11-12; addressed and accepted with S2.5c on 2026-11-13):** no Critical or High findings.
  - **M1:** sensitive values no longer stay in TanStack Query's MutationCache. Every mutation carrying a password, code, recovery code, the secret or the URI uses `gcTime: 0` (`features/auth/lib/sensitive-mutation.ts`) and is `reset()` as soon as its answer is consumed (the sign-in at the `202`, which also clears the password field; every rejected code; the setup, enable and regeneration answers); unmounting detaches it. Verified on the actual TanStack lifecycle (5.104.5): `gcTime: 0` alone does not remove a mutation a mounted observer still points at; `reset()` does.
  - **M2:** the local countdown no longer compares `expiresAt` with the device clock (`features/auth/lib/challenge-timer.ts`): it starts at the `202` on `performance.now()`, capped at the 5-minute policy; unavailable or exhausted means no local end (the API's `challenge_invalid` decides). The backend lifetime is unchanged.
  - **L1:** a synchronous guard (`features/auth/lib/submit-guard.ts`) on verify, setup, enable and (same defect class) recovery-code regeneration. With the guard disabled, the four new e2e tests saw 2–3 requests instead of 1.
  - **L2:** an empty password in the regeneration form shows `auth.validation.currentPasswordRequired`; `passwordIncorrect` only for the API's rejection.
  - **L3:** after enrollment focus moves to the password field, and after saving new codes to a confirmation (`account.recoveryCodes.savedNotice`); both are announced by a live region mounted in every state.
  - **L4:** a bn/en hint next to "Copy the codes" about clipboard history and sync (the app does not claim to clear the clipboard).
  - **L5:** Bengali digits ০–৯ are converted to ASCII before validation; requests stay `^[0-9]{6}$`.
  - **Safeguards:** a provisioning URI that is not printable ASCII is refused when parsed and again before drawing (`QR_SAFE_VALUE`; a localized message, the URI never shown); on `pagehide` (and a `pageshow` from the back/forward cache) the login form and the recovery-codes card clear the step, password, codes and mutations synchronously.
  - **Tests:** new `tests/unit/two-factor-corrections.spec.ts` (15) and `tests/e2e/two-factor-corrections.spec.ts` (13 tests × 2 languages × 2 projects = 52); the old local-expiry e2e test (wall-clock based, 4 runs) was replaced. `test:unit` **205 passed**. Full `test:e2e`: first run 714 passed, 3 failed, 5 skipped (26.9 min under heavy machine load; the failures were a smoke-test timeout and two panel pages still streaming after the 5 s check, one of them a non-SuperAdmin sign-in); rerun with 4 workers **716 passed, 1 failed, 5 skipped** (722): the one failure, `two-factor.spec.ts` "a correct password alone…" on mobile, was the `/admin` page still streaming (document finished after 7.3 s, check limit 5 s), and that test then passed 12 of 12 (desktop and mobile, 3 repeats each). Root `npm run check` exit 0; i18n 493 keys; documentation links 0 problems.
  - **Limitations:** stub API only (no real API, no real SuperAdmin); the back/forward cache path is exercised with a synthetic `pagehide` and a real navigation, but whether headless Chromium actually cached the page is not asserted; in-memory copies outside TanStack Query and React (for example the browser's own input or network buffers) cannot be inspected from the page; the e2e suite is load-sensitive on this machine (panel streaming time).

- **Final verification (2026-11-12/13) and acceptance (2026-11-13):** one complete `test:e2e` run with 2 workers and no source, test, configuration or documentation change: **722 total, 717 passed, 0 failed, 5 skipped** (the known conditional skips: `smoke.spec.ts` drawer and link-target tests, `i18n-content.spec.ts`, and the two mobile variants of the partly-typed-date test in `audit-log.spec.ts`). With `test:unit` 205 passed, root `npm run check` passed, i18n 493 keys (bn/en parity) and 149 documentation links without problems, **the owner accepted S2.5c on 2026-11-13**, including the review findings M1, M2, L1–L5 and the two safeguards.
- **Still true after acceptance:** S2.5c is the 2FA frontend originally planned as **S2.6** in security-zone §2d, pulled forward by the owner's instruction. It was verified against the **test-only stub API only** (not against the real API or a real SuperAdmin); **M2 is not applied to the local database**; **no real SuperAdmin enrollment and no rollout** have happened. S2.6 was delivered early through S2.5c, with no remaining implementation (owner clarification, 2026-11-13); S2.7–S2.8 remain pending on the approved roadmap; **S2 is not complete**. All security and rollout restrictions stay in force (M2, enrollment and rollout each need separate explicit approval).

#### S2.5b: SuperAdmin TOTP 2FA backend (SZ-08; completed and accepted 2026-11-12; S2.5 not completed)

- **Scope (approved 2026-11-12):** the S2.5 backend per security-zone §2d (S2.5-1 to S2.5-12). Not done in S2.5b (S2.5c, separate approval): the regenerated frontend `schema.ts`, the API and security documentation of the new endpoints; applying M2 to the owner's local database (separate approval with verified backups, S2.5-12).
- **Flow:** a correct SuperAdmin password creates **no session**: `202` with `{ step: "verify" | "setup", expiresAt }` and only the HttpOnly `lp_2fa` cookie (opaque 256-bit, SHA-256 stored, 5 minutes absolute, single use with rotation on every step, bound to the security stamp; `Secure` as every auth cookie, `SameSite=Strict`, `Path=/api/v1`). `POST /api/v1/me/2fa/setup` (new 160-bit secret, shown once, kept encrypted in the rotated challenge), `POST /api/v1/me/2fa/enable` (first code; then 2FA on, every session revoked, 10 recovery codes shown once), `POST /api/v1/auth/2fa/verify` (TOTP or one recovery code; creates the `mfa_verified` session), `POST /api/v1/me/2fa/recovery-codes` (signed-in SuperAdmin; password plus TOTP; replaces all codes). Other roles sign in unchanged.
- **Security:** own RFC 6238 implementation (SHA-1, 6 digits, 30 s, exactly ±1 step, injected clock, constant-time); replay blocked by a conditional update of `identity.users.two_factor_last_time_step` on the locked user row; secret in `identity.user_tokens` only as a Data Protection payload (own purpose, existing key ring); recovery codes 80-bit, only SHA-256 stored, consumed by one conditional update; failed codes count toward the existing lockout (5 → 15 minutes); one `two-factor` rate-limit policy (10 per IP per minute) on all four endpoints; CSRF and Origin on all; `SessionValidator` and refresh refuse SuperAdmin sessions without a verified second factor or with 2FA disabled (pre-2FA sessions stop working); a password change keeps the replacement session verified.
- **Break-glass (S2.5-11):** `dotnet run --project src/LearningPlatform.API -- reset-superadmin-2fa --email <address> --confirm <address>`: command mode only (no web server, no HTTP surface), the confirmation must repeat the email exactly, arguments only from the command line; one transaction disables 2FA, removes secret, codes and replay marker, renews the stamp, supersedes challenges, revokes every session, and audits `identity.superadmin_two_factor_reset` (source `break_glass_cli`). Exit codes 0/1/2/3/4. Tested in process and as a real child process; **not run against the owner's database**.
- **Audit actions (new; S2.4's page shows them raw until S2.6 adds labels):** `auth.two_factor_required`, `auth.two_factor_failed`, `auth.two_factor_setup_started`, `auth.two_factor_enabled`, `auth.recovery_code_used`, `auth.recovery_codes_regenerated`, `identity.superadmin_two_factor_reset`; `auth.sign_in` with method `pwd+totp` / `pwd+recovery_code`; `auth.lockout` with source `failed_two_factor`. New error codes `auth.two_factor_invalid`, `auth.two_factor_challenge_invalid` (bn/en).
- **Migration M2 `20261112115626_Identity_TwoFactor` (additive):** column `identity.users.two_factor_last_time_step` (nullable), tables `identity.two_factor_challenges` (purpose, hash-length, 5-minute lifetime and setup-only pending-secret checks; unique token hash; FK cascade) and `identity.recovery_codes` (hash-length check, unique hash, FK cascade). Generated with `dotnet ef` against an unreachable database address; verified only on disposable Testcontainers databases (up from M1 with existing rows unchanged, down, up again, idempotent script, constraints by direct SQL). **Not applied locally.**
- **Defect found and fixed during the tests:** Identity's `UserManager.UpdateAsync` writes every column of the tracked user, which overwrote the step recorded by the conditional replay update; the tracked entity now carries the same value.
- **Decisions taken within §2d (for review):** `202` + body for the challenge (not an error); single-use enforced by rotation (a still unfinished step gets a fresh value with the same absolute expiry); the rate limit of the not-yet-decided endpoints (setup, enable, regeneration) is the same policy as verification (§2d had left it open); the three challenge-based endpoints are on the anonymous allowlist (no session exists before the second factor; they accept only the purpose-bound challenge); `amr` = `mfa` for SuperAdmin sessions; `last_login_at` is still recorded at the password check (unchanged S1 behaviour).
- **Verification:** backend build 0 warnings, 0 errors; `dotnet test` **1,325 passed, 0 skipped** (555 unit + 770 integration); root `npm run check` exit 0. Local database, real SuperAdmin, API, frontend, Worker and Git untouched.
- **Independent security review (2026-11-12) and corrections (approved, done 2026-11-12):**
  - **H1 (High):** a correct SuperAdmin password no longer clears the failure count before the second factor (`PasswordSignInService`); alternating sign-ins and wrong codes reach the lockout after 5 failures in total. Cleared only after a completed verification or enrollment.
  - **M1:** for SuperAdmin, `last_login_at` is recorded only after a successful TOTP or recovery-code verification (`VerifyTwoFactorHandler`); other roles unchanged.
  - **L1:** a rotation with less than 1 second of the original absolute expiry left ends with `400 auth.two_factor_challenge_invalid` instead of an error (verify, setup, enable).
  - **L2:** challenge-based failures carry no actor (entity only), like `auth.sign_in_failed`; regeneration failures keep the signed-in owner as actor.
  - **L3:** an undecryptable stored secret is `secret_unavailable`: fails closed, not counted toward lockout, logged server-side with the user id only; recovery codes and break-glass still work. The server log line is in the code but **not directly asserted by a test** (the tests cover the response, the unchanged failure count, the audit reason and the recovery path).
  - Regression tests: 6 new (`TwoFactorTests`: H1 lockout across sign-ins, H1 reset after success, M1, L1 with a frozen clock, L2, L3). Backend `dotnet test` **1,331 passed, 0 skipped** (555 unit + 776 integration); build 0 warnings; root `npm run check` exit 0. No schema or migration change.
- **Accepted by the owner on 2026-11-12** on this evidence. Not done: M2 applied to the owner's local database (tested on disposable databases only), a real SuperAdmin enrollment, any production-like rollout, and S2.5c (not started; separate explicit approval).
- **Owner decisions (2026-11-12):** the shared `two-factor` rate limit (10 per IP per minute, per API instance, all four endpoints) is the **interim S2.5 policy**, to be reviewed later (not distributed limiting). **Rollout:** M2 is not applied to the owner's local database and the real SuperAdmin is not enrolled before S2.6 is completed and the rollout is separately approved.

#### S2.4: Admin › Audit log page (SZ-07; completed and accepted 2026-11-12)

- **Scope (approved 2026-11-12):** the read-only frontend for the S2.3 API, `/admin/audit-logs`. No backend, contract, schema or database change; `schema.ts` unchanged (no contract defect found).
- **Access:** page and metadata call `requirePermission("admin", "audit.read")` (SuperAdmin only, as S2.2 D3); AcademicAdmin gets the localized 404 page and nothing is fetched; Student and Marketing go to their panels. The "Audit log" menu item is shown only with `audit.read`.
- **Features:** filters (action from the 20 known codes, outcome, user id, affected item type `user`/`role` and id, UTC date range with inclusive whole days), validated like the API before sending; the summary list (table from 768 px, cards below), newest first, times in UTC; cursor paging (Previous/Next with the opaque `nextCursor`, page sizes 20/50/100, restart at page 1 on filter or size change, `audit.cursor_invalid` offers the first page); a modal detail sheet with every approved field and the JSON as returned; loading, empty (with and without filters), error and retry states; malformed answers are `client.invalid_response` (not retried). Read-only: no edit, delete, export or bulk action.
- **Localization (D5):** new `audit` namespace (`bn`, `en`): page, filters, validation, list, paging, states, detail, **all 20 action codes**, outcomes, entity types; roles reuse `auth.roles`; nav label `navigation.panels.audit`. Unknown codes are shown raw with `translate="no"` and `lang="en"`. "UTC" stays Latin on Bangla pages (allow-listed for this page in the e2e language check). Bangla texts are drafts (as all `bn` texts).
- **Accessibility:** full-strength focus rings on the page's controls (as S2.2d); outcome badges use the outline style with a colored icon, because the shared tinted success/destructive badges measure about 4.3:1 in the light theme; focus returns to the "Details" button when the sheet closes; focus moves to the results heading on a page change, with a polite status.
- **Files:** `src/app/[locale]/admin/audit-logs/page.tsx`; `src/features/audit/{api,queries,schemas,labels,pagination}.ts` and `components/{audit-log-page,audit-filters,audit-log-list,audit-log-detail,audit-values}.tsx`; `messages/{bn,en}/audit.json`; modified `src/config/navigation.ts`, `src/lib/auth/permissions.ts`, `src/i18n/request.ts`, `messages/{bn,en}/navigation.json`. Tests: `tests/unit/audit-log.spec.ts` (19), `tests/e2e/audit-log.spec.ts` and `audit-log-a11y.spec.ts` (62 × desktop/mobile = 124), `tests/e2e/support/{audit,a11y}.ts`; the test-only stub API mirrors the S2.3 audit contract (`stub-api.mjs`, `stub.ts`, `i18n.ts`, `page-texts.ts`). Docs: `frontend-architecture.md` §5.6, `security-zone.md` §9 and the SZ-07 row, `frontend/README.md`, `frontend/messages/README.md`.
- **Verification:** root `npm run check` exit 0 (backend build 0 warnings, Prettier, `i18n:check` 9 namespaces and 432 keys, ESLint, typecheck); `test:unit` **171 passed**; `test:e2e` (stub API, production build) **609 passed, 3 skipped** (existing conditional skips), layouts at 360/390/768/1024/1280 px in both languages, text and focus contrast in light and dark. Backend, database, Worker and Git untouched.
- **Review corrections C1–C4 (approved and done 2026-11-12, frontend only):** C1 the inclusive `to` bound is `T23:59:59.9999999Z` (was `.999Z`, which left out an event's last half millisecond of the day); C2 a date the browser could not read (`validity.badInput`) shows `dateInvalid` and is not applied as "no filter"; C3 focus returns to the exact clicked "Details" button (`event.currentTarget`), also where clicks do not focus buttons (Safari, Firefox on macOS); C4 one page-summary `role="status"` stays mounted across loading and results. Verified: `test:unit` **173 passed**; `test:e2e` **617 passed, 5 skipped** (the 3 existing conditional skips, plus the partly-typed-date test on the mobile project, where touch date pickers cannot hold a partial date); root `npm run check` exit 0.
- **D6 real-API verification (approved option 2: owner-performed browser checks, 2026-11-12): PASS.** Preflight (read-only): both containers healthy, `learning_platform` on PostgreSQL 18.6 at 5433, 4 migrations, 1 active SuperAdmin, post-M1 backup hash verified (no fresh backup required by the procedure). Claude started the API (Development, the real User Secrets; "Permission catalog verified" at startup) and the frontend (`npm run web`, 15300). The owner signed in with the existing SuperAdmin in their own browser (Bangla, the stored preference), checked the list, the filters, the page sizes and the detail panel, and signed out. The password was never handled by Claude; no browser automation, screenshots or recordings.
  - **API log:** sign-in 200, sign-out 204; 18 list and 4 detail reads, all 200; no 4xx or 5xx during the session (the one 401 was Claude's anonymous pre-check); no exceptions or warnings.
  - **Database (SELECT only):** the 10 existing audit rows unchanged (ids and per-row content hashes); 2 rows appended (`auth.sign_in`, `auth.sign_out`); 1 new session (ended), 1 new refresh token, `last_login_at` updated. Users, account tokens (invitations), the permission catalog and role permissions (0) unchanged; migrations, columns and indexes unchanged (hashes).
  - **Shutdown:** API and frontend stopped cleanly ("Application is shutting down..." logged), ports 15080 and 15300 released, no project process left; the Worker was never started; PostgreSQL and Redis left running. No Git operations, no source or configuration changes.
- **D6 limitations (not resolved; covered by the stub-API browser tests):** real cursor paging was not exercised (only 12 audit events, fewer than the smallest page size of 20); focus restoration was not verified by the owner on the real system; English was not checked against the real API (switching the language writes the stored preference); no real not-found or error detail response was triggered.
- **S2.4 is completed and accepted (2026-11-12),** including C1–C4 and D6.

#### S2.3: Audit Log Read API (SZ-07; completed and accepted 2026-11-12)

- **Approved decisions applied:** D1 (SuperAdmin-only, non-delegable `audit.read`; list without IP, user agent, correlation id, `changes`, `metadata`; detail with all fields; email masking on output; actors by id and role; no read auditing; no export), D2 (viewer only), D3 (audit-only cursor exception; `CLAUDE.md` §5 and `backend-architecture.md` updated), D4 (contract, order, limits, errors, `no-store`), plus the owner's integrity requirement for the cursor.
- **Endpoints:** `GET /api/v1/audit-logs` (`AuditLogPageResponse { items, nextCursor, pageSize }`) and `GET /api/v1/audit-logs/{id}` (`AuditLogDetailResponse`). `[RequirePermission(audit.read)]` plus a SuperAdmin check in both handlers. Errors: `400 validation.failed`, `400 audit.cursor_invalid`, `403 auth.forbidden`, `404 audit.log.not_found` (bilingual).
- **Paging:** keyset in the order `occurred_at DESC, id DESC` (row-value comparison plus an `occurred_at` bound). The cursor carries the last position, a SHA-256 fingerprint of all filters (not the page size) and its issue time; it is protected with ASP.NET Core Data Protection (purpose `LearningPlatform.Audit.AuditLogCursor.v1`, the existing key ring; no new secret) and valid for 24 hours.
- **Email masking:** string values inside detail `changes` and `metadata`, at any depth, with the existing `EmailMask`; keys, numbers, booleans, other text and already masked addresses are unchanged; stored rows are never changed.
- **Files:** Contracts `Audit/AuditLogContracts.cs`; Application `Audit/AuditErrorCodes.cs`, `Audit/AuditLogs/{AuditLogPersistence,AuditLogCursor,AuditEmailMasking,AuditLogQueriesHandlers}.cs`, `DependencyInjection.cs`; Infrastructure `Auditing/{AuditLogReadQueries,DataProtectionAuditCursorProtector}.cs`, `DependencyInjection.cs`; API `Controllers/V1/Audit/AuditLogsController.cs`, `Resources/ErrorMessages{,.bn}.resx`; tests: unit `Application/Audit/AuditLogTests.cs` (34), integration `Audit/AuditLogApiTests.cs` (26) and `Audit/AuditLogPerformanceTests.cs` (1); frontend `src/lib/api/schema.ts` regenerated (Option B; the only frontend change); docs `docs/api/README.md`, `docs/modules/security-zone.md` §9.
- **Verification:** backend build 0 warnings, 0 errors; `dotnet test` **1,278 passed, 0 skipped** (535 unit + 743 integration). Seeded volume (50,000 rows): every list query shape uses an existing index (`ix_audit_logs_occurred_at`, `ix_audit_logs_actor_user_id_occurred_at`, `ix_audit_logs_entity_type_entity_id`), no sequential scan, 0.07–0.29 ms; no migration needed. The `schema.ts` diff is exactly the two audit paths and three audit schemas (proven by hash: the file minus those blocks equals the previous file). Local database, Worker and Git untouched.
- **Action codes for S2.4 labels (20, as defined in the Application code today):** `auth.lockout`, `auth.other_sessions_revoked`, `auth.password_changed`, `auth.password_reset_completed`, `auth.password_reset_failed`, `auth.password_reset_requested`, `auth.refresh_token_reused`, `auth.session_revoked`, `auth.sign_in`, `auth.sign_in_failed`, `auth.sign_out`, `identity.invitation_accept_failed`, `identity.invitation_accepted`, `identity.invitation_created`, `identity.invitation_resent`, `identity.role_permissions_changed`, `identity.superadmin_bootstrap_refused`, `identity.superadmin_bootstrapped`, `identity.user_sessions_revoked`, `identity.user_status_changed`. S2.4 checks its labels against this list.

#### S2.2e: migration M1 and real-API verification (completed and accepted 2026-11-12)

- **M1 applied to the local database (2026-11-12):** `20261111173147_Identity_RolePermissions`, after a read-only readiness audit and a fresh pre-M1 backup verified by a full restore into a disposable container. Exit 0; 4 migrations; `identity.permissions` 8 rows identical to the code catalog; `identity.role_permissions` 0 rows; constraints, indexes and the generated column verified; every pre-existing table's content unchanged; no pending model changes. A post-M1 backup was taken and checked. Backups: `docs/handover/DOCKER_AND_LOCAL_ENVIRONMENT.md` §10.3.
- **API (Development, real configuration):** the startup check logged "Permission catalog verified: 8 permissions match the database"; `/health/live` and `/health/ready` 200; security headers present; no secrets in the logs. Anonymous role endpoints answered 401; cross-origin `PUT` 403 `auth.origin_invalid`.
- **Real SuperAdmin browser verification passed** (performed by the owner; page in Bangla, the stored preference, without using the language switcher): `/admin/roles` showed the real roles and catalog. The AcademicAdmin `users.read` **grant and revoke both returned HTTP 200** (complete sets `["users.read"]` and `[]`), and the reloaded page reflected each change.
- **Database afterwards:** exactly **0** role-permission mappings; all **8** permission catalog rows unchanged; the grant and revoke **audit events verified** (`identity.role_permissions_changed`, entity `role` AcademicAdmin, `added`/`removed` `users.read`, no secrets), next to the sign-in and sign-out rows. Beyond the sign-in's own session, refresh tokens and `last_login_at`, no data changed.
- **Shutdown:** API and frontend stopped gracefully ("Application is shutting down..." logged); the **Worker was never started**. **No Git operations or source-code changes** during S2.2e.
- **Covered by integration tests instead of real accounts (owner decisions P12, P13):** role-specific refusals and the signed-in CSRF refusal.
- **S2.2 is completed** (S2.2a–S2.2e completed and accepted).

#### S2 follow-ups (recorded 2026-11-12, not fixed)

- Next.js development-mode "uncached data" diagnostics: 4 messages on `/admin/roles` during S2.2e (all requests answered 200). Not investigated (owner decision).
- The shared `Button` hover state (`bg-primary/80`, white text) is about 4.1:1, below 4.5:1, app-wide.
- The app-wide default focus ring (50 % ring color) is below 3:1 on pages outside Roles & Permissions.
- Backend Bangla error messages contain Latin "SuperAdmin" (decision P11).
- M1's XML comment still says authorization does not use the tables yet (outdated since S2.1b; comment only).
- `frontend/messages/README.md`: the namespace table lacks an `account` row.
- **From S2.4 D6:** the Next.js development Issues panel showed a Runtime AbortError with a TanStack Query cancellation/unsubscription stack trace. No request failed on the server and no functional problem was seen. Not investigated; no fix made.
- **From S2.4:** the shared tinted `Badge` variants `success` and `destructive` measure about 4.3:1 (text) in the light theme, below 4.5:1, app-wide. The audit page avoids them; the shared component is unchanged.
- **For S2.7 (hardening), from the S2.3 review:** `Cache-Control: no-store` is set inside controller actions only, so responses produced before the action runs (401, 403, `400 validation.failed`, and 400 for unreadable values such as `pageSize=abc`) lack it. This affects every API controller. None of these responses contains audit data.

#### S2.2d: Roles & Permissions accessibility, layout and documentation (completed 2026-11-12, accepted)

- **Accessibility fixes** (WCAG 2.2 AA target; all in `src/features/roles/components/`): full-strength focus rings on the page's checkboxes and Save/Reset/retry buttons (the default 50 % ring measured 2.28:1 light and 2.60:1 dark, below 3:1; now about 6.3:1 and 6.6:1); scroll margin so focused buttons are never hidden by the sticky top bar; a polite status per form announcing "Saving…" and changes made elsewhere (the warning itself is no longer a second live region: the shared Alert's default `role="alert"` is overridden with `note`); SuperAdmin's read-only checkboxes are also described by the card's explanation.
- **Verified** (new `tests/e2e/roles-permissions-a11y.spec.ts`, 23 tests × desktop/mobile): focus-indicator contrast ≥ 3:1 and every text ≥ 4.5:1 (measured from rendered colors, light and dark, `bn` and `en`, with summary and error shown); focused controls never hidden or clipped (Tab and Shift+Tab at 390 and 1280 px); checkbox targets ≥ 24 × 24 px; names, groups and descriptions; announcements (saving, success, error, changed elsewhere); reduced motion; layout at 360, 390, 768, 1024 and 1280 px in both languages with every message shown (no overflow, clipping or overlap; Save/Reset usable). Reverting each fix makes these tests fail.
- **Remaining (outside this phase):** the shared `Button` primitive's hover state (`bg-primary/80`, white text) is about 4.1:1, below 4.5:1, app-wide; the shared primitives' default focus ring is the 50 % ring on other pages; screen-reader output was not verified with a real screen reader; Bangla texts remain drafts awaiting native-speaker review; the backend's Bangla error texts contain Latin "SuperAdmin" (P11).
- **Documentation:** `docs/architecture/frontend-architecture.md` (§2 feature layout, new §5.5), `docs/modules/security-zone.md` (§7, status, frontend table), `docs/modules/module-roadmap.md`, `frontend/README.md` (stub worlds and faults), `frontend/messages/README.md` (`roles` namespace).
- **Verification:** `test:unit` 152 passed; `test:e2e` 485 passed, 3 skipped (the known viewport skips); root `npm run check` exit 0. Backend, database, migrations, generated schema, packages and S2.1 untouched.
- **At the time, S2.2 was not closed:** it needed migration M1 applied locally and the real-API verification S2.2e; both were completed on 2026-11-12 (see S2.2e).

#### S2.2c: Roles & Permissions editing (completed 2026-11-12, accepted)

- **Decisions applied:** D5, P3 (React Hook Form + Zod), P6 (`beforeunload`), P7 (change summary, no dialog), P8 (reload after every save outcome); last save wins (no version contract in the API).
- **Behaviour:** one independent form per editable role (AcademicAdmin, Marketing); only delegable permissions can be toggled; SuperAdmin and Student stay read-only. Save sends the complete set in catalog order (`buildPermissionSet`, Zod mirror of the API's validation) and is enabled only when the latest roles and catalog loads succeeded, the selection differs from the server's set and the card isn't saving; double submits are ignored; the card shows `aria-busy` and "Saving…". Reset restores the latest server state. After any outcome the roles are reloaded (plus the catalog after 400/422). Network failures, 5xx and unusable answers are uncertain: the reloaded set decides (equal to the attempt = saved; otherwise the selection is kept). Refusals show the API's localized detail; CSRF/Origin failures the shared message. New server data is adopted when there are no unsaved edits; otherwise the edits are kept with a "changed elsewhere" warning. A failed reload keeps the cards and pauses saving. `beforeunload` protects unsaved edits, except when the session ended (new `isLeavingEndedSession` in `lib/auth/session-ended.ts`).
- **Files:** new `src/features/roles/components/role-permissions-form.tsx`, `tests/e2e/roles-permissions-editing.spec.ts`, `tests/e2e/support/roles.ts`; changed `src/features/roles/{api,queries,schemas,permission-set}.ts`, `src/features/roles/components/{role-card,permission-groups,roles-permissions-page}.tsx`, `src/lib/auth/session-ended.ts`, `messages/{bn,en}/roles.json`, `tests/e2e/roles-permissions.spec.ts`, `tests/unit/roles-permissions.spec.ts`. The `PUT` answer is now checked like the reads.
- **Verification:** `test:unit` 152 passed; `test:e2e` 439 passed, 3 skipped (the known viewport skips); both role specs 132 tests (desktop and mobile); mutation checks (Save not paused after a failed reload, edits overwritten by new server data, no double-submit guard) each make tests fail; root `npm run check` exit 0. Backend, database, migrations, generated schema and S2.1 untouched.

#### S2.2b: Roles & Permissions read-only page (completed 2026-11-12, accepted)

- **Owner decisions P1–P16 applied** (2026-11-12). Recorded: P1 the denied page is the normal localized 404 with `noindex`, **measured HTTP 200** (V-09; streaming); P11 the backend's Bangla error texts with Latin "SuperAdmin" are a separate localization follow-up; P12/P13 real negative and next-request checks rely on the S2.1 integration tests.
- **Access:** `/admin/roles` needs `roles.manage` from the per-request `GET /me` (`requirePermission` in `lib/auth/session.server.ts`; also in `generateMetadata`). AcademicAdmin gets the localized 404 page and the page makes no `GET /roles` or `/permissions`; Student and Marketing are sent to their panels; anonymous visitors to the login page. The menu item "Roles & Permissions" ("ভূমিকা ও অনুমতি") appears only with `roles.manage`, in the sidebar and the mobile drawer (`visibleSections`).
- **Page (read-only):** four role cards in API order. SuperAdmin: all 8 checked and disabled, with an explanation. AcademicAdmin and Marketing: their stored permissions, all controls disabled in this phase, grouped in six fieldsets, codes shown as `translate="no"` identifiers; "Super admin only" (5) and "Not effective yet" (3) badges with linked explanations. Student: explanation only. Loading, error with retry, empty and invalid-response states; responses are checked at runtime with Zod (P9), so a malformed answer shows the error state.
- **Files:** new `src/lib/auth/permissions.ts`, `src/features/roles/{schemas,labels}.ts`, `src/features/roles/components/{roles-permissions-page,role-card,permission-groups}.tsx`, `src/app/[locale]/admin/roles/page.tsx`, `messages/{bn,en}/roles.json`, `tests/e2e/roles-permissions.spec.ts`; changed `src/lib/auth/session.server.ts`, `src/config/navigation.ts`, `src/components/layouts/{panel-nav,panel-shell,panel-topbar}.tsx`, `src/features/roles/{api,permission-set}.ts`, `src/i18n/request.ts`, `messages/{bn,en}/navigation.json`, `tests/e2e/support/{stub-api.mjs,stub.ts,i18n.ts}`, `tests/unit/roles-permissions.spec.ts`.
- **Stub (test-only):** per-test worlds for role mappings and faults (default: one per user), so parallel desktop/mobile tests cannot interfere; `/me` permissions per world; `GET /roles`, `GET /permissions` and `PUT /roles/{id}/permissions` mirroring S2.1c; faults `respond`, `drop`, `invalid`, `delay`, `commit-drop`; controls under `/__stub/worlds/{world}/`.
- **Verification:** `test:unit` 141 passed; `test:e2e` 368 passed, 4 skipped (3 known viewport skips, 1 intended: the keyboard check on mobile); the new spec 61 tests (desktop and mobile); root `npm run check` exit 0. Backend, database, migrations and generated schema untouched.

#### S2.2a: Roles & Permissions contract and data layer (completed 2026-11-12, accepted)

- **Scope (approved; owner decisions D1–D10 recorded for S2.2):** frontend types and data layer only; no page, navigation, message catalog or stub-API change yet.
- **API types:** `frontend/src/lib/api/schema.ts` regenerated with `npm run api:types` (Option B: the API ran in Development with process-only unreachable PostgreSQL and Redis addresses; the startup check logged its "could not be verified" warning; no connection to the local database or Redis; the API was stopped afterwards and port 15080 freed). The diff only **adds** the three role endpoints and `RoleResponse`, `PermissionResponse`, `UpdateRolePermissionsRequest` (255 lines, nothing removed).
- **New files:** `frontend/src/features/roles/api.ts` (`listRoles`, `listPermissions`, `updateRolePermissions`), `queries.ts` (keys `["roles"]`, `["permissions"]`; a save reloads the roles), `permission-set.ts` (`buildPermissionSet`, `hasChanges`, `groupPermissions`, `NOT_EFFECTIVE_YET`), `frontend/tests/unit/roles-permissions.spec.ts` (17 tests).
- **Verification:** `test:unit` 132 passed (115 before); root `npm run check` exit 0; local database unchanged. Real-API verification remains required before S2.2 closes (D8).

#### S2.1c: role-permission endpoints (completed 2026-11-12, accepted with `identity.role.not_editable`)

- **Approved decisions applied:** N3 (full-set replacement, only AcademicAdmin and Marketing, row locking, added and removed codes audited), N4 (`roles.manage` for every endpoint), N5 (`identity.role_permissions_changed`, entity `role`), R1 (`audit.read` refused), R3 (error codes), R4 (no change: `200`, no write, no audit).
- **Endpoints:** `GET /api/v1/roles` (`RoleResponse[]`), `GET /api/v1/permissions` (`PermissionResponse[]`), `PUT /api/v1/roles/{id}/permissions` (`UpdateRolePermissionsRequest` → `RoleResponse`). All `no-store`. Behaviour: `docs/modules/security-zone.md` §7 "As implemented in S2.1c"; API: `docs/api/README.md`.
- **Behaviour:**
  - Only SuperAdmin passes `roles.manage`; the handlers check the caller's role again (defence in depth).
  - `PUT`: validation (`400 validation.failed`: list required, at most 8, exact known codes, no duplicates); then `404 identity.role.not_found`, `422 identity.role.superadmin_protected`, `422 identity.role.not_editable` (Student), `422 identity.role.permission_not_delegable` (any SuperAdmin-only code, including `audit.read`). Every refusal changes nothing.
  - One transaction: lock the role row (`SELECT … FOR UPDATE`), read the stored set, compute the difference. No difference: rollback, `200` with the current set. Otherwise the grants, removals and audit event are committed together. The response is the set this request committed.
- **One addition to R3, for review:** R3 named no code for a **Student** target. S2.1c answers it with **`422 identity.role.not_editable`** (bilingual), keeping `identity.role.superadmin_protected` for SuperAdmin only.
- **Files:**
  - Contracts: new `Identity/RoleContracts.cs` (`RoleResponse`, `PermissionResponse`, `UpdateRolePermissionsRequest`).
  - Application: `Identity/IdentityErrorCodes.cs` (four role codes); new `Identity/Roles/RolePersistence.cs` (`IRolePermissionRepository`, `IRoleReadQueries`), `Identity/Roles/RoleQueriesHandlers.cs` (`RoleManagement`, `ListRolesHandler`, `ListPermissionsHandler`), `Identity/Roles/UpdateRolePermissions/UpdateRolePermissionsHandler.cs` (errors, validator, handler); `DependencyInjection.cs`.
  - Infrastructure: new `Identity/Authorization/RolePermissionRepository.cs`, `Identity/Authorization/RoleReadQueries.cs`; `DependencyInjection.cs`.
  - API: new `Controllers/V1/Identity/RolesController.cs`, `Controllers/V1/Identity/PermissionsController.cs`; `Resources/ErrorMessages.resx`, `Resources/ErrorMessages.bn.resx` (four codes, `bn` and `en`).
  - Tests: new integration `Security/RolePermissionManagementTests.cs` (48), unit `Application/Identity/RolePermissionsHandlerTests.cs` (27).
  - Docs: `docs/modules/security-zone.md`, `docs/api/README.md`, `docs/modules/module-roadmap.md`, this file.
- **Tests:**
  - Authorization: anonymous `401` on all three; AcademicAdmin, Marketing and Student `403 auth.forbidden` on all three, even with every delegable permission granted, for their own role and the other one (no self-granting, no escalation).
  - Contents: the catalog in order without descriptions; the four roles with what each holds now.
  - Updates: replacement, empty list, audit with added and removed codes and no other fields, **the mappings and the audit row share one transaction id (`xmin`)**, the change applies on the next request; AcademicAdmin updates leave Marketing untouched.
  - No change (R4): `200` with the current set, no audit row, the rows' `xmin` unchanged, no INSERT/UPDATE/DELETE.
  - Validation (11 bodies) and R3 refusals (15 cases × `en`/`bn`, titles checked): nothing changes, no audit.
  - Atomicity: a failing audit insert (a test-only trigger) rolls back the mapping change (`500`, nothing stored).
  - Concurrency: a `PUT` waits for a held role lock and then applies on top of the committed state; another role is not blocked; 8 parallel `PUT`s all succeed, each response shows its own set, and replaying the audit trail gives exactly the final state.
  - CSRF and Origin: no token `403 auth.csrf_invalid`; foreign or missing Origin `403 auth.origin_invalid`; nothing changes; the same request with both succeeds.
  - Mutation checks (temporary, reverted byte for byte): removing the row lock, auditing an unchanged set, and skipping the delegability check each make tests fail.
- **Verification:** backend `dotnet build` 0 warnings, 0 errors; `dotnet test` **1,217 passed, 0 skipped** (501 unit + 716 integration; 1,142 before). Root `npm run check` exit 0. Local database unchanged (still 3 migrations, no `identity.permissions`).
- **Not done (S2.2 or later):** the frontend `schema.ts` is not regenerated (it needs a running API; planned with the S2.2 UI). M1 is still not applied locally.

#### S2.1b: stored permissions resolved on every request (completed and accepted 2026-11-12)

- **Approved decisions applied:** 2 (SuperAdmin implicit), 4 (empty mappings grant nothing), 5 (PostgreSQL on every request, no cache), R5 (startup catalog check), C-b (the `security-zone.md` §5.1 correction).
- **Behaviour:**
  - The session check's single per-request query (`SessionValidator`) also reads the role's stored permission codes; `CurrentUserProfile.Permissions` carries the result for the request.
  - `RolePermissions.Resolve(role, storedCodes)` (replaces the S1 `RolePermissions.For`): SuperAdmin all 8 without stored rows; AcademicAdmin and Marketing exactly their stored delegable codes, in catalog order; every other role none.
  - `PermissionAuthorizationHandler` grants only what that resolution produced for the current request; without a validated profile nothing is granted (fail closed). The `[RequirePermission]` architecture is unchanged; nothing is read from the token.
  - `GET /me` returns the resolved permissions; sign-in (`PasswordSignInService`) reads the same mappings, so its response matches `GET /me`.
  - **Startup check (R5, `PermissionCatalogStartupCheck`, API only):** ids, codes, groups, descriptions and delegability are compared at startup. A missing `identity.permissions` table or any difference stops startup with `PermissionCatalogMismatchException` (codes and field names only). An unreachable database logs a warning and the API starts, failing closed per request (`503`), like the existing localization startup. Not run by the bootstrap command mode or the EF tools.
- **Consequence for the local database:** it does not have M1 yet (not applied, as instructed), so the API **will refuse to start against the local database** until `Identity_RolePermissions` is applied (with its own approval and a verified backup). This was verified on disposable databases, not by starting the API locally.
- **Test infrastructure:** `ContainersApiFactory` now migrates its disposable database **before** starting the host (it used to start the host first, which the startup check correctly rejects for an empty database). A static `ContainersApiFactory.MigrateAsync` uses the same provider settings as Infrastructure.
- **Files:**
  - Application: `Identity/Authorization/Permissions.cs` (`RolePermissions.Resolve`), `Identity/Authentication/ICurrentUserProfile.cs` (`Permissions`), `Identity/Authentication/IPasswordSignInService.cs` (`SignedInUser.Permissions`), `Identity/Me/GetCurrentUser/GetCurrentUserHandler.cs`.
  - Infrastructure: `Identity/Sessions/SessionValidator.cs`, `Identity/PasswordSignInService.cs`, new `Identity/Authorization/StoredPermissions.cs` and `Identity/Authorization/PermissionCatalogStartupCheck.cs`, `DependencyInjection.cs` (`AddPermissionCatalogStartupCheck`).
  - API: `Common/Security/Authorization/RequirePermissionAttribute.cs` (handler), `Controllers/V1/Identity/MeResponses.cs`, `Controllers/V1/Identity/AuthController.cs`, `Common/Extensions/ServiceCollectionExtensions.cs` (registration).
  - Tests: new `Security/StoredPermissionTests.cs`, `Persistence/PermissionCatalogStartupCheckTests.cs`; updated `Infrastructure/ContainersApiFactory.cs`, unit `PermissionCatalogTests.cs`, `LoginHandlerTests.cs`, `MeHandlerTests.cs`.
  - Docs: `docs/modules/security-zone.md` (§5.1 correction, §7 as implemented, status), `docs/api/README.md` (`permissions`), `backend/README.md` (startup refusal), `docs/modules/module-roadmap.md`, this file.
- **Tests:**
  - `StoredPermissionTests` (10): SuperAdmin holds all 8 with no stored rows; empty mappings grant nothing for AcademicAdmin, Marketing and Student (`GET /users` 403); a grant applies on the **next** request and a revocation is denied on the next, over three cycles on the same session and token; grants apply only to their own role, in catalog order; sign-in returns the stored permissions like `/me`; **query budget:** `GET /me` sends exactly one SQL command, and it contains `identity.sessions` and `identity.role_permissions`; a permission-protected endpoint reads the permissions only in that command; the access token carries no permissions.
  - `PermissionCatalogStartupCheckTests` (9): a matching catalog starts; a missing table stops startup and names the migration; a changed description, group, delegability (`audit.read` made delegable), code, a missing row or an extra row each stop startup and name the difference; no message contains connection details or credentials; an unreachable database still starts.
  - Existing query-budget tests (`MeTests`, `SessionValidationTests`: one command per request) and every S1 test still pass.
- **Verification:** backend `dotnet build` 0 warnings, 0 errors; `dotnet test` **1,142 passed, 0 skipped** (474 unit + 668 integration; 1,113 before).

#### S2.1a: permission catalog schema (completed 2026-11-11, accepted)

- **Approved decisions applied:** 2 (SuperAdmin implicit), 3 (four SuperAdmin-only permissions), 4 (empty initial mappings), N1 and R6 (database enforcement), N2 (explicit delegability, default SuperAdmin-only), R1 (`audit.read` temporarily not delegable), R2 (technical English descriptions, groups), R7 (fixed ids).
- **Code:**
  - Application `Identity/Authorization/Permissions.cs`: `Permissions.Catalog` (`PermissionDefinition` with fixed id, code, group, explicit delegability through `Delegable(…)` / `SuperAdminOnly(…)`, description) and `PermissionGroups`. `Permissions.All` and `RolePermissions` are **unchanged**.
  - Domain `Identity/Permission.cs`, `Identity/RolePermission.cs` (only AcademicAdmin and Marketing accepted).
  - Infrastructure `Persistence/Configurations/Identity/PermissionConfiguration.cs`, `RolePermissionConfiguration.cs`.
- **Migration `20261111173147_Identity_RolePermissions`** (additive): `identity.permissions` (8 rows: `users.read`, `users.manage-status`, `marketing.manage` delegable; `audit.read`, `roles.manage`, `settings.manage`, `sessions.manage`, `users.invite` not delegable) and `identity.role_permissions` (empty; check constraint on the AcademicAdmin and Marketing ids; generated `is_delegable` plus a composite foreign key to delegable permissions only). Down drops only the two tables. **Not applied to the local database.**
- **No behaviour change:** authorization, `/me` and every endpoint still use the S1 code catalog.
- **Tests:**
  - New unit tests: `PermissionCatalogTests` (classification, fixed ids, groups, descriptions, `All` unchanged, `RolePermissions` unchanged), `PermissionEntityTests`.
  - New integration tests: `RolePermissionSchemaTests` (27, disposable database, direct SQL): seed equals the code catalog; mappings start empty; delegable mappings for AcademicAdmin and Marketing accepted; SuperAdmin, Student and an unknown role rejected (check constraint); every non-delegable permission including `audit.read` rejected for both roles (composite foreign key); unknown permission, writing `is_delegable`, duplicates rejected; a granted permission can be neither deleted (restrict) nor made non-delegable (foreign key); Up, Down and Up again change nothing else.
  - Updated: `MigrationSafetyTests` (the new migration in the expected list; the idempotent script now creates 4 history rows, 8 permissions and no mappings).
- **Verification:** backend `dotnet build` 0 warnings, 0 errors; `dotnet test` **1,113 passed, 0 skipped** (464 unit + 649 integration; 1,064 before).
- **Found while testing:** deleting a granted permission is rejected with SQLSTATE `23001` (`restrict_violation`, from `ON DELETE RESTRICT`), not `23503`; the test expectation was corrected, the rule itself held from the start.

### S1: Security Zone (from 2026-11-05; operationally closed 2026-11-11)

Design: `docs/modules/security-zone.md` (decisions D1–D18 and S1-A–S1-K, §2a). Milestones S1.1–S1.8, each reviewed and approved before the next.

| Milestone | Scope | Status |
|---|---|---|
| S1-00 | Readiness audit, final decisions, safeguards (migration safety, refresh-token concurrency, certificate setup) | Approved 2026-11-05 |
| **S1.1** | Identity persistence and Data Protection | **Completed 2026-11-05** (implemented, verified, migration applied locally) |
| **S1.2** | SuperAdmin bootstrap and audit write path | **Completed 2026-11-05** (reviewed and approved; no migration; bootstrap not run on the local database) |
| **S1.3** | Authentication API | **Completed 2026-11-05** (S1.3a–S1.3g; migration verified in containers, not applied locally) |
| **S1.4** | Account tokens, email, password reset, invitations | **Completed 2026-11-06** (S1.4a–S1.4f approved). No migration; nothing run against the local database |
| **S1.5** | User management: list, details, status changes | **Completed 2026-11-06** (S1.5a–S1.5c approved). Backend only; no migration; nothing run against the local database |
| **S1.6** | Sessions and account security | **Completed 2026-11-06** (approved). Backend only; no migration; nothing run against the local database |
| **S1.7** | Frontend authentication | **Completed 2026-11-07** (S1.7a–S1.7d approved; S1.7e/S1.7f folded into them). Admin › Users excluded |
| **S1.8** | Hardening | **Completed 2026-11-07** (approved). Backend and frontend; no migration, no new package |
| S1.8b | Real-API verification | **A1 completed 2026-11-07** (PASS with concerns). **A2–A5 completed 2026-11-11:** A2 migration PASS, A3 bootstrap PASS, A4 PASS after the T7 fix, A5 PASS with deviations. **A6 completed 2026-11-11** (V1–V7 PASS). **S1 operationally closed 2026-11-11** |

**Recorded follow-up for S1.5 (from the S1.4d final review, 2026-11-06), done in S1.5b:** when an account's status changes (blocked, disabled, suspended, deleted), supersede its outstanding password-reset tokens in the same transaction. Since S1.4d, a reset token presented for an ineligible account is used up for good (`auth.password_reset_failed`), but a link that is never presented stays valid until it expires (60 minutes) and would work again if the account were reactivated within that time.

#### S1.8: hardening (completed 2026-11-07, approved)

Design as implemented: `docs/modules/security-zone.md` §5.11. No migration, no new package, no API contract change. Nothing touched the local development database: every test used a disposable Testcontainers database or the test-only stub API.

- **Approved decisions (2026-11-07):**
  1. Database-side lock order through `ISessionStore.RevokeManyAsync`, never sorting Guids in .NET.
  2. Real-API verification kept separate as **S1.8b**.
  3. Minimal security headers on frontend and API.
  4. `application/problem+json` for malformed-JSON errors without internal details.
  5. The ids of sessions revoked by a sign-in in the `auth.sign_in` metadata.
- **Lock order:**
  - `ISessionStore.RevokeManyAsync` (Application interface; implemented in `SessionStore`) sorts the ids in PostgreSQL (`ORDER BY id`, uuid order), then locks and revokes each still-active session through `SessionFamily` (session row, then its refresh tokens). It returns the revoked sessions with their owners.
  - `LoginHandler` and `LogoutHandler` use it for the two sessions a browser can present (access and refresh cookie). Before, they revoked them one by one in arbitrary order, which could deadlock with revoke-others, password change, password reset, status change or administrator revocation (a `500`, nothing partial committed).
  - Logout still writes one `auth.sign_out` per session actually ended, each with its `sessionId` and owner.
  - No retry policy was added.
- **Sign-in audit:** `auth.sign_in` metadata gains `replacedSessionIds` (ids only, never tokens) beside `replacedSessions`.
- **Security headers** on every API response (`SecurityHeadersMiddleware`, first in the pipeline, added when the response starts so error responses keep them, never duplicated) and every frontend response (`next.config.ts` `headers()`, which also covers proxy redirects, 404s and static files):
  - `Content-Security-Policy: frame-ancestors 'none'`, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`;
  - `Referrer-Policy: strict-origin-when-cross-origin`. `no-referrer` was ruled out: it would make same-origin POSTs send `Origin: null`, which the Origin check rejects under the one-host topology.
  - The full CSP stays in SZ-08.
- **Error content type:**
  - **Measured scope:** not only the malformed-JSON `400` but every controller `Result` error was labelled `application/json`, by `[Produces("application/json")]` on `ApiControllerBase`. Fixing all controller error responses (not only malformed JSON) was **approved 2026-11-07 as a justified scope extension** of decision 4.
  - **Fix:** a global `ProblemDetailsContentTypeFilter` (registered as an instance so its order applies after `[Produces]`) labels every ProblemDetails result `application/problem+json`; success bodies stay `application/json`. `AllowInputFormatterExceptionMessages = false` keeps System.Text.Json exception text out of responses.
  - **Unchanged:** `[Produces]` stays, so the OpenAPI document and `schema.ts` are unchanged; the document still lists `application/json` for error bodies until it can be regenerated (S1.8b). The frontend client is unaffected: it parses any JSON content type.
- **Files:**
  - **New:**
    - backend `src/LearningPlatform.API/Common/Security/SecurityHeadersMiddleware.cs`, `src/LearningPlatform.API/Common/ErrorHandling/ProblemDetailsContentTypeFilter.cs`;
    - tests `tests/LearningPlatform.IntegrationTests/Security/MultiSessionLockOrderTests.cs`, `tests/LearningPlatform.IntegrationTests/Platform/SecurityHeadersTests.cs`.
  - **Modified:**
    - backend: `ISessionStore.cs`, `SessionStore.cs`, `LoginHandler.cs`, `LogoutHandler.cs`, `ServiceCollectionExtensions.cs`, `WebApplicationExtensions.cs`;
    - tests: the seven unit-test `ISessionStore` fakes (`LoginHandlerTests` and `RefreshAndLogoutHandlerTests` now assert one batch and the audit ids), `Platform/ValidationTests.cs` (content-type tests and two probe actions);
    - frontend: `next.config.ts`, `tests/e2e/proxy.spec.ts` (header test);
    - docs: `docs/modules/security-zone.md` (status, D10, sign-in and sign-out, §5.10 concurrency, the audit-table note, §8 SZ-08, §13 tests, §14 risks, new §5.11), `docs/architecture/backend-architecture.md` (lock order), `docs/modules/module-roadmap.md` (status).
- **Tests added:**
  - **Functional:** sign-in with access and refresh cookies of different sessions; signing in as another account on a shared browser; sign-in without presented sessions; logout with two sessions of one user with one `auth.sign_out` each.
  - **Deterministic interleavings:** for sign-in and for logout. A raw transaction holds the lower session, the request is observed waiting in `pg_stat_activity`, then the higher session is requested.
  - **Stress:** 8 variants × 8 rounds, sign-in or logout with two presented sessions racing revoke-others, a password change, a status change and an administrator revocation. No `5xx`, and both presented sessions and their refresh tokens always end.
  - **API security headers:** a success, a routing 404, a 401 challenge, an Origin 403, a controller `Result` error, an exception-handler 500 (which reveals nothing of the exception), a health endpoint.
  - **Frontend security headers:** a page, a static asset, the proxy's language and session redirects, a 404, a signed-in panel page.
  - **Content types:** four unreadable bodies are `application/problem+json` `validation.failed` with no parser details; `Result` errors are `problem+json` while success stays `application/json`.
- **Mutation checks: 6 of 6 caught, every file restored and verified byte for byte, no timeouts:**
  - **unordered locking restored** (the handler's order): both deterministic tests and stress variants fail (6 failures);
  - replaced session ids removed from the audit (3);
  - the content-type filter removed (5);
  - parser exception messages re-enabled (3);
  - the API header middleware removed (7);
  - the frontend `headers()` removed (the frontend header test fails).
- **Verification:**
  - backend `dotnet build` 0 warnings, 0 errors; `dotnet test` **1,063 passed, 0 skipped** (442 unit + 621 integration; 1,035 before);
  - root `npm run check` passed (backend build, Prettier, `i18n:check` 277 keys, ESLint, typecheck);
  - frontend `test:unit` 115 passed; `test:e2e` **307 passed, 3 skipped** (the viewport-conditional ones), and the Next.js server output had no lines;
  - Markdown links 97 checked, 0 problems; `git diff --check` exit 0.
  - **Startup:** the API and Worker were not started as processes, because a Development start connects to the local database, which this step must not touch. Instead `ApiCompositionTests` and `WorkerCompositionTests` (DI graphs with scope and build validation, two environments) passed, and every HTTP integration test boots the full API host and pipeline, including the new middleware and filter, on a disposable container.
  - The local database was not queried or changed in this step: no snapshot query either, since it would have connected.
- **Accepted residual risks** (security-zone §14):
  - a session created by a sign-in completing during revoke-others survives;
  - per-instance rate limits;
  - no retry policy for database errors (a `500`, by design);
  - the OpenAPI error content type (until S1.8b);
  - the stub-only frontend verification (until S1.8b);
  - the synchronous Development email sender (an outbox is required before go-live).
- **Deferred:**
  - **with SZ-08 (S2):** 2FA and the full CSP, required before go-live;
  - **separate decisions:** session, token and audit retention and cleanup; distributed rate limiting; production cookie, HTTPS and trusted-proxy values;
  - **other milestones:** the Admin › Users frontend; account deletion; role changes; profile editing; manual unlocking; Dockerfiles, CI and Hangfire;
  - **content:** the native-speaker review of the Bangla texts.
- **S1.8b:** see "S1.8b: real-API verification" below.

#### S1.8b: real-API verification (completed 2026-11-11; S1 operationally closed)

Full handover: `docs/handover/` (`S1_FINAL_HANDOVER.md`, `CURRENT_PROJECT_STATE.md`, `NEXT_STEPS.md`, `SESSION_CONTINUATION_PROMPT.md`).

- **A1 (completed 2026-11-07, PASS with concerns; read-only on the working database):**
  - Target confirmed: container `learning-platform-postgres-1`, PostgreSQL 18.6, `learning_platform`, `127.0.0.1:5433`, volume `learning-platform_postgres-data` (not the Windows instance on 5432).
  - Baseline: 2 migrations (`Platform_AddLanguagesAndSettings`, `Identity_Initial`); roles 4, languages 2, settings 1, Data Protection keys 1; every other table 0 (users, sessions, audit rows 0).
  - Backup `D:\My Dream\backups\learning-platform\learning_platform-pre-S1.8b-20261107T022454Z.dump` (custom format, 33,373 bytes, SHA256 `799C0A7D8D5D1A1727710531BE84506F461C8D4197BCC9FA85E6C35627D0859D`); `pg_restore --list` OK; restored into a disposable PostgreSQL 18.6 container (no network, tmpfs) and compared: identical except 3 equivalent check-constraint texts; disposable container removed.
  - Migration SQL for review only: `D:\My Dream\backups\learning-platform\S1.8b-migration-Identity_Initial-to-Identity_SessionSecurityStamp.sql` (786 bytes, SHA256 `B9F9AE776B396C7AF9BFFACF37B8D955D7EA51B783B4A87335168EAF74D88FC0`). Not applied.
  - Working database byte-identical before and after (re-checked again at the handover).
- **A2 (2026-11-11, PASS):**
  - Docker was restarted with `npm run infra:up`, which recreated the PostgreSQL and Redis containers on the same named volumes; the data was byte-identical to the A1 baseline.
  - Read-only preflight: target `localhost:5433/learning_platform`, both A1 hashes unchanged, exactly one pending migration, 0 users and sessions, API and Worker stopped.
  - `dotnet ef database update 20261105062942_Identity_SessionSecurityStamp` (explicit target, from `backend/`): exit 0, no warnings.
  - Verified: 3 migrations; `identity.sessions.security_stamp_hash` is `bytea NOT NULL`; `ck_sessions_security_stamp_hash_length` exists; all other row counts unchanged; `dotnet ef migrations list` shows nothing pending; `has-pending-model-changes`: no changes.
- **Post-A2 backup (2026-11-11):** `D:\My Dream\backups\learning-platform\learning_platform-post-A2-pre-A3-20261111T140353Z.dump` (custom format, 33,564 bytes, SHA256 `0AA6783560ED4006C7BF70B9AF388539BB884958A7BC78BD7C082470D2850A15`); `pg_restore --list` OK (84 entries); it contains the A2 column, its constraint and all 3 history rows. The first attempt with the documented procedure failed without creating a file (procedure corrected in `docs/handover/DOCKER_AND_LOCAL_ENVIRONMENT.md` §10.1).
- **A3 (2026-11-11, PASS):** the owner ran `bootstrap-superadmin` in their own terminal (exit 0); the password was never shown to or handled by Claude (according to the recorded S1.8b work). Read-only verification: exactly 1 SuperAdmin, `Active`, email confirmed, lockout enabled, password hash present; exactly 1 `identity.superadmin_bootstrapped` audit row, with no secrets; 0 sessions and refresh tokens; 3 migrations.
- **A4 (2026-11-11):**
  - **First run: FAIL at T7.** `GET /api/v1/auth/csrf` returned `X-Frame-Options: SAMEORIGIN` instead of the approved `DENY`: ASP.NET Core Antiforgery adds its default header when it issues tokens, and `SecurityHeadersMiddleware` never overrides an existing header. `Content-Security-Policy: frame-ancestors 'none'` was present. The owner ended the run; the database was unchanged.
  - **Fix (approved, backend only):** `CsrfSetup` sets `AntiforgeryOptions.SuppressXFrameOptionsHeader = true`. New regression test `CsrfProtectionTests.CsrfEndpoint_CarriesEveryApprovedSecurityHeaderExactlyOnce`: it failed before the fix (`SAMEORIGIN`) and passes after it. The existing CSRF token and cookie test is unchanged and passes. Backend `dotnet build` 0 warnings, 0 errors; `dotnet test` **1,064 passed, 0 skipped** (442 unit + 622 integration).
  - **Re-run: PASS.** T1–T11 and O1–O3: startup log; health and system endpoints; localization (`bn`, `en`, `Content-Language`); CSRF token and `lp_csrf` cookie (no session cookies); `GET /me` `401 auth.unauthenticated` as `application/problem+json`; the 4 security headers exactly once on every response, including `/auth/csrf` with `DENY`; correlation ids; `test:e2e:api` **5 passed**; unknown route 404; `POST /auth/logout` without `Origin` 403 `auth.origin_invalid`; CORS preflight (allowed origin answered, foreign origin not). API log 0 warnings and errors; clean shutdown; database identical before and after.
  - **Observation:** the 60-second localization refresh issues `INSERT … ON CONFLICT (key) DO NOTHING` for the default-language setting. It writes nothing (row version and write counters unchanged).
- **A5 (2026-11-11, PASS with deviations):** the owner did every browser step (API and frontend dev server started and stopped by the owner; no Worker).
  - Passed: A1–A3 (panel URL redirects to the login page after one silent resume attempt; English and Bangla forms) and B1–B9 (one wrong password shows the generic message; sign-in lands on `/admin`; user menu; `/student` and `/marketing` redirect to `/admin`; Profile › Security with exactly one "This device" session and no end button; language saved as `bn` inside the panel; silent resume after deleting only `lp_at`; sign-out; `/admin` and Back after sign-out show the login page).
  - **Deviation 1:** an unplanned sign-in cycle by the owner before B1 (sign-in, one language save to `en`, Security page, sign-out), accepted as observations; B3–B6 were then re-checked.
  - **Deviation 2 (B7):** two legitimate refreshes instead of one: the in-page retry after a `401` and the reload resume. Rotation was correct and no replay was detected; the trigger of the second refresh is not confirmed.
  - **Limitation:** the teed API log did not capture the final "Application is shutting down" line; process exit, free ports and 0 warnings or errors were verified.
  - **End state:** 1 SuperAdmin (`Active`, 0 failed attempts, not locked out, preference `bn`); 2 sessions, both revoked (`logout`); 4 refresh tokens, all consumed; 0 account tokens; 6 audit rows (`identity.superadmin_bootstrapped` 1, `auth.sign_in` 2, `auth.sign_in_failed` 1, `auth.sign_out` 2), no `auth.lockout` or `auth.refresh_token_reused`, no secrets in audit data; 3 migrations.
  - Resolves the S1.8 residual risk "stub-only frontend verification": the signed-in flows are now verified against the real API.
- **A6 (completed 2026-11-11, PASS):**
  - **V1** read-only database and audit verification: **PASS** (identical to the A5 end state; audit-secret scan 0 hits).
  - **V2** `npm run api:types` contract-drift check: **PASS.** `frontend/src/lib/api/schema.ts` unchanged (no contract drift since S1.7a); one `GET /swagger/v1/swagger.json`; database unchanged. The API log captured a clean shutdown line ("Application is shutting down..."), which the A5 log had missed (see the A5 limitation above).
  - **Documentation review:** the status and handover documents were updated, reviewed by the owner and corrected (three outdated status rows; review findings R1–R6).
  - **V3** `npm run check`: **PASS, exit 0** (backend build 0 warnings, 0 errors; Prettier; `i18n:check` 7 namespaces, 277 keys, identical in `bn` and `en`; ESLint; typecheck).
  - **V4** frontend tests with the test-only stub API (the real API not running; database identical before and after): `test:unit` **115 passed**; `test:e2e` **307 passed, 3 skipped** (the known viewport-conditional tests), 0 failed.
  - **V6** documentation: **PASS.** 23 Markdown files, **138 relative links, 0 problems**; no inbound links to renamed headings; `git diff --check` **exit 0**; all changed files LF only.
  - **V7** final read-only snapshot: **PASS**, identical to A6 V1 and to the A5 end state. 3 migrations; 4 roles; 1 SuperAdmin (`Active`, email confirmed, 0 failed attempts, not locked out, preference `bn`); 2 sessions, both revoked (`logout`); 4 refresh tokens, all consumed; 0 account tokens; 6 audit rows (`identity.superadmin_bootstrapped` 1, `auth.sign_in` 2, `auth.sign_in_failed` 1, `auth.sign_out` 2; no `auth.lockout` or `auth.refresh_token_reused`; audit-secret scan 0 hits); write counters 941/114/0. PostgreSQL and Redis healthy; no API, Worker, frontend or test process; ports free; the three backups unchanged.
  - Backend tests (after the T7 fix): 442 unit + 622 integration = **1,064 passed**, 0 skipped.
- **S1 operationally closed (2026-11-11), approved by the owner** after A6 V1–V7 passed. This closes S1 (SZ-01, SZ-02, SZ-06) only; S2 and the later milestones have not started.
  - **Recorded A5 deviations and limitation:** (1) an additional unplanned sign-in cycle by the owner before B1; (2) two refreshes during B7, the trigger of the second not confirmed; (3) the A5 log did not capture the final shutdown line, although the processes had exited and the ports were free (A6 V2 later captured a clean shutdown line).
  - **Git at closure:** branch `main`, HEAD `ec84724c67ddd448d14aea0e17dcfb13a79a679b`, 1 commit ahead of the local `origin/main` (not pushed); 10 expected modified files (the T7 fix and the S1.8b/A6 documentation), none staged, none untracked. The T7 code and test changes are **uncommitted and unpushed**.
- **Correction (2026-11-07):** regenerating `schema.ts` with `npm run api:types` alone will **not** change the OpenAPI error content type, because `[Produces("application/json")]` stays on `ApiControllerBase`. Aligning it needs a separate approved change.
- **Open concerns:** `docs/handover/NEXT_STEPS.md` §2, notably the unpushed commit, the Worker's missing connection strings, the absence of account deletion and the OpenAPI error content type.

#### S1.7: frontend authentication (completed 2026-11-07, approved)

**Approved decisions (2026-11-06, from the S1.7 assessment):**

1. **Packages:** install `@tanstack/react-query`, `react-hook-form` and `@hookform/resolvers`.
2. **Idle sessions:** `proxy.ts` redirects panel requests without `lp_at` to the localized login page. The login page first tries a silent refresh and, if it succeeds, returns to the validated original panel path; otherwise it shows the form. This is needed because `lp_at` expires after 15 minutes while the session lasts 14 days, and `lp_rt` never reaches the Next.js server.
3. **Production topology:** one public host with `/api` reverse-proxied to ASP.NET Core, and host-only cookies with no parent `Domain`. Documentation only: `frontend-architecture.md` §5.1.
4. **Admin › Users is excluded from S1.7.**
5. **Security pages:** panel-specific routes built from shared components and logic.
6. **Signed-in frontend tests:** a dedicated local `node:http` stub API (test-only, never a production API, no new dependency), built in the relevant testing step.
7. **`AuthUnavailableNotice`** is deleted once the forms replace it.

- **S1.7a (completed 2026-11-06, approved):** frontend authentication foundation. No pages or flows; no backend change.
  - **Dependencies:** `@tanstack/react-query` 5.104.5, `react-hook-form` 7.90.0, `@hookform/resolvers` 5.9.2 (with `@tanstack/query-core` and `@standard-schema/utils`).
    - These are the newest releases at least two weeks old; the latest ones were a day old.
    - Otherwise the lockfile only re-hoisted existing `ajv`/`json-schema-traverse` versions.
    - The 13 `npm audit` findings are all in pre-existing development tooling (`shadcn`, `eslint-config-next`); none is in the new packages.
  - **`schema.ts` regenerated** with `npm run api:types` (all auth, `/me`, users and invitations paths). The Development API was started only for that and served exactly one request, `GET /swagger/v1/swagger.json`. The local database's row counts, migrations and write counters were identical before and after.
  - **New:**
    - `src/lib/auth/`: `constants.ts`, `csrf.ts` (in-memory token store), `refresh.ts` (Web Locks coordinator with in-tab fallback, bounded `409` retries), `browser-auth.ts` (request policy: CSRF header, one retry on `auth.csrf_invalid`, one refresh on `401` outside `/api/v1/auth/`), `forwarded-cookie.ts`.
    - `src/lib/query-client.ts`.
    - `src/services/auth.ts`, `src/services/me.ts`.
    - `playwright.unit.config.ts` and `tests/unit/` (with `support/fake-api.ts`).
  - **Modified:**
    - `src/lib/api/client.ts`: request policy; at most two sends per request; the browser `apiClient` with `browserAuth`.
    - `src/lib/api/server.ts`: new read-only `authenticatedServerApiClient`, forwarding only a well-formed `lp_at`, always `no-store`.
    - `src/app/[locale]/providers.tsx`: `QueryClientProvider`.
    - `package.json` (dependencies and the `test:unit` script), `package-lock.json`, `src/lib/api/schema.ts` (generated).
    - Docs: `frontend/README.md`, `docs/architecture/frontend-architecture.md` (§2, §4, §5, new §5.1).
  - **Tests:**
    - New `npm run test:unit`: **53 passed**. These are Node logic tests on the Playwright runner, against an in-memory fake `fetch`; no new dependency.
    - The fake API fails a test with `RunawayRequestError` after 50 requests, so an unbounded retry fails at once.
    - **Mutation checks: 12/12 caught:** unbounded retry, refresh for auth endpoints, missing CSRF header, no `csrf_invalid` retry, token kept after a caller change, stale token stored after `clear()`, no in-tab refresh sharing, `409` not retried, lock fallback sending a second refresh, refresh without the lock, unvalidated forwarded cookie, retried 4xx queries.
    - The first mutation run hung on the unbounded-retry mutation: a microtask loop that Playwright's test timeout cannot interrupt. That led to the fail-fast guard. Every mutated file was restored and verified byte for byte.
  - **Verification:**
    - root `npm run check` passed (backend build 0 warnings, Prettier, `i18n:check`, ESLint, typecheck);
    - `test:e2e` 120 passed, 3 skipped (viewport-conditional by design), so the F4 localization behavior is unchanged;
    - `test:e2e:api` 5 passed against a locally started API (anonymous reads only; database identical before and after);
    - Markdown links and anchors checked; `git diff --check` clean.
  - **Limitations:**
    - Both resolved in S1.7b: `authenticatedServerApiClient` is used by the panel guards, and a `401` after the refresh leads to the login page.
- **S1.7b (completed 2026-11-06, approved):** sign-in, silent session resume, panel guards, user menu and sign-out. Frontend only; no backend change, no new dependency. Behavior: `docs/architecture/frontend-architecture.md` §5.2.
  - **Login** (`features/auth/components/login-form.tsx`, page `(auth)/login`):
    - React Hook Form + Zod with localized messages (`auth.validation`); the email format check runs in the browser only.
    - One generic message for every `auth.invalid_credentials`; own messages for `429`, CSRF/Origin and transport failures; the password is cleared after a failure.
    - On success: the query cache is replaced and `["me"]` seeded, then a full page load of the landing path in `effectiveLanguage`. The remember-me checkbox is removed.
  - **Silent resume:** with a valid panel `returnTo` and without `resume=0`, one coordinated refresh per page load, then `GET /me` and back to the validated path; otherwise the form.
    - **Loop prevention:** the one-time `lp_resumed=1` marker. Without the cookie, the proxy shows the form with `resume=0`; with it, the proxy removes the marker. A failed refresh never redirects.
  - **Return paths** (`lib/auth/return-to.ts`): same-origin panel paths only, normalized, at most 2,048 characters, no backslash, control character or scheme. A path in another role's panel falls back to the role's home.
  - **Proxy:** a role panel without `lp_at` gets `307` to `/{locale}/login?returnTo=…` (a hint only; `/dev` is not affected; F4 language and cookie rules kept). Panel rewrites carry the path for the server guard in `x-lp-return-to`, which the proxy always overwrites.
  - **Panel guards** (`lib/auth/session.server.ts`): `requirePanel(area)` in the three panel layouts.
    - `getCurrentUser()` reads `GET /me` (only `lp_at` forwarded, `no-store`, React `cache` per request).
    - `401` → login with `resume=0`; another role → that role's panel home; other failures → the error boundary.
    - The layouts render per request inside `[locale]/loading.tsx` (the build shows them as partial prerenders; responses are `private, no-store`). Cache Components stays enabled.
  - **User menu** (`features/auth/components/user-menu.tsx`, every panel top bar): name, email (both `translate="no"`) and role label.
    - **Sign-out:** `POST /auth/logout`, cache cleared, `/{locale}/login`. A failure says the user is still signed in and offers a retry.
    - **Back/forward cache:** a panel restored from it reloads.
  - **Session ended while open:** a query or mutation ending in `401` (after the refresh) in a panel goes to the login page with `resume=0` (`lib/auth/session-ended.ts`, wired into the query client); a failed sign-in never does.
  - **Language:** `effectiveLanguage` applies after sign-in. In panels, the switcher saves the choice with `PUT /me/language` before navigating (best effort).
  - **`/register`** is an invitation-only information page, linked from the login page only. The header, footer, mobile menu and home page CTAs no longer link to sign-up; their buttons lead to sign-in. `AuthUnavailableNotice` is kept, because the forgot/reset pages (S1.7c) still use it; its messages too.
  - **Messages** (bn/en): `auth.validation`, `auth.errors`, `auth.userMenu`, `auth.roles` and new `auth.login`/`auth.register` texts. Removed: `rememberMe`, `newHere`, `createAccount`, `fields.fullName`, the old register form texts, `navigation.auth.register`. The home CTA text now mentions invitation-only accounts. **The Bangla texts are drafts awaiting native-speaker review.**
  - **Tests infrastructure (decision 6):** a test-only `node:http` stub API (`tests/e2e/support/stub-api.mjs` with helpers in `support/stub.ts`).
    - Refuses to start without `LP_STUB_API=test-only`; loopback only; never imported by application code.
    - Mirrors cookies, Origin and caller-bound CSRF; logs every request, including the Next.js server's own `GET /me`.
    - `test:e2e` starts it and builds the app against it. The real-API suite moved to `playwright.api.config.ts` (`test:e2e:api`). Port `STUB_API_PORT` (default 15480).
  - **Files:**
    - New: `src/lib/auth/{return-to,session.server,session-ended}.ts`, `src/features/auth/{components/login-form,components/user-menu}.tsx`, `src/features/auth/{queries,schemas/login,lib/auth-error-message}.ts`, `playwright.api.config.ts`, `tests/e2e/auth.spec.ts`, `tests/e2e/support/{stub-api.mjs,stub.ts}`, `tests/unit/{return-to,auth-flow}.spec.ts`.
    - Modified: `src/proxy.ts`, `src/lib/auth/roles.ts`, `src/lib/query-client.ts`, `src/app/[locale]/providers.tsx`, the login, register and home pages, the three panel layouts, `panel-shell.tsx`, `panel-topbar.tsx`, `language-switcher.tsx`, `public-header.tsx`, `public-mobile-nav.tsx`, `config/navigation.ts`, `messages/{bn,en}/{auth,navigation,public}.json`, `playwright.config.ts`, `package.json` (scripts only), `scripts/ports.mjs`, the existing e2e specs (smoke, i18n, i18n-content, proxy: panels now sign in through the stub), `frontend/README.md`, `docs/architecture/frontend-architecture.md` (§2, §5, new §5.2), `docs/modules/security-zone.md` (status, §12).
    - Deleted: none.
  - **Tests:**
    - `npm run test:unit` **92 passed** (39 new: return paths, landing, login schema, error messages, session-ended wiring).
    - `npm run test:e2e` **202 passed, 3 skipped** (new `auth.spec.ts`: 35 tests per viewport; new proxy session-redirect tests; the existing panel tests sign in through the stub).
    - The 3 skips are by design: the public mobile-drawer test only runs on the mobile project (×2 languages), and the internal-links test only on desktop.
  - **First full e2e run: 187 passed, 15 failed, 3 skipped.** The 15 are unique test failures (no retries: retries run only in CI, and the log has none), all in the new `auth.spec.ts`, all test faults (no application change was needed):
    - **8:** `getByRole("alert")` also matched Next.js's route announcer (`#__next-route-announcer__`). Affected: "one generic message…" and "a network failure…", each in bn/en on desktop and mobile. Fix: the tests use the alert component's own locator.
    - **4:** the "no sign-up links" check matched the language switcher's own link to the other language's `/register`. Affected: the registration test in bn/en on desktop and mobile. Fix: switcher links (`hreflang`) are excluded.
    - **2:** the bn sign-out test (desktop and mobile) treated the browser's "Failed to load resource: 401" from the expected single silent-refresh attempt after signing out (no refresh cookie left) as an error. The en variant passed in that run only because the request finished after its assertion. Fix: resource failures are allowed in that test.
    - **1:** the mobile "no cached user data" test read the trigger's visible text, which on small screens is only the hidden label. Fix: it reads the name element.
    - 8 + 4 + 2 + 1 = 15. (An earlier report gave the first group as 12 and listed a fifth item; both were mistakes. The fifth item, a fragile clock-based e2e test of "session ended while the page is open", had already been replaced by deterministic unit tests before that run, so it never failed.)
  - **Additional hardening found while testing:** the back/forward-cache reload in the user menu.
  - **Mutation checks: 6 of 7 caught, every file restored and verified byte for byte, no timeouts:**
    - **caught (unit):** landing ignores the role; a failed sign-in treated as an ended session;
    - **caught (e2e, desktop and proxy projects):** proxy without the session redirect (11 failures); proxy ignoring the resume marker, i.e. a loop (2); panel guard without the role check (4); server forwarding every cookie (1).
    - **Missed:** removing only the `//` prefix check from `validateReturnTo`, an equivalent mutant: the same-origin check rejects every protocol-relative input on its own. Removing both guards together is caught ("rejects protocol-relative"). Both layers are kept as defense in depth.
  - **Verification:**
    - root `npm run check` passed (backend build 0 warnings, Prettier, `i18n:check`, ESLint, typecheck); `test:unit` 92 passed; `test:e2e` 202 passed, 3 skipped;
    - `test:e2e:api` not run: the real API was not running, and per the S1.7b instructions it was not started;
    - Markdown links and anchors checked (95, 0 problems);
    - `git diff --check`: exit code 0, no whitespace errors. It prints one notice, not an error: "in the working copy of `backend/src/LearningPlatform.Infrastructure/Persistence/Migrations/AppDbContextModelSnapshot.cs`, CRLF will be replaced by LF the next time Git touches it". That earlier S1 backend file has CRLF line endings in the working copy, all 803 lines, while `.gitattributes` sets `* text=auto eol=lf`, so Git will normalize it to LF when it is staged. Not touched in S1.7b;
    - local database row counts, migrations and write counters identical to the S1.7a baseline.
  - **Limitations:**
    - The real-API signed-in flow is untested (blocker below).
    - The language preference save is best effort.
    - After signing out, opening a panel makes one (failing) silent refresh request.
    - The back/forward-cache reload itself was not observed: browsers may not keep `no-store` panel pages in that cache at all, and the test only proves that "Back" after sign-out lands on the login page.
    - The stub API mirrors the contract but is not the API: S1.8 or the real-API run must confirm.
- **S1.7c (completed 2026-11-06, approved):** forgot password, password reset and invitation acceptance on the existing S1.4 endpoints. Frontend only; no backend change, no new dependency. Behavior: `docs/architecture/frontend-architecture.md` §5.3.
  - **Routes:** `/{locale}/forgot-password` (functional), `/{locale}/reset-password` (functional), new `/{locale}/accept-invitation` (`noindex`, like the reset page). `/register` stays invitation-only.
  - **Endpoints and contracts, as verified in the API code:**
    - `POST /auth/forgot-password {email}`: `202` for every address.
    - `POST /auth/reset-password {token, newPassword}`: `204`; every session is revoked and the cookies are cleared.
    - `POST /auth/accept-invitation {token, password}`: `204`, no session.
    - Failures: `400 auth.token_invalid` (never distinguished); `400 validation.failed` with the token kept usable; `403` CSRF/Origin; `429`; `503 auth.email_unavailable` (forgot-password).
  - **Forgot password:** one identical confirmation for every accepted request; never says whether an account exists. Own messages for `503`, `429`, CSRF and network failures.
  - **Reset and invitation:** one shared form (new password and confirmation; 10–512 characters, never trimmed; API field errors shown on the field).
    - `auth.token_invalid` shows "this link can't be used" (the reset page offers a new link).
    - Success clears the query cache and offers **Log in**; nothing signs the user in.
  - **Token handling** (`features/auth/lib/fragment-token.ts`):
    - Read once from `#token=` after mounting; only base64url of at most 128 characters is accepted.
    - Any fragment is removed from the address bar at once (`history.replaceState`).
    - The token is kept in a React ref only: never rendered, stored, logged or put in a query string; sent only in the POST body.
    - Another link opened in the same tab (a fragment-only navigation, `hashchange`) is read too and starts the form over. Found by the tests: first the page ignored such a link.
    - A reload after the cleanup shows "open the link from your email again", by design.
  - **Accessibility:** results receive focus (`role="status"`/`role="alert"`); a running request blocks further submits.
  - **Deleted:** `AuthUnavailableNotice` (decision 7: no references left) and its two messages.
  - **Messages** (bn/en): `auth.shared` (link check, password hint, log in), new `auth.validation` and `auth.errors` keys, the forgot/reset texts, and a new `auth.acceptInvitation` section. **The Bangla texts are drafts awaiting native-speaker review.**
  - **Stub API (test-only) extended:**
    - forgot, reset and accept endpoints with the API's semantics (`202` for any address; `auth.token_invalid` for unknown, expired, used, superseded or wrong-purpose tokens; policy field errors keeping the token; reset revokes sessions and clears cookies; acceptance creates no session);
    - invited users who cannot sign in before accepting;
    - control endpoints to issue tokens (what the API would email) and to count the reset emails.
  - **Files:**
    - New: `src/app/[locale]/(auth)/accept-invitation/page.tsx`; `src/features/auth/components/{forgot-password-form,token-password-form}.tsx`; `src/features/auth/lib/fragment-token.ts`; `src/features/auth/schemas/password.ts`; `tests/e2e/auth-recovery.spec.ts`; `tests/unit/account-tokens.spec.ts`.
    - Modified: the forgot-password and reset-password pages; `features/auth/lib/auth-error-message.ts`; `messages/{bn,en}/auth.json`; `tests/e2e/support/{stub-api.mjs,stub.ts}`; the smoke, i18n and i18n-content specs (the old notice is gone; the accept-invitation page is included); `frontend/README.md`; `docs/architecture/frontend-architecture.md` (§5, new §5.3); `docs/modules/security-zone.md` (status, §5.8 frontend note, §12).
    - Deleted: `src/features/auth/components/auth-unavailable-notice.tsx`.
  - **Tests:**
    - `npm run test:unit` **108 passed** (16 new: fragment parsing, forgot and new-password schemas, the `503` message).
    - `npm run test:e2e` **260 passed, 3 skipped** (new `auth-recovery.spec.ts`: 27 tests per viewport). The 3 skips are by design: the public mobile-drawer test only runs on the mobile project (×2 languages), the internal-links test only on desktop.
    - The stub tests check the frontend against the documented contract; they are not backend integration tests.
  - **E2E runs:**
    - **First run:** 252 passed, 8 failed (4 tests on 2 viewports).
      - 2 were a real defect, now fixed: the second link opened in the same tab was ignored (`hashchange`).
      - The others were test faults: a Bangla "too short" check also matched the field hint; a helper used the English labels on a Bangla page.
    - **A later full run under heavy machine load** (9.8 minutes instead of about 4): 256 passed, 4 failed. All 4 were S1.7b tests timing out while the panel still showed its loading state.
    - **Re-run of the whole suite with the machine otherwise idle:** 260 passed, 3 skipped, 4.2 minutes, no failures.
  - **Mutation checks: 5 of 5 caught, every file restored and verified byte for byte, no timeouts:**
    - token pattern accepting any characters (unit, 5 failures);
    - fragment not removed from the address bar (e2e, 12);
    - `auth.token_invalid` not shown as an unusable link (e2e, 1);
    - a second link in the same tab ignored (e2e, 2);
    - confirmation not compared (unit, 1).
  - **Verification:**
    - root `npm run check` passed (backend build 0 warnings, 0 errors; Prettier; `i18n:check` 224 keys identical in bn and en; ESLint; typecheck);
    - `test:e2e:api` not run: the real API was not running, and it was not started;
    - Markdown links and anchors: 96 checked, 0 problems;
    - `git diff --check`: exit code 0 (the known line-ending notice for `AppDbContextModelSnapshot.cs` only);
    - local database row counts, migrations and write counters identical to the S1.7a baseline.
  - **Resolved finding, pre-existing since S1.7b (fix applied 2026-11-06 and approved; it changes shared S1.7b code):**
    - **Symptom:** the e2e server logged `Error: Route "/[locale]/student|admin|marketing": Next.js encountered the unstable value crypto.randomUUID() while prerendering` (150 times in a clean run). It had not been noticed in S1.7b because only the test summaries were checked.
    - **Cause:** Next's runtime prerender for prefetches (Cache Components with `partialPrefetching`) runs the panel layouts with request data available. `cookies()` resolved, so the API client went on to create the request's correlation id (`crypto.randomUUID()`) during the prerender.
    - **Fix (`src/lib/api/server.ts`, the only change):** `authenticatedServerApiClient.get` now starts with `await connection()` (`next/server`, supported in the installed Next.js 16.4.4). During any prerender it never resolves, so no per-user read, cookie access or per-request value happens there; at request time it resolves immediately. Its only caller is `getCurrentUser()` (`requirePanel` in the three panel layouts). Authentication, `no-store`, cookie forwarding and caching are unchanged; nothing is suppressed.
    - **Verification after the fix:**
      - production build exit 0, no warnings or errors in its output, panels still partial prerenders;
      - root `npm run check` passed (backend 0 warnings, 0 errors; Prettier; `i18n:check` 224 keys; ESLint; typecheck); `npm run test:unit` 108 passed;
      - `npm run test:e2e` on an otherwise idle machine: **260 passed, 3 skipped**, 3.5 minutes. The Next.js server output (stderr, shown by Playwright as `[WebServer]`, the same capture that had shown the 150 errors) contained **no lines at all**: 0 prerender errors;
      - the tests for a per-request server `GET /me` forwarding only `lp_at`, no shared data between two users, `private`/`no-store` panel responses, sign-in landing per role, silent resume and its loop prevention, role-mismatch redirects, sign-out (and its failure), forgot password, reset password and invitation acceptance all passed on both viewports.
  - **Limitations:**
    - Real-API flows are untested (the S1.3c migration blocker below; there is also no real email delivery in the local setup).
    - A reload or a language switch on the reset/invitation page loses the token by design (the user reopens the link).
    - The token is in memory for the page's lifetime until it is used or rejected.
- **S1.7d (completed 2026-11-07, approved):** Profile › Security on the S1.6 APIs. Frontend only; no backend change, no new dependency. Behavior: `docs/architecture/frontend-architecture.md` §5.4.
  - **Approved decisions (2026-11-07):**
    1. Routes `/{panel}/security` for Student, Admin and Marketing.
    2. A Security link in each panel's navigation and in the user menu.
    3. The current session gets a "This device" badge and no end button (users log out instead).
    4. A read-only account summary (name, email, role, language).
    5. The raw user agent as escaped text, clipped, with the full value one click away; no parser, no dependency.
  - **Pages:** `/student/security`, `/admin/security`, `/marketing/security`.
    - The existing panel guard applies; the page reuses the layout's `GET /me` (React `cache`).
    - Breadcrumbs and `aria-current` follow from the new navigation item.
  - **Account summary** (server-rendered, the caller's own data in a `private, no-store` page): name and email (`translate="no"`), role label, interface language ("(platform default)" when no preference is stored).
  - **Sessions** (`GET /me/sessions`, fetched in the browser only, query key `["me", "sessions"]`):
    - **Privacy:** IP addresses and user agents are never in server-rendered HTML, URLs, logs or shared caches; they are rendered as React text (escaped) and marked `translate="no"`.
    - **Labels:** "Last sign-in or refresh" for `lastSeenAt` (never "last active"); "Expires unless used" for `expiresAt`.
    - **Ending one or all others:** confirmed with an AlertDialog, then the list reloads. `404 auth.session_not_found` gives the "had already ended" notice. The ended count uses ICU plurals in bn and en.
    - **Session ended meanwhile:** a `401` leads to the login page (S1.7b handling).
  - **Change password** (`PUT /me/password`): current password, then the new one with its confirmation (10–512, never trimmed, no "must differ" rule).
    - **Success:** invalidates `["me"]`, which also refreshes `["me", "sessions"]`. The replacement cookies and a new CSRF token are used from then on.
    - **Errors:** `auth.password_incorrect` on the current-password field (generic, the field cleared); API policy errors on the new-password field; `429`, CSRF and network failures with the shared messages.
  - **Localization finding (24-hour clock approved 2026-11-07 for both languages):** the shared named `time` format (unused until S1.7d) printed "11:24 PM" on Bangla pages, because CLDR's Bangla day periods are the Latin "AM"/"PM", and the leftover check flagged it.
    - **Changed:** `src/i18n/formats.ts` `time` now uses the 24-hour clock (`hourCycle: "h23"`, "23:24"), digits only in both languages. Recorded in `docs/architecture/localization.md`.
    - **Alternative:** keep the 12-hour clock and allow "AM"/"PM" on Bangla pages.
  - **Messages** (bn/en): new `account` namespace (registered in `i18n/request.ts` and the e2e catalogs), `navigation.panels.security`, `auth.validation.currentPasswordRequired`, `auth.errors.passwordIncorrect`. **The Bangla texts are drafts awaiting native-speaker review.**
  - **Stub API (test-only) extended to the S1.6 contract:**
    - sessions record the sign-in's IP address and user agent, `createdAt`, `lastSeenAt`/`expiresAt` (moved by refresh);
    - `GET /me/sessions` (active only, most recent first, `isCurrent`);
    - `DELETE /me/sessions/{id}`: own active sessions only, every other case the same `404 auth.session_not_found`; ending the current one clears the cookies;
    - `POST /me/sessions/revoke-others` (count; the current session stays);
    - `PUT /me/password`: current password verified (`auth.password_incorrect`), the policy applied, every session ended, a replacement session issued with new cookies;
    - authorization before the CSRF check, refresh tokens consumed on revocation.
  - **Files:**
    - New: `src/app/[locale]/{student,admin,marketing}/security/page.tsx`; `src/features/account/{queries,schemas}.ts`; `src/features/account/components/{security-page,account-summary,sessions-list,change-password-form}.tsx`; `messages/{bn,en}/account.json`; `tests/e2e/account-security.spec.ts`; `tests/unit/{change-password,time-format}.spec.ts`.
    - Modified: `src/config/navigation.ts`, `src/features/auth/components/user-menu.tsx` (Security link), `src/components/layouts/panel-topbar.tsx`, `src/i18n/request.ts`, `src/i18n/formats.ts` (24-hour `time`); `messages/{bn,en}/{auth,navigation}.json`; `tests/e2e/support/{stub-api.mjs,stub.ts,i18n.ts}`; `tests/e2e/{i18n-content,smoke}.spec.ts` (the Security pages added to the leftover, 390 px, title and internal-link checks; the leftover test marked slow because it walks every page); `frontend/README.md`; `docs/architecture/frontend-architecture.md` (§5, new §5.4); `docs/architecture/localization.md`; `docs/modules/security-zone.md` (status, §5.10 note, §12).
    - Deleted: none.
  - **Tests:**
    - `npm run test:unit` **115 passed** (7 new: the change-password schema, the query-key relation, the 24-hour time format).
    - `npm run test:e2e` **306 passed, 3 skipped**: `account-security.spec.ts` with 23 tests per viewport, plus the Security pages in the shared checks. The 3 skips are by design: the public mobile-drawer test only on mobile (×2), the internal-links test only on desktop.
    - The final run took 9.2 minutes on a loaded machine. The Next.js server output (`[WebServer]`) had **no lines at all**.
    - The stub tests check the frontend against the documented contract; they are not backend integration tests.
  - **E2E runs before the final one:**
    - **First full run:** 304 passed, 2 failed: the leftover check found "PM" on the Bangla Security pages, the localization finding above.
    - **Then** two test timeouts appeared under load, at 30 s:
      - the leftover test now walks more pages (34.5 s when run alone) → `test.slow()`;
      - tests that use a second browser context took 20–25 s on mobile → `test.slow()` in the shared helper;
      - one test's full-page navigation to the login page (after a 401 and a failed refresh) needed more than 5 s → a 15 s wait for that assertion.
    - No application change was needed for the timeouts.
  - **Mutation checks: 6 of 6 caught, every file restored and verified byte for byte, no timeouts:**
    - an end button on the current session (2 failures);
    - an already-ended session reported as an error (1);
    - no refresh after a password change (1);
    - ending without a confirmation (7);
    - the user agent rendered as HTML (1);
    - the current password not required (unit, 1).
  - **Verification:**
    - root `npm run check` passed (backend build 0 warnings, 0 errors; Prettier; `i18n:check` 7 namespaces, 277 keys identical in bn and en; ESLint; typecheck);
    - `test:e2e:api` not run (the real API is not running and was not started);
    - Markdown links and anchors checked; `git diff --check` exit 0;
    - local database identical to the recorded baseline.
  - **Limitations:**
    - Real-API flows are untested (the S1.3c migration blocker below).
    - Session times show in the browser's time zone.
    - The IP address and user agent are those of the sign-in, as the API records them.
    - Bangla texts are drafts.
- **S1.7e/S1.7f (folded in, no separate steps):** the signed-in end-to-end tests on the test-only stub (planned for S1.7e) were built step by step in S1.7b–S1.7d, and each step carried its own documentation and final verification (planned for S1.7f). **S1.7 was declared complete on approval of S1.7d (2026-11-07). Admin › Users is excluded from S1.7** and remains scheduled separately.
- **Blocker for real signed-in API testing:** the local database lacks the S1.3c migration (`Identity_SessionSecurityStamp`). Signed-in testing against the real API stays blocked until a verified backup, applying the migration and the SuperAdmin bootstrap are separately approved. Until then, signed-in flows are tested against the stub API only.

#### S1.6: sessions and account security (completed 2026-11-06, approved)

Design and behavior as implemented: `docs/modules/security-zone.md` §5.10. Backend only (the Profile › Security pages are S1.7). No migration and no new package; nothing was run against the local database.

- **S1.6a (approved):** `GET /api/v1/me/sessions` (active sessions only, most recently seen first; `id`, `createdAt`, `lastSeenAt`, `expiresAt`, `ipAddress`, `userAgent`, `isCurrent`), `DELETE /api/v1/me/sessions/{id}` (own sessions only, ownership checked under the session lock; `404 auth.session_not_found` otherwise; the current one signs out and clears the cookies), `POST /api/v1/me/sessions/revoke-others` (`200 {revokedSessions}`). Reason `revoked_by_user`; audit `auth.session_revoked`, `auth.other_sessions_revoked`.
- **S1.6b (approved):** `POST /api/v1/users/{id}/sessions/revoke` (`sessions.manage`, SuperAdmin only; the S1.5 target rules through the shared `ManagedAccountGuard`; `200 {revokedSessions}`). Reason `revoked_by_admin`; audit `identity.user_sessions_revoked`. Status, stamp and account tokens untouched. The self-change error text was generalized ("You cannot do this to your own account.") for both endpoints.
- **S1.6c (approved):** `PUT /api/v1/me/password` (`204` with replacement cookies). Identity verifies the current password (`400 auth.password_incorrect`, generic; failures count toward the lockout; `auth.lockout` with source `failed_password_changes`), the policy applies, 5 attempts per user per 15 minutes (`RateLimiting:PasswordChange`). One transaction: new hash and stamp, password-reset links superseded (invitation and verification links kept), every session revoked (`password_changed`), a replacement session and refresh token, audit `auth.password_changed`. A session or account ended meanwhile is `401 auth.session_invalid` with the cookies cleared.
- **S1.6d (done 2026-11-06, awaiting final review):** documentation (`security-zone.md` §5.10 and status, §9 list, §10, §12, cleanup note; `docs/api/README.md`; `backend/README.md`; `backend-architecture.md`; `system-overview.md`; `module-roadmap.md` status). Review fix: the password change locked the current session before the user's other sessions, which deadlocked with a concurrent revoke-others from another session (reproduced: a 500 on every run); it now locks the user's active sessions in database id order like every bulk revocation, with a regression test.
- **Verification (S1.6d):** backend `dotnet test` **1,035 passed, 0 skipped** (442 unit + 593 integration, including the log-exposure and concurrency tests); `dotnet build` 0 warnings; `npm run check` passed; frontend `test:e2e` 120 passed, 3 skipped (viewport-conditional by design); `test:e2e:api` 5 passed against a locally started API (anonymous reads only; the first of four runs failed and its output was not captured, the next three passed); API and Worker start in Development without warnings; Markdown links and anchors: 93 checked, 0 broken; `git diff --check` clean.
- **Deferred / limitations:** cleanup of expired and revoked sessions and consumed refresh tokens (no job, no retention rule; with the pending retention decision); per-instance rate limits; an administrator view of another user's sessions (not documented); the frontend (S1.7). Resolved in S1.8: sign-in and logout revoked two presented sessions in arbitrary order (rare: only when the access and refresh cookies name different sessions), which could deadlock with a concurrent multi-session operation; both now lock in the database's id order (`RevokeManyAsync`).

#### S1.5: user management (completed 2026-11-06)

Design and behavior as implemented: `docs/modules/security-zone.md` §5.9. Backend only (the Admin › Users pages are S1.7). No migration and no new package; nothing was run against the local database.

- **S1.5a (approved):** `GET /api/v1/users` (paged; filters `role`, `status`, `invitationPending`; `search` on email and name, case-insensitive, wildcards literal, at most 100 characters; sort whitelist `createdAt`, `fullName`, `email`, `lastLoginAt`, default `-createdAt`; deleted accounts excluded) and `GET /api/v1/users/{id}` (`404 identity.user.not_found`). `users.read`, SuperAdmin only; other callers see nothing. `IUserReadQueries` (no-tracking EF Core projections; no secret column is read). Approved logging hardening: `Microsoft.AspNetCore.Hosting.Diagnostics` pinned to `Warning` in the API's `appsettings.json`, so search terms in query strings never reach the logs.
- **S1.5b (approved):** `POST /api/v1/users/{id}/status` (`users.manage-status`; reason 1–500 characters for non-active statuses, cleared for `Active`; optional future `suspendedUntil` only for `Suspended`). Self-change and SuperAdmin targets `422` (`identity.user.self_change_forbidden`, `identity.user.last_superadmin`, new `identity.user.superadmin_protected`); blocking or unblocking by a non-SuperAdmin `403 identity.user.unblock_forbidden`. One transaction, user row first: status, every outstanding account token superseded and every session and refresh-token family revoked (`account_status_changed`) for any non-active result, audit `identity.user_status_changed`. The security stamp is not renewed; reactivation restores nothing; an expired suspension allows access while the status stays `Suspended`.
- **S1.5c (done 2026-11-06, awaiting final review):** documentation (`security-zone.md` §5.9 and §3.2/§5.8/§9/§10/§12, `docs/api/README.md`, `backend/README.md`, `backend-architecture.md`, `system-overview.md`) and `.env.example` corrected (`Jwt__Issuer=LearningPlatform.API`, `Jwt__Audience=LearningPlatform`, `Auth__RefreshTokenDays`, `Auth__Refresh__ReuseGraceSeconds`, Auth cookie and Data Protection variables, an explicit signing-key requirement).
- **Verification (S1.5c):** backend `dotnet test` **964 passed, 0 skipped** (405 unit + 559 integration, including the log-exposure and concurrency tests); `dotnet build` 0 warnings; `npm run check` passed; API and Worker start in Development with no warnings (anonymous checks only); the query-string logging probe finds no search term; Markdown links and anchors: 91 checked, 0 broken; `git diff --check` clean; no secret value in any changed file.
- **Deferred:** account deletion (a separately approved milestone; it must supersede tokens and revoke sessions like a status change), role changes (S2), profile editing, manual unlocking, scope rules for non-SuperAdmin readers (S2–S4), ICU collation and trigram search indexes, the Admin › Users frontend (S1.7; the generated API types are regenerated there).

#### S1.4c–S1.4f: account tokens, email, password reset, invitations (completed 2026-11-06)

Design and behavior as implemented: `docs/modules/security-zone.md` §5.8. No migration (the S1.1 `identity.account_tokens` table is used as is); nothing was applied to or run against the local database.

- **S1.4c (approved):** hashed, purpose-bound, single-use account tokens with supersede and atomic consumption; `ITransactionRunner.ExecuteWithOutcomeAsync` (explicit commit/rollback); `IEmailSender` (`Disabled` default, `Development` log-only sender, startup checks), bilingual templates, `Frontend:BaseUrl` links with the token in the fragment; account rate-limit configuration. Review fixes: shared commit/rollback-faithful unit-test transaction fake; email rate-limit keys normalized at the limiter.
- **S1.4d (approved):** `POST /auth/forgot-password` (always `202`), `POST /auth/reset-password` (sessions revoked, lockout cleared, cookies cleared; rejected password rolls back; ineligible account consumes the token with `auth.password_reset_failed`). Found and fixed: a lock-order deadlock between consuming and issuing tokens for one user; singleton limiters depending on a scoped service (the API did not start in Development; guarded by `ApiCompositionTests`).
- **S1.4e (approved, including the resend `202` correction):** `POST /users/invitations` (SuperAdmin → AcademicAdmin only; role derived from the type; account created through Identity without a password; 7-day token; email after the commit; `201` without the token; `409` for a used address, concurrent invitations serialized per address), `POST /users/{id}/invitations/resend` (pending invitations the caller may manage; supersedes earlier links; `404` otherwise; 3 per invitation per hour), `POST /auth/accept-invitation` (sets the password, confirms the email, keeps the role; `204`, no session; rejected password rolls back; an account that can no longer accept consumes the token with `identity.invitation_accept_failed`). Audit: `identity.invitation_created`, `_resent`, `_accepted`, `_accept_failed`.
- **S1.4f (done 2026-11-06, awaiting final review):** security review of S1.4c–S1.4e against S1-00 and S1.4b (token handling, purpose separation, supersede, expiry, replay, concurrency, rollback, eligibility, delivery failures, limiter keys, authorization, CSRF/Origin, generic answers, logs/audit/exceptions/responses): no new defect found, no code changed. Documentation completed: `docs/modules/security-zone.md` §5.4/§5.5/§8 and §5.8 (final response codes, Development vs production configuration, shared API/Worker configuration, sensitive data, known limitations), `docs/api/README.md` (error codes, request and response bodies), `backend/README.md` (go-live requirement), `docs/architecture/backend-architecture.md` (interfaces, `ITransactionRunner`, templates, email outbox), `docs/architecture/system-overview.md` (invitations, settings, startup checks), `.env.example` (the S1.4 settings).
- **Final endpoint codes:** `POST /auth/forgot-password` `202`; `POST /auth/reset-password` `204`; `POST /auth/accept-invitation` `204`; `POST /users/invitations` `201`; `POST /users/{id}/invitations/resend` `202`. Errors: §5.8.
- **Verification (S1.4f):** backend `dotnet test` **819 passed, 0 skipped** (311 unit + 508 integration, including the log-exposure and concurrency tests); `dotnet build` 0 warnings; `npm run check` passed (backend build, Prettier, i18n 171 keys in `bn`/`en`, ESLint, typecheck); API and Worker start in Development with no warnings (anonymous checks only); Markdown links and anchors: 89 checked, 0 broken; `git diff --check` clean.
- **Deferred (details in security-zone §5.8):** a production email provider with an outbox delivered by the Worker (required before go-live; `emailSent` then means "queued"); the S1.5 follow-up recorded above (done in S1.5b); cleanup of consumed/expired tokens and never-accepted invited accounts (with the retention decision); Marketing and Student invitations (S3/S4); frontend reset and invitation pages (S1.7); native review of the Bangla texts; per-instance rate limits.
- **Pre-existing `.env.example` inaccuracies noticed in S1.4f:** corrected in S1.5c (see S1.5).

#### S1.4a: Data Protection certificate rotation (completed 2026-11-05, approved)

- **Configuration:** the current certificate is unchanged (`DataProtection:Certificate:Path` + `:Password`, or `:Thumbprint`); new `DataProtection:PreviousCertificates:N:Path` + `:Password`, or `:Thumbprint` (zero or more) only decrypt older keys. Existing configurations without previous certificates behave exactly as before.
- **Implementation:** `DataProtectionCertificateLoader` loads and validates the previous certificates (load, RSA private key, not not-yet-valid, not the current one, no duplicates; an expired previous certificate is accepted because keys it encrypted stay in use after it expires; any invalid entry stops startup without revealing paths or passwords). `DataProtectionSetup` passes the current certificate to `ProtectKeysWithCertificate` and the current plus all previous certificates to `UnprotectKeysWithAnyCertificate` (built-in ASP.NET Core APIs; no custom encryption). The startup log lists previous certificates by thumbprint and expiry only. API and Worker share the registration (Infrastructure) and the fixed application name.
- **Tests (temporary certificates, disposable database):** `DataProtectionRotationTests` (keys from the old certificate readable after rotation only while it is configured as previous; new keys encrypted with the current certificate; two previous generations; API host and Worker composition share application name, certificates and key ring), 11 new `DataProtectionCertificateTests` cases (no previous certificates is the unchanged default; valid and expired previous certificates register; 8 invalid configurations stop startup). Removing the previous certificates from the decryption list makes the three rotation tests that need them fail.
- **Verification:** backend `dotnet test` **542 passed** (220 unit + 322 integration); `dotnet build` 0 warnings. The real API and Worker started with the unchanged local configuration (no previous certificates): certificate loaded, `GET /auth/csrf` read the existing local key, no warnings. The local key ring still holds its single key; the local certificate and user secrets were not changed.
- **Documentation:** `backend/README.md` ("Rotating the Data Protection certificate": settings, two-phase procedure, retirement with a key-dates query, consistency, Production/Staging secrets), `docs/modules/security-zone.md` §5.6.
- **Decision to confirm:** expired *previous* certificates are accepted (the brief asked that expired configured certificates fail at startup; applied to previous certificates, that would make retaining the old certificate through the key lifetime impossible). The current certificate must still be within its validity period.

#### S1.3: authentication API (completed 2026-11-05)

Design and as-built rules: `docs/modules/security-zone.md` §2b (decisions D-1–D-13) and §5.7. Operator steps: `backend/README.md` ("JWT signing key", "Authentication, cookies and rate limits", "Production and Staging requirements"). Each sub-step was reviewed and approved before the next.

| Sub-step | Scope |
|---|---|
| S1.3a | JWT (HS256, `kid`, rotation via `Jwt:PreviousSigningKeys`, startup validation; the bootstrap command needs no JWT settings), token only from the `lp_at` cookie, secure-by-default fallback policy (unknown routes keep 404, D-12), role policies, anonymous allowlist test. Package `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.14 (API only) |
| S1.3b | Origin/Referer check and Antiforgery (`X-CSRF-TOKEN`, `lp_csrf` cookie) on every state-changing request; `GET /api/v1/auth/csrf`; `Auth:Cookies:Secure` (false only in Development) |
| S1.3c | Migration `20261105062942_Identity_SessionSecurityStamp` (D-1); session store; session validation in PostgreSQL on every request (D-13, nothing cached); `503 server.unavailable` when the database cannot be reached |
| S1.3d | `POST /api/v1/auth/login` (user-row lock, Identity password check and lockout with `TimeProvider`, identical failures with one hash verification each, refresh token, cookies, `MeResponse`); built-in per-instance rate limits; audit `auth.sign_in`, `auth.sign_in_failed`, `auth.lockout`; code-defined permission catalog (moved forward from S1.3f, approved) |
| S1.3e | `POST /api/v1/auth/refresh` (session row locked first, atomic consumption, sliding 14 days, 10 s reuse grace for the immediate predecessor, family revocation on replay, `auth.refresh_token_reused`); `POST /api/v1/auth/logout` (own session only, idempotent, `auth.sign_out`); refresh and sign-out rate limits |
| S1.3f | `[RequirePermission]` policies (SuperAdmin all permissions, other roles none until S2); `GET /api/v1/me` (reuses the session check's query); `PUT /api/v1/me/language` (enabled languages or `null`, own user only, 20/min) |
| S1.3g | Security review, trusted-proxy configuration, log-exposure test, documentation, full verification |

**Defects found and fixed during S1.3** (each with a regression test):
- S1.3d: two Identity updates in one unit of work failed (`NoAutoSaveUserStore.UpdateAsync` re-attached tracked users); fixed in the store.
- S1.3e: the Worker could not start in Development since S1.3d (an Application handler needed a setting only the API registered); settings moved to Infrastructure; `WorkerCompositionTests` builds the Worker's services with startup validation.
- S1.3e: a malformed `lp_rt` cookie caused a 500 (sign-in, refresh, sign-out); strict token parsing.
- S1.3e: lock order changed to session-first to avoid a refresh/replay deadlock (approved).
- S1.3f: the new `/me` handler would again have broken the Worker; `SystemCurrentUserProfile` registered (caught by `WorkerCompositionTests`).
- S1.3g: forwarded headers were trusted only from loopback with no configuration hook, so behind a non-loopback reverse proxy every client would share one rate-limit bucket and be recorded with the proxy's IP. Added `ForwardedHeaders:KnownProxies` / `KnownNetworks` (default unchanged: loopback only; last hop only; invalid entries stop the host).

**S1.3g security review (no other changes needed):** JWT validation and rotation, cookie attributes and startup enforcement, Origin and CSRF ordering, session and security-stamp checks, login lockout and rate limiting, refresh rotation and replay, permission and role enforcement, `/me` and language update, audit and redaction, API and Worker registration were reviewed against the approved decisions. Confirmed: EF sensitive-data logging and developer exception pages are off; JWT error details are not sent; request logging records method, path and status only; validation messages do not echo values.

**Verification (S1.3g, 2026-11-05):**
- `dotnet build`: 0 warnings, 0 errors. `dotnet ef migrations has-pending-model-changes`: no changes.
- Backend `dotnet test`: **527 passed** (220 unit + 307 integration, Testcontainers; 0 failed, 0 skipped).
- `npm run check`: passed. Frontend `test:e2e`: **120 passed, 3 skipped** (by design). `test:e2e:api` (API running against the local database, read-only requests): **5 passed**.
- Real API against the local database (anonymous GET requests only): health, system, localization and CSRF 200; `/me` 401; no warnings or errors in the log.
- Real Worker (Development, connection strings as process-only environment variables): started, certificate loaded, no warnings, graceful shutdown, no secrets in its output.
- New S1.3g tests: `TrustedProxyTests` (client IP only via trusted proxies, last hop only, per-client rate limits, forwarded HTTPS scheme, invalid configuration), `LogExposureTests` (verbose logs of a full sign-in/refresh/replay/sign-out lifecycle contain no password, token, cookie value, stamp, hash, signing key or certificate password).

**Local database:** the S1.3 migration is **not applied locally** (only `Platform_AddLanguagesAndSettings` and `Identity_Initial`). No users, sessions or audit rows exist locally; no bootstrap was run. Signed-in testing against the local database requires applying `Identity_SessionSecurityStamp` first (after a verified backup and separate approval).

**Known limitations and deferred work:**
- Frontend authentication (login form, refresh with Web Locks, CSRF handling, sign-out, `/me` in panel layouts, `proxy.ts` redirect, language sync, `schema.ts` regeneration, removing "Remember me" and the public sign-up links): **S1.7**.
- Password reset, invitations and email: **done in S1.4**; user management and status changes: **done in S1.5**; session list and revocation, administrator revocation and password change: **done in S1.6** (see above; deletion, role changes, profile editing and unlocking deferred). session list, "sign out other sessions", password change (S1.6); permission tables and editing (S2/SZ-03); SuperAdmin 2FA and security headers (SZ-08, required before go-live).
- Session clean-up: expired/revoked sessions and consumed refresh tokens are not deleted; still deferred to a session-management/retention decision (with the pending audit-retention decision). S1.6 added no cleanup job and no retention rule.
- Data Protection certificate rotation with an overlap (old certificate kept for decryption): **resolved in S1.4a** (see above).
- Rate limiting is per API instance; a distributed limiter is a later decision. Account lockout is global.
- Concurrent sign-ins create separate sessions; replay of an older refresh token within the grace period revokes the session (approved behavior).
- Production cookie `Domain` (`www.`/`api.`) awaits the deployment domain. Production HTTPS, trusted proxies and explicit CORS origins are deployment configuration (documented, not configured).
- Resolved in S1.8: a malformed-JSON 400 from model binding (and every controller `Result` error) was served as `application/json`; all are `application/problem+json` now, without parser details.

**Blockers:** none for S1.7 planning. Signed-in local testing of the frontend needs the S1.3 migration applied to the local database (verified backup and separate approval).

#### S1.2: SuperAdmin bootstrap and audit write path (completed 2026-11-05)

Approved decisions A–I and safeguards (2026-11-05); design in `docs/modules/security-zone.md` §9.1–§9.2, operator steps in `backend/README.md` → "First SuperAdmin bootstrap".

- **Application:**
  - `Common/Auditing`: `IAuditLog`, `AuditEvent`, `AuditRedactor`.
  - `Common/Abstractions/IRequestContext`; `Common/Privacy/EmailMask`.
  - `Identity/`: `IdentityErrorCodes`, `Accounts/IUserAccountService` + `NewUserAccount`, `Bootstrap/BootstrapSuperAdmin` (command with the password hidden from `ToString()`, validator, handler).
  - `InternalsVisibleTo` for the unit tests.
- **Domain:** `Identity/AccountLimits` (email/full-name/reason lengths shared with `ApplicationUser`).
- **Infrastructure:**
  - `Identity/IdentitySetup`: `AddIdentityCore` with the D15 password/lockout options; no sign-in, token providers or role store.
  - `Identity/NoAutoSaveUserStore` and `Identity/UserAccountService`: row lock on the SuperAdmin role, any SuperAdmin counts.
  - `Auditing/EfAuditLog`.
- **API:**
  - `Common/Commands/BootstrapSuperAdminCli`: `bootstrap-superadmin` command mode; exit codes 0/1/2/3; masked email; reminder to remove the password.
  - `Common/Security/HttpRequestContext`.
  - `Program.cs` enters command mode only for an exact first argument.
- **Worker:** `Common/SystemRequestContext`.
- **Schema drift, approved option (a):** registering Identity's options gave 5 columns a maximum length (`users.phone_number` 256; `user_logins.login_provider`/`provider_key` and `user_tokens.login_provider`/`name` 128) that `Identity_Initial` does not have.
  - They are pinned to `text` (`IdentityColumnMapping.KeepUnboundedText`).
  - No migration was added; `Identity_Initial` is unchanged.
  - `dotnet ef migrations has-pending-model-changes`: "No changes have been made to the model since the last migration."
  - `IdentityModelDriftTests` covers the model with and without DI, and every mapped column against the migrated schema. Removing one pin made all three tests fail; the change was then restored.
- **Verification (2026-11-05):**
  - `npm run check` passed (0 warnings).
  - `dotnet test`: **259 passed** (163 unit, +111; 96 integration, +27).
    - Unit tests: redaction including false positives, action names, email masking, command `ToString`, validator, and the handler with fakes.
    - Integration tests: drift, Identity core services, audit writes (commit, rollback, redaction, request context), the bootstrap as a real child process (exit 0, then 3), validation (exit 2, and a normal host start creates no user), and 6 concurrent runs (exactly one SuperAdmin).
  - Frontend `test:e2e`: 120 passed, 3 skipped.
  - The API started against the local database: `/health/live` 200, `/health/ready` Healthy, no warnings. The local database was unchanged afterwards (1 Data Protection key, 0 users, 0 audit rows, 2 migrations).
- **Found during verification (pre-existing):** the Testing environment has no Serilog sink (only Development and Production configure one). The child-process test adds the console sink through an environment variable.
- **Not done by design:** the bootstrap was **not** run against the local database (decision I; the user runs it). No migration; nothing committed or pushed.
- **Worker startup verified (2026-11-05, after review):**
  - Started in Development with the PostgreSQL and Redis connection strings supplied as process-only environment variables; its user secrets still hold only the certificate settings (see S1.1).
  - The Data Protection certificate loaded (log: thumbprint and expiry only), with no warnings or errors.
  - `SystemRequestContext` is confirmed indirectly: the Development host validates all registrations at build, including the audit log's `IRequestContext` dependency.
  - Stopped gracefully ("Application is shutting down"); no secrets in the output; user secrets and the local database unchanged.

#### S1.1: identity persistence and Data Protection (completed 2026-11-05)

- **Packages:** `Microsoft.AspNetCore.Identity.EntityFrameworkCore` and `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` 10.0.14 (Infrastructure only; same patch level as EF Core 10.0.14). No other dependency changed.
- **Domain:** `Identity/` (`Role`, `SystemRoles` with 4 fixed ids, `AccountStatus`, `AccountToken`, `AccountTokenPurpose`, `Session`, `RefreshToken`, `TokenHash`, basic `StudentProfile`), `Audit/` (`AuditLog`, `AuditOutcome`), `Common/IAuditable` (the audit interceptor now fills every `IAuditable`).
- **Application:** `ITransactionRunner` (D17); `IAppDbContext` comment corrected (D17).
- **Infrastructure:** `Identity/ApplicationUser`; `AppDbContext : IdentityUserContext<ApplicationUser, Guid>` with Identity schema version 2 fixed and `IDataProtectionKeyContext`; configurations for all identity, audit and Data Protection tables; `TransactionRunner`; `Platform/DataProtection` (certificate loading and validation at startup, keys persisted and encrypted, shared application name `LearningPlatform`, thumbprint/expiry logging).
- **Migration `20261105013537_Identity_Initial`:** reviewed (Up/Down code, model snapshot with zero changed lines for the existing model, generated SQL). Up creates only S1.1 objects plus the hand-written append-only trigger; Down drops only those objects and the `identity`/`audit` schemas with `RESTRICT`; neither touches `platform.languages`, `platform.settings` or the F4 history row.
- **Verification:** `npm run check` passed (0 warnings). Backend 121 passed (+15 unit: entities, roles, Identity architecture rule; +22 integration: schema and constraints, transaction runner, append-only trigger, rollback to F4 and re-apply with F4 data preserved, idempotent script run twice, Data Protection round trip with encrypted keys, Worker-like host sharing keys, foreign certificate rejected, 7 certificate validation cases). Frontend `test:e2e` 120 passed/3 skipped, `test:e2e:api` 5 passed. The API and the Worker started with the development certificate (log: thumbprint and expiry only).
- **Local database (2026-11-05):** a backup was created and verified first: `%USERPROFILE%\.learning-platform\backups\learning_platform_before_identity_initial_20261105-075226.dump` (pg_dump, custom format; readable with `pg_restore --list`). Then `dotnet ef database update 20261105013537_Identity_Initial` applied the migration to Docker PostgreSQL (`learning_platform` on `localhost:5433`). Verified afterwards:
  - **History:** `20261104040248_Platform_AddLanguagesAndSettings` and `20261105013537_Identity_Initial` (both 10.0.14), nothing else.
  - **Objects:** schemas `identity` and `audit`; the 9 `identity` tables, `audit.audit_logs` and `platform.data_protection_keys`; the 4 fixed roles with their fixed ids; 18 indexes, including the partial unique email/user-name indexes and the partial active-session index; 5 check constraints; the append-only trigger `trg_audit_logs_append_only` (enabled, BEFORE UPDATE OR DELETE).
  - **F4 data unchanged:** identical to a snapshot taken before the migration: `bn` and `en` with all columns, `localization.default_language = "bn"` with its original timestamp, and the F4 history row.
  - **Health:** the API started against the migrated database with the development Data Protection certificate (log: thumbprint and expiry only, no warnings, no credentials). `/health/live` 200; `/health/ready` and `/api/v1/system/health` Healthy (PostgreSQL and Redis); `/api/v1/localization` correct.
- **Found during verification (not caused by S1.1):** the Worker's user secrets have no connection strings, so `npm run worker` fails before Data Protection is reached. The root README now says the Worker needs its own connection strings.
- **Not changed:** frontend, API contracts and endpoints, authentication behavior (no Identity services, sign-in or JWT yet), Docker configuration. Nothing committed or pushed.

### S1-00: Security Zone and localization architecture (approved 2026-11-04)

Assessment and planning only. No code, configuration, schema or package changes.

**Sources:**
- Master Instruction Zone 2, Parts 8 and 15, and the **new Part 21 (Bangla and English)**, added on the project owner's instruction.
- The architecture docs.
- The owner's decisions of 2026-11-04.

The SZ-/LZ- codes, the four account statuses, SuperAdmin 2FA and bilingual support were not in the repository before. They are now documented as approved requirements.

**Decisions (full table and rules: `docs/modules/security-zone.md` §2):**

| # | Decision | Final |
|---|---|---|
| D1 | SZ-01 + SZ-02 | One milestone S1, separate code boundaries |
| D2 | Identity | ASP.NET Core Identity isolated in Infrastructure (`IdentityUserContext`, no Identity role tables) |
| D3 | Roles | One primary role per user: `users.role_id`; User, Role, Permission and RolePermission are separate; four fixed roles |
| D4 | Class | No Class entity in Security; assignments reference `academic.classes` after L1 |
| D5 | Login | Email; phone/SMS out of scope |
| D6 | Email | `IEmailSender`; Development logs links server-side only; no production provider yet |
| D7 | Data Protection | Keys in PostgreSQL, **encrypted at rest with an X.509 certificate** (approved 2026-11-04). Production/Staging: certificate from the hosting environment, and the API refuses to start outside Development if it is missing or invalid. Development: local development certificate (option b). References and passwords only in User Secrets or environment configuration; nothing committed; one fixed application name for API and Worker; no extra package. See `security-zone.md` §5.6 |
| D8 | SuperAdmin 2FA | Mandatory TOTP + recovery codes (SZ-08) |
| D9 | Bootstrap | One-time command, env/user-secrets, refuses if a SuperAdmin exists, no credential logging |
| D10 | Test cleanup | Respawn (tests only) |
| D11 | Account creation (corrected 2026-11-04; **superseded 2026-11-19 by BV-1: open Student self-registration**, see docs/architecture/student-access-and-registration.md) | Email invitations only. SuperAdmin → AcademicAdmin, Marketing L1; L1 → L2, Student; L2 → Student; L2 invites no Marketing accounts. **No Student self-registration**; SuperAdmin and AcademicAdmin do not invite Students at this stage |
| D12 | Roles | No custom roles |
| D13 | Class access | Explicit assignments for AcademicAdmin/Marketing; SuperAdmin all; after L1 |
| D14 | Rate limiting | Per instance + database lockout (limitation documented) |
| D15 | Defaults | Password ≥ 10, no composition rules; 5 failures → 15 min; access 15 min; refresh 14 days; audit retention pending |
| D16 | Packages | Only per phase (security-zone.md §11) |
| D17 | `IAppDbContext` | Keep the name; fix its comment; transaction abstraction for atomic multi-writes |
| D18 | Phone/SMS | Out of scope |

**Other approved answers:**
- Reset, verification and invitation tokens are stored hashed, expire, are single-use and are consumed atomically.
- Account statuses: Active, Suspended, Blocked, Disabled (lockout is separate).
- F4 comes before S1.
- `next-intl`, with `/bn` and `/en` public URLs; panels use the user's preference.
- The audit write path is built in S1; SZ-07 adds the viewer.
- Western digits initially.
- Roadmap codes are kept, with SZ/LZ mapped onto them. **New S4 = SZ-04** (approved as a separate milestone), because class scope needs the canonical Class entity from L1.
- **Approved sequence:** F4 → S1 → S2 → L1 → S4 → S3 → remaining Learning modules → Subscription modules.
- Content is publishable once the platform-default language exists.
- Invitations, never temporary passwords.
- AcademicAdmin does not manage Students initially.
- Master Instruction Part 21 added.

**Documentation updated:**
- `docs/MASTER_INSTRUCTION.md` (Part 21 appended)
- `CLAUDE.md` (§3 stack rows, §4a security rules, §4b localization rules, §7 order)
- `docs/modules/module-roadmap.md`
- **new** `docs/modules/security-zone.md`
- **new** `docs/architecture/localization.md`
- `docs/architecture/system-overview.md`, `backend-architecture.md`, `frontend-architecture.md`, `database-design-principles.md`
- this file.

### Step 5: Frontend and Backend Integration (2026-11-03)

**Approved decisions:**
- API on `http://localhost:15080`; the HTTPS profile on 15443 is kept.
- New `GET /api/v1/system/health` with a shared `HealthReportResponse`; `/health/live` and `/health/ready` stay as they are.
- `openapi-typescript` is a dev dependency; `schema.ts` is generated and committed.
- Root `.vscode/` replaces `LearningPlatform.code-workspace` (deleted after migration).
- Root `package.json` with no dependencies.
- API user-secrets were set from the local `.env`.

**Backend**
- `launchSettings.json`: http 15080, https 15443/15080.
- `appsettings.Development.json`: `Cors:AllowedOrigins` = 15300 + 15400.
- `CorsExtensions`: validates origins at startup (no `*`, no wildcards, no paths, http(s) only) and ignores empty entries.
- `FluentValidationActionFilter` (new, global): validates arguments that have a registered `IValidator<T>` and reuses the existing `ValidationException` → 400 `validation.failed` format.
- Contracts: `HealthReportResponse`, `HealthCheckResponse`, `HealthState`.
- `HealthEndpoints.ToResponse`: one sanitizing mapper, shared by `/health/*` and the new `SystemController.GetHealth`.
- `ConfigureSwaggerOptions`: nullability-aware schemas (`SupportNonNullableReferenceTypes`, `NonNullableReferenceTypesAsRequired`).
- No migrations, no business modules, no authentication.

**Frontend**
- `env.server.ts`: `API_INTERNAL_URL` optional, falls back to `NEXT_PUBLIC_API_BASE_URL`; adds `areDevPagesEnabled()`.
- `server.ts` uses the resolved URL.
- `scripts/api-types.mjs` + `npm run api:types`: generates `src/lib/api/schema.ts`. Reproducible: two consecutive generations are byte-identical.
- `services/system.ts`: types derived from the schema.
- `app/dev/layout.tsx` + `app/dev/health/page.tsx`: server check through `connection()` + `Suspense`.
- `features/diagnostics/components/` (`ApiCheckResult`, `BrowserApiCheck`).
- Playwright projects `desktop`/`mobile` (smoke) and `integration` (`tests/e2e/integration/api-connection.spec.ts`); the e2e build sets `ENABLE_DEV_PAGES=true`.
- `openapi-typescript` 7.13 declares a `typescript ^5` peer dependency. A targeted `overrides` entry points it at TypeScript 6.0.3: no `--force`/`--legacy-peer-deps`, output verified. It brings 2 more moderate dev-only `minimatch` audit findings (via `@redocly/openapi-core`); `npm audit --omit=dev`: 0.

**Developer experience**
- Root `package.json`: `infra:*`, `api`, `worker`, `web`, `api:types`, `build`, `check`, `test*`.
- `.vscode/`: settings (migrated), extensions (migrated), tasks (calling the root scripts; "Dev: full stack"), launch (API, Worker, Next.js server, Chrome, compound "Full stack").
- `LearningPlatform.code-workspace` deleted after checking that every setting and recommendation was migrated.

**Local machine setup (not in git):**
- API user-secrets `ConnectionStrings:Postgres`/`:Redis`, set from the root `.env` without printing values (stored in `%APPDATA%\Microsoft\UserSecrets`).
- `frontend/.env.local` with `NEXT_PUBLIC_API_BASE_URL=http://localhost:15080`.
- The Worker has no user-secrets yet (approval covered the API only).
- The local root `.env` still contains the old frontend/CORS/`ASPNETCORE_URLS` values from the earlier template. Nothing reads them (Compose uses only the Docker variables), but it no longer matches `.env.example`.

**Verification** (2026-11-03)

| Check | Result |
|---|---|
| `dotnet build` | 0 warnings, 0 errors |
| `dotnet test` | **21/21 unit + 29/29 integration** (new: CORS 11, validation 4, system health 5) |
| API on 15080 against Docker | Swagger UI 200; `/swagger/v1/swagger.json` lists `/api/v1/system/info` and `/api/v1/system/health`; `/health/live`, `/health/ready`, `/api/v1/system/health` all Healthy; responses contain only `status`, `totalDurationMs`, `checks[name,status,durationMs]` |
| CORS (curl preflight) | `localhost:15300` and `localhost:15400`: `Access-Control-Allow-Origin` + `Allow-Credentials: true`; `localhost:3000`, `127.0.0.1:15300`, `https://evil.example`: no CORS headers. `X-Correlation-Id` exposed. |
| Unhealthy and sanitized responses | Integration tests: unreachable dependencies give `/api/v1/system/health` 200 + `Unhealthy`, `/health/ready` 503; no host, password or exception text in the body |
| Generated types | `npm run api:types` from bash and PowerShell; every property required and non-null as in C#; consecutive generations identical |
| Frontend checks | `format:check`, `lint`, `typecheck`: pass |
| E2E | Smoke **21 passed, 1 skipped**; integration (server → API and browser → API through CORS on 15400) **1 passed** |
| Dev server (root `npm run web`) | `/dev/health` on 15300 at 1440 px and 390 px: both server and browser checks Healthy, browser response `ACAO=http://localhost:15300`, 0 console errors |
| Normal production build | `/` 200, `/dev/health` **404** |
| Root scripts | `infra:ps` (PowerShell and bash), `api:types` (PowerShell), `check` (PowerShell, exit 0), `test:backend` (bash, 50 passed), `web`, `api` |
| VS Code | Both `.vscode` files parse; every task, `preLaunchTask` and compound reference resolves, as does every `npm run` script used by the tasks. Launch `program` DLLs exist after build, and the `http` profile resolves to 15080. Background-task patterns match the real output (`Now listening on`, `Ready in`). Not run inside VS Code itself (F5 can't be pressed from this session). |

**Final review (2026-11-03)**
- **Fixed:** `/dev/health` read `process.env.NEXT_PUBLIC_API_BASE_URL` directly. It now uses the new non-throwing `getConfiguredApiBaseUrl()` in `config/env.ts`; no `process.env` reads remain outside `src/config/`.
- **Security:**
  - CORS is limited to explicit origins.
  - The validation filter reuses the standard 400 format.
  - Errors are ProblemDetails (404/405/500 checked) with no internal details.
  - Health responses are sanitized.
  - Anonymous endpoints are unchanged except the new `GET /api/v1/system/health`, which is anonymous like `/health/*`.
  - Production mode (checked on a scratch port): Swagger 404, no CORS origins, health still public and sanitized.
- **`minimatch` audit:** GHSA-g3hv-75wg-m249 (moderate ReDoS via glob patterns) affects every `minimatch` < 11.0.1.
  - Chain: `openapi-typescript@7.13.0` → `@redocly/openapi-core@1.34.23` → `minimatch@5.1.9` (exact pin). The same advisory already covered ESLint's `minimatch` 3.1.5/10.2.6.
  - No compatible fix exists: 5.x ends at 5.1.9, and Redocly calls `require("minimatch")(…)`, which 11.x no longer supports. npm's suggested fix is a major ESLint downgrade.
  - Not applied. Dev/build tooling only, fed our own OpenAPI document and config. `npm audit --omit=dev`: 0.
- **Local `.env`** (git-ignored) still had the old values: `ASPNETCORE_URLS`, `Cors__AllowedOrigins__0`, `Jwt__Issuer`, `NEXT_PUBLIC_API_BASE_URL`, `NEXT_PUBLIC_SITE_URL`, plus an obsolete `API_INTERNAL_URL`, and no `Cors__AllowedOrigins__1`. None of these values are read by anything (Compose uses only the Docker variables). Update instructions were given to the user; credentials untouched.
- **User-secrets:** the API has `ConnectionStrings:Postgres` and `:Redis`; the Worker has none yet.
- **VS Code:** configuration statically verified; the user manually verified the "Dev: full stack" task and the "Full stack (API + frontend)" debug configuration (2026-11-04).

### Development ports (2026-11-03, approved; between F3 and Step 5)

| Purpose | Default | Override | Defined in |
|---|---|---|---|
| Frontend dev server (`npm run dev`) | **15300** | `PORT` (shell env) or `npm run dev -- --port <n>` | `frontend/scripts/ports.mjs` (launcher `scripts/dev.mjs`) |
| Frontend e2e server (`npm run test:e2e`) | **15400** | `E2E_PORT` (shell env) | `frontend/scripts/ports.mjs` (read by `playwright.config.ts`) |
| API | 5080 → **15080** in Step 5 (HTTPS profile 15443) | `launchSettings.json` / `ASPNETCORE_URLS` | see Step 5 |

- **Why:** see note #12. Windows networking was deliberately left unchanged.
- **Changed files:**
  - Code and config: `frontend/scripts/ports.mjs` (new), `frontend/scripts/dev.mjs` (new), `frontend/package.json` (`dev` script), `frontend/playwright.config.ts`.
  - `.env.example`: `NEXT_PUBLIC_SITE_URL=http://localhost:15300`.
  - Docs: `frontend/README.md` ("Ports"), `docs/architecture/system-overview.md` §7.1, `infrastructure/README.md` troubleshooting.
- **Verified:**
  - `npm run dev`: listens on 15300, HTTP 200. `PORT=15350 npm run dev`: listens on 15350, HTTP 200. Next 16 allows only one `next dev` per project folder.
  - `npm run test:e2e`: 21 passed, 1 skipped, on 15400 with no wrapper. `E2E_PORT=15450` desktop run: 11 passed. An invalid `E2E_PORT` fails with a clear message.
  - `format:check`, `lint`, `typecheck`: pass.
- **Backend CORS changes for Step 5: done in Step 5** (see below). Original plan:
  1. `backend/src/LearningPlatform.API/appsettings.Development.json`: change `Cors:AllowedOrigins` from `["http://localhost:3000"]` to `["http://localhost:15300", "http://localhost:15400"]`.
  2. `.env.example`: change `Cors__AllowedOrigins__0=http://localhost:3000` to `http://localhost:15300` and add `Cors__AllowedOrigins__1=http://localhost:15400`. Developers on other ports override these indexed variables.
  3. Keep an explicit origin list with credentials: no `*`, no `SetIsOriginAllowed(_ => true)`. Check that `CorsExtensions` ignores empty entries and rejects `*`.
  4. Add an integration test: a preflight from an allowed origin gets `Access-Control-Allow-Origin` + `Allow-Credentials`; one from another origin gets none.
  5. Always use `localhost`, never `127.0.0.1`, for both the frontend and the API: CORS compares exact origins.

### F3: Local Infrastructure ("Step 4", 2026-11-03)

**Approved decisions:**
- Docker PostgreSQL uses host port **5433**. The existing Windows service `postgresql-x64-18` on 5432 was left untouched.
- Hangfire is **not** part of F3: no packages, configuration, tables or schema.
- No empty initial migration. The first migration comes with S1.
- Out of scope: Dockerfiles, frontend `output: "standalone"`, GitHub Actions, business tables, auth and frontend/backend integration.

**Built**

- **`infrastructure/docker/compose.yaml`** (project `learning-platform`):
  - `postgres:18.6-alpine`: `pg_isready` health check; volume mounted at `/var/lib/postgresql`, because PostgreSQL 18 images keep data in `/var/lib/postgresql/18/docker`.
  - `redis:8.10.3-alpine`: `--appendonly yes --requirepass`; authenticated `redis-cli ping` health check, with the password passed through `REDISCLI_AUTH`.
  - `dpage/pgadmin4:9.19`: profile `tools`, so it is off by default; desktop mode; server pre-registered by `infrastructure/docker/pgadmin/servers.json`.
  - All ports are bound to `127.0.0.1`. Named volumes `postgres-data`, `redis-data` and `pgadmin-data`. Required variables fail fast (`${VAR:?}`).
- **Backend:**
  - `AddInfrastructure()` now also requires `ConnectionStrings:Redis` (fail fast) and registers one shared `IConnectionMultiplexer` (singleton, `AbortOnConnectFail = false`).
  - New `Infrastructure/Caching/RedisHealthCheck.cs` (`PING`), registered as `redis` with the `ready` tag next to `postgres`.
  - `appsettings.json` of the API and the Worker gained an empty `ConnectionStrings:Redis` placeholder.
  - No cache abstraction, no Application changes, no new projects.
- **Tests:**
  - `ApiFactory` gained an unreachable Redis.
  - The readiness test now expects `postgres` and `redis`, both Unhealthy.
  - New `ContainersApiFactory` (Testcontainers PostgreSQL + Redis, same images as Compose) and `RedisUnavailableApiFactory` (PostgreSQL only).
  - New tests: `Ready_WhenPostgresAndRedisAvailable_ReturnsOk` and `Ready_WhenRedisUnavailable_ReturnsServiceUnavailableAndReportsRedis`.
- **`.env.example`:** `POSTGRES_PORT=5433`; the connection string uses port 5433; `REDIS_PASSWORD` placeholder; Redis connection string with password; pgAdmin variables. Placeholders only.
- **Packages** (central management): `StackExchange.Redis` 3.4.31 (Infrastructure); `Testcontainers.PostgreSql` and `Testcontainers.Redis` 4.16.0 (IntegrationTests). `dotnet list package --vulnerable --include-transitive`: no vulnerable packages.

**Verification** (2026-11-03)

| # | Check | Result |
|---|---|---|
| 1 | `docker compose ... up -d --wait` | `postgres` **healthy** (PostgreSQL 18.6; `lp_app`/`learning_platform`; 0 user tables) |
| 2 | Redis | **healthy**; unauthenticated `PING` → `NOAUTH`/`WRONGPASS`; authenticated → `PONG` |
| 3 | pgAdmin | Not started by a plain `up`. `--profile tools up -d --wait pgadmin` started it; `/misc/ping` 200; server "LearningPlatform (Docker)" imported; `psql` from the pgAdmin container to `postgres:5432` succeeded. Stopped afterwards. |
| 4–6 | API (`dotnet run`, connection strings as env vars) against Docker | `/health/live` 200; `/health/ready` **200**, `postgres` + `redis` Healthy; `/api/v1/system/info` 200 |
| 7 | Readiness with a dependency down | Redis stopped → 503 (`redis` Unhealthy, `postgres` Healthy). Redis restarted → 200 (automatic reconnect). PostgreSQL stopped → 503 (`postgres` Unhealthy). PostgreSQL restarted → 200. Both down: covered by the `ApiFactory` test (503). |
| – | Worker | Starts with both connection strings; exits with "Connection string 'Redis' is not configured" without the Redis one |
| – | EF Core tooling against Docker (no migration generated) | `dotnet ef dbcontext info` → Npgsql, `tcp://localhost:5433`, `learning_platform`; `dotnet ef migrations list` → "No migrations were found"; database still has 0 user tables |
| 8–9 | `dotnet build` / `dotnet test` | **0 warnings, 0 errors**; **21/21 unit + 9/9 integration passed** (Testcontainers tests included) |
| 10 | Frontend (unchanged) | `format:check`, `lint`, `typecheck` pass. `test:e2e` could not start its server on port 3100 (Windows-reserved, note #12). The same suite, run through a temporary scratchpad config that only changed the port to 3400: **21 passed, 1 skipped**. |

**Not done (by decision):** Dockerfiles, CI, Hangfire, migrations, a cache abstraction. Test data reset (Respawn or transactions) comes with the first tables (S1).

### F2: Frontend Foundation ("Step 3", 2026-11-03)

**Step numbering.** The user's task numbering maps onto the roadmap as follows: Step 3 = **F2**; Step 4 (PostgreSQL, Redis, Docker) = **F3**; Step 5 (frontend–backend integration: real auth, sessions, API-driven screens) starts with **S1**; Step 7 (zone-wise modules) = the S/L/P modules.

**Built**

- Scaffolded with `create-next-app@16.4.4` in `frontend/` (npm, `src/`, App Router, Tailwind, ESLint). The `frontend/.gitkeep` placeholder was removed so the scaffold could run.
- **Routes:** `/` (public home: hero, introduction, benefits, features, call to action; static copy, no statistics), `/login`, `/register`, `/forgot-password`, `/reset-password` (UI only; forms rendered disabled with an "Accounts are not available yet" notice), `/student`, `/admin`, `/marketing` (panel shell + dashboard empty state, `noindex`), custom 404, root `loading`/`error`/`global-error`, per-panel `loading`/`error`.
- **Layouts:** public header with desktop nav and mobile drawer, footer; `PanelShell` with a sidebar (from `lg`), a mobile drawer, a top bar, active-link state (`aria-current`) and breadcrumbs. Navigation is configured per area in `src/config/navigation.ts`, and only existing pages are linked.
- **Design system** (`src/styles/globals.css`, Tailwind v4 `@theme`): primary, secondary, accent, neutral, border/input/ring, and destructive/success/warning/info tokens for light and dark (`.dark`); Inter + Plus Jakarta Sans; radius scale; `shadow-card`/`shadow-raised`; `page-container`; focus styles; reduced-motion support. All checked text/background pairs meet WCAG AA in both themes (computed).
- **Components:** 17 shadcn/ui primitives (the 15 requested + alert + breadcrumb); shared `PageHeader`, `EmptyState`, `LoadingState`, `LoadingSkeleton`, `ErrorState`, `RouteError`, `FormField`.
- **API foundation:** `lib/api/client.ts` (fetch core + browser client, JSON, query, headers, `AbortSignal`, `X-Correlation-Id`, `credentials: "include"`), `lib/api/server.ts` (`server-only`, `API_INTERNAL_URL`), `lib/api/errors.ts` (`ApiError` preserving `code`, `traceId`, `correlationId`, field errors). Zod-validated env in `config/env.ts` / `config/env.server.ts`. No endpoint is called.
- **Auth integration points:** `lib/auth/roles.ts` (the 4 roles and panel-access mapping). Not enforced yet.
- **No backend changes.** The root `.env.example` gained one comment (copy the frontend section to `frontend/.env.local`).

**Packages** (exact versions in `frontend/package-lock.json`): runtime `next` 16.4.4, `react`/`react-dom` 19.3.0, `radix-ui` 1.8.1, `lucide-react` 1.67, `class-variance-authority` 0.7.1, `cn` 0.5.2, `tw-animate-css` 1.4.0, `zod` 4.6.7, `server-only` 0.0.1; dev `typescript` 6.0.3, `tailwindcss` + `@tailwindcss/turbopack` 4.3.4, `eslint` 9.39.5 + `eslint-config-next` 16.4.4, `prettier` 3.9.10 + `prettier-plugin-tailwindcss` 0.8.1, `shadcn` 4.23.0 (CLI + its Tailwind CSS import), `@playwright/test` 1.64.1, `@types/*`.

**Verification** (from `frontend/`, 2026-11-03)

| Check | Result |
|---|---|
| `npm run format:check` | All files use Prettier code style |
| `npm run lint` | 0 problems |
| `npm run typecheck` (`next typegen && tsc --noEmit`, strict + `noUncheckedIndexedAccess`) | 0 errors |
| `npm run build` | Succeeded; all 10 routes prerendered as static |
| `npm run test:e2e` (production build; desktop Chrome + Pixel 7) | **21 passed, 1 skipped by design** (the link crawl runs on desktop only). Covers: home page, header nav and mobile drawer, 4 auth pages, 3 panel layouts with active nav and breadcrumbs (including the mobile drawer), custom 404 (HTTP 404), every internal link resolves, no browser console errors. |
| Dev server console check (all pages, 1440px and 390px) | No console errors or warnings |
| Visual check (screenshots, desktop and mobile) | Two issues fixed: panel name truncated in the sidebar logo; over-tight word spacing in small headings |
| `npm audit --omit=dev` | 0 vulnerabilities in runtime dependencies |

**Known limitations**

- Panels are open to anyone until authentication exists (no guard, `noindex` only).
- Auth pages are non-functional by design.
- The API client has not been exercised against the running API (no endpoint is called in this step).
- ESLint stays on v9: `eslint-plugin-react`, `-import` and `-jsx-a11y` (via `eslint-config-next`) do not support ESLint 10 yet. npm reports ESLint 9 as no longer maintained.
- `npm audit` lists 21 low/moderate advisories in dev-only tooling (e.g. `minimatch`, `deepmerge` via lint and shadcn CLI dependencies); none in runtime dependencies.
- Brand name, logo and marketing copy are placeholders in `src/config/site.ts` and the home page.
- No dark-mode toggle, sitemap/robots or structured data yet.

**Deferred:** F3 adds the frontend Dockerfile and CI. S1/API integration adds real auth, the `proxy.ts` route guard, session forwarding, TanStack Query, React Hook Form and OpenAPI type generation. Module pages and their navigation come with their modules.

### F1.1 final verification (2026-11-03): approved

Reviewed on commit `30f27d1`; no backend code was changed.

| Area | Result |
|---|---|
| .NET 10 | `net10.0` set once in `Directory.Build.props`; SDK 10.0.114 pinned in `global.json`; central package versions on the 10.x lines |
| Projects and layering | Exactly 8 projects; references match `backend-architecture.md` §4 and are enforced by `LayerDependencyTests` |
| DI | `AddApplication()` → `AddInfrastructure()` → `AddApiServices()`; the Worker uses the same Application/Infrastructure registrations |
| EF Core / PostgreSQL | One `AppDbContext`, Npgsql, snake_case, `__ef_migrations_history` in `public`, audit interceptor, fail-fast on a missing connection string |
| Errors | `GlobalExceptionHandler` + `ProblemDetailsEnricher`: unknown route → 404 `application/problem+json` with `code`, `traceId` and `correlationId` |
| Logging / correlation | Serilog (console template in Development, compact JSON in Production), request logging, `X-Correlation-Id` accepted, validated and echoed |
| Versioning / Swagger | URL-segment versioning; `/swagger/v1/swagger.json` 200 in Development only |
| Health | `/health/live` 200; `/health/ready` 503 with no PostgreSQL (expected) |
| CORS / environments | Preflight from `http://localhost:3000` allowed with credentials in Development; no origins in base/Production settings |
| Build / tests | `dotnet build --no-incremental`: **0 warnings, 0 errors**. **21/21 unit + 7/7 integration passed.** |

Non-critical observations, deferred to the module that needs them:

1. `IAppDbContext` XML comment still mentions `DbSet`s (known; fixed in the first database-dependent module, Decision I3).
2. `ProblemDetailsEnricher` summary lists `code`, `traceId` and `instance` but not `correlationId` (comment only).
3. `UseForwardedHeaders` has no `KnownProxies`/`KnownNetworks`, so only loopback proxies are trusted. That default is safe; trusted proxies get configured with the deployment (F3).
4. Serilog is not yet enriched with `UserId`/`Module` (planned from S1); `/health/ready` checks PostgreSQL only (Redis arrives in F3).

### Foundation reconciliation (2026-11-03)

- **Audit result:** no critical findings. Re-verified on .NET 10:
  - build: 0 warnings and 0 errors;
  - tests: 28/28 passing;
  - API: Development and Production behave as configured (Swagger 404 in Production);
  - Worker: starts, and fails fast without a connection string.
- **D1:** status summary above.
- **D2:** the reasons for the Contracts dependencies are documented in `backend-architecture.md` §4.1, `system-overview.md` §2, `backend/README.md` and `CLAUDE.md`.
- **D3:** `correlationId` vs `traceId` corrected in `system-overview.md` §7.5, `backend-architecture.md` §7.5 (error example) and `frontend-architecture.md` §4.
- **D4:** settings validation clarified in `system-overview.md` §6: a manual fail-fast check today; Options + `ValidateOnStart` for new settings sections from S1.
- **D5:** Swagger environments corrected in `backend-architecture.md` §7.8: Development only; there is no Staging configuration yet.
- **D6:** integration-test database strategy documented in `backend-architecture.md` §3.1: unreachable-port connection now; Testcontainers PostgreSQL from F3.
- **Decision I3 (Option B, approved):** Application uses module-specific persistence interfaces implemented by Infrastructure. There is no EF Core in Application and no generic repositories. Documented in `backend-architecture.md` §6.1 and `CLAUDE.md`.
  - **Follow-ups for the first database-dependent module:** fix the obsolete XML comment on `IAppDbContext`, which mentions `DbSet`s. Optionally (with approval) add EF Core and Dapper to the forbidden Application dependencies in `LayerDependencyTests`.
- **Git:** repository initialized at the project root (branch `main`) with an initial commit. The commit uses the existing global git identity; global git configuration was not changed. `.gitignore` now also excludes `*.pem` and `*.p12`.
- No application source code, project files or project references were changed.

### Master Instruction saved (2026-11-03)

- The file is `docs/MASTER_INSTRUCTION.md` (900 lines). It contains the full text the user provided, with no changes.
- **Verified:**
  - All 20 PART headings are present, in order.
  - All 9 ZONE sections are present.
  - The subsection counts match the original: 1.1–1.4, 3.1–3.5, 8.1–8.2, 9.1–9.4, Steps 1–5, and 11 completion-report items.
  - Spot-checked passages and the final line are intact.
- `CLAUDE.md` now names it as the primary specification. It includes the permanent rules from Master Instruction §1.2 and the required reading order: Master Instruction → `PROJECT_STATUS.md` → architecture and module docs.
- **Conflict noted:** Master Instruction §1.3 and Part 20 describe initializing from an *empty* folder. They ask for an initial status of "Backend: Not Implemented" and say not to create the solution yet. That describes the original Step 0, which is now in the past: F0, F1 and F1.1 are done. This file therefore keeps the **actual** status instead of resetting to "Not Implemented", following Part 17 ("Never mark incomplete work as completed… Keep the status accurate"). Nothing was deleted.

---

## F1.1: .NET 10 Migration (2026-11-03)

### Environment

| Item | Value |
|---|---|
| .NET 10 SDK installed (`dotnet --list-sdks`) | 10.0.114 |
| SDK selected in `backend/` (`dotnet --version`) | **10.0.114** |
| Runtimes used | Microsoft.NETCore.App / Microsoft.AspNetCore.App 10.0.14 |
| `TargetFramework` of all 8 projects | **net10.0**, inherited from `Directory.Build.props`. No `.csproj` sets its own TFM, so no `.csproj` needed changes. |

### Files changed

| File | Change |
|---|---|
| `backend/global.json` | SDK `8.0.413` → `10.0.114` (`rollForward: latestFeature` unchanged) |
| `backend/Directory.Build.props` | `net8.0` → `net10.0`; comment no longer names a specific version |
| `backend/Directory.Packages.props` | Package versions (table below) |
| `backend/.config/dotnet-tools.json` | dotnet-ef `8.0.33` → `10.0.14` |
| `src/LearningPlatform.API/Common/OpenApi/ConfigureSwaggerOptions.cs` | `using Microsoft.OpenApi.Models;` → `using Microsoft.OpenApi;` (Swashbuckle 10 uses Microsoft.OpenApi 2.x). `OpenApiInfo` usage is unchanged. |
| `src/LearningPlatform.API/Common/Extensions/ServiceCollectionExtensions.cs` | Removed `options.AssumeDefaultVersionWhenUnspecified = true;`, which the Asp.Versioning 10 analyzer AV0016 flags as an error. With URL-segment versioning it had no effect. `DefaultApiVersion`, `ReportApiVersions`, `UrlSegmentApiVersionReader`, the ApiExplorer group format and URL substitution are unchanged. |
| Docs | `README.md`, `backend/README.md`, `CLAUDE.md`, `docs/architecture/backend-architecture.md`, `docs/architecture/database-design-principles.md`, this file. `system-overview.md` has no framework-version references and was not changed. |

No analyzer was disabled and no warning was suppressed. `TreatWarningsAsErrors` stays on.

### Package versions

| Package | Old | New |
|---|---|---|
| Microsoft.EntityFrameworkCore | 8.0.33 | 10.0.14 |
| Microsoft.EntityFrameworkCore.Design | 8.0.33 | 10.0.14 |
| Npgsql.EntityFrameworkCore.PostgreSQL | 8.0.11 | 10.0.3 |
| EFCore.NamingConventions | 8.0.3 | 10.0.1 |
| Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore | 8.0.33 | 10.0.14 |
| Asp.Versioning.Mvc | 8.1.1 | 10.2.1 |
| Asp.Versioning.Mvc.ApiExplorer | 8.1.1 | 10.2.1 |
| Swashbuckle.AspNetCore | 8.1.4 | 10.3.1 |
| Microsoft.Extensions.Hosting | 8.0.1 | 10.0.14 |
| Serilog.AspNetCore | 8.0.3 | 10.0.0 |
| Serilog.Extensions.Hosting | 8.0.0 | 10.0.0 |
| Serilog.Settings.Configuration | 8.0.4 | 10.0.1 |
| Microsoft.AspNetCore.Mvc.Testing | 8.0.33 | 10.0.14 |
| dotnet-ef (local tool) | 8.0.33 | 10.0.14 |

**Unchanged (compatible with net10.0, verified by build and tests):** FluentValidation 11.12.0, FluentValidation.DependencyInjectionExtensions 11.12.0, Serilog.Sinks.Console 6.1.1, Serilog.Formatting.Compact 3.0.0, Microsoft.NET.Test.Sdk 17.14.1, xunit 2.9.3, xunit.runner.visualstudio 3.1.5, coverlet.collector 6.0.4, NetArchTest.Rules 1.3.2. TestHost is not referenced directly; it comes transitively through Mvc.Testing 10.0.14. All versions are stable releases; there are no previews or RCs.

### Verification

| Check | Result |
|---|---|
| `dotnet --version` | 10.0.114 |
| `dotnet tool restore` | Succeeded (dotnet-ef 10.0.14) |
| `dotnet restore` | Succeeded: all 8 projects |
| `dotnet build --no-incremental` | **Succeeded: 0 warnings, 0 errors**. All outputs are in `bin/Debug/net10.0/`. |
| UnitTests | **21/21 passed**, 0 skipped. This includes all 5 `LayerDependencyTests` architecture tests. |
| IntegrationTests | **7/7 passed**, 0 skipped |
| API (`dotnet run --project src/LearningPlatform.API --launch-profile http`, Development, placeholder connection string, no PostgreSQL running) | `/health/live` **200**. `/health/ready` **503** `{"status":"Unhealthy",...,"postgres":"Unhealthy"}`, as expected with no PostgreSQL running; this is not a migration failure. `/api/v1/system/info` **200**, with `api-supported-versions: 1.0`. `/swagger/index.html` **200**. `/swagger/v1/swagger.json` **200** (OpenAPI 3.0.4, `/api/v1/system/info` listed). Unknown route **404** `application/problem+json` with `code`, `traceId` and `correlationId`. `X-Correlation-Id` is echoed. |
| Worker with a connection string | Started: Serilog initialized, DI built, "Application started", Development environment. Stopped manually. |
| Worker without a connection string | Logs `FTL LearningPlatform.Worker terminated unexpectedly` with `InvalidOperationException: Connection string 'Postgres' is not configured...` and exits with a non-zero code (0xE0434352, the unhandled CLR exception from the rethrow in `Program.cs`). Same behavior as before. |

### Commands executed (from `backend/`)

```bash
dotnet --list-sdks
dotnet --version                     # 10.0.114 after the global.json change
# edits: global.json, Directory.Build.props, Directory.Packages.props, .config/dotnet-tools.json,
#        ConfigureSwaggerOptions.cs, ServiceCollectionExtensions.cs
dotnet tool restore
dotnet restore
dotnet build --no-restore --no-incremental
dotnet test --no-build --logger "console;verbosity=normal"
ConnectionStrings__Postgres="Host=localhost;...;Timeout=2" dotnet run --no-build --project src/LearningPlatform.API --launch-profile http
ConnectionStrings__Postgres="Host=localhost;..." dotnet run --no-build --project src/LearningPlatform.Worker
dotnet run --no-build --project src/LearningPlatform.Worker   # without a connection string
```

### Remaining notes

- `SequentialGuid.NewGuid()` is unchanged. `Guid.CreateVersion7()` is available on .NET 10; switching is an optional follow-up, not part of this migration.
- Microsoft.NET.Test.Sdk (17.14.1) and xUnit (2.x) work on net10.0 and were deliberately not upgraded, because newer major lines are not required.

---

## Foundation Audit (2026-11-03, before F1.1)

> This section records the state **before** the migration. The current state is described in F1.1 above.

### Current .NET state

| Item | Value |
|---|---|
| Installed SDKs (`dotnet --list-sdks`) | 3.1.113, 6.0.413, 8.0.204, 8.0.413, 9.0.102, 9.0.305, **10.0.114** |
| Installed runtimes | Includes Microsoft.NETCore.App and Microsoft.AspNetCore.App **10.0.14** |
| SDK selected in `backend/` (`dotnet --version`) | **8.0.413**, because `global.json` pins `8.0.413` with `rollForward: latestFeature` (stays on 8.0.x) |
| `TargetFramework` (all 8 projects, set once in `Directory.Build.props`) | **net8.0** |
| `Directory.Packages.props` | All on 8.x lines (EF Core 8.0.33, Npgsql 8.0.11, Asp.Versioning 8.1.1, Swashbuckle 8.1.4, Serilog.AspNetCore 8.0.3) |
| `.config/dotnet-tools.json` | dotnet-ef 8.0.33 |

**Result: the .NET 10 migration has NOT been done.** The .NET 10 SDK is installed, but the solution still pins and targets .NET 8.

### Verification of the current (net8.0) solution

| Check | Result |
|---|---|
| `dotnet restore` | Succeeded (8 projects) |
| `dotnet build` (warnings as errors) | Succeeded: 0 warnings, 0 errors |
| `dotnet test`: UnitTests | 21/21 passed |
| `dotnet test`: IntegrationTests | 7/7 passed |
| API start (`--launch-profile http`, placeholder connection string, no DB) | `/health/live` 200, `/health/ready` 503 (expected, no PostgreSQL), `/api/v1/system/info` 200, `/swagger/v1/swagger.json` 200, unknown route 404 |
| Solution structure | Exactly 8 projects. References match `docs/architecture/backend-architecture.md` §4 and are enforced by `LayerDependencyTests`. |

### .NET 10 trial upgrade (on a throwaway copy, NOT applied to the repo)

The documented upgrade steps were applied to a scratch copy of `backend/` to find the exact changes the migration needs. Result: **builds with 0 warnings, 28/28 tests pass, and the API boots with Swagger working on net10.0**, once the changes below are made.

| File | Change |
|---|---|
| `backend/global.json` | `"version": "8.0.413"` → `"10.0.114"` |
| `backend/Directory.Build.props` | `net8.0` → `net10.0` (and update the comment) |
| `backend/Directory.Packages.props` | EF Core, EF Core Design, HealthChecks.EntityFrameworkCore, Microsoft.Extensions.Hosting, Mvc.Testing 8.0.x → **10.0.14**; Npgsql.EntityFrameworkCore.PostgreSQL → **10.0.3**; EFCore.NamingConventions → **10.0.1**; Asp.Versioning.Mvc / .ApiExplorer → **10.2.1**; Swashbuckle.AspNetCore → **10.3.1**; Serilog.AspNetCore → **10.0.0**; Serilog.Extensions.Hosting → **10.0.0**; Serilog.Settings.Configuration → **10.0.1** |
| `backend/.config/dotnet-tools.json` | dotnet-ef 8.0.33 → 10.0.14 |
| `src/LearningPlatform.API/Common/OpenApi/ConfigureSwaggerOptions.cs` | **Required code change:** `using Microsoft.OpenApi.Models;` → `using Microsoft.OpenApi;` (Swashbuckle 10 uses Microsoft.OpenApi 2.x) |
| `src/LearningPlatform.API/Common/Extensions/ServiceCollectionExtensions.cs` | **Required code change:** remove `options.AssumeDefaultVersionWhenUnspecified = true;`. The Asp.Versioning 10 analyzer AV0016 fails the build because of warnings-as-errors, and the option has no effect with URL-segment versioning. |
| `src/LearningPlatform.Domain/Common/SequentialGuid.cs` | Optional: switch callers to `Guid.CreateVersion7()` (planned in `backend/README.md`) |
| Docs | `README.md`, `backend/README.md`, `docs/architecture/backend-architecture.md`: replace "net8.0 / 8.0.4xx" with net10.0 / 10.0.1xx |

Test packages (xUnit 2.9.3, Microsoft.NET.Test.Sdk 17.14.1, NetArchTest 1.3.2) and FluentValidation 11.12.0 work unchanged on net10.0.

### Documentation consistency findings

- `README.md` still says "Status: **Foundation (Step 0)**. Only documentation...". This is stale, because F1 is done.
- `README.md`, `backend/README.md` and `backend-architecture.md` describe .NET 8. This is correct for now, and must change with the migration.
- `CLAUDE.md` did not exist. It was created in this audit from the existing docs and code.
- The complete original **Master Instruction** is not stored in the repository. `CLAUDE.md` contains only rules that are verifiable from the existing docs and code.

### Current project structure

```
Educational-Learning-Platform/     (project root; project name is LearningPlatform)
├── backend/                       LearningPlatform.sln, 8 projects (src × 6, tests × 2)
├── frontend/                      empty (.gitkeep): F2 not started
├── database/{seeds,scripts}/      empty
├── infrastructure/docker/         empty: F3
├── docs/architecture/             4 docs
├── docs/modules/                  module-roadmap.md
├── docs/api/                      empty
├── CLAUDE.md, README.md, PROJECT_STATUS.md, .env.example, .editorconfig, .gitignore, .gitattributes
└── LearningPlatform.code-workspace
```

---

## F1: Backend Solution Skeleton

### What was created

- `backend/LearningPlatform.sln` with **exactly 8 projects** (`src/` × 6, `tests/` × 2), target framework **net8.0 (LTS)**
- Build configuration:
  - `global.json`: SDK 8.0.413
  - `nuget.config`: nuget.org only
  - `Directory.Build.props`: nullable, implicit usings, warnings as errors
  - `Directory.Packages.props`: central package versions
  - `.config/dotnet-tools.json`: dotnet-ef 8.0.33
- Project references follow Clean Architecture and are enforced by architecture tests
- **Domain:** `Entity`, `AuditableEntity`, `SequentialGuid` (UUID v7). No business entities.
- **Contracts:** `PagedResponse<T>`, `PagingDefaults`, `ErrorCodes`, `SystemInfoResponse`
- **Application:** `IAppDbContext`, `ICurrentUser`, `Result`/`Result<T>`/`Error`, `AddApplication()` (FluentValidation registration)
- **Infrastructure:**
  - `AppDbContext` using Npgsql and snake_case naming
  - `AuditableEntityInterceptor`
  - `AddInfrastructure()`, which fails fast if `ConnectionStrings:Postgres` is missing
  - PostgreSQL readiness health check
- **API:**
  - Serilog structured logging
  - URL-segment API versioning
  - Swagger (one document per version, with XML comments)
  - ProblemDetails with `code`, `traceId` and `correlationId`
  - `GlobalExceptionHandler`
  - Correlation-ID middleware
  - CORS policy for the frontend
  - `/health/live` and `/health/ready`
  - `GET /api/v1/system/info`
  - Development and Production settings
- **Worker:** a generic host with Serilog, the Application and Infrastructure layers, and `SystemCurrentUser`. Hangfire comes in F3.
- `backend/README.md`: build, run, configure, migrate, and upgrade the target framework

### Database migrations

None. No business entities exist yet. The migration commands are documented in `backend/README.md`.

### APIs

| Method | Route | Auth |
|---|---|---|
| GET | `/health/live` | Anonymous |
| GET | `/health/ready` | Anonymous |
| GET | `/api/v1/system/info` | Anonymous |
| GET | `/swagger` (Development only) | – |

### Frontend pages

None. The frontend starts in F2.

### Tests performed

| Suite | Result |
|---|---|
| `dotnet build` (clean, warnings-as-errors) | Succeeded: 0 warnings, 0 errors |
| UnitTests (architecture rules, SequentialGuid, AuditableEntity, Result, PagedResponse) | 21 passed |
| IntegrationTests (health live/ready, versioned endpoint, ProblemDetails 404, correlation ID, OpenAPI doc) | 7 passed |
| Manual run: `dotnet run` API on :5080 | live 200, ready 503 (no DB, as expected), info 200, swagger 200, 404 as problem+json |
| Manual run: Worker | Starts with a connection string. Exits with a fatal log when the connection string is missing. |

### Commands used

```bash
# Scaffolding (from backend/)
dotnet new sln -n LearningPlatform
dotnet new webapi    -n LearningPlatform.API              -o src/LearningPlatform.API -f net8.0 --use-controllers
dotnet new classlib  -n LearningPlatform.Application      -o src/LearningPlatform.Application -f net8.0
dotnet new classlib  -n LearningPlatform.Domain           -o src/LearningPlatform.Domain -f net8.0
dotnet new classlib  -n LearningPlatform.Infrastructure   -o src/LearningPlatform.Infrastructure -f net8.0
dotnet new classlib  -n LearningPlatform.Contracts        -o src/LearningPlatform.Contracts -f net8.0
dotnet new worker    -n LearningPlatform.Worker           -o src/LearningPlatform.Worker -f net8.0
dotnet new xunit     -n LearningPlatform.UnitTests        -o tests/LearningPlatform.UnitTests -f net8.0
dotnet new xunit     -n LearningPlatform.IntegrationTests -o tests/LearningPlatform.IntegrationTests -f net8.0
dotnet sln add --solution-folder src   src/*/*.csproj
dotnet sln add --solution-folder tests tests/*/*.csproj
dotnet new tool-manifest
dotnet tool install dotnet-ef --version 8.0.33
# Project references and package versions were then written directly into the .csproj files
# and Directory.Packages.props (central package management).

# Verification
dotnet restore
dotnet build --no-incremental
dotnet test
dotnet run --project src/LearningPlatform.API --launch-profile http
dotnet run --project src/LearningPlatform.Worker
```

### How to run

```bash
cd backend
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5432;Database=learning_platform;Username=lp_app;Password=<local>" --project src/LearningPlatform.API
dotnet run --project src/LearningPlatform.API --launch-profile http
# open http://localhost:15080/swagger
```

---

## F0: Monorepo Foundation

- Root folders: `frontend/`, `backend/`, `database/`, `infrastructure/`, `docs/`
- Root files: `README.md`, `PROJECT_STATUS.md`, `.gitignore`, `.gitattributes`, `.editorconfig`, `.env.example`, `LearningPlatform.code-workspace`
- Architecture docs in `docs/architecture/` and the roadmap in `docs/modules/module-roadmap.md`

## Next Planned Step

**F4 is completed and committed** (see "F4: Localization Foundation" above). **S1.1 is completed** (see "S1.1" below): implemented, verified, and its migration applied to the local database. **S1.2 is completed** (reviewed and approved, see "S1.2"). **S1.3 is completed** (see "S1.3"; its migration is not applied locally yet). **S1.4 is completed** (see "S1.4c–S1.4f"). **S1.5 is completed** (see "S1.5"). **S1.6 is completed** (see "S1.6"). **S1.7 is completed** (see "S1.7"; S1.7a–S1.7d approved). **S1.8 is completed** (see "S1.8"; approved), so **S1's implementation is closed** (2026-11-07); S1 was operationally closed on 2026-11-11 (below). **S1.8b A1–A6 are completed** (2026-11-07 to 2026-11-11, see "S1.8b"), and **S1 was operationally closed on 2026-11-11** with the owner's approval. **S2 was closed on 2026-11-13:** S2.1a accepted (2026-11-11); S2.1b accepted (2026-11-12); S2.1c accepted (2026-11-12); S2.2 completed and accepted (2026-11-12) (see "S2"). S2.3 completed and accepted (2026-11-12). S2.4 completed and accepted (2026-11-12), including the D6 real-API verification. S2.5b (2FA backend) completed and accepted (2026-11-12). S2.5c (the 2FA frontend) completed and accepted (2026-11-13; stub API only). S2.6 delivered early through S2.5c (no remaining implementation); S2.7 completed 2026-11-13; S2.8 completed 2026-11-13 (local real-API verification); S2 closed 2026-11-13. Approved order: F4 → S1 → S2 → L1 → S4 → S3 → remaining Learning modules → Subscription modules. After F4: **S1** (SZ-01 + SZ-02 + SZ-06) per `docs/modules/security-zone.md`. Dockerfiles, CI and Hangfire are scheduled separately, when the user approves them.

## Open Decisions / Notes

| # | Topic | Notes |
|---|---|---|
| 1 | .NET version | **Resolved in F1.1.** The solution targets net10.0 with SDK 10.0.114. |
| 2 | Docker | **Resolved.** Docker 29.9.2 / Compose v5.6.1 installed (verified 2026-11-03). `dotnet test` needs Docker running (Testcontainers). |
| 3 | Machine NuGet feed | A machine-wide feed (`sitecore.myget.org`) is unreachable. `backend/nuget.config` bypasses it for this repo. |
| 4 | Authentication | **Implemented in S1.3 (2026-11-05):** JWT in `HttpOnly` cookies, PostgreSQL-validated sessions, refresh rotation with replay detection, CSRF and Origin checks, rate limits, permission and role policies, `/me`. Frontend integration in S1.7. See `docs/modules/security-zone.md` §5.7. |
| 5 | Payment gateway | Not chosen yet. Decide before P4. |
| 6 | Email/SMS providers | Not chosen yet. S1 uses the `IEmailSender` abstraction with a Development-only sender (server-side log). Production reset/verification/invitation emails stay unavailable until a provider is chosen. SMS is out of scope. |
| 7 | Source control | **Resolved.** `origin` = `https://github.com/samiulnahid/Educational-Learning-Platform.git`; `main` pushed. |
| 8 | Root folder name | **Resolved (2026-11-03).** Renamed `Lreaning Platform` → `Educational-Learning-Platform`, verified by git, build and tests. The project and solution name stays `LearningPlatform`. |
| 9 | Master Instruction | **Resolved.** It is saved as `docs/MASTER_INSTRUCTION.md`. The Contracts edges are justified and documented in `backend-architecture.md` §4.1. |
| 11 | Persistence access | **Decided (I3, Option B).** See `backend-architecture.md` §6.1. |
| 10 | Stale README status | **Resolved in F1.1.** |
| 12 | Windows reserved ports | **Worked around in the project (2026-11-03); Windows unchanged by the user's decision.** Cause: `HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\MaxUserPort` = 15000 (legacy setting, origin unknown; `ReservedPorts` 1433-1434 suggests a SQL Server install). It makes the dynamic port range 1024–15000 instead of the Windows default 49152–65535. WinNAT/Hyper-V reserves blocks of about 100 ports from that range, re-chosen at boot; currently these include 2930–3129, so 3000 and 3100 fail with `EACCES`. The frontend defaults moved to **15300/15400**, outside the range. MaxUserPort, WinNAT and the dynamic range are **not** to be changed until the reason for MaxUserPort is known. Backend ports (5080, 5433, 6379, 5050) are inside the range and bindable today, but could be reserved after a reboot. If that happens, override them through configuration. |
| 14 | Pending security decisions | Audit-log retention period (configurable, no deletion until decided); distributed (multi-instance) rate limiting; production cookie domain (`www.`/`api.`); session and refresh-token clean-up/retention (with S1.6); production HTTPS and trusted-proxy values (deployment). Sign-in requires a confirmed email (enforced since S1.3d, as required; accepting an invitation confirms it). |
| 15 | Localization | Bangla/English mandatory (Master Instruction Part 21). Default language is a platform setting, never hard-coded; seeded at first start from `Localization__DefaultLanguage`. Bengali numerals possible later as a setting. |
| 13 | Local PostgreSQL service | `postgresql-x64-18` (Windows service) runs on 5432 and is untouched. Docker PostgreSQL uses 5433; connection strings must use 5433. |

## Module Completion Tracker

| Module | Backend | Frontend | Tests | Docs |
|---|---|---|---|---|
| **L1 Academic Structure** (LZ-01): **formally closed 2026-11-18** (L1.1–L1.2b.1 accepted 2026-11-13; L1.3 and L1.4 accepted 2026-11-18; open follow-ups carried forward) | L1.1 domain, persistence, migration M3 (not applied locally); L1.2a Subjects API and L1.2b Chapters/Topics/Subtopics API done | L1.3 Admin › Academic structure done (stub API and, in L1.4, the real API on disposable infrastructure) | L1.2b.1: backend 1,524 passed; L1.3: unit 301, academic e2e 34, full e2e 805 passed / 5 skipped (before M1) | PROJECT_STATUS "L1: Academic Structure"; docs/modules/academic-structure.md (complete) |

**Security and platform milestones** (tracked separately; not business modules):

| Milestone | Backend | Frontend | Tests | Docs |
|---|---|---|---|---|
| **S1 Security core** (SZ-01, SZ-02, SZ-06): operationally closed 2026-11-11 | Done (S1.1–S1.6, S1.8; the S1.8b T7 header fix) | Done (S1.7; Admin › Users not built, scheduled separately) | Backend 1,064 passed (442 unit + 622 integration); frontend `test:unit` 115 passed, `test:e2e` 307 passed / 3 skipped; real API verified in S1.8b A4–A5 (`test:e2e:api` 5 passed) | `docs/modules/security-zone.md`, `docs/handover/` |
