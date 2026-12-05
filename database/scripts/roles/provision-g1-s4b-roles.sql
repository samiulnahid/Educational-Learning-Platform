-- =====================================================================================================================
-- LearningPlatform: database identities for the Hangfire schema (G1-14, G1 S4b-1; owner decisions of 2026-12-04)
-- =====================================================================================================================
--
-- STATUS: REVIEWED ARTIFACT. NOT EXECUTED AGAINST ANY REAL ENVIRONMENT (D-11: not the Development database, not
-- production). It runs only inside disposable Testcontainers databases (D-3). Applying it anywhere else needs a
-- separate, explicit owner approval (Deployment Readiness milestone).
--
-- Scope (D-4): the four identities and the Hangfire schema's permissions only. The application-schema grants of
-- lp_api and lp_worker (G1-6) are NOT here. The Worker's are PROPOSED (not approved for deployment) in
-- database/scripts/roles/grant-g1-6-worker.PROPOSED.sql (G1-6a), which supersedes the earlier test-only
-- NON-FINAL file; lp_api's are PROPOSED (not approved for deployment) in grant-m1-api.PROPOSED.sql (M1). Final
-- grants belong to Deployment Readiness.
--
-- Run as a SUPERUSER, connected to the target database, before the Hangfire installer. A non-superuser is refused:
-- creating the schema with AUTHORIZATION lp_schema_owner needs SET membership in it, and a CREATEROLE administrator
-- would also receive implicit ADMIN memberships of the roles it creates, which this script refuses. Requires
-- PostgreSQL 16 or later.
--
--     psql -X -v ON_ERROR_STOP=1 -d <database> -f provision-g1-s4b-roles.sql
--
-- FAIL CLOSED. Before changing anything, the script checks the existing state and REFUSES (changing nothing) on any
-- of these; each one is reported and needs an operator's review, nothing is revoked or repaired automatically:
--   * an lp_* role with a privileged attribute (SUPERUSER, CREATEDB, CREATEROLE, REPLICATION, BYPASSRLS), or a
--     lp_schema_owner that can log in;
--   * any role membership involving an lp_* role other than "lp_migrator is a member of lp_schema_owner, granted
--     once, WITH ADMIN FALSE, INHERIT FALSE, SET TRUE" (this covers predefined roles such as pg_write_all_data,
--     ADMIN OPTION, other roles being members of an lp_* role, and duplicate grants);
--   * schema hangfire owned by another role, or any relation in it owned by another role;
--   * any privilege on schema hangfire or its relations beyond the role model below;
--   * any default privilege of an lp_* role, or in schema hangfire, beyond the two defined below.
-- After its changes it runs the same checks again and verifies the positive state. It is idempotent: a second run on
-- a correct state changes nothing. Roles are cluster-wide but schemas, privileges and default privileges are
-- per database: run it in every database that hosts a hangfire schema.
--
-- Roles are created WITHOUT passwords: no credential is ever stored in this repository. Login passwords (or another
-- authentication method) are set out of band by the operator, per environment.
--
-- Role model:
--   lp_schema_owner  NOLOGIN. Owns schema hangfire and every Hangfire object.
--   lp_migrator      LOGIN. Runs the reviewed installer; may SET ROLE lp_schema_owner but does not inherit its
--                    privileges (INHERIT FALSE), so it acts as the owner only inside the installer.
--   lp_api           LOGIN. The API's intended identity. No access to schema hangfire at all (no USAGE).
--   lp_worker        LOGIN. The Worker's identity. USAGE on schema hangfire; SELECT, INSERT, UPDATE, DELETE on its
--                    tables except the version table "schema" (SELECT only: the Worker never changes it); USAGE on its
--                    sequences. No CREATE, ownership, TRUNCATE, REFERENCES, TRIGGER or grant option.
--   Nobody else has any privilege on schema hangfire or its objects (PUBLIC included).
-- =====================================================================================================================

\set ON_ERROR_STOP on
SET client_min_messages = warning;

DO $environment$
BEGIN
    IF current_setting('server_version_num')::int < 160000 THEN
        RAISE EXCEPTION 'provision: PostgreSQL 16 or later is required; nothing was changed.';
    END IF;
    IF NOT (SELECT rolsuper FROM pg_catalog.pg_roles WHERE rolname = current_user) THEN
        RAISE EXCEPTION 'provision: run this script as a superuser (current user %); nothing was changed.', current_user;
    END IF;
END
$environment$;

-- Every deviation from the role model, one line each (empty when the state is correct or not yet created).
CREATE FUNCTION pg_temp.lp_provision_violations() RETURNS SETOF text LANGUAGE sql STABLE AS $violations$
    WITH managed(name) AS (VALUES ('lp_schema_owner'), ('lp_migrator'), ('lp_api'), ('lp_worker')),
    hangfire AS (SELECT oid, nspowner, nspacl FROM pg_catalog.pg_namespace WHERE nspname = 'hangfire')
    -- Role attributes.
    SELECT format('role %s has a privileged attribute (superuser, createdb, createrole, replication or bypassrls)', r.rolname)
      FROM pg_catalog.pg_roles r JOIN managed m ON m.name = r.rolname
     WHERE r.rolsuper OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls
    UNION ALL
    SELECT 'role lp_schema_owner can log in' FROM pg_catalog.pg_roles WHERE rolname = 'lp_schema_owner' AND rolcanlogin
    UNION ALL
    -- Memberships: only lp_migrator in lp_schema_owner, with exactly ADMIN FALSE, INHERIT FALSE, SET TRUE.
    SELECT format('membership: %s is a member of %s (admin %s, inherit %s, set %s, granted by %s)',
                  pg_catalog.pg_get_userbyid(a.member), pg_catalog.pg_get_userbyid(a.roleid),
                  a.admin_option::text, a.inherit_option::text, a.set_option::text, pg_catalog.pg_get_userbyid(a.grantor))
      FROM pg_catalog.pg_auth_members a
     WHERE (pg_catalog.pg_get_userbyid(a.roleid) IN (SELECT name FROM managed)
            OR pg_catalog.pg_get_userbyid(a.member) IN (SELECT name FROM managed))
       AND NOT (pg_catalog.pg_get_userbyid(a.roleid) = 'lp_schema_owner' AND pg_catalog.pg_get_userbyid(a.member) = 'lp_migrator'
                AND NOT a.admin_option AND NOT a.inherit_option AND a.set_option)
    UNION ALL
    SELECT 'membership: lp_migrator is a member of lp_schema_owner more than once (several grantors)'
     WHERE (SELECT count(*) FROM pg_catalog.pg_auth_members a
             WHERE pg_catalog.pg_get_userbyid(a.roleid) = 'lp_schema_owner' AND pg_catalog.pg_get_userbyid(a.member) = 'lp_migrator') > 1
    UNION ALL
    -- Ownership.
    SELECT format('schema hangfire is owned by %s, not lp_schema_owner', pg_catalog.pg_get_userbyid(h.nspowner))
      FROM hangfire h WHERE pg_catalog.pg_get_userbyid(h.nspowner) <> 'lp_schema_owner'
    UNION ALL
    SELECT format('%s is owned by %s, not lp_schema_owner', c.oid::regclass, pg_catalog.pg_get_userbyid(c.relowner))
      FROM pg_catalog.pg_class c JOIN hangfire h ON c.relnamespace = h.oid
     WHERE pg_catalog.pg_get_userbyid(c.relowner) <> 'lp_schema_owner'
    UNION ALL
    -- Schema privileges: lp_worker USAGE only.
    SELECT format('schema hangfire: %s has %s%s', CASE a.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_catalog.pg_get_userbyid(a.grantee) END,
                  a.privilege_type, CASE WHEN a.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM hangfire h CROSS JOIN LATERAL pg_catalog.aclexplode(h.nspacl) a
     WHERE a.grantee <> h.nspowner
       AND NOT (pg_catalog.pg_get_userbyid(a.grantee) = 'lp_worker' AND a.privilege_type = 'USAGE' AND NOT a.is_grantable)
    UNION ALL
    -- Object privileges: lp_worker DML on the tables (SELECT only on "schema"), USAGE on the sequences.
    SELECT format('%s: %s has %s%s', c.oid::regclass, CASE a.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_catalog.pg_get_userbyid(a.grantee) END,
                  a.privilege_type, CASE WHEN a.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM pg_catalog.pg_class c JOIN hangfire h ON c.relnamespace = h.oid CROSS JOIN LATERAL pg_catalog.aclexplode(c.relacl) a
     WHERE a.grantee <> c.relowner
       AND NOT (pg_catalog.pg_get_userbyid(a.grantee) = 'lp_worker' AND NOT a.is_grantable AND (
                (c.relkind IN ('r', 'p') AND c.relname <> 'schema' AND a.privilege_type IN ('SELECT', 'INSERT', 'UPDATE', 'DELETE'))
             OR (c.relkind IN ('r', 'p') AND c.relname = 'schema' AND a.privilege_type = 'SELECT')
             OR (c.relkind = 'S' AND a.privilege_type = 'USAGE')))
    UNION ALL
    -- Default privileges: only lp_schema_owner's, in schema hangfire, for lp_worker: table DML and sequence USAGE.
    SELECT format('default privileges of %s in %s for %s: %s has %s%s',
                  pg_catalog.pg_get_userbyid(d.defaclrole), coalesce(n.nspname, 'every schema'), d.defaclobjtype,
                  CASE a.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_catalog.pg_get_userbyid(a.grantee) END,
                  a.privilege_type, CASE WHEN a.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM pg_catalog.pg_default_acl d
      LEFT JOIN pg_catalog.pg_namespace n ON n.oid = d.defaclnamespace
      CROSS JOIN LATERAL pg_catalog.aclexplode(d.defaclacl) a
     WHERE (pg_catalog.pg_get_userbyid(d.defaclrole) IN (SELECT name FROM managed) OR n.nspname = 'hangfire')
       AND NOT (pg_catalog.pg_get_userbyid(d.defaclrole) = 'lp_schema_owner' AND n.nspname = 'hangfire'
                AND pg_catalog.pg_get_userbyid(a.grantee) = 'lp_worker' AND NOT a.is_grantable
                AND ((d.defaclobjtype = 'r' AND a.privilege_type IN ('SELECT', 'INSERT', 'UPDATE', 'DELETE'))
                  OR (d.defaclobjtype = 'S' AND a.privilege_type = 'USAGE')))
$violations$;

-- 1. Refuse an unexpected existing state before changing anything.
DO $precheck$
DECLARE
    found text;
BEGIN
    SELECT string_agg(v, '; ') INTO found FROM pg_temp.lp_provision_violations() v;
    IF found IS NOT NULL THEN
        RAISE EXCEPTION 'provision: the existing state differs from the role model; nothing was changed. Review: %', found;
    END IF;
END
$precheck$;

-- 2. Identities (created only when missing; an existing role is never altered).
DO $roles$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'lp_schema_owner') THEN
        CREATE ROLE lp_schema_owner NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'lp_migrator') THEN
        CREATE ROLE lp_migrator LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'lp_api') THEN
        CREATE ROLE lp_api LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_roles WHERE rolname = 'lp_worker') THEN
        CREATE ROLE lp_worker LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS;
    END IF;
    -- lp_migrator may become the schema owner (SET) but does not inherit its privileges. Granted only when missing.
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_auth_members a
                    WHERE pg_catalog.pg_get_userbyid(a.roleid) = 'lp_schema_owner' AND pg_catalog.pg_get_userbyid(a.member) = 'lp_migrator') THEN
        GRANT lp_schema_owner TO lp_migrator WITH ADMIN FALSE, INHERIT FALSE, SET TRUE;
    END IF;
END
$roles$;

-- 3. The schema, created empty and owned by lp_schema_owner (the precheck refused another owner).
CREATE SCHEMA IF NOT EXISTS hangfire AUTHORIZATION lp_schema_owner;
GRANT USAGE ON SCHEMA hangfire TO lp_worker;

-- 4. Objects the installer creates later (as lp_schema_owner) get lp_worker's privileges automatically; the installer
--    then reduces the version table to SELECT. (No per-schema REVOKE ... FROM PUBLIC: per-schema default privileges can
--    only add to the global defaults, and tables and sequences have no PUBLIC default privilege.)
ALTER DEFAULT PRIVILEGES FOR ROLE lp_schema_owner IN SCHEMA hangfire GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO lp_worker;
ALTER DEFAULT PRIVILEGES FOR ROLE lp_schema_owner IN SCHEMA hangfire GRANT USAGE ON SEQUENCES TO lp_worker;

-- 5. Objects that already exist (a re-run after the installer): the same privileges, nothing more.
DO $existing$
DECLARE
    t record;
BEGIN
    FOR t IN SELECT c.oid::regclass AS name, c.relname FROM pg_catalog.pg_class c
              WHERE c.relnamespace = 'hangfire'::regnamespace AND c.relkind IN ('r', 'p') LOOP
        IF t.relname = 'schema' THEN
            EXECUTE format('GRANT SELECT ON %s TO lp_worker', t.name);
        ELSE
            EXECUTE format('GRANT SELECT, INSERT, UPDATE, DELETE ON %s TO lp_worker', t.name);
        END IF;
    END LOOP;
END
$existing$;
GRANT USAGE ON ALL SEQUENCES IN SCHEMA hangfire TO lp_worker;

-- 6. Verify: no deviation, and the positive state exists.
DO $postcheck$
DECLARE
    found text;
BEGIN
    SELECT string_agg(v, '; ') INTO found FROM pg_temp.lp_provision_violations() v;
    IF found IS NOT NULL THEN
        RAISE EXCEPTION 'provision: verification failed: %', found;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_catalog.pg_auth_members a
                    WHERE pg_catalog.pg_get_userbyid(a.roleid) = 'lp_schema_owner' AND pg_catalog.pg_get_userbyid(a.member) = 'lp_migrator')
       OR NOT pg_catalog.has_schema_privilege('lp_worker', 'hangfire', 'USAGE')
       OR pg_catalog.has_schema_privilege('lp_api', 'hangfire', 'USAGE')
       OR (SELECT count(*) FROM pg_catalog.pg_default_acl d
            WHERE pg_catalog.pg_get_userbyid(d.defaclrole) = 'lp_schema_owner' AND d.defaclnamespace = 'hangfire'::regnamespace) <> 2 THEN
        RAISE EXCEPTION 'provision: verification failed: membership, schema privileges or default privileges are missing.';
    END IF;
END
$postcheck$;

DROP FUNCTION pg_temp.lp_provision_violations();
