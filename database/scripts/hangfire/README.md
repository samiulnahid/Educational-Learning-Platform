# Hangfire schema installer (G1-14, G1 S4b-1)

`install-hangfire-schema-v23.sql` installs the Hangfire PostgreSQL schema, version **23**, for **Hangfire.PostgreSql
1.20.13**. It is a deployment step run by a privileged identity. The Worker never creates or changes the schema: it runs
with `PrepareSchemaIfNecessary = false`, and its startup gate refuses any other version or object set.

> **Status:** reviewed artifact. It was run **only** in disposable Testcontainers databases (integration tests). It has
> **not** been run against the Development database or any real environment. Doing so needs a separate owner approval
> (decision D-11, 2026-12-04).

## Deployment order

> **Blocked (review finding M2, 2026-12-04).** Every step below was run **only** in disposable Testcontainers databases.
> Steps 1 and 4 are reviewed artifacts. Step 2 exists only as a test-only file and the per-database privilege policy is
> an open decision; step 3's migration identity is proposed and tested but not decided, and no migration runner exists;
> step 5 is a tested proposal (`database/scripts/roles/grant-g1-6-worker.PROPOSED.sql`, G1-6a, **PROPOSED / NOT APPROVED
> FOR DEPLOYMENT**; it supersedes the NON-FINAL test file). Step 6 cannot run under this role model yet: `lp_api` has no
> privilege on any application schema (M1). Details: `backend-architecture.md` §8.1.14. These are G1-6 and Deployment
> Readiness decisions. **Do not grant application-schema privileges ad hoc** to make step 6 work. Deploying the API and
> the Worker under these identities stays blocked until those grants and responsibilities are defined and reviewed.

This is the order the integration tests execute (`HangfireTestSupport.MigrateAsSchemaOwnerAndInstallAsync`, then
`HangfireTestSupport.ApplyProposedWorkerGrantsAsync`). An earlier version of this list put the EF Core migrations first;
that cannot work when they run as `lp_migrator`, which step 1 creates.

1. `database/scripts/roles/provision-g1-s4b-roles.sql`, as a **superuser** (a non-superuser is refused). It creates the
   identities with no passwords and the empty schema `hangfire` owned by `lp_schema_owner`, and refuses, changing
   nothing, any existing state outside the role model (memberships, ADMIN or INHERIT options, privileges, default
   privileges, attributes, ownership). Credentials are set out of band.
2. `CREATE` on the database and on schema `public` (the EF Core history table `public.__ef_migrations_history`) for
   `lp_schema_owner`, as a superuser. The tests use a test-only file
   (`backend/tests/LearningPlatform.IntegrationTests/Notification/Sql/test-only-schema-owner-database-privileges.sql`);
   there is **no** reviewed deployment script for this step.
3. The EF Core migrations, as `lp_migrator` acting as `lp_schema_owner` (`SET ROLE lp_schema_owner`; the tests set it
   through the Npgsql connection option `-c role=lp_schema_owner`), so every application object belongs to the schema
   owner. Proposed (G1-6a), not decided.
4. This installer, as `lp_migrator`:

   ```sh
   psql -X -v ON_ERROR_STOP=1 -d <database> -U lp_migrator -f install-hangfire-schema-v23.sql
   ```

   Do **not** add `--single-transaction`: the script manages its own transaction.
5. `database/scripts/roles/grant-g1-6-worker.PROPOSED.sql`, as a **superuser**: the Worker's application-schema
   grants. **PROPOSED / NOT APPROVED FOR DEPLOYMENT.**
6. The API (as `lp_api`, or another identity without `USAGE` on `hangfire`), then the Worker (as `lp_worker`).
   **Blocked**, see above. The Worker refuses to start, with exit code 1, unless step 4 has produced exactly version 23.

### Prerequisites

- PostgreSQL 16 or later.
- `lp_schema_owner` needs the **TEMPORARY** privilege on the database: the installer creates a temporary view, as
  `lp_schema_owner`, to hold its pre- and post-check state (review finding L7). PostgreSQL grants TEMPORARY to PUBLIC by
  default. A hardened database that revokes it from PUBLIC makes the installer fail at that view, before its
  transaction, changing nothing. This record does not grant it: whether the approved deployment model revokes
  TEMPORARY from PUBLIC is a Deployment Readiness decision.
- The role provisioning (step 1) in the same database: privileges and default privileges are per database.

## Security boundary: Hangfire storage executes code (review finding I1)

A row in `hangfire.job` names a .NET type and method and their arguments. The Worker loads and calls them. **Anyone who
can write to the Hangfire tables can make the Worker call any public method of any type it can load**, with the
Worker's database identity, secrets and network access. Write access to the `hangfire` schema is therefore equivalent to
running code in the Worker.

Consequences:

- Only `lp_worker` (the Worker itself) and `lp_schema_owner` (installation, through `lp_migrator`) may touch the schema.
- The API's identity, any reporting or analyst identity, and any other untrusted identity must **never** receive any
  privilege on `hangfire`, not even `USAGE`. Read access also exposes job data.
- The role provisioning and the installer refuse every other privilege (tested). The Worker cannot change the version
  table (review finding L3).
- Database administrators and backups of this schema carry the same sensitivity.

## Provenance

The source is the NuGet package `Hangfire.PostgreSql` 1.20.13, `lib/netstandard2.0/Hangfire.PostgreSql.dll`.

| Item | SHA-256 |
|---|---|
| `Hangfire.PostgreSql.dll` (1.20.13) | `2eb8a0f4cf84b8594610001f482efc447b39a9a0b17a1aa23e1e41cd7924ad70` |
| `install-hangfire-schema-v23.sql` (this reviewed file) | `93b47ea41e752e36e349397342d8f7cbc343b0f2cd9bf2b979af994f48014a52` |

The 21 embedded resources `Hangfire.PostgreSql.Scripts.Install.v3.sql` … `v23.sql` are copied in order. Each sits
between its `-- >>> upstream` and `-- <<< upstream` marker lines. The text is unchanged except for three mechanical
normalizations required by the repository's line-ending policy (`* text=auto eol=lf`):

- the UTF-8 byte-order mark is removed;
- CRLF line endings become LF;
- a final LF is added where the resource has none.

None of these changes what the SQL does: no string literal spans a line.

After each script comes the same statement the package's own installer (`PostgreSqlObjectsInstaller`) runs:
`UPDATE "hangfire"."schema" SET "version" = <n> WHERE "version" = <previous>`. Script v3 inserts version 1.

| Script | Raw resource SHA-256 | Normalized block SHA-256 |
|---|---|---|
| v3 | `d4a607d47338a28abb4784a57173a2d3882bc2a129becf1f9e07e9a3d6ea40a4` | `ad3adf5ec5aa3eed50e85b2b12c121541ec0f2e1fe4f90c892ce33c296ffd926` |
| v4 | `09140bf66e290ff34bdb18430b12e87e32dc6c33295eb499c884c1d7bcd6168e` | `9c4bbc63e0b81a716953aed1efc13a253ff567e4f038bd797d96bc442374161c` |
| v5 | `540ab26be9cf8e4b40e889b9cf4b0d0943862595cc7920df78e772546afe2084` | `ca2578b9607fa14579cc0040b808e2e944ee63db7cbc1931fa39252de7860de9` |
| v6 | `820c4041e0c6db131934d3774a58fce90582620ecd3de0924fc42c6c5b80426e` | `01e4fa1ec1226ee62321b5ba3237a34505b019ab9d121b80aae09aa7e534a99a` |
| v7 | `e7706b4352a8d823f0810397afd9e0bbaac2249041d0710e3efa36891954b0b8` | `2c8c911f2e8879eca939074a52fe980e685891c3d1571ef2d78f12a0b4663482` |
| v8 | `58554725f5b912b576d8ba818e95479c4009825f1703925cb52284f4de57ee35` | `c524b64b3346345738dc08b0fba02674a24eb0a41f8fbb37efd4ad2ab9e2d07e` |
| v9 | `354ae77640b45ca54aca15d41a92cd0bdf037b2e3e96ad6de9a62a78e290faea` | `a2b293ad309f6008d9841ae646d8986081769b815b6bfcba25a0a2e64667c9f1` |
| v10 | `cb0073e40056ea495a91e9d5c167cb54365be61b38e324e51ba2a991caebfb56` | `38868e95f7741ccde3c44c1dd82b67408612a7051ad83e6893b4fc6b988134c8` |
| v11 | `63e96d40cdef25c3b548aa08d454e3d879faa05a43581f50fb0ce36986712884` | `c7b0b0f8303c4d3f08930ed05f59cf384497a12f8d4e0bb87c971e66ccb4c5ce` |
| v12 | `1f007aa0d8782178e208d675c94d7d43df1e1127f7d1838d8e01be6cc0628f7a` | `59663c4213d028f658d423d86b1b1d59ce72179afc2364da13c790a212224ced` |
| v13 | `e1bd6c59aace820da75ad077d3eb00133f4b7f8fa65f9218f9873a6fa70798fc` | `df2fc2e8d9eabf5e7ae70788faeb82ab354c2d3799c5377a095847751acc8ee1` |
| v14 | `8bdbc4ab7b91adbd04e8149af6edbe8c681b9f0fc7b664e5925ec3309449015b` | same (already normalized) |
| v15 | `e147e89537947a8a4583ba575a8ed4f338d74fea378231752d8d64fd99b22c74` | same (already normalized) |
| v16 | `aeea3ba5ccd3b0f5a34ee63def4e832c3b0499bf982cbc47f22ba01bab3869ae` | `e2b144306e6543a09891c8d4adbf2f955f583e2e3534103b97b6b15190169666` |
| v17 | `c07ebee4d318decb7554d34cd9c20651ff7e892f600b06e304fe74a33b208074` | `7d549ea381b42ab18de4a96a1784cd694dd896b26e1dc71acca7cc39e0aa8876` |
| v18 | `c829f39326e90ddcd7d03816b92f90324c8927e932cf87716dec0ba2d6e52699` | `c9ca45010e7f3ef117f66936f4ceb952fcb7c86e8494067c8d2f97cf865ae90c` |
| v19 | `0547c68f187344caa501f880b4dcc44be2aa3916ff226cbc0ad4569c6c39c3f4` | `6bdf2ceffbec64975d4af49dfbb69db7785fce3da8e466ed98ab2cd74b53e095` |
| v20 | `23eb87b00c6b25c62d8a5ee105bc96dc1b9b65fc9f68608163f96d4b1a9a8327` | `66e8328fd5fa258333fb66918d435a40a4b8ace2b5768f2fce66e3bd089dbc0f` |
| v21 | `7fbf66a3ff8f2769edcd791373ac728359feca0b34499d118609f2cdaaba0be4` | `11ab73e4ff127a77813b4c81ec7ef5f04d36efcb6fd2c16a62b6467313408b56` |
| v22 | `10cea6ac80afa8410a473fc13c5f76c771d0596f0f6e148f7f75065c192df126` | `25e6675931f4574f232633f19dcafe112890e562e2ae8315831369eb5690f785` |
| v23 | `3ff03fbd0ef68a57ba79a462f769555e277dc2a2090f569becbd1c8f761d1d63` | same (already normalized) |

### Review findings (stop condition 1, verified 2026-12-04)

None of the embedded scripts contains:

- top-level transaction control (`BEGIN`, `COMMIT`, `ROLLBACK`, `SAVEPOINT`); the only `BEGIN … END` are PL/pgSQL
  blocks inside `DO`;
- psql meta-commands;
- `CONCURRENTLY`, `VACUUM` or any other statement that cannot run inside a transaction.

So all 21 scripts can run in one transaction. The wrapper does use psql features (`\set`, `\gset`, `\if`, `\echo`),
which is why it must be run with psql (owner decision D-2).

The package's runtime SQL (string literals in the assembly) contains only DML and `LISTEN new_job`. There is no
`TRUNCATE`, `LOCK TABLE`, `setval`, DDL or advisory lock. Hangfire.PostgreSql's distributed locks use the
`hangfire.lock` table.

### Enforced by tests

These tests are in `backend/tests/LearningPlatform.IntegrationTests/Notification/HangfireInstallerTests.cs`:

- this file's SHA-256 and the package assembly's SHA-256 match the values above (the hash changed on 2026-12-04, in
  the review remediation: a corrected header (L2) and the privilege checks below (L3, L4); the 21 upstream blocks are
  unchanged and still match the package);
- every embedded script appears verbatim (after the normalization), in order, each followed by its version update;
  v23 is the highest embedded version;
- a database installed by this file and one installed by the package's own installer have **identical** catalogs
  (relations, columns with types, nullability and defaults, index and constraint definitions, sequences, replica
  identity, version rows).

Any package or file change fails these tests. A new package version needs a new installer, a new review and a new
approval.

## Behaviour

| Step | What happens |
|---|---|
| Lock | `pg_try_advisory_lock(1819306086, 23)`, a **session-level** lock in the two-int4 key space, held from the pre-check to the post-check. If another session holds it, the run stops at once: "another installation holds the installer lock; nothing was changed." The application's only advisory lock uses the separate single-bigint key space (tested: no collision). |
| Identity | Requires PostgreSQL 16+, role `lp_schema_owner`, `SET` membership of the current user in it, and schema `hangfire` owned by `lp_schema_owner`. Then `SET ROLE lp_schema_owner`, so every object is owned by the NOLOGIN owner. |
| Pre-check | The schema's privileges must be the role model's (`lp_worker` `USAGE`, nothing else, PUBLIC included); otherwise refused. Then an **empty** schema is installed. **Exactly version 23** with the exact objects and the role model's object privileges is left unchanged ("already installed and verified; nothing was changed", exit 0). Everything else is refused: objects not owned by `lp_schema_owner`, objects without a version table (partial), any other version or several version rows, version 23 with different objects, or version 23 with other privileges ("its privileges differ from the role model (unexpected n, missing m)"). |
| Install | `BEGIN`, v3 … v23 each with its version update, `REVOKE INSERT, UPDATE, DELETE ON hangfire."schema" FROM lp_worker` (the Worker reads the version table but never changes it), the post-check, `COMMIT`. |
| Post-check | Inside the transaction: versions `{23}`, 12 tables, 58 columns, 29 indexes, 9 sequences, no other relation, no foreign-owned object, no routine, no standalone type, and exactly the role model's privileges: `lp_worker` `SELECT, INSERT, UPDATE, DELETE` on 11 tables, `SELECT` only on `schema`, `USAGE` on the 9 sequences, never with grant option; nobody else. Any difference rolls everything back (tested: without the role provisioning's default privileges the install fails with "missing privileges 12" and the schema stays empty). |
| Release | Drops the temporary view, `RESET ROLE`, unlock. After any error, psql exits (`ON_ERROR_STOP`), the open transaction is rolled back and the session lock is released with the session. |

Exit code: 0 on success (installed, or verified unchanged). psql's error code (3) on any refusal or failure.

## Failure recovery

- **A refusal changes nothing.** Fix the stated cause and run again. A wrong owner or a missing schema is fixed by the
  role provisioning, which is reviewed separately.
- **A failure during installation rolls the whole transaction back.** The schema is left empty (tested with an
  injected failure in the last script, followed by a successful retry). Run again after fixing the cause.
- **A partial or foreign schema is never repaired automatically.** It needs a human decision. Dropping the schema
  requires a backup and owner approval.
- **Lock contention:** wait for the other installer to finish, then run again; a second run is a verified no-op.
- **Rollback of a deployment:** stop the Worker. The `hangfire` schema can stay (the API has no access to it).
  Removing it is a separate, approved, backed-up operation.

## Upgrades

Never edit this file for another package version. A Hangfire.PostgreSql upgrade needs:

1. a new reviewed upgrade script for the versions it adds;
2. updated `HangfireSchema` constants and tests;
3. the upstream maintenance review (`docs/architecture/dependency-licences.md`);
4. owner approval.
