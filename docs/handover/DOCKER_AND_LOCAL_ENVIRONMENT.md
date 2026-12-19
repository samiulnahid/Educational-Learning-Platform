# Docker and Local Environment

_Verified 2026-11-07 against `infrastructure/docker/compose.yaml`, the root `package.json`, `backend/README.md`, `frontend/README.md` and `infrastructure/README.md`. Every command below was taken from those files or run read-only during the handover. General reference: [infrastructure/README.md](../../infrastructure/README.md)._

## 0. Rules that are never broken

- The project database is **Docker PostgreSQL on `127.0.0.1:5433`** (container `learning-platform-postgres-1`, database `learning_platform`). **The Windows PostgreSQL on port 5432 is NOT the project database.** Never connect migrations, backups or the API to 5432.
- **Never run `docker compose … down -v`**, `docker volume rm …`, `docker system prune`, `docker volume prune` or any other cleanup that removes volumes. The section "Resetting local data (destructive)" in `infrastructure/README.md` describes `down -v`; **do not use it** for this project's current data.
- Never delete or recreate the volume `learning-platform_postgres-data`.
- Preserve the User Secrets (API and Worker), the Data Protection certificate (`.pfx` outside the repository) and the root `.env` / `frontend/.env.local`. Never print their values.
- Migrations, the bootstrap and any restore into the working database need explicit approval (see [NEXT_STEPS.md](NEXT_STEPS.md)).

All commands are run from the **repository root** `D:\My Dream\Educational-Learning-Platform` unless stated otherwise. The `npm run …` shortcuts work in PowerShell and Git Bash. The raw `docker compose` lines are written for Git Bash.

## 1. Start Docker Desktop

1. Start **Docker Desktop** from the Start menu and wait until it reports "Engine running".
2. Check: `docker version` (engine 29.9.2 at the time of writing) and `docker compose version` (v5.6.1).

The containers use `restart: unless-stopped`. **After `docker compose … stop` they do not start by themselves** when Docker Desktop starts; start them as in §2.

## 2. Start PostgreSQL and Redis

```bash
npm run infra:up
# = docker compose -f infrastructure/docker/compose.yaml --env-file .env up -d --wait
```

`--wait` returns when both services are healthy. This reuses the existing containers and volumes; it never deletes data. pgAdmin is optional and not needed: `npm run infra:pgadmin` (http://127.0.0.1:5050).

If a port cannot be bound (`port is already allocated` or `EACCES`): Windows may have reserved it after a reboot (PROJECT_STATUS note #12). Check with `netsh int ipv4 show excludedportrange protocol=tcp`. Override `POSTGRES_PORT`/`REDIS_PORT` in `.env` and the connection strings in User Secrets only with approval. Do not change Windows networking settings.

## 3. Check container health

```bash
npm run infra:ps
# expected: learning-platform-postgres-1  postgres  Up … (healthy)  127.0.0.1:5433->5432/tcp
#           learning-platform-redis-1     redis     Up … (healthy)  127.0.0.1:6379->6379/tcp

docker inspect --format '{{.Name}} {{.State.Health.Status}}' learning-platform-postgres-1 learning-platform-redis-1
docker compose -f infrastructure/docker/compose.yaml --env-file .env exec -T redis sh -c 'redis-cli ping'   # PONG
```

## 4. Confirm it is the correct database (read-only)

```bash
docker compose -f infrastructure/docker/compose.yaml --env-file .env exec -T postgres sh -c \
  'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -At -c "select current_database(), current_setting('"'"'server_version'"'"'); select migration_id from public.__ef_migrations_history order by 1; select count(*) from identity.users;"'
```

Expected **at the pause (before A2):** `learning_platform|18.6`, the two migrations `20261104040248_Platform_AddLanguagesAndSettings` and `20261105013537_Identity_Initial`, and `0` users. The command uses the container's own environment, so no password is typed or printed. Also check that `npm run infra:ps` shows host port **5433**.

Expected **since S1.8b A2–A5 (2026-11-11):** `learning_platform|18.6`, **three** migrations (the two above and `20261105062942_Identity_SessionSecurityStamp`) and `1` user (the SuperAdmin).

Expected **since 2026-11-23 (post-S4 merge):** `learning_platform|18.6`, **nine** migrations (from `20261104040248_Platform_AddLanguagesAndSettings` to `20261119114059_Identity_ClassAccess`) and `1` user (the SuperAdmin).

Expected **since 2026-11-29 (C0):** `learning_platform|18.6` and **ten** migrations (the nine above and `20261128151522_Content_Initial`); the user count was not part of that check.

## 5. Start the API and the frontend

Start the API or the frontend only for an approved step (see [NEXT_STEPS.md](NEXT_STEPS.md)). The Worker is not started in S1.8b. During S1.8b the owner starts and stops them in their own terminals. The commands are:

| What         | Command (repository root) | Equivalent                                                                          | URL                                                          |
| ------------ | ------------------------- | ----------------------------------------------------------------------------------- | ------------------------------------------------------------ |
| API          | `npm run api`             | `cd backend && dotnet run --project src/LearningPlatform.API --launch-profile http` | http://localhost:15080 (Swagger `/swagger`, `/health/ready`) |
| Worker       | `npm run worker`          | `cd backend && dotnet run --project src/LearningPlatform.Worker`                    | – (needs connection strings: its User Secrets have none)     |
| Frontend dev | `npm run web`             | `cd frontend && npm run dev`                                                        | http://localhost:15300                                       |

The API reads its connection strings, JWT key and certificate from **User Secrets** (Development). It never applies migrations by itself. Use `localhost`, never `127.0.0.1`, in the browser (CORS compares exact origins: 15300 and 15400 are allowed).

Quick anonymous checks once the API runs: `curl http://localhost:15080/health/live`, `curl http://localhost:15080/health/ready`, `curl http://localhost:15080/api/v1/system/health`.

## 6. Run tests

| Suite               | Command                                                                   | Needs                                                                                                                  |
| ------------------- | ------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------- |
| Backend build       | `cd backend && dotnet restore && dotnet build`                            | – (warnings are errors)                                                                                                |
| Backend tests       | `cd backend && dotnet test` (or `npm run test:backend`)                   | **Docker running** (Testcontainers starts its own disposable PostgreSQL/Redis; it does not touch the project database) |
| Static checks       | `npm run check`                                                           | –                                                                                                                      |
| Frontend unit       | `cd frontend && npm run test:unit`                                        | –                                                                                                                      |
| Frontend e2e        | `cd frontend && npm run test:e2e` (or `npm run test:frontend`)            | nothing else: starts the test-only stub API (15480) and the e2e server (15400) itself                                  |
| Frontend ↔ real API | `cd frontend && npm run test:e2e:api` (the root has the same script name) | the API running on 15080 (anonymous reads only)                                                                        |

First time on a machine: `cd frontend && npx playwright install chromium`.

## 7. Stop API, frontend and test processes

- **API, Worker, `npm run web`:** press `Ctrl+C` in the terminal that runs them.
- **Playwright and `dotnet test`:** they stop their own servers and Testcontainers when they finish. If one hangs, press `Ctrl+C`.
- **Check that nothing is left:** `netstat -ano | findstr ":15080 :15300 :15400 :15480"` (PowerShell or cmd). A listed PID can be inspected with `Get-CimInstance Win32_Process -Filter "ProcessId=<pid>" | Select-Object CommandLine`. Stop it only if it is a project process (`LearningPlatform.API`, `LearningPlatform.Worker`, `next dev`/`next start`, `stub-api.mjs`).
- Do **not** stop VS Code's own `dotnet.exe`/`node.exe` helpers (C# Dev Kit, MSBuild tools, SQL tools, MCP helpers).

## 8. Stop the Docker containers safely

```bash
npm run infra:stop
# = docker compose -f infrastructure/docker/compose.yaml --env-file .env stop
```

`stop` keeps the containers, the network and **all volumes**. (`npm run infra:down` also removes the containers and the network but keeps the volumes. It is not needed here; prefer `stop`.) Afterwards `docker ps -a` shows the two containers as `Exited`, and `docker volume ls` still lists `learning-platform_postgres-data`, `learning-platform_redis-data` and `learning-platform_pgadmin-data`.

**State after the 2026-11-07 handover shutdown (verified):** `npm run infra:stop` exited 0 at 2026-11-07 03:08:22 UTC. `learning-platform-postgres-1` and `learning-platform-redis-1` exited with code 0; the PostgreSQL log ends with a clean shutdown checkpoint ("database system is shut down", 0 buffers to write). `learning-platform-pgadmin-1` was already exited, and `naughty_elion` (unrelated) was left alone. All three volumes (`learning-platform_postgres-data`, `learning-platform_redis-data`, `learning-platform_pgadmin-data`) are present. No API, Worker, frontend or test server was running, so none was stopped.

## 9. Restart everything after the pause (2–3 days)

1. Open VS Code on `D:\My Dream\Educational-Learning-Platform`.
2. Start Docker Desktop and wait for "Engine running" (§1).
3. `npm run infra:up` (§2), then `npm run infra:ps` (§3): both services `healthy`.
4. Run the read-only check in §4 and compare it with the expected state there (since 2026-11-29: 10 migrations).
5. Check the backups (§10.3) and `git status` (read-only).
6. **Do not** start the API or apply anything without an approved step. Current state and next steps: [PROJECT_STATUS.md](../../PROJECT_STATUS.md) and [NEXT_STEPS.md](NEXT_STEPS.md). (`SESSION_CONTINUATION_PROMPT.md` is a superseded 2026-11-07 snapshot.)

## 10. Backup and restore

### 10.1 Backup (non-destructive, custom format)

The procedure used and verified in S1.8b on 2026-11-11 (post-A2 backup). `pg_dump` runs inside the container with its own credentials and streams the custom-format archive to stdout. Git Bash writes it byte for byte into the backup folder: no temporary file in the container, nothing to remove afterwards. Never use PowerShell `>` redirection for the binary file. Git Bash:

```bash
set -C                                          # noclobber: never overwrite an existing backup
NAME="learning_platform-$(date -u +%Y%m%dT%H%M%SZ).dump"
DEST="/d/My Dream/backups/learning-platform"
docker exec learning-platform-postgres-1 sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc' > "$DEST/$NAME"
echo "pg_dump exit: $?"                         # must be 0; otherwise the file is incomplete: do not use it
ls -l "$DEST/$NAME"; sha256sum "$DEST/$NAME"    # non-zero size; record the hash
set +C
```

**Corrected on 2026-11-11.** The earlier version of this procedure (`pg_dump -f /tmp/…`, then `docker cp` to `$DEST`, with `export MSYS_NO_PATHCONV=1`) **fails**. With path conversion turned off, Docker receives the Git Bash path `/d/My Dream/…` unconverted, and `docker cp` exits 1 ("directory … does not exist"). This file was written after the A1 backup. A1 ran with Git Bash path conversion active, which is why its `docker cp` to the host path worked.

### 10.2 Verify a backup (read-only)

- Table of contents (verified 2026-11-11; the archive is streamed into the container, nothing is copied or left there): `docker exec -i learning-platform-postgres-1 pg_restore --list < "$DEST/$NAME" | head`. A readable archive starts with the `PGDMP` signature (`head -c 5 "$DEST/$NAME"`).
- Full check (done by hand in A1; automated since G3 by the restore-verification tool below): restore into a **disposable** `postgres:18.6-alpine` container with `--network none`, a tmpfs data directory and a random password, using `pg_restore --no-owner --no-privileges --single-transaction --exit-on-error`, then compare migrations, row counts and the schema. Then remove only that disposable container.

#### 10.2.1 Restore-verification tool (G3, committed as `f715c54`; PR #9 open and under review; not merged or deployed)

It has never been run against the local `learning_platform` database or any production system; doing so needs separate approval.

The tool is two Git Bash scripts in `database/scripts/backup/`. They need only Docker. They use no application credentials and never touch a Docker volume or a persistent container.

```bash
export MSYS_NO_PATHCONV=1
DEST="/d/My Dream/backups/learning-platform"
NAME="learning_platform-$(date -u +%Y%m%dT%H%M%SZ)"

# 1. Backup plus manifest, both from ONE consistent snapshot (read-only)
database/scripts/backup/backup-with-manifest.sh --container learning-platform-postgres-1 --out-dir "$DEST" --name "$NAME"

# 2. Verify: restore into a disposable container and compare with the manifest
database/scripts/backup/verify-backup.sh --archive "$DEST/$NAME.dump" --manifest "$DEST/$NAME.manifest.tsv" --report "$DEST/$NAME.verify"

# Older backups without a manifest: restore only (proves the archive restores; nothing is compared)
database/scripts/backup/verify-backup.sh --archive "$DEST/<old>.dump" --restore-only --sha256 <recorded hash> --report "$DEST/<old>.verify"
```

- **Snapshot strategy.** `backup-with-manifest.sh` opens one `REPEATABLE READ, READ ONLY` transaction in the source container and exports its snapshot. It runs `pg_dump --snapshot` on that snapshot and builds the manifest (`inventory.sql`) in the same transaction. Table rows and the migration history in the manifest therefore come from exactly the data in the archive, even while the application writes. The verification never compares against the live database.
- **Restriction: no schema changes during a backup.** Schema definitions are **not** snapshot-isolated: PostgreSQL's `pg_get_*def` functions read the latest committed catalog, and `pg_dump`'s table locks end before the inventory runs. Never run a backup while a migration or any other DDL can run. If a schema change does happen concurrently, the verification fails, or the backup itself fails; it never wrongly passes.
- **Outputs:**
  - `NAME.dump` (custom format);
  - `NAME.dump.sha256`;
  - `NAME.manifest.tsv`: the migration history, the object inventory as SHA-256 digests, and per-table row counts and content hashes (no row contents);
  - `NAME.verify.json` and `NAME.verify.txt`.

  Every file is private by default: both scripts set `umask 077`, so new files are mode 0600 on Linux. (On Windows NTFS the folder's ACLs decide; Git Bash shows 0644 whatever the umask.) Every file is created exclusively: an existing backup or report is never overwritten (exit 2). A backup that fails, or is interrupted by SIGINT, SIGTERM or SIGHUP (exit 130, 143 or 129), removes only the partial files that run created. Its read-only session in the source container then ends at its next output.
- **Checks, in order, failing closed:**
  1. the `PGDMP` signature, checked on a private copy of the archive in the run's temporary directory (the copy that is checked is the copy that is restored; it briefly needs the archive's size in temporary disk space);
  2. the SHA-256, against the manifest (or `--sha256`), plus unique inventory keys in the manifest (and later in the restore);
  3. the restore (`--single-transaction --exit-on-error`);
  4. every inventory line: migrations, schemas, extensions, relations, columns, constraints, indexes, triggers, functions, views, enums, sequences, the large-object count, and per-table row counts and content hashes.

  Each difference is reported as `missing in restore`, `unexpected in restore` or `different`, with only the kind and the object name.
- **Result and exit code:**
  - `PASS`: 0;
  - `RESTORED_ONLY`: 0 (restore-only mode; nothing compared);
  - `FAIL`: 1 (also when interrupted by SIGINT, SIGTERM or SIGHUP; the report then says so);
  - usage error or refused overwrite: 2.
- **Disposable target only.** The restore target is always a container the tool creates: `--network none`, a size-limited tmpfs, a memory limit, a random password, and the labels `org.learning-platform.tool=restore-verify` and `org.learning-platform.run=<run id>`. Any option naming another target is refused.
  - **Resource limits** keep a large restore from exhausting the Docker VM that the persistent project containers share:
    - defaults: tmpfs (the restored data directory, held in memory) **2048 MiB**, and container memory **4096 MiB** with no swap;
    - tmpfs pages count against the memory limit, so memory must exceed tmpfs by at least 1024 MiB;
    - the limits are read back with `docker inspect` before the restore; a mismatch fails, and the report records the limits and whether they were observed;
    - a backup that does not fit **fails closed**: pg_restore runs out of space, or the container is killed at its memory limit. The result is FAIL, and only the container is removed.
  - **Raising the limits deliberately:** pass `--tmpfs-mib N` and `--memory-mib N`. Values are whole MiB only, tmpfs 256–65536 and memory 512–131072, and memory must exceed tmpfs by at least 1024. For example, `--tmpfs-mib 8192 --memory-mib 10240`. Anything else is refused (exit 2), and no Docker option text is ever passed through. Before raising them, check the Docker VM's free memory: the limits cap the restore, they do not reserve memory for it.
  - Cleanup removes only the container with this run's label, after an identity check (label, run ID, network mode `none`). It runs on success, on failure and on interruption, also for a container that was created but never started.
  - The report records whether the container was removed, and the network mode actually observed (`null` if no container was checked).
- **Privacy.** Reports and manifests contain only names, counts, digests and file names: no row contents, credentials, token hashes or Data Protection key XML.
  - They are still **confidential operational records**: object names, row counts, sequence values and per-table content digests reveal, for example, how many users exist. Keep them with the backups, under the same access rules, and never publish them.
  - While the disposable container exists (seconds to minutes), its random password is visible to `docker inspect` on this machine. That password protects nothing persistent: the tool connects only through `docker exec`, which already gives full access to that container.
- **Known limits:**
  - **CHECK constraints and partial indexes.** On restore, PostgreSQL rewrites an IN list on a varchar column, `(ARRAY['a'::character varying, …])::text[]`, into the equivalent `ARRAY[('a'::character varying)::text, …]` (NEXT_STEPS C8). For CHECK constraints, partial indexes and (since 2026-12-19, L3.2a B2) trigger WHEN conditions only, the tool applies exactly that rewrite before hashing; L3.1's `trg_versions_video_ready` was the first trigger with such a condition, and without it every verification of a database at or after L3.1 reported a false mismatch. Everything else is compared byte for byte: grouping, whitespace, operators, literals and every other cast.
    - This was verified on 2026-12-10 against the full migrated schema: 24 CHECK constraints and 4 partial indexes change on restore, all in exactly this way, and a second restore changes nothing.
    - A changed grouping, literal or cast type fails (tested). Any other re-rendering that a future PostgreSQL version or schema might introduce would also fail (a false FAIL, never a false PASS) until it is analysed.
  - **Table size.** Each table's rows are hashed as one text value. A table whose text form exceeds about 1 GB (PostgreSQL's text limit) makes the inventory, and therefore the **backup**, fail. It fails closed; replace it with a streaming digest before any table can grow that large.
  - Ownership and privileges are not compared, because the restore uses `--no-owner --no-privileges`.
  - Not compared (none exist in the schema today): RLS policies, domains, composite and range types, aggregates, rules, comments, column collations, table storage options, sequence parameters other than the last value, large-object contents and materialized-view contents.
  - The manifest is bound to the archive by its SHA-256. That detects corruption and mix-ups, but not deliberate replacement of both files: protecting the backup store is part of the backup policy (operations-governance.md §3).
  - Not part of the tool: an application smoke test against the restore, retention, encryption, off-site copies, RPO/RTO and scheduling (operations-governance.md §3).
- **Tests:** `backend/tests/LearningPlatform.IntegrationTests/Operations/BackupRestoreVerificationTests.cs` (26 tests; Docker required). The file-mode check (0600) runs only on Linux.
- **Git:** both scripts must be committed as executable (`100755`). The repository has `core.fileMode=false`, so stage them with `git add --chmod=+x`.

### 10.3 Existing backups

| File                                                                                                                                                               | Size         | SHA256                                                             |
| ------------------------------------------------------------------------------------------------------------------------------------------------------------------ | ------------ | ------------------------------------------------------------------ |
| `D:\My Dream\backups\learning-platform\learning_platform-pre-S1.8b-20261107T022454Z.dump`                                                                          | 33,373 bytes | `799C0A7D8D5D1A1727710531BE84506F461C8D4197BCC9FA85E6C35627D0859D` |
| `D:\My Dream\backups\learning-platform\S1.8b-migration-Identity_Initial-to-Identity_SessionSecurityStamp.sql` (migration SQL, not a backup)                        | 786 bytes    | `B9F9AE776B396C7AF9BFFACF37B8D955D7EA51B783B4A87335168EAF74D88FC0` |
| `D:\My Dream\backups\learning-platform\learning_platform-post-A2-pre-A3-20261111T140353Z.dump` (after A2, before the bootstrap; 3 migrations, 0 users)             | 33,564 bytes | `0AA6783560ED4006C7BF70B9AF388539BB884958A7BC78BD7C082470D2850A15` |
| `D:\My Dream\backups\learning-platform\learning_platform-pre-M1-20261112T041244Z.dump` (before M1: 3 migrations, 1 SuperAdmin)                                     | 35,495 bytes | `F8A3E7EDFBC473D8C8D1624481BE8015036999D6F091A0AA1C0CAEF04B9C950A` |
| `D:\My Dream\backups\learning-platform\learning_platform-post-M1-20261112T042141Z.dump` (after M1: 4 migrations, 0 role-permission mappings)                       | 39,995 bytes | `F013C630B6B789B219591643C0A4E12A2FB11A749363EF1BDF074E0A9DC9880A` |
| `D:\My Dream\backups\learning-platform\learning_platform-pre-M2-20261123T112654Z.dump` (2026-11-23, before M2, M3, OB-59, M4a and M4b: 4 migrations, 1 SuperAdmin) | 41,007 bytes | `DB0291E25BEF9EDCCAAB74AABE6A623E9D65E7713A066FC74FC3E1DC8D7B0AEC` |
| `D:\My Dream\backups\learning-platform\learning_platform-pre-C0-20261129T113312Z.dump` (2026-11-29, before C0 `Content_Initial`: 9 migrations) | 92,308 bytes | `1BB8625B8B2154534539138E6A37C9C71130AB25163F3788502B399ADB312DD7` |

Both M1 backups (2026-11-12) were verified with the `PGDMP` signature and `pg_restore --list`. The pre-M1 backup was additionally restored into a disposable PostgreSQL 18.6 container (`--network none`) and compared with the original: migration history, row counts, per-table content hashes and the object inventory were identical.

The pre-M2 backup (2026-11-23) was verified with the `PGDMP` signature and `pg_restore --list` (95 entries), and restored into a disposable PostgreSQL 18.6 container (`--network none`, tmpfs): the migration history (4 entries) and all 16 tables' row counts and content hashes were identical; the schema was identical apart from the CHECK-expression rendering (NEXT_STEPS C8).

The pre-C0 backup (2026-11-29) was verified with the `PGDMP` signature and `pg_restore --list` (exit 0; 201 TOC entries, data for 32 tables); it was not restored into a test database.

Check them with PowerShell: `Get-FileHash -Algorithm SHA256 "D:\My Dream\backups\learning-platform\*"`.

### 10.4 Restore (requires explicit approval: destructive for the working database)

Restoring into `learning_platform` replaces its contents. Do it **only** with the owner's explicit approval, and only after a fresh backup of the current state (§10.1). The non-destructive way to inspect a backup is to restore it into a **separate** database or a disposable container (§10.2), never into `learning_platform`. A restore into the working database must be planned and approved as its own step (stop the API and Worker first; decide between `pg_restore --clean --if-exists` and dropping/recreating the database; verify afterwards with §4). It is not part of S1.8b.
