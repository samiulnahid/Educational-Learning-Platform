# Performance measurement: Student academic browsing (C.1b)

Reproducible before/after measurement of the Student academic browsing API with and without the Redis cache
(`StudentAcademicCache:Enabled`). **Disposable stacks only:** a throwaway PostgreSQL and Redis (tmpfs, loopback
ports, no volumes), a throwaway-secret API and fake accounts. Never run any of this against a real, shared or
development database.

| File | Purpose |
|---|---|
| `student-browsing-seed.sql` | The dataset: Classes 6–9 × 10 subjects × 20 chapters × 10 topics × 10 subtopics (40 / 800 / 8,000 / 80,000), all Published, Bangla for every item and English for nine in ten, with deterministic ids |
| `student-browsing.mjs` | The load driver (Node 20+, built-in modules only): signs the fake Students in, then runs a fixed request mix with fixed-seed choices and reports per-endpoint p50, p95 and p99; optionally measures admin translation saves |

## Procedure

1. Start the disposable stack (as in the C.1d real-API runs): `postgres:18.6-alpine` and `redis:8.10.3-alpine` with
   `--tmpfs`, bound to `127.0.0.1`, throwaway passwords; apply the migrations with an explicit `--connection` to the
   throwaway database; bootstrap a fake SuperAdmin; create fake Students through invitations.
2. Load the dataset: `psql … -v ON_ERROR_STOP=1 < tests/perf/student-browsing-seed.sql`, then approve the Students'
   classes among 6–9 (different sets per Student).
3. Run the API as a **Release** build with quiet logging (`Serilog__MinimumLevel__Default=Warning` and the
   `Microsoft.EntityFrameworkCore.Database.Command` override at `Warning`): SQL logging distorts latency.
4. For each phase, at concurrency 1 and 8, run three times, 61 s apart (the API's real per-IP sign-in limit):

   ```bash
   node tests/perf/student-browsing.mjs --api http://localhost:<port> --accounts <fake accounts.json> \
     --label A-c8-r1 --requests 8000 --concurrency 8 --warmup 200
   ```

   - **A:** cache disabled (the baseline).
   - **B (cold):** cache enabled, right after a new generation token (API start or an admin write).
   - **C (warm):** cache enabled, the same run repeated without any write in between.
5. Around each run, record the database and Redis counters (deltas):
   `pg_stat_database` (`xact_commit`, `tup_returned`, `tup_fetched`, `blks_hit + blks_read`),
   the sum of `seq_scan + idx_scan` over `pg_stat_user_tables` in schema `academic`, and Redis
   `INFO stats` (`keyspace_hits`, `keyspace_misses`).
6. Write overhead: one run with `--writes 60` per build (translation saves; each rotates the generation token in its
   transaction).

## Reading the results

Report each endpoint's p50, p95 and p99 per phase as the median of the three runs, with the run-to-run spread.
Claim an improvement only where the difference exceeds that spread. Results and their interpretation are recorded
in `PROJECT_STATUS.md` (C.1b) and `docs/modules/academic-structure.md` §10.
