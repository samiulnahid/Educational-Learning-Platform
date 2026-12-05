# Local Infrastructure (Docker Compose)

Local development services for LearningPlatform, introduced in roadmap step **F3**. The Compose file is
[`docker/compose.yaml`](docker/compose.yaml) (Compose project name `learning-platform`).

| Service | Image | Host address | Starts by default |
|---|---|---|---|
| `postgres` | `postgres:18.6-alpine` | `127.0.0.1:5433` (container port 5432) | yes |
| `redis` | `redis:8.10.3-alpine` (append-only persistence, password required) | `127.0.0.1:6379` | yes |
| `pgadmin` | `dpage/pgadmin4:9.19` | `http://127.0.0.1:5050` | **no**: `tools` profile |

- Every port is bound to `127.0.0.1`, so nothing is reachable from other machines.
- Data lives in the named volumes `learning-platform_postgres-data`, `learning-platform_redis-data` and `learning-platform_pgadmin-data`, so it survives container restarts and `down`.
- PostgreSQL uses host port **5433** because a local Windows PostgreSQL install may already use 5432. Both can run side by side.
- Not included yet: Dockerfiles for the API, Worker and frontend, and CI. They come in later steps.
- Hangfire (G1 S4b-1, 2026-12-04, uncommitted) needs its schema installed by a deployment step: see "Hangfire schema (deployment order)" below. It has **not** been installed in this Compose database.

## Prerequisites

- Docker Desktop (or another Docker engine with Compose v2).
- A root `.env` file. Copy the template once and change the placeholder passwords if you like:

  ```bash
  cp .env.example .env          # .env is git-ignored; never commit it
  ```

  Compose reads `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD`, `POSTGRES_PORT`, `REDIS_PORT`, `REDIS_PASSWORD` and, for pgAdmin, `PGADMIN_PORT`, `PGADMIN_DEFAULT_EMAIL` and `PGADMIN_DEFAULT_PASSWORD`. A missing required value stops Compose with a clear message.

All commands below are run from the **repository root**. To shorten them in Bash:

```bash
alias lpdc='docker compose -f infrastructure/docker/compose.yaml --env-file .env'
```

## Start, status, logs, stop

```bash
# Start PostgreSQL and Redis and wait until both are healthy
docker compose -f infrastructure/docker/compose.yaml --env-file .env up -d --wait

# Status (both should show "healthy")
docker compose -f infrastructure/docker/compose.yaml --env-file .env ps

# Logs (follow; Ctrl+C to stop following)
docker compose -f infrastructure/docker/compose.yaml --env-file .env logs -f postgres redis

# Stop the containers (data is kept)
docker compose -f infrastructure/docker/compose.yaml --env-file .env stop

# Stop and remove the containers and network (data volumes are KEPT)
docker compose -f infrastructure/docker/compose.yaml --env-file .env down
```

Health checks: PostgreSQL uses `pg_isready` for the configured user and database. Redis uses an authenticated `redis-cli ping`; the password is passed through the `REDISCLI_AUTH` environment variable, never on a command line.

## Connection details

| | PostgreSQL | Redis |
|---|---|---|
| Host (from your machine) | `localhost` | `localhost` |
| Port | `5433` (`POSTGRES_PORT`) | `6379` (`REDIS_PORT`) |
| Database / user | `learning_platform` / `lp_app` | – |
| Password | `POSTGRES_PASSWORD` | `REDIS_PASSWORD` |
| Host (from another container in this Compose project) | `postgres`, port `5432` | `redis`, port `6379` |

The .NET apps do not read `.env`. Give the API and the Worker the same values as connection strings, once per machine, with user-secrets (from `backend/`):

```bash
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5433;Database=learning_platform;Username=lp_app;Password=<POSTGRES_PASSWORD>" --project src/LearningPlatform.API
dotnet user-secrets set "ConnectionStrings:Redis" "localhost:6379,password=<REDIS_PASSWORD>" --project src/LearningPlatform.API
# Repeat both commands with --project src/LearningPlatform.Worker
```

Then `GET http://localhost:15080/health/ready` returns `200` with `postgres` and `redis` both `Healthy`.

Quick manual checks:

```bash
docker compose -f infrastructure/docker/compose.yaml --env-file .env exec postgres psql -U lp_app -d learning_platform
docker compose -f infrastructure/docker/compose.yaml --env-file .env exec redis redis-cli ping     # PONG
```

## pgAdmin (optional)

pgAdmin belongs to the `tools` profile, so a plain `up` never starts it.

```bash
docker compose -f infrastructure/docker/compose.yaml --env-file .env --profile tools up -d --wait pgadmin
# open http://127.0.0.1:5050  (allow ~30 s on first start)

docker compose -f infrastructure/docker/compose.yaml --env-file .env --profile tools stop pgadmin
```

- It runs in desktop mode on localhost, so there is no pgAdmin login page. `PGADMIN_DEFAULT_EMAIL`/`PASSWORD` are still required by the image.
- The server **"LearningPlatform (Docker)"** is pre-registered from [`docker/pgadmin/servers.json`](docker/pgadmin/servers.json): host `postgres`, port `5432`, database `learning_platform`, user `lp_app`. pgAdmin asks for the PostgreSQL password on first connect. If you change `POSTGRES_DB` or `POSTGRES_USER`, edit the server's properties in pgAdmin.
- `servers.json` is imported only the first time pgAdmin starts with an empty `pgadmin-data` volume.

## Hangfire schema (deployment order)

G1 S4b-1 (2026-12-04, uncommitted). The Worker never creates its schema. The proposed deployment order, as the
integration tests execute it (G1-6a; an earlier version listed the EF Core migrations first, which cannot work when they
run as `lp_migrator`, created in step 1):

1. `database/scripts/roles/provision-g1-s4b-roles.sql` as a **superuser** (identities `lp_schema_owner`,
   `lp_migrator`, `lp_api`, `lp_worker`, without passwords; credentials are set out of band). It refuses any existing
   state outside the role model;
2. `CREATE` on the database and on schema `public` for `lp_schema_owner`, as a superuser (test-only file in the
   integration tests; **no** reviewed deployment script);
3. the EF Core migrations, as `lp_migrator` with `SET ROLE lp_schema_owner` (proposed, not decided; no migration
   runner exists);
4. `database/scripts/hangfire/install-hangfire-schema-v23.sql` with psql, as `lp_migrator`;
5. `database/scripts/roles/grant-g1-6-worker.PROPOSED.sql` as a **superuser** (PROPOSED / NOT APPROVED FOR
   DEPLOYMENT);
6. the API (as `lp_api`), then the Worker (as `lp_worker`).

> **Step 6 is blocked**, and no step is approved for the Development database or any real environment (D-11; every
> step ran only in disposable Testcontainers databases). `lp_api` has no application-schema privileges, `lp_worker`'s exist only as a tested
> proposal (`database/scripts/roles/grant-g1-6-worker.PROPOSED.sql`, G1-6a, PROPOSED / NOT APPROVED FOR DEPLOYMENT),
> and the identity that owns the application schemas and runs the migrations is not decided. These are G1-6
> and Deployment Readiness decisions. Do not grant application-schema privileges ad hoc. Details, prerequisites (among
> them the TEMPORARY privilege the installer needs), hashes and failure recovery are in
> `database/scripts/hangfire/README.md`. Requires PostgreSQL 16 or later (this Compose file runs 18.6).

> **This Compose database does not isolate the API from Hangfire.** The API and the Worker both connect as `lp_app`,
> which the official PostgreSQL image makes a **superuser** (`POSTGRES_USER`). If the Hangfire schema were installed
> here, the API's identity could read and write it. API isolation from the `hangfire` schema at the database level
> requires the deployed API to connect as `lp_api` (or another identity without `USAGE` on `hangfire`); no
> configuration does that yet. The tested isolation today is in code and DI only.

> **Not done for this Compose database.** None of these steps has been run against it. Doing so is a separate owner
> approval (decision D-11). Until then, a Worker built from this branch is expected to refuse to start against it
> (exit code 1), because the `hangfire` schema is missing. That refusal is tested in disposable containers, not against
> this database.

## Resetting local data (destructive)

> **`docker compose ... down -v` deletes the named volumes, so ALL local PostgreSQL, Redis and pgAdmin data is gone.** There is no undo. Back up anything you need first.

```bash
# Optional backup first
docker compose -f infrastructure/docker/compose.yaml --env-file .env exec -T postgres pg_dump -U lp_app -d learning_platform > backup.sql

# Remove containers AND volumes (also pgAdmin's, if it was created)
docker compose -f infrastructure/docker/compose.yaml --env-file .env --profile tools down -v

# Start fresh (empty database), then apply the EF Core migrations again
docker compose -f infrastructure/docker/compose.yaml --env-file .env up -d --wait
npm run db:migrate
```

To reset only one service, remove just its volume after `down`, for example `docker volume rm learning-platform_redis-data`.

## Troubleshooting

| Symptom | Cause and fix |
|---|---|
| `Set POSTGRES_PASSWORD in .env` (or a similar message) | `.env` is missing or `--env-file .env` was omitted. Run from the repository root and copy `.env.example` to `.env`. |
| `password authentication failed for user "lp_app"` after changing `POSTGRES_PASSWORD` | The PostgreSQL image uses the password only when it **first creates** the data volume. Change it inside the database (`ALTER USER lp_app PASSWORD '...'`) or reset the data (see above). |
| `/health/ready` reports `postgres` Unhealthy | Check `docker compose ... ps`. Check that the connection string uses **port 5433**, not 5432: 5432 is the local Windows PostgreSQL, if installed. |
| `/health/ready` reports `redis` Unhealthy, or `NOAUTH`/`WRONGPASS` | The Redis container is down, or the password in `ConnectionStrings:Redis` doesn't match `REDIS_PASSWORD`. The API reconnects automatically once Redis is back. |
| `Bind for 127.0.0.1:5433 failed: port is already allocated` | Another process uses the port. Change `POSTGRES_PORT` (or `REDIS_PORT`/`PGADMIN_PORT`) in `.env` and update the connection strings. |
| Port refused with `EACCES`/"access permissions" (Windows), e.g. `next dev` on 3000 | Windows (WinNAT/Hyper-V) reserves blocks of the dynamic port range. List them with `netsh int ipv4 show excludedportrange protocol=tcp`. The frontend therefore defaults to ports 15300 (dev) and 15400 (e2e), and you can override them with `PORT`/`E2E_PORT` (`frontend/README.md` "Ports"). Changing Windows networking (WinNAT, dynamic range, `MaxUserPort`) is a machine-level decision; the project does not require it. |
| Integration tests fail with a Docker error | `dotnet test` starts PostgreSQL and Redis containers through Testcontainers. Start Docker Desktop first. |
