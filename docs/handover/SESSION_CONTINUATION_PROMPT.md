# Session Continuation Prompt

> **SUPERSEDED — historical snapshot of 2026-11-07. Do not paste this prompt as it is.** It was written for resuming at S1.8b A2: its expected state (HEAD `2c89caa`, uncommitted S1 work, 2 migrations, 0 users) and its first task are outdated. A2–A5 have been completed since. For the current state and next steps, see [PROJECT_STATUS.md](../../PROJECT_STATUS.md) ("S1.8b") and [NEXT_STEPS.md](NEXT_STEPS.md).

_Prepared 2026-11-07 at the S1 pause. Before you paste it: start Docker Desktop and run `npm run infra:up` from the repository root ([DOCKER_AND_LOCAL_ENVIRONMENT.md](DOCKER_AND_LOCAL_ENVIRONMENT.md) §9). Then copy everything between the two lines into a new Claude Code session opened on `D:\My Dream\Educational-Learning-Platform`._

---

```text
We are resuming the Educational Learning Platform (LearningPlatform) after a pause that began on 2026-11-07.
The project root is D:\My Dream\Educational-Learning-Platform.

TASK FOR THIS FIRST SESSION: READ-ONLY RE-ORIENTATION, THEN PREPARE S1.8b A2. DO NOT APPLY ANYTHING.

1. Read these files completely before doing anything else:
   - CLAUDE.md
   - docs/MASTER_INSTRUCTION.md (the primary specification; it wins over everything else)
   - PROJECT_STATUS.md
   - docs/handover/S1_FINAL_HANDOVER.md
   - docs/handover/CURRENT_PROJECT_STATE.md
   - docs/handover/S1_SECURITY_DECISIONS.md
   - docs/handover/DOCKER_AND_LOCAL_ENVIRONMENT.md
   - docs/handover/NEXT_STEPS.md
   - docs/modules/security-zone.md and docs/modules/module-roadmap.md
   - backend/README.md, frontend/README.md, infrastructure/README.md, docs/architecture/*.md and docs/api/README.md where relevant
   If any of these files contradict each other, report it. Do not resolve it by assumption.

2. Understand the existing architecture and every S1 decision (D1–D18, S1-A–S1-K, D-1–D-13, the S1.7 and S1.8 decisions). S1.1–S1.8 are complete and approved. S1.8b A1 is complete (PASS with concerns). S1.8b A2–A6 and the S1 operational closure are pending.

3. Do not recreate, rewrite or "clean up" completed implementation. Do not modify the existing authentication logic unless a verified defect requires it, and then only after reporting it and getting approval.

4. Preserve the existing login, cookie (lp_at, lp_rt, lp_csrf), JWT, refresh-token rotation, CSRF/Origin, security-stamp and PostgreSQL session-validation behavior exactly as documented.

5. Keep student-facing authentication simple and age-appropriate. Any concrete UX change needs its own proposal and approval.

ABSOLUTE RULES (they apply to every step until I say otherwise):
- No Git operations of any kind (no add, commit, stash, reset, clean, checkout, fetch, pull, push) without my explicit approval. All S1 work is UNCOMMITTED: protect the working tree. Read-only `git status`, `git log`, `git diff` are allowed.
- Never apply, roll back or script-run a database migration without my explicit approval for that exact step.
- Never run the SuperAdmin bootstrap. I run it myself in my own terminal (step A3).
- Never ask for, display, log or store my SuperAdmin password, or any secret value (User Secrets, .env, certificate password, JWT key, connection strings, tokens, cookies, hashes).
- Never delete or recreate the PostgreSQL Docker volume (learning-platform_postgres-data). Never use `docker compose down -v`, `docker volume rm`, `docker system prune` or any destructive cleanup.
- The project database is Docker PostgreSQL on 127.0.0.1:5433 (container learning-platform-postgres-1, database learning_platform). The Windows PostgreSQL on port 5432 is NOT the project database: never touch it.
- Do not change User Secrets, certificates, .env files or credentials.
- Do not start the API or the Worker before A2 is approved and done.
- Work one task at a time. After each task: report the results (Master Instruction Part 18 style, only verified claims), then STOP and wait for my approval.
- Ask for approval at every previously defined boundary (A2, A3, A4, A5, A6, S1 closure, any commit).
- Do not begin S2, L1, S4, S3 or anything else until S1 is operationally closed and I approve the next milestone. The approved order is S1 → S2 → L1 → S4 → S3 → remaining Learning → Subscription.

WHAT TO DO NOW (read-only only):
a. Verify the current state:
   - Git branch, HEAD (expected 2c89caa) and that the uncommitted S1 work is still present (git status).
   - Docker: `npm run infra:ps` shows learning-platform-postgres-1 and learning-platform-redis-1 healthy (if they are not running, tell me; do not start anything without asking).
   - Database (read-only, using the container's own environment): exactly 2 migrations (20261104040248_Platform_AddLanguagesAndSettings, 20261105013537_Identity_Initial), 20261105062942_Identity_SessionSecurityStamp NOT applied, 0 users, 0 sessions, 0 audit rows, 4 roles, 1 Data Protection key.
   - That no API, Worker, frontend or test server is running.
b. Verify the saved backup and the migration SQL. Compare both SHA256 hashes and sizes with these values:
   - D:\My Dream\backups\learning-platform\learning_platform-pre-S1.8b-20261107T022454Z.dump
     33,373 bytes, SHA256 799C0A7D8D5D1A1727710531BE84506F461C8D4197BCC9FA85E6C35627D0859D
   - D:\My Dream\backups\learning-platform\S1.8b-migration-Identity_Initial-to-Identity_SessionSecurityStamp.sql
     786 bytes, SHA256 B9F9AE776B396C7AF9BFFACF37B8D955D7EA51B783B4A87335168EAF74D88FC0
   Read the SQL file and confirm it still matches the migration code in
   backend/src/LearningPlatform.Infrastructure/Persistence/Migrations/20261105062942_Identity_SessionSecurityStamp.cs.
c. Review the A1 evidence and concerns in docs/handover/NEXT_STEPS.md §2 (C1–C16).
d. Report: whether the state still matches the handover exactly (list every difference), whether the A1 backup is still valid for A2 (if the database changed, a new verified backup is needed first), and the exact A2 plan from docs/handover/NEXT_STEPS.md for my approval.
e. STOP. Do not apply A2 until I explicitly approve it in a later message.
```

---

## Notes for the user

- **Next task:** S1.8b **A2** (apply `20261105062942_Identity_SessionSecurityStamp`). It comes only after the new session has re-verified the state and backup and you have explicitly approved it.
- **Then:** A3, which you run yourself ([NEXT_STEPS.md](NEXT_STEPS.md) A3), followed by A4 → A5 → A6, each approved separately.
- **Docker start before the session:** `npm run infra:up`, then `npm run infra:ps` (both `healthy`). If they don't start, see [DOCKER_AND_LOCAL_ENVIRONMENT.md](DOCKER_AND_LOCAL_ENVIRONMENT.md) §2.
