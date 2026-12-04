-- =====================================================================================================================
-- TEST ONLY. NOT A MIGRATION OR DEPLOYMENT STEP FOR ANY ENVIRONMENT.
-- =====================================================================================================================
-- G1-6a: the integration tests apply the EF Core migrations as the disposable container's superuser. The proposed
-- ownership model (M2) is that the NOLOGIN role lp_schema_owner owns every application schema and object, created by
-- a separate one-shot deployment identity. This script reproduces that END STATE in a disposable Testcontainers
-- database by handing ownership of the migrated objects to lp_schema_owner, so that
-- database/scripts/roles/grant-g1-6-worker.PROPOSED.sql can be tested against it. How a real deployment reaches that
-- state (the migration identity and process) is not decided here.
--
-- Run as the container's superuser, after the migrations and provision-g1-s4b-roles.sql. Schema hangfire is already
-- owned by lp_schema_owner (installer) and is not touched; schema public keeps its owner (only the migrations history
-- table in it is moved).
-- =====================================================================================================================

\set ON_ERROR_STOP on
SET client_min_messages = warning;

BEGIN;

DO $adopt$
DECLARE
    item record;
BEGIN
    FOR item IN SELECT n.nspname FROM pg_catalog.pg_namespace n
                 WHERE n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast', 'public', 'hangfire')
                   AND n.nspname NOT LIKE 'pg\_%' LOOP
        EXECUTE format('ALTER SCHEMA %I OWNER TO lp_schema_owner', item.nspname);
    END LOOP;

    -- Tables, views and materialized views (their indexes and owned sequences follow them).
    FOR item IN SELECT c.oid::regclass AS name, c.relkind FROM pg_catalog.pg_class c
                  JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                 WHERE c.relkind IN ('r', 'p', 'v', 'm', 'f')
                   AND (n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast', 'public', 'hangfire')
                        AND n.nspname NOT LIKE 'pg\_%'
                        OR (n.nspname = 'public' AND c.relname = '__ef_migrations_history')) LOOP
        EXECUTE format('ALTER %s %s OWNER TO lp_schema_owner',
                       CASE item.relkind WHEN 'v' THEN 'VIEW' WHEN 'm' THEN 'MATERIALIZED VIEW' WHEN 'f' THEN 'FOREIGN TABLE' ELSE 'TABLE' END,
                       item.name);
    END LOOP;

    -- Free-standing sequences (not owned by a column).
    FOR item IN SELECT c.oid::regclass AS name FROM pg_catalog.pg_class c
                  JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                 WHERE c.relkind = 'S' AND n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast', 'public', 'hangfire')
                   AND n.nspname NOT LIKE 'pg\_%'
                   AND pg_catalog.pg_get_userbyid(c.relowner) <> 'lp_schema_owner' LOOP
        EXECUTE format('ALTER SEQUENCE %s OWNER TO lp_schema_owner', item.name);
    END LOOP;

    FOR item IN SELECT p.oid::regprocedure AS name FROM pg_catalog.pg_proc p
                  JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
                 WHERE n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast', 'public', 'hangfire')
                   AND n.nspname NOT LIKE 'pg\_%' LOOP
        EXECUTE format('ALTER ROUTINE %s OWNER TO lp_schema_owner', item.name);
    END LOOP;

    -- Enums, domains and ranges (table row types and array types follow their owners).
    FOR item IN SELECT t.oid::regtype AS name FROM pg_catalog.pg_type t
                  JOIN pg_catalog.pg_namespace n ON n.oid = t.typnamespace
                 WHERE t.typtype IN ('e', 'd', 'r') AND t.typelem = 0
                   AND n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast', 'public', 'hangfire')
                   AND n.nspname NOT LIKE 'pg\_%' LOOP
        EXECUTE format('ALTER TYPE %s OWNER TO lp_schema_owner', item.name);
    END LOOP;
END
$adopt$;

-- Verify: nothing in an application schema (or the migrations history) belongs to anyone else.
DO $verify$
DECLARE
    found text;
BEGIN
    SELECT string_agg(x, '; ') INTO found FROM (
        SELECT format('schema %s owned by %s', n.nspname, pg_catalog.pg_get_userbyid(n.nspowner)) AS x
          FROM pg_catalog.pg_namespace n
         WHERE n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast', 'public') AND n.nspname NOT LIKE 'pg\_%'
           AND pg_catalog.pg_get_userbyid(n.nspowner) <> 'lp_schema_owner'
        UNION ALL
        SELECT format('%s owned by %s', c.oid::regclass, pg_catalog.pg_get_userbyid(c.relowner))
          FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
         WHERE (n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast', 'public') AND n.nspname NOT LIKE 'pg\_%'
                OR (n.nspname = 'public' AND c.relname = '__ef_migrations_history'))
           AND pg_catalog.pg_get_userbyid(c.relowner) <> 'lp_schema_owner'
        UNION ALL
        SELECT format('%s owned by %s', p.oid::regprocedure, pg_catalog.pg_get_userbyid(p.proowner))
          FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
         WHERE n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast', 'public') AND n.nspname NOT LIKE 'pg\_%'
           AND pg_catalog.pg_get_userbyid(p.proowner) <> 'lp_schema_owner') v;
    IF found IS NOT NULL THEN
        RAISE EXCEPTION 'test-only ownership adoption failed: %', found;
    END IF;
END
$verify$;

COMMIT;
