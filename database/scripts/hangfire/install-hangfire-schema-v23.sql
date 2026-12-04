-- =====================================================================================================================
-- LearningPlatform: reviewed Hangfire schema installer, version 23 (G1-14, G1 S4b-1; owner decisions of 2026-12-04)
-- =====================================================================================================================
--
-- Source: Hangfire.PostgreSql 1.20.13 (NuGet), lib/netstandard2.0/Hangfire.PostgreSql.dll. Every block between an
-- "-- >>> upstream Install.vN.sql" line and its "-- <<< upstream Install.vN.sql" line is that embedded resource
-- (Hangfire.PostgreSql.Scripts.Install.vN.sql), VERBATIM except for three mechanical normalizations required by the
-- repository's line-ending policy: a leading UTF-8 byte-order mark is removed, CRLF line endings become LF, and a final
-- LF is added where the resource has none. After each block comes the version update the package's own installer
-- (PostgreSqlObjectsInstaller) runs after that script.
-- Provenance, hashes and the review record: database/scripts/hangfire/README.md. The provenance test in
-- backend/tests/LearningPlatform.IntegrationTests fails if this file, the package or any embedded script changes.
--
-- Run (deployment step, after the EF Core migrations and before the API and the Worker), connected to the target
-- database as lp_migrator, never with --single-transaction (this script manages its own transaction):
--
--     psql -X -v ON_ERROR_STOP=1 -d <database> -U lp_migrator -f install-hangfire-schema-v23.sql
--
-- Requires PostgreSQL 16 or later and database/scripts/roles/provision-g1-s4b-roles.sql applied first (the empty schema
-- "hangfire" owned by lp_schema_owner; lp_migrator may SET ROLE lp_schema_owner; lp_schema_owner's default privileges
-- for lp_worker). lp_schema_owner also needs the TEMPORARY privilege on the database (PostgreSQL grants it to PUBLIC by
-- default) for the installer's temporary state view.
--
-- Behaviour:
--   * A session-level advisory lock (two-int4 key space: 1819306086, 23) is held from the pre-check to the post-check.
--     If another installer holds it, this run stops at once and changes nothing.
--   * Empty schema: installs v3..v23 in ONE transaction, then verifies version 23 and the object fingerprint inside it.
--     Any failure rolls everything back and leaves the schema empty.
--   * Already version 23 with the exact fingerprint and owner: changes nothing and succeeds.
--   * Anything else (wrong owner, missing schema, another version, partial or extra objects, or privileges other than
--     the role model's: lp_worker USAGE on the schema, DML on the tables but SELECT only on "schema", USAGE on the
--     sequences, nothing for anyone else): refused, nothing changed.
--   * Exit code 0 on success; psql's error exit code (3 with ON_ERROR_STOP) on any refusal or failure.
-- =====================================================================================================================

\set ON_ERROR_STOP on
SET client_min_messages = warning;
SET lock_timeout = '30s';

-- 1. Lock: session level, so it covers the pre-check, the installation transaction and the post-check. It is released
--    by the unlock at the end or, after any error, when psql exits and the session ends.
DO $lock$
BEGIN
    IF NOT pg_try_advisory_lock(1819306086, 23) THEN
        RAISE EXCEPTION 'hangfire-installer: another installation holds the installer lock; nothing was changed.';
    END IF;
END
$lock$;

-- 2. Identity and ownership.
DO $identity$
DECLARE
    owner_name text;
BEGIN
    IF current_setting('server_version_num')::int < 160000 THEN
        RAISE EXCEPTION 'hangfire-installer: PostgreSQL 16 or later is required; nothing was changed.';
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'lp_schema_owner')
       OR NOT EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'lp_worker') THEN
        RAISE EXCEPTION 'hangfire-installer: role lp_schema_owner or lp_worker does not exist; run the role provisioning first.';
    END IF;
    IF NOT pg_catalog.pg_has_role(current_user, 'lp_schema_owner', 'SET') THEN
        RAISE EXCEPTION 'hangfire-installer: % may not SET ROLE lp_schema_owner; run it as lp_migrator.', current_user;
    END IF;
    SELECT pg_catalog.pg_get_userbyid(nspowner) INTO owner_name FROM pg_catalog.pg_namespace WHERE nspname = 'hangfire';
    IF owner_name IS NULL THEN
        RAISE EXCEPTION 'hangfire-installer: schema hangfire does not exist; run the role provisioning first.';
    END IF;
    IF owner_name <> 'lp_schema_owner' THEN
        RAISE EXCEPTION 'hangfire-installer: schema hangfire is owned by %, not lp_schema_owner; refused.', owner_name;
    END IF;
END
$identity$;

SET ROLE lp_schema_owner;

-- 3. Pre-check: the schema is either completely empty (install) or exactly version 23 with the expected objects (no
--    change). Every other state is refused.
CREATE TEMPORARY VIEW hangfire_installer_state AS
SELECT
    (SELECT count(*) FROM pg_catalog.pg_class c WHERE c.relnamespace = n.oid) AS relations,
    (SELECT count(*) FROM pg_catalog.pg_class c WHERE c.relnamespace = n.oid AND c.relkind IN ('r', 'p')) AS tables,
    (SELECT count(*) FROM pg_catalog.pg_attribute a JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
      WHERE c.relnamespace = n.oid AND c.relkind IN ('r', 'p') AND a.attnum > 0 AND NOT a.attisdropped) AS columns,
    (SELECT count(*) FROM pg_catalog.pg_class c WHERE c.relnamespace = n.oid AND c.relkind IN ('i', 'I')) AS indexes,
    (SELECT count(*) FROM pg_catalog.pg_class c WHERE c.relnamespace = n.oid AND c.relkind = 'S') AS sequences,
    (SELECT count(*) FROM pg_catalog.pg_class c WHERE c.relnamespace = n.oid AND c.relkind NOT IN ('r', 'p', 'i', 'I', 'S')) AS other_relations,
    (SELECT count(*) FROM pg_catalog.pg_class c WHERE c.relnamespace = n.oid AND c.relowner <> n.nspowner) AS foreign_owned,
    (SELECT count(*) FROM pg_catalog.pg_proc p WHERE p.pronamespace = n.oid) AS routines,
    (SELECT count(*) FROM pg_catalog.pg_type t WHERE t.typnamespace = n.oid AND t.typrelid = 0 AND t.typcategory <> 'A') AS standalone_types,
    pg_catalog.to_regclass('hangfire.schema') IS NOT NULL AS has_schema_table,
    -- Schema privileges other than lp_worker's USAGE (the owner's own entry aside).
    (SELECT count(*) FROM pg_catalog.aclexplode(n.nspacl) a
      WHERE a.grantee <> n.nspowner
        AND NOT (pg_catalog.pg_get_userbyid(a.grantee) = 'lp_worker' AND a.privilege_type = 'USAGE' AND NOT a.is_grantable)) AS schema_acl_unexpected,
    NOT pg_catalog.has_schema_privilege('lp_worker', n.oid, 'USAGE') AS schema_acl_missing,
    -- Object privileges other than the role model's: lp_worker DML on the tables, SELECT only on "schema", USAGE on the
    -- sequences, never grantable; nobody else.
    (SELECT count(*) FROM pg_catalog.pg_class c CROSS JOIN LATERAL pg_catalog.aclexplode(c.relacl) a
      WHERE c.relnamespace = n.oid AND a.grantee <> c.relowner
        AND NOT (pg_catalog.pg_get_userbyid(a.grantee) = 'lp_worker' AND NOT a.is_grantable AND (
                 (c.relkind IN ('r', 'p') AND c.relname <> 'schema' AND a.privilege_type IN ('SELECT', 'INSERT', 'UPDATE', 'DELETE'))
              OR (c.relkind IN ('r', 'p') AND c.relname = 'schema' AND a.privilege_type = 'SELECT')
              OR (c.relkind = 'S' AND a.privilege_type = 'USAGE')))) AS acl_unexpected,
    -- Objects on which lp_worker lacks a privilege the role model gives it.
    (SELECT count(*) FROM pg_catalog.pg_class c
      WHERE c.relnamespace = n.oid AND (
            (c.relkind IN ('r', 'p') AND c.relname <> 'schema' AND NOT (
                 pg_catalog.has_table_privilege('lp_worker', c.oid, 'SELECT') AND pg_catalog.has_table_privilege('lp_worker', c.oid, 'INSERT')
             AND pg_catalog.has_table_privilege('lp_worker', c.oid, 'UPDATE') AND pg_catalog.has_table_privilege('lp_worker', c.oid, 'DELETE')))
         OR (c.relkind IN ('r', 'p') AND c.relname = 'schema' AND NOT pg_catalog.has_table_privilege('lp_worker', c.oid, 'SELECT'))
         OR (c.relkind = 'S' AND NOT pg_catalog.has_sequence_privilege('lp_worker', c.oid, 'USAGE')))) AS acl_missing
FROM pg_catalog.pg_namespace n
WHERE n.nspname = 'hangfire';

DO $precheck$
DECLARE
    s record;
    versions int[];
BEGIN
    SELECT * INTO STRICT s FROM hangfire_installer_state;
    IF s.schema_acl_unexpected > 0 OR s.schema_acl_missing THEN
        RAISE EXCEPTION 'hangfire-installer: schema hangfire''s privileges differ from the role model (lp_worker USAGE only); refused. Re-run the role provisioning, which reports the difference.';
    END IF;
    IF s.relations = 0 AND s.routines = 0 AND s.standalone_types = 0 THEN
        RETURN; -- empty: install
    END IF;
    IF s.foreign_owned > 0 THEN
        RAISE EXCEPTION 'hangfire-installer: schema hangfire holds % object(s) not owned by lp_schema_owner; refused.', s.foreign_owned;
    END IF;
    IF NOT s.has_schema_table THEN
        RAISE EXCEPTION 'hangfire-installer: schema hangfire holds objects but no version table (partial or foreign objects); refused.';
    END IF;
    SELECT array_agg(version ORDER BY version) INTO versions FROM hangfire."schema";
    IF versions IS DISTINCT FROM ARRAY[23] THEN
        RAISE EXCEPTION 'hangfire-installer: unsupported schema version % (this installer installs only on an empty schema or verifies version 23); refused.', versions;
    END IF;
    IF (s.tables, s.columns, s.indexes, s.sequences, s.other_relations, s.foreign_owned, s.routines, s.standalone_types)
        IS DISTINCT FROM (12::bigint, 58::bigint, 29::bigint, 9::bigint, 0::bigint, 0::bigint, 0::bigint, 0::bigint) THEN
        RAISE EXCEPTION 'hangfire-installer: version 23 recorded but the objects differ (tables %, columns %, indexes %, sequences %, other %, foreign-owned %, routines %, types %); refused.',
            s.tables, s.columns, s.indexes, s.sequences, s.other_relations, s.foreign_owned, s.routines, s.standalone_types;
    END IF;
    IF s.acl_unexpected > 0 OR s.acl_missing > 0 THEN
        RAISE EXCEPTION 'hangfire-installer: version 23 installed but its privileges differ from the role model (unexpected %, missing %); refused.',
            s.acl_unexpected, s.acl_missing;
    END IF;
END
$precheck$;

SELECT (relations = 0 AND routines = 0 AND standalone_types = 0) AS hangfire_install_needed FROM hangfire_installer_state \gset

\if :hangfire_install_needed

-- 4. Installation: one transaction for every upstream script and its version update.
BEGIN;

-- >>> upstream Install.v3.sql
DO
$$
    BEGIN
        IF NOT EXISTS(
            SELECT schema_name
            FROM information_schema.schemata
            WHERE schema_name = 'hangfire'
            )
        THEN
            EXECUTE 'CREATE SCHEMA "hangfire";';
        END IF;

    END
$$;

SET search_path = 'hangfire';
--
-- Table structure for table `Schema`
--

CREATE TABLE IF NOT EXISTS "schema"
(
    "version" INT NOT NULL,
    PRIMARY KEY ("version")
);


DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 3) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

INSERT INTO "schema"("version")
VALUES ('1');

--
-- Table structure for table `Counter`
--

CREATE TABLE IF NOT EXISTS "counter"
(
    "id"       SERIAL       NOT NULL,
    "key"      VARCHAR(100) NOT NULL,
    "value"    SMALLINT     NOT NULL,
    "expireat" TIMESTAMP    NULL,
    PRIMARY KEY ("id")
);

DO
$$
    BEGIN
        BEGIN
            CREATE INDEX "ix_hangfire_counter_key" ON "counter" ("key");
        EXCEPTION
            WHEN duplicate_table THEN RAISE NOTICE 'INDEX ix_hangfire_counter_key already exists.';
        END;
    END;
$$;

--
-- Table structure for table `Hash`
--

CREATE TABLE IF NOT EXISTS "hash"
(
    "id"       SERIAL       NOT NULL,
    "key"      VARCHAR(100) NOT NULL,
    "field"    VARCHAR(100) NOT NULL,
    "value"    TEXT         NULL,
    "expireat" TIMESTAMP    NULL,
    PRIMARY KEY ("id"),
    UNIQUE ("key", "field")
);


--
-- Table structure for table `Job`
--

CREATE TABLE IF NOT EXISTS "job"
(
    "id"             SERIAL      NOT NULL,
    "stateid"        INT         NULL,
    "statename"      VARCHAR(20) NULL,
    "invocationdata" TEXT        NOT NULL,
    "arguments"      TEXT        NOT NULL,
    "createdat"      TIMESTAMP   NOT NULL,
    "expireat"       TIMESTAMP   NULL,
    PRIMARY KEY ("id")
);

DO
$$
    BEGIN
        BEGIN
            CREATE INDEX "ix_hangfire_job_statename" ON "job" ("statename");
        EXCEPTION
            WHEN duplicate_table THEN RAISE NOTICE 'INDEX "ix_hangfire_job_statename" already exists.';
        END;
    END;
$$;

--
-- Table structure for table `State`
--

CREATE TABLE IF NOT EXISTS "state"
(
    "id"        SERIAL       NOT NULL,
    "jobid"     INT          NOT NULL,
    "name"      VARCHAR(20)  NOT NULL,
    "reason"    VARCHAR(100) NULL,
    "createdat" TIMESTAMP    NOT NULL,
    "data"      TEXT         NULL,
    PRIMARY KEY ("id"),
    FOREIGN KEY ("jobid") REFERENCES "job" ("id") ON UPDATE CASCADE ON DELETE CASCADE
);

DO
$$
    BEGIN
        BEGIN
            CREATE INDEX "ix_hangfire_state_jobid" ON "state" ("jobid");
        EXCEPTION
            WHEN duplicate_table THEN RAISE NOTICE 'INDEX "ix_hangfire_state_jobid" already exists.';
        END;
    END;
$$;



--
-- Table structure for table `JobQueue`
--

CREATE TABLE IF NOT EXISTS "jobqueue"
(
    "id"        SERIAL      NOT NULL,
    "jobid"     INT         NOT NULL,
    "queue"     VARCHAR(20) NOT NULL,
    "fetchedat" TIMESTAMP   NULL,
    PRIMARY KEY ("id")
);

DO
$$
    BEGIN
        BEGIN
            CREATE INDEX "ix_hangfire_jobqueue_queueandfetchedat" ON "jobqueue" ("queue", "fetchedat");
        EXCEPTION
            WHEN duplicate_table THEN RAISE NOTICE 'INDEX "ix_hangfire_jobqueue_queueandfetchedat" already exists.';
        END;
    END;
$$;


--
-- Table structure for table `List`
--

CREATE TABLE IF NOT EXISTS "list"
(
    "id"       SERIAL       NOT NULL,
    "key"      VARCHAR(100) NOT NULL,
    "value"    TEXT         NULL,
    "expireat" TIMESTAMP    NULL,
    PRIMARY KEY ("id")
);


--
-- Table structure for table `Server`
--

CREATE TABLE IF NOT EXISTS "server"
(
    "id"            VARCHAR(50) NOT NULL,
    "data"          TEXT        NULL,
    "lastheartbeat" TIMESTAMP   NOT NULL,
    PRIMARY KEY ("id")
);


--
-- Table structure for table `Set`
--

CREATE TABLE IF NOT EXISTS "set"
(
    "id"       SERIAL       NOT NULL,
    "key"      VARCHAR(100) NOT NULL,
    "score"    FLOAT8       NOT NULL,
    "value"    TEXT         NOT NULL,
    "expireat" TIMESTAMP    NULL,
    PRIMARY KEY ("id"),
    UNIQUE ("key", "value")
);


--
-- Table structure for table `JobParameter`
--

CREATE TABLE IF NOT EXISTS "jobparameter"
(
    "id"    SERIAL      NOT NULL,
    "jobid" INT         NOT NULL,
    "name"  VARCHAR(40) NOT NULL,
    "value" TEXT        NULL,
    PRIMARY KEY ("id"),
    FOREIGN KEY ("jobid") REFERENCES "job" ("id") ON UPDATE CASCADE ON DELETE CASCADE
);

DO
$$
    BEGIN
        BEGIN
            CREATE INDEX "ix_hangfire_jobparameter_jobidandname" ON "jobparameter" ("jobid", "name");
        EXCEPTION
            WHEN duplicate_table THEN RAISE NOTICE 'INDEX "ix_hangfire_jobparameter_jobidandname" already exists.';
        END;
    END;
$$;

CREATE TABLE IF NOT EXISTS "lock"
(
    "resource" VARCHAR(100) NOT NULL,
    UNIQUE ("resource")
);

RESET search_path;
-- <<< upstream Install.v3.sql
UPDATE "hangfire"."schema" SET "version" = 3 WHERE "version" = 1;

-- >>> upstream Install.v4.sql
SET search_path = 'hangfire';
--
-- Table structure for table `Schema`
--

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 4) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

ALTER TABLE "counter"
    ADD COLUMN "updatecount" integer NOT NULL DEFAULT 0;
ALTER TABLE "lock"
    ADD COLUMN "updatecount" integer NOT NULL DEFAULT 0;
ALTER TABLE "hash"
    ADD COLUMN "updatecount" integer NOT NULL DEFAULT 0;
ALTER TABLE "job"
    ADD COLUMN "updatecount" integer NOT NULL DEFAULT 0;
ALTER TABLE "jobparameter"
    ADD COLUMN "updatecount" integer NOT NULL DEFAULT 0;
ALTER TABLE "jobqueue"
    ADD COLUMN "updatecount" integer NOT NULL DEFAULT 0;
ALTER TABLE "list"
    ADD COLUMN "updatecount" integer NOT NULL DEFAULT 0;
ALTER TABLE "server"
    ADD COLUMN "updatecount" integer NOT NULL DEFAULT 0;
ALTER TABLE "set"
    ADD COLUMN "updatecount" integer NOT NULL DEFAULT 0;
ALTER TABLE "state"
    ADD COLUMN "updatecount" integer NOT NULL DEFAULT 0;

RESET search_path;
-- <<< upstream Install.v4.sql
UPDATE "hangfire"."schema" SET "version" = 4 WHERE "version" = 3;

-- >>> upstream Install.v5.sql
SET search_path = 'hangfire';
--
-- Table structure for table `Schema`
--

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 5) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

ALTER TABLE "server"
    ALTER COLUMN "id" TYPE VARCHAR(100);

RESET search_path;
-- <<< upstream Install.v5.sql
UPDATE "hangfire"."schema" SET "version" = 5 WHERE "version" = 4;

-- >>> upstream Install.v6.sql
SET search_path = 'hangfire';
--
-- Adds indices, greatly speeds-up deleting old jobs.
--

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 6) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;


DO
$$
    BEGIN
        BEGIN
            CREATE INDEX "ix_hangfire_counter_expireat" ON "counter" ("expireat");
        EXCEPTION
            WHEN duplicate_table THEN RAISE NOTICE 'INDEX ix_hangfire_counter_expireat already exists.';
        END;
    END;
$$;

DO
$$
    BEGIN
        BEGIN
            CREATE INDEX "ix_hangfire_jobqueue_jobidandqueue" ON "jobqueue" ("jobid", "queue");
        EXCEPTION
            WHEN duplicate_table THEN RAISE NOTICE 'INDEX "ix_hangfire_jobqueue_jobidandqueue" already exists.';
        END;
    END;
$$;

RESET search_path;
-- <<< upstream Install.v6.sql
UPDATE "hangfire"."schema" SET "version" = 6 WHERE "version" = 5;

-- >>> upstream Install.v7.sql
SET search_path = 'hangfire';
--
-- Table structure for table `Schema`
--

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 7) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

ALTER TABLE "lock"
    ADD COLUMN acquired timestamp without time zone;

RESET search_path;
-- <<< upstream Install.v7.sql
UPDATE "hangfire"."schema" SET "version" = 7 WHERE "version" = 6;

-- >>> upstream Install.v8.sql
SET search_path = 'hangfire';
--
-- Table structure for table `Schema`
--

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 8) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

ALTER TABLE "counter"
    ALTER COLUMN value TYPE bigint;
ALTER TABLE "counter"
    DROP COLUMN updatecount RESTRICT;

RESET search_path;
-- <<< upstream Install.v8.sql
UPDATE "hangfire"."schema" SET "version" = 8 WHERE "version" = 7;

-- >>> upstream Install.v9.sql
SET search_path = 'hangfire';
--
-- Table structure for table `Schema`
--

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 9) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

ALTER TABLE "lock"
    ALTER COLUMN "resource" TYPE TEXT;

RESET search_path;
-- <<< upstream Install.v9.sql
UPDATE "hangfire"."schema" SET "version" = 9 WHERE "version" = 8;

-- >>> upstream Install.v10.sql
SET search_path = 'hangfire';
--
-- Table structure for table `Schema`
--

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 10) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

ALTER TABLE "jobqueue"
    ALTER COLUMN "queue" TYPE TEXT;

RESET search_path;
-- <<< upstream Install.v10.sql
UPDATE "hangfire"."schema" SET "version" = 10 WHERE "version" = 9;

-- >>> upstream Install.v11.sql
SET search_path = 'hangfire';

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 11) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

ALTER TABLE "counter"
    ALTER COLUMN id TYPE BIGINT;
ALTER TABLE "hash"
    ALTER COLUMN id TYPE BIGINT;
ALTER TABLE "job"
    ALTER COLUMN id TYPE BIGINT;
ALTER TABLE "job"
    ALTER COLUMN stateid TYPE BIGINT;
ALTER TABLE "state"
    ALTER COLUMN id TYPE BIGINT;
ALTER TABLE "state"
    ALTER COLUMN jobid TYPE BIGINT;
ALTER TABLE "jobparameter"
    ALTER COLUMN id TYPE BIGINT;
ALTER TABLE "jobparameter"
    ALTER COLUMN jobid TYPE BIGINT;
ALTER TABLE "jobqueue"
    ALTER COLUMN id TYPE BIGINT;
ALTER TABLE "jobqueue"
    ALTER COLUMN jobid TYPE BIGINT;
ALTER TABLE "list"
    ALTER COLUMN id TYPE BIGINT;
ALTER TABLE "set"
    ALTER COLUMN id TYPE BIGINT;

RESET search_path;
-- <<< upstream Install.v11.sql
UPDATE "hangfire"."schema" SET "version" = 11 WHERE "version" = 10;

-- >>> upstream Install.v12.sql
SET search_path = 'hangfire';

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 12) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

ALTER TABLE "counter"
    ALTER COLUMN "key" TYPE TEXT;
ALTER TABLE "hash"
    ALTER COLUMN "key" TYPE TEXT;
ALTER TABLE "hash"
    ALTER COLUMN field TYPE TEXT;
ALTER TABLE "job"
    ALTER COLUMN statename TYPE TEXT;
ALTER TABLE "list"
    ALTER COLUMN "key" TYPE TEXT;
ALTER TABLE "server"
    ALTER COLUMN id TYPE TEXT;
ALTER TABLE "set"
    ALTER COLUMN "key" TYPE TEXT;
ALTER TABLE "jobparameter"
    ALTER COLUMN "name" TYPE TEXT;
ALTER TABLE "state"
    ALTER COLUMN "name" TYPE TEXT;
ALTER TABLE "state"
    ALTER COLUMN reason TYPE TEXT;

RESET search_path;
-- <<< upstream Install.v12.sql
UPDATE "hangfire"."schema" SET "version" = 12 WHERE "version" = 11;

-- >>> upstream Install.v13.sql
SET search_path = 'hangfire';



DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 13) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

CREATE INDEX IF NOT EXISTS jobqueue_queue_fetchat_jobId ON jobqueue USING btree (queue asc, fetchedat asc nulls last, jobid asc);

RESET search_path;
-- <<< upstream Install.v13.sql
UPDATE "hangfire"."schema" SET "version" = 13 WHERE "version" = 12;

-- >>> upstream Install.v14.sql
SET search_path = 'hangfire';

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 14) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

do
$$
    DECLARE
    BEGIN
        EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".job_id_seq AS bigint MAXVALUE 9223372036854775807');
    EXCEPTION
        WHEN syntax_error THEN
            EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".job_id_seq MAXVALUE 9223372036854775807');
    END;
$$;

RESET search_path;
-- <<< upstream Install.v14.sql
UPDATE "hangfire"."schema" SET "version" = 14 WHERE "version" = 13;

-- >>> upstream Install.v15.sql
SET search_path = 'hangfire';

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 15) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

CREATE INDEX ix_hangfire_job_expireat ON "job" (expireat);
CREATE INDEX ix_hangfire_list_expireat ON "list" (expireat);
CREATE INDEX ix_hangfire_set_expireat ON "set" (expireat);
CREATE INDEX ix_hangfire_hash_expireat ON "hash" (expireat);

RESET search_path;
-- <<< upstream Install.v15.sql
UPDATE "hangfire"."schema" SET "version" = 15 WHERE "version" = 14;

-- >>> upstream Install.v16.sql
SET search_path = 'hangfire';

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 16) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

-- Note: job_id_seq is already bigint as per migration script v14
DO
$$
    DECLARE
    BEGIN
        EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".counter_id_seq AS bigint MAXVALUE 9223372036854775807');
        EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".hash_id_seq AS bigint MAXVALUE 9223372036854775807');
        EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".jobparameter_id_seq AS bigint MAXVALUE 9223372036854775807');
        EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".jobqueue_id_seq AS bigint MAXVALUE 9223372036854775807');
        EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".list_id_seq AS bigint MAXVALUE 9223372036854775807');
        EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".set_id_seq AS bigint MAXVALUE 9223372036854775807');
        EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".state_id_seq AS bigint MAXVALUE 9223372036854775807');
    EXCEPTION
        WHEN syntax_error THEN
            EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".counter_id_seq MAXVALUE 9223372036854775807');
            EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".hash_id_seq MAXVALUE 9223372036854775807');
            EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".jobparameter_id_seq MAXVALUE 9223372036854775807');
            EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".jobqueue_id_seq MAXVALUE 9223372036854775807');
            EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".list_id_seq MAXVALUE 9223372036854775807');
            EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".set_id_seq MAXVALUE 9223372036854775807');
            EXECUTE ('ALTER SEQUENCE "' || 'hangfire' || '".state_id_seq MAXVALUE 9223372036854775807');
    END
$$;

RESET search_path;
-- <<< upstream Install.v16.sql
UPDATE "hangfire"."schema" SET "version" = 16 WHERE "version" = 15;

-- >>> upstream Install.v17.sql
SET search_path = 'hangfire';

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 17) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

CREATE INDEX IF NOT EXISTS ix_hangfire_set_key_score ON "set" (key, score);

RESET search_path;
-- <<< upstream Install.v17.sql
UPDATE "hangfire"."schema" SET "version" = 17 WHERE "version" = 16;

-- >>> upstream Install.v18.sql
SET search_path = 'hangfire';

DO
$$
    BEGIN
        IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 18) THEN
            RAISE EXCEPTION 'version-already-applied';
        END IF;
    END
$$;

CREATE TABLE aggregatedcounter (
    "id" bigserial PRIMARY KEY NOT NULL,
    "key" text NOT NULL UNIQUE,
    "value" int8 NOT NULL,
    "expireat" timestamp
);

RESET search_path;
-- <<< upstream Install.v18.sql
UPDATE "hangfire"."schema" SET "version" = 18 WHERE "version" = 17;

-- >>> upstream Install.v19.sql
SET search_path = 'hangfire';

DO $$
BEGIN
    IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 19) THEN
        RAISE EXCEPTION 'version-already-applied';
END IF;
END $$;

ALTER TABLE "aggregatedcounter" ALTER COLUMN "expireat" TYPE timestamp with time zone;
ALTER TABLE "counter" ALTER COLUMN "expireat" TYPE timestamp with time zone;
ALTER TABLE "hash" ALTER COLUMN "expireat" TYPE timestamp with time zone;
ALTER TABLE "job" ALTER COLUMN "createdat" TYPE timestamp with time zone;
ALTER TABLE "job" ALTER COLUMN "expireat" TYPE timestamp with time zone;
ALTER TABLE "jobqueue" ALTER COLUMN "fetchedat" TYPE timestamp with time zone;
ALTER TABLE "list" ALTER COLUMN "expireat" TYPE timestamp with time zone;
ALTER TABLE "lock" ALTER COLUMN "acquired" TYPE timestamp with time zone;
ALTER TABLE "server" ALTER COLUMN "lastheartbeat" TYPE timestamp with time zone;
ALTER TABLE "set" ALTER COLUMN "expireat" TYPE timestamp with time zone;
ALTER TABLE "state" ALTER COLUMN "createdat" TYPE timestamp with time zone;

RESET search_path;
-- <<< upstream Install.v19.sql
UPDATE "hangfire"."schema" SET "version" = 19 WHERE "version" = 18;

-- >>> upstream Install.v20.sql
SET search_path = 'hangfire';

DO $$
BEGIN
    IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 20) THEN
        RAISE EXCEPTION 'version-already-applied';
END IF;
END $$;

-- Update existing jobs, if any have empty values first
UPDATE "job" SET "invocationdata" = '{}' WHERE "invocationdata" = '';
UPDATE "job" SET "arguments" = '[]' WHERE "arguments" = '';

-- Change the type

ALTER TABLE "job" ALTER COLUMN "invocationdata" TYPE jsonb USING "invocationdata"::jsonb;
ALTER TABLE "job" ALTER COLUMN "arguments" TYPE jsonb USING "arguments"::jsonb;
ALTER TABLE "server" ALTER COLUMN "data" TYPE jsonb USING "data"::jsonb;
ALTER TABLE "state" ALTER COLUMN "data" TYPE jsonb USING "data"::jsonb;

RESET search_path;
-- <<< upstream Install.v20.sql
UPDATE "hangfire"."schema" SET "version" = 20 WHERE "version" = 19;

-- >>> upstream Install.v21.sql
SET search_path = 'hangfire';

DO $$
BEGIN
    IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 21) THEN
        RAISE EXCEPTION 'version-already-applied';
END IF;
END $$;

-- Set REPLICA IDENTITY to allow replication
ALTER TABLE "lock" REPLICA IDENTITY USING INDEX "lock_resource_key";

RESET search_path;
-- <<< upstream Install.v21.sql
UPDATE "hangfire"."schema" SET "version" = 21 WHERE "version" = 20;

-- >>> upstream Install.v22.sql
SET search_path = 'hangfire';

DO $$
BEGIN
    IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 22) THEN
        RAISE EXCEPTION 'version-already-applied';
END IF;
END $$;

DROP INDEX IF EXISTS jobqueue_queue_fetchat_jobId;
CREATE INDEX IF NOT EXISTS ix_hangfire_jobqueue_fetchedat_queue_jobid ON jobqueue USING btree (fetchedat nulls first, queue, jobid);

RESET search_path;
-- <<< upstream Install.v22.sql
UPDATE "hangfire"."schema" SET "version" = 22 WHERE "version" = 21;

-- >>> upstream Install.v23.sql
SET search_path = 'hangfire';

DO $$
BEGIN
    IF EXISTS(SELECT 1 FROM "schema" WHERE "version"::integer >= 23) THEN
        RAISE EXCEPTION 'version-already-applied';
    END IF;
END $$;

DROP INDEX IF EXISTS ix_hangfire_job_statename_is_not_null;

DO $$
BEGIN
    IF current_setting('server_version_num')::int >= 110000 THEN
        EXECUTE 'CREATE INDEX ix_hangfire_job_statename_is_not_null ON job USING btree(statename) INCLUDE (id) WHERE statename IS NOT NULL';
    ELSE
		CREATE INDEX ix_hangfire_job_statename_is_not_null ON job USING btree(statename) WHERE statename IS NOT NULL;
    END IF;
END $$;

RESET search_path;
-- <<< upstream Install.v23.sql
UPDATE "hangfire"."schema" SET "version" = 23 WHERE "version" = 22;

-- The Worker reads the version table but never changes it (PrepareSchemaIfNecessary = false). The role provisioning's
-- default privileges gave lp_worker DML on every new table; on this one it keeps SELECT only.
REVOKE INSERT, UPDATE, DELETE ON "hangfire"."schema" FROM lp_worker;

-- 5. Post-check, inside the transaction: any difference rolls the whole installation back.
DO $postcheck$
DECLARE
    s record;
    versions int[];
BEGIN
    SELECT * INTO STRICT s FROM hangfire_installer_state;
    SELECT array_agg(version ORDER BY version) INTO versions FROM hangfire."schema";
    IF versions IS DISTINCT FROM ARRAY[23]
        OR (s.tables, s.columns, s.indexes, s.sequences, s.other_relations, s.foreign_owned, s.routines, s.standalone_types, s.acl_unexpected, s.acl_missing)
            IS DISTINCT FROM (12::bigint, 58::bigint, 29::bigint, 9::bigint, 0::bigint, 0::bigint, 0::bigint, 0::bigint, 0::bigint, 0::bigint) THEN
        RAISE EXCEPTION 'hangfire-installer: post-check failed (versions %, tables %, columns %, indexes %, sequences %, other %, foreign-owned %, routines %, types %, unexpected privileges %, missing privileges %); rolled back.',
            versions, s.tables, s.columns, s.indexes, s.sequences, s.other_relations, s.foreign_owned, s.routines, s.standalone_types, s.acl_unexpected, s.acl_missing;
    END IF;
END
$postcheck$;

COMMIT;
\echo 'hangfire-installer: installed and verified version 23.'

\else

\echo 'hangfire-installer: version 23 already installed and verified; nothing was changed.'

\endif

-- 6. Release (the temporary view belongs to lp_schema_owner, so it is dropped before RESET ROLE).
DROP VIEW hangfire_installer_state;
RESET ROLE;
SELECT pg_advisory_unlock(1819306086, 23) AS hangfire_installer_unlocked \gset
