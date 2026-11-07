# Next Steps (from the S1 pause, 2026-11-07)

_Every step below needs the project owner's **fresh, explicit approval** before it starts. One step at a time: run it, report, wait. "Confirmed" = recorded in the approved documents. "Recommendation" = a proposal that still needs approval._

## 1. Remaining S1.8b sequence

| Step | What | Who | Status |
|---|---|---|---|
| **A1** | Verified backup, disposable restore test, migration SQL generated for review | Claude | **PASS (with concerns), 2026-11-07.** Backup and restore verified |
| **A2** | Apply `20261105062942_Identity_SessionSecurityStamp` to the local Docker database | Claude, after approval | Pending |
| **A3** | SuperAdmin bootstrap | **The user**, in their own terminal, typing the password themselves | Pending |
| **A4** | API startup, readiness and anonymous API tests | Claude, after approval | Pending |
| **A5** | Browser-based signed-in verification | **The user** (Claude may guide) | Pending |
| **A6** | Final read-only database verification and documentation closure | Claude, after approval | Pending |

S1 is **operationally closed** only after A6 is approved.

### A2: migration (pending; fresh explicit approval required)

**Confirmed inputs:** backup `D:\My Dream\backups\learning-platform\learning_platform-pre-S1.8b-20261107T022454Z.dump` (33,373 bytes, SHA256 `799C0A7D8D5D1A1727710531BE84506F461C8D4197BCC9FA85E6C35627D0859D`). Reviewed SQL `D:\My Dream\backups\learning-platform\S1.8b-migration-Identity_Initial-to-Identity_SessionSecurityStamp.sql` (786 bytes, SHA256 `B9F9AE776B396C7AF9BFFACF37B8D955D7EA51B783B4A87335168EAF74D88FC0`). Migration code: `backend/src/LearningPlatform.Infrastructure/Persistence/Migrations/20261105062942_Identity_SessionSecurityStamp.cs`.

**Recommendation (to be approved):**
1. Preconditions (read-only): Docker healthy; the target is container `learning-platform-postgres-1` / `learning_platform` / port 5433; both file hashes unchanged; a fresh snapshot equals the A1 baseline (2 migrations, 0 users, 0 sessions); the API and Worker are **not** running. If the database changed since A1, stop and take a new verified backup first.
2. Apply exactly this one migration with an explicit target, from `backend/`: `dotnet ef database update 20261105062942_Identity_SessionSecurityStamp --project src/LearningPlatform.Infrastructure --startup-project src/LearningPlatform.API` (the documented `npm run db:migrate` applies all pending migrations; today that is the same single migration). The EF tool reads the API's User Secrets (both connection strings are present).
3. Verify (read-only): 3 history rows; `identity.sessions.security_stamp_hash` is `bytea NOT NULL`; check `ck_sessions_security_stamp_hash_length` exists; every row count unchanged; `dotnet ef migrations has-pending-model-changes` reports none.
4. **If it fails:** the migration runs in one transaction, so a failure leaves nothing applied. Report and stop. **Undo after success** (Down migration or restoring the backup) is destructive and needs its own approval.

### A3: SuperAdmin bootstrap (pending; the user runs it)

- **Confirmed procedure:** [backend/README.md → First SuperAdmin bootstrap](../../backend/README.md#first-superadmin-bootstrap). The user sets `Bootstrap__SuperAdmin__Email`, `__FullName`, optional `__PreferredLanguage` and the password (typed with `Read-Host -AsSecureString`, never written to disk) as session environment variables in **their own PowerShell**. They run `dotnet run --project src/LearningPlatform.API --launch-profile http -- bootstrap-superadmin` from `backend/`, check `$LASTEXITCODE` (0 created, 1 error, 2 invalid configuration or password, 3 a SuperAdmin already exists), then remove the variables.
- **Claude never asks for, sees, stores or prints the password**, and does not run this command.
- **Afterwards (read-only, Claude):** exactly 1 user with role SuperAdmin, status `Active`, email confirmed; 1 audit row `identity.superadmin_bootstrapped`; no password or hash shown.

### A4: API startup and anonymous checks (pending)

- `npm run api` (http://localhost:15080). Check `/health/live` 200; `/health/ready` and `/api/v1/system/health` Healthy (postgres, redis); `/api/v1/localization` 200; `GET /api/v1/auth/csrf` 200; `GET /api/v1/me` 401 with `application/problem+json`; the four security headers present; no warnings or errors in the log.
- `npm run test:e2e:api` (5 tests expected; last run in S1.7a, before the S1.8 header and content-type changes).
- **Worker (decision needed):** its User Secrets have no connection strings. Options: (a) don't start it in S1.8b (it has no S1 job); (b) give them as process-only environment variables for one verification run (as in S1.2 and S1.3g); (c) the user adds them to the Worker's User Secrets. **Recommendation:** (a) or (b), with the user's choice.
- `npm run api:types` (optional): expect **no** error content-type change, because `[Produces("application/json")]` stays (see concern C4).

### A5: browser-based signed-in verification (pending; the user signs in)

- **Recommendation (checklist):** `npm run web` → `http://localhost:15300/bn/login` and `/en/login`. Sign in as the SuperAdmin; land on `/admin`; user menu (name, email, role); Profile › Security (`/admin/security`: account summary, session list with "This device"); language switch saved; sign out; open `/admin` again → login page; silent resume after the access cookie expires (15 min); wrong password shows the generic error.
- **Changes data permanently (only if explicitly approved):** password change, ending sessions, and especially **invitations: an invited account can never be deleted** (no deletion feature exists; it can only be `Disabled`). In Development the invitation/reset **link appears in the API log**, so treat that terminal output as secret.

### A6: final verification and closure (pending)

- Read-only database check: users, sessions, refresh tokens and audit rows match what A3–A5 did; audit metadata holds no secrets.
- Update `PROJECT_STATUS.md`, `docs/modules/security-zone.md`, `docs/modules/module-roadmap.md` and these handover files; record S1 as operationally closed only after the owner approves.
- **Recommendation:** after closure, ask the owner whether to commit the S1 work (see C1). Claude never commits without being asked.

## 2. Known concerns (from the A1 preflight, the A1 report and this handover)

| # | Concern | Impact / handling |
|---|---|---|
| **C1** | **All S1 work is uncommitted** (84 tracked changes, 264 untracked files; HEAD `2c89caa` is the F4 checkpoint) | Highest preservation risk: a lost or reset working tree loses S1. Do not run `git reset`, `git clean`, `git checkout -- .` or `git stash`. Commit or back up only when the owner asks |
| C2 | Worker User Secrets lack the connection strings | The Worker cannot start from User Secrets; decision in A4 |
| C3 | No account deletion exists | Anything created in A5 (invitations) stays; only `Disabled` is possible |
| C4 | OpenAPI still lists `application/json` for errors; **regenerating `schema.ts` alone will not change it** | S1.8 docs (PROJECT_STATUS S1.8, security-zone §14) say it is "aligned when the API can run for `npm run api:types` (S1.8b)". That overstates it. Aligning needs a separate approved change (e.g. ProblemDetails response annotations) |
| C5 | Development email writes reset/invitation links (tokens) to the API log | Keep API console output private; `Email:Delivery` stays `Disabled` outside Development |
| C6 | The SuperAdmin password is the user's alone | Claude never asks for it; the user runs A3 |
| C7 | (A1) The connection counter rose by 5 during `dotnet ef migrations script`. That fits the 5-second health check (about 4 expected) but doesn't strictly prove that EF never connected | No writes happened (the snapshot is identical) |
| C8 | (A1) 3 check-constraint texts differ after a restore (cast re-parsing) | Proven equivalent; expect the same in future restores |
| C9 | (A1) The parent folder `D:\My Dream\backups` was created with the backup folder | Informational |
| C10 | (A1) Unrelated stopped containers exist (`naughty_elion`, `hello-world`) | Leave them |
| C11 | (A1) A temporary dump in the container's `/tmp` was not deleted on the first attempt (Git Bash path rewrite), then deleted and verified | Use `MSYS_NO_PATHCONV=1` (see DOCKER_AND_LOCAL_ENVIRONMENT §10.1) |
| C12 | `test:e2e:api` has not run since S1.7a; S1.8 changed headers and error content types | Re-run in A4 |
| C13 | Bangla texts are drafts | Native-speaker review is still pending |
| C14 | Docker ports 5433/6379/5050 lie in Windows' reserved range and could be blocked after a reboot (note #12) | Override in `.env` (with approval) if a bind fails |
| C15 | Line-ending notice for `AppDbContextModelSnapshot.cs` (CRLF, normalized on staging) | Not an error; expect it in `git diff --check` |
| C16 | Pending security decisions (retention, distributed rate limiting, production cookie domain, HTTPS/proxies, email provider + outbox) | Not decided; do not assume |

## 3. Future roadmap (do not start any of these without approval)

**Confirmed approved order** ([module-roadmap.md](../modules/module-roadmap.md) §2–§3, [security-zone.md](../modules/security-zone.md) §1): **S1 (operational closure) → S2 → L1 → S4 → S3 → remaining Learning modules (L2–L9) → Subscription (P1–P5).**

| Milestone | Scope | Confirmed dependency |
|---|---|---|
| **S2** | SZ-03 role and permission management (permission tables, editable AcademicAdmin/Marketing mappings), SZ-07 audit log viewer and monitoring, SZ-08 mandatory SuperAdmin TOTP 2FA with recovery codes, full CSP, rate limiting. Then a minimal Zone 4 default-language settings page | S1. **Production go-live requires S2** |
| **L1** | LZ-01 Academic Structure: Class 5–12 → Subject → Chapter → Topic → Subtopic, bilingual translation tables, admin CRUD, student browsing, Redis tree cache | S2, F4 |
| **S4** | SZ-04 class and data-scope authorization: real `IClassAccessService`, `identity.user_class_access` → canonical `academic.classes`, student class assignment, 404 outside scope | **L1** (needs `academic.classes`; no duplicate Class entity, D4) |
| **S3** | SZ-05 marketing hierarchy: `MarketingProfile` Layer 1/2, referral codes, Marketing Layer 1 invitations, Layer 1 → Layer 2, Students invited into assigned classes, attribution | **S4** (marketers invite students only into assigned classes) |

**Conflict with the order in the pause request:** the request listed "S2, S3 (SZ-05), SZ-04 class and data-scope foundation, L1". The approved documents put SZ-04 **after** L1 and S3 **after** SZ-04. A "class-scope foundation" before L1 is not in any approved document. **Recommendation:** keep the approved order. Any change needs an explicit decision by the project owner.

**Separately scheduled, not in the ordered roadmap (each needs a decision):** Admin › Users frontend (excluded from S1.7); account deletion; role changes; profile editing; manual unlocking; production email provider and outbox; Dockerfiles, CI, Hangfire; retention and cleanup jobs.
