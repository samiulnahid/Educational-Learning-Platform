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

## 5. Start the API and the frontend

**Before A2 is approved and applied, do not start the API or the Worker** (S1.8b order; see [NEXT_STEPS.md](NEXT_STEPS.md)). For reference, the commands are:

| What | Command (repository root) | Equivalent | URL |
|---|---|---|---|
| API | `npm run api` | `cd backend && dotnet run --project src/LearningPlatform.API --launch-profile http` | http://localhost:15080 (Swagger `/swagger`, `/health/ready`) |
| Worker | `npm run worker` | `cd backend && dotnet run --project src/LearningPlatform.Worker` | – (needs connection strings: its User Secrets have none) |
| Frontend dev | `npm run web` | `cd frontend && npm run dev` | http://localhost:15300 |

The API reads its connection strings, JWT key and certificate from **User Secrets** (Development). It never applies migrations by itself. Use `localhost`, never `127.0.0.1`, in the browser (CORS compares exact origins: 15300 and 15400 are allowed).

Quick anonymous checks once the API runs: `curl http://localhost:15080/health/live`, `curl http://localhost:15080/health/ready`, `curl http://localhost:15080/api/v1/system/health`.

## 6. Run tests

| Suite | Command | Needs |
|---|---|---|
| Backend build | `cd backend && dotnet restore && dotnet build` | – (warnings are errors) |
| Backend tests | `cd backend && dotnet test` (or `npm run test:backend`) | **Docker running** (Testcontainers starts its own disposable PostgreSQL/Redis; it does not touch the project database) |
| Static checks | `npm run check` | – |
| Frontend unit | `cd frontend && npm run test:unit` | – |
| Frontend e2e | `cd frontend && npm run test:e2e` (or `npm run test:frontend`) | nothing else: starts the test-only stub API (15480) and the e2e server (15400) itself |
| Frontend ↔ real API | `cd frontend && npm run test:e2e:api` (the root has the same script name) | the API running on 15080 (anonymous reads only) |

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
4. Run the read-only check in §4: still 2 migrations and 0 users (unless A2/A3 were done in the meantime).
5. Check the backups (§10.3) and `git status` (read-only).
6. **Do not** start the API or apply anything yet. Open a new Claude session with [SESSION_CONTINUATION_PROMPT.md](SESSION_CONTINUATION_PROMPT.md).

## 10. Backup and restore

### 10.1 Backup (non-destructive, custom format)

The procedure used and verified in S1.8b A1. It runs `pg_dump` inside the container with its own credentials, copies the file out with `docker cp`, and never uses PowerShell `>` redirection for the binary file. Git Bash:

```bash
export MSYS_NO_PATHCONV=1                      # stop Git Bash from rewriting /tmp paths
NAME="learning_platform-$(date -u +%Y%m%dT%H%M%SZ).dump"
DEST="/d/My Dream/backups/learning-platform"
if [ -e "$DEST/$NAME" ]; then echo "exists, choose another name"; else   # never overwrite
  docker exec learning-platform-postgres-1 sh -c "pg_dump -U \"\$POSTGRES_USER\" -d \"\$POSTGRES_DB\" -Fc -f /tmp/$NAME"
  docker cp "learning-platform-postgres-1:/tmp/$NAME" "$DEST/$NAME"
  docker exec learning-platform-postgres-1 sh -c "rm -f /tmp/$NAME"
  sha256sum "$DEST/$NAME"; ls -l "$DEST/$NAME"
fi
```

### 10.2 Verify a backup (read-only)

- Table of contents: `docker cp "$DEST/$NAME" learning-platform-postgres-1:/tmp/check.dump && docker exec learning-platform-postgres-1 pg_restore --list /tmp/check.dump | head && docker exec learning-platform-postgres-1 rm -f /tmp/check.dump`.
- Full check (done in A1): restore into a **disposable** `postgres:18.6-alpine` container with `--network none`, a tmpfs data directory and a random password, using `pg_restore --no-owner --no-privileges --single-transaction --exit-on-error`, then compare migrations, row counts and the schema dump. Then remove only that disposable container.

### 10.3 Existing backups

| File | Size | SHA256 |
|---|---|---|
| `D:\My Dream\backups\learning-platform\learning_platform-pre-S1.8b-20261107T022454Z.dump` | 33,373 bytes | `799C0A7D8D5D1A1727710531BE84506F461C8D4197BCC9FA85E6C35627D0859D` |
| `D:\My Dream\backups\learning-platform\S1.8b-migration-Identity_Initial-to-Identity_SessionSecurityStamp.sql` (migration SQL, not a backup) | 786 bytes | `B9F9AE776B396C7AF9BFFACF37B8D955D7EA51B783B4A87335168EAF74D88FC0` |

Check them with PowerShell: `Get-FileHash -Algorithm SHA256 "D:\My Dream\backups\learning-platform\*"`.

### 10.4 Restore (requires explicit approval: destructive for the working database)

Restoring into `learning_platform` replaces its contents. Do it **only** with the owner's explicit approval, and only after a fresh backup of the current state (§10.1). The non-destructive way to inspect a backup is to restore it into a **separate** database or a disposable container (§10.2), never into `learning_platform`. A restore into the working database must be planned and approved as its own step (stop the API and Worker first; decide between `pg_restore --clean --if-exists` and dropping/recreating the database; verify afterwards with §4). It is not part of S1.8b.
