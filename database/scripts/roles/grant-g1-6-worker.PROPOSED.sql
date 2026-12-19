-- =====================================================================================================================
-- LearningPlatform: the Worker's application-schema grants (G1-6a, least privilege)
-- =====================================================================================================================
--
-- STATUS: PROPOSED / NOT APPROVED FOR DEPLOYMENT.
-- Not executed against any real environment: not the Development database, not staging, not production (D-11). It
-- runs only inside disposable Testcontainers databases. Applying it anywhere else needs a separate, explicit owner
-- approval (M2 / Deployment Readiness). Passing tests do not make it final.
--
-- Scope: lp_worker's privileges OUTSIDE schema hangfire. The Hangfire privileges are unchanged and stay in
-- provision-g1-s4b-roles.sql (reviewed in G1 S4b-1). lp_api's grants (M1) are not here; they are proposed in
-- grant-m1-api.PROPOSED.sql.
--
-- Prerequisites (each is checked; the script refuses, changing nothing, when one is not met):
--   * PostgreSQL 16 or later; run as a SUPERUSER connected to the target database, after the EF Core migrations,
--     provision-g1-s4b-roles.sql and the Hangfire installer:
--         psql -X -v ON_ERROR_STOP=1 -d <database> -f grant-g1-6-worker.PROPOSED.sql
--   * Ownership model (proposed, M2): the NOLOGIN role lp_schema_owner owns schemas platform, identity,
--     notification and content, the six tables below and the OB-61 object tracking functions. lp_worker owns nothing.
--     Schema changes are made by a separate one-shot deployment identity (lp_migrator, SET ROLE lp_schema_owner),
--     never by the API or the Worker at runtime.
--
-- Every privilege below is one the Worker's code was shown to use (backend-architecture.md section 8.1.14 lists the SQL that
-- needs it). Grants are COLUMN-LEVEL wherever the Worker uses only some columns: SELECT for every column a statement
-- reads (including WHERE, RETURNING and SET expressions), UPDATE only for the columns the outbox writes. No INSERT,
-- DELETE, TRUNCATE, REFERENCES, TRIGGER, CREATE, ownership or grant option anywhere. No default privileges: a new
-- application table is never readable by the Worker until it is granted explicitly.
--
-- OB-61 object tracking: lp_worker has USAGE on schema content and EXECUTE on five SECURITY DEFINER functions only
-- (content.quarantine_inconsistent_asset_objects, claim_asset_objects, complete_asset_object_delete,
-- complete_asset_object_purge, record_asset_object_failure); no privilege on any content table. PUBLIC's EXECUTE on
-- them is revoked by the migration.
--
-- L3.2a B2 video status synchronization: lp_worker has EXECUTE on two more SECURITY DEFINER functions only
-- (content.claim_video_status_checks, content.record_video_status_check), and no privilege on content.videos,
-- content.video_status_checks or audit.audit_logs: the record function applies the status and writes its audit row
-- itself (owner decision A4). lp_worker never gets EXECUTE on content.record_video_status (the unaudited function the
-- API uses): the record function calls it internally as its owner.
--
-- FAIL CLOSED. Before changing anything the script refuses (changing nothing) when it finds any of these; nothing is
-- revoked or repaired automatically:
--   * lp_worker or lp_schema_owner missing; lp_worker with a privileged attribute; any membership involving lp_worker;
--   * any object of this database (or any database) owned by lp_worker;
--   * one of the four schemas or six tables missing, or not owned by lp_schema_owner; a granted column missing;
--   * any privilege of lp_worker outside schema hangfire beyond the set below (table-level grants included, so the
--     superseded NON-FINAL test grants are refused), any grant option, any default privilege for lp_worker outside
--     schema hangfire;
--   * any PUBLIC privilege on an application schema (other than schema public's USAGE) or on an application table or
--     column, CREATE on schema public or on the database for PUBLIC;
--   * any SECURITY DEFINER function outside pg_catalog and information_schema other than the fourteen approved functions
--     (the eleven OB-61 object tracking functions, L3.1's content.record_video_status and L3.2a B2's two video status
--     check functions; PUBLIC can EXECUTE functions by default); one of those fourteen missing, not SECURITY DEFINER, not
--     owned by lp_schema_owner, without the exact hardened setting search_path=pg_catalog, pg_temp, or executable by
--     PUBLIC;
--   * any function privilege of lp_worker other than EXECUTE (not grantable) on its five OB-61 functions and its two
--     L3.2a B2 functions (so EXECUTE on content.record_video_status is refused).
-- After granting it runs the same checks again and verifies that every privilege below is present.
-- It is idempotent: a second run on a correct state changes nothing.
--
-- Known limits (not changed by this script; see backend-architecture.md section 8.1.14):
--   * PUBLIC keeps PostgreSQL's database defaults CONNECT and TEMPORARY, and EXECUTE on functions. The Worker can
--     therefore create temporary tables. Revoking them is a database-wide decision (M2).
--   * identity.users.password_hash is NOT granted: the recipient check reads the generated column has_password
--     (migration Identity_HasPassword), so the Worker cannot read password hashes.
--   * platform.settings is readable for every key (no row-level restriction).
-- =====================================================================================================================

\set ON_ERROR_STOP on
SET client_min_messages = warning;

-- One transaction: a refused precheck or a failed verification leaves no grant behind (psql stops at the error and
-- the open transaction is rolled back).
BEGIN;
-- Resolve every unqualified function, operator and type from pg_catalog only, whatever the session's search_path (a
-- hostile schema earlier in the path cannot redirect them). Every relation this script reads is schema-qualified or a
-- CTE; LOCAL ends with the transaction.
SET LOCAL search_path = pg_catalog;

DO $environment$
BEGIN
    IF current_setting('server_version_num')::int < 160000 THEN
        RAISE EXCEPTION 'grant-g1-6-worker: PostgreSQL 16 or later is required; nothing was changed.';
    END IF;
    IF NOT (SELECT rolsuper FROM pg_catalog.pg_roles WHERE rolname = current_user) THEN
        RAISE EXCEPTION 'grant-g1-6-worker: run this script as a superuser (current user %); nothing was changed.', current_user;
    END IF;
END
$environment$;

-- The complete proposed set: one row per column privilege.
CREATE FUNCTION pg_temp.lp_worker_expected() RETURNS TABLE (schema_name text, table_name text, column_name text, privilege text)
LANGUAGE sql IMMUTABLE AS $expected$
    VALUES
        -- Data Protection: the Worker reads the shared key ring (G1-9); it never writes keys. The framework's EF Core
        -- repository loads whole entities (measured: SELECT d.id, d.friendly_name, d.xml), so all three columns.
        ('platform', 'data_protection_keys', 'id', 'SELECT'),
        ('platform', 'data_protection_keys', 'friendly_name', 'SELECT'),
        ('platform', 'data_protection_keys', 'xml', 'SELECT'),
        -- Localization refresh (N1): the enabled languages and the stored default language; reads only.
        ('platform', 'languages', 'code', 'SELECT'),
        ('platform', 'languages', 'english_name', 'SELECT'),
        ('platform', 'languages', 'native_name', 'SELECT'),
        ('platform', 'languages', 'is_enabled', 'SELECT'),
        ('platform', 'languages', 'sort_order', 'SELECT'),
        ('platform', 'settings', 'key', 'SELECT'),
        ('platform', 'settings', 'value', 'SELECT'),
        -- Dispatch-time token validity (G1-10): one count over the current token; reads only.
        ('identity', 'account_tokens', 'token_hash', 'SELECT'),
        ('identity', 'account_tokens', 'purpose', 'SELECT'),
        ('identity', 'account_tokens', 'user_id', 'SELECT'),
        ('identity', 'account_tokens', 'consumed_at', 'SELECT'),
        ('identity', 'account_tokens', 'expires_at', 'SELECT'),
        -- Recipient lookup and eligibility (G1-10); reads only. has_password is generated by PostgreSQL from password_hash;
        -- the hash column itself is never granted.
        ('identity', 'users', 'id', 'SELECT'),
        ('identity', 'users', 'is_deleted', 'SELECT'),
        ('identity', 'users', 'email', 'SELECT'),
        ('identity', 'users', 'full_name', 'SELECT'),
        ('identity', 'users', 'preferred_language_code', 'SELECT'),
        ('identity', 'users', 'role_id', 'SELECT'),
        ('identity', 'users', 'status', 'SELECT'),
        ('identity', 'users', 'suspended_until', 'SELECT'),
        ('identity', 'users', 'email_confirmed', 'SELECT'),
        ('identity', 'users', 'has_password', 'SELECT'),
        -- The outbox: sweep, attempt limit, claim (FOR UPDATE SKIP LOCKED ... RETURNING), outcomes, payload purge and the
        -- backlog gauges. Read: every column a statement reads. Written: only the state columns. Never written: id,
        -- kind, recipient_user_id, created_at, expires_at. No INSERT (the API enqueues) and no DELETE.
        ('notification', 'outbox_messages', 'id', 'SELECT'),
        ('notification', 'outbox_messages', 'status', 'SELECT'),
        ('notification', 'outbox_messages', 'kind', 'SELECT'),
        ('notification', 'outbox_messages', 'recipient_user_id', 'SELECT'),
        ('notification', 'outbox_messages', 'protected_payload', 'SELECT'),
        ('notification', 'outbox_messages', 'created_at', 'SELECT'),
        ('notification', 'outbox_messages', 'expires_at', 'SELECT'),
        ('notification', 'outbox_messages', 'next_attempt_at', 'SELECT'),
        ('notification', 'outbox_messages', 'lease_until', 'SELECT'),
        ('notification', 'outbox_messages', 'claim_id', 'SELECT'),
        ('notification', 'outbox_messages', 'attempts', 'SELECT'),
        ('notification', 'outbox_messages', 'status', 'UPDATE'),
        ('notification', 'outbox_messages', 'protected_payload', 'UPDATE'),
        ('notification', 'outbox_messages', 'next_attempt_at', 'UPDATE'),
        ('notification', 'outbox_messages', 'lease_until', 'UPDATE'),
        ('notification', 'outbox_messages', 'claim_id', 'UPDATE'),
        ('notification', 'outbox_messages', 'attempts', 'UPDATE'),
        ('notification', 'outbox_messages', 'status_changed_at', 'UPDATE')
$expected$;

-- OB-61, L3.1 and L3.2a B2: the only SECURITY DEFINER functions allowed (the same list in the API script), and the ones
-- lp_worker executes.
CREATE FUNCTION pg_temp.lp_worker_definer_functions() RETURNS TABLE (signature text) LANGUAGE sql IMMUTABLE AS $definers$
    VALUES ('content.reserve_asset_object(text, interval)'),
           ('content.version_assets_attach_object()'),
           ('content.version_assets_release_object()'),
           ('content.quarantine_asset_object(text)'),
           ('content.retire_unwritten_asset_object(text)'),
           ('content.complete_asset_object_release(text)'),
           ('content.quarantine_inconsistent_asset_objects()'),
           ('content.claim_asset_objects(integer)'),
           ('content.complete_asset_object_delete(text, uuid)'),
           ('content.complete_asset_object_purge(text, uuid)'),
           ('content.record_asset_object_failure(text, uuid, text)'),
           -- L3.1: the API's status function. Never executable by the Worker (L3.2a B2 calls it internally, A4).
           ('content.record_video_status(uuid, text, text, timestamp with time zone, bigint, integer, text, timestamp with time zone)'),
           -- L3.2a B2: the Worker's video status checks (claim, then the audited and fenced record).
           ('content.claim_video_status_checks(integer)'),
           ('content.record_video_status_check(uuid, uuid, text, bigint, integer, text, timestamp with time zone, text, text)')
$definers$;

CREATE FUNCTION pg_temp.lp_worker_executes() RETURNS TABLE (signature text) LANGUAGE sql IMMUTABLE AS $executes$
    VALUES ('content.quarantine_inconsistent_asset_objects()'),
           ('content.claim_asset_objects(integer)'),
           ('content.complete_asset_object_delete(text, uuid)'),
           ('content.complete_asset_object_purge(text, uuid)'),
           ('content.record_asset_object_failure(text, uuid, text)'),
           ('content.claim_video_status_checks(integer)'),
           ('content.record_video_status_check(uuid, uuid, text, bigint, integer, text, timestamp with time zone, text, text)')
$executes$;

-- Every deviation from the proposed model, one line each (empty when the state is correct). With complete = false the
-- expected privileges may still be missing (before granting); with complete = true they must all be present.
CREATE FUNCTION pg_temp.lp_worker_violations(complete boolean) RETURNS SETOF text LANGUAGE sql STABLE AS $violations$
    WITH worker AS (SELECT oid FROM pg_catalog.pg_roles WHERE rolname = 'lp_worker'),
    owner AS (SELECT oid FROM pg_catalog.pg_roles WHERE rolname = 'lp_schema_owner'),
    app_schema AS (
        SELECT n.oid, n.nspname, n.nspowner, n.nspacl FROM pg_catalog.pg_namespace n
         WHERE n.nspname NOT IN ('pg_catalog', 'information_schema', 'pg_toast', 'hangfire')
           AND n.nspname NOT LIKE 'pg\_temp\_%' AND n.nspname NOT LIKE 'pg\_toast\_temp\_%'),
    expected AS (SELECT * FROM pg_temp.lp_worker_expected()),
    granted_schema(name) AS (VALUES ('platform'), ('identity'), ('notification'), ('content')),
    definer AS (SELECT d.signature, pg_catalog.to_regprocedure(d.signature) AS oid FROM pg_temp.lp_worker_definer_functions() d),
    executes AS (SELECT e.signature, pg_catalog.to_regprocedure(e.signature) AS oid FROM pg_temp.lp_worker_executes() e),
    granted_table AS (SELECT DISTINCT schema_name, table_name FROM expected),
    column_acl AS (
        SELECT s.nspname, c.relname, a.attname, x.grantee, x.privilege_type, x.is_grantable
          FROM app_schema s JOIN pg_catalog.pg_class c ON c.relnamespace = s.oid
          JOIN pg_catalog.pg_attribute a ON a.attrelid = c.oid AND a.attnum > 0 AND NOT a.attisdropped
          CROSS JOIN LATERAL pg_catalog.aclexplode(a.attacl) x)
    -- Roles.
    SELECT 'role lp_worker does not exist' WHERE NOT EXISTS (SELECT 1 FROM worker)
    UNION ALL
    SELECT 'role lp_schema_owner does not exist' WHERE NOT EXISTS (SELECT 1 FROM owner)
    UNION ALL
    SELECT 'role lp_worker has a privileged attribute (superuser, createdb, createrole, replication or bypassrls)'
      FROM pg_catalog.pg_roles r WHERE r.rolname = 'lp_worker'
       AND (r.rolsuper OR r.rolcreatedb OR r.rolcreaterole OR r.rolreplication OR r.rolbypassrls)
    UNION ALL
    SELECT 'role lp_schema_owner can log in' FROM pg_catalog.pg_roles WHERE rolname = 'lp_schema_owner' AND rolcanlogin
    UNION ALL
    SELECT format('membership: %s is a member of %s', pg_catalog.pg_get_userbyid(a.member), pg_catalog.pg_get_userbyid(a.roleid))
      FROM pg_catalog.pg_auth_members a, worker w WHERE a.member = w.oid OR a.roleid = w.oid
    UNION ALL
    -- lp_worker owns nothing.
    SELECT format('lp_worker owns schema %s', n.nspname) FROM pg_catalog.pg_namespace n, worker w WHERE n.nspowner = w.oid
    UNION ALL
    SELECT format('lp_worker owns relation %s', c.oid::regclass) FROM pg_catalog.pg_class c, worker w WHERE c.relowner = w.oid
    UNION ALL
    SELECT format('lp_worker owns function %s', p.oid::regprocedure) FROM pg_catalog.pg_proc p, worker w WHERE p.proowner = w.oid
    UNION ALL
    SELECT format('lp_worker owns type %s', t.oid::regtype) FROM pg_catalog.pg_type t, worker w WHERE t.typowner = w.oid
    UNION ALL
    SELECT format('lp_worker owns database %s', d.datname) FROM pg_catalog.pg_database d, worker w WHERE d.datdba = w.oid
    UNION ALL
    SELECT format('lp_worker owns large object %s', l.oid) FROM pg_catalog.pg_largeobject_metadata l, worker w WHERE l.lomowner = w.oid
    UNION ALL
    -- The granted schemas and tables exist and belong to lp_schema_owner; every granted column exists.
    SELECT format('schema %s is missing', g.name) FROM granted_schema g
     WHERE NOT EXISTS (SELECT 1 FROM pg_catalog.pg_namespace n WHERE n.nspname = g.name)
    UNION ALL
    SELECT format('schema %s is owned by %s, not lp_schema_owner', n.nspname, pg_catalog.pg_get_userbyid(n.nspowner))
      FROM pg_catalog.pg_namespace n JOIN granted_schema g ON g.name = n.nspname
     WHERE pg_catalog.pg_get_userbyid(n.nspowner) <> 'lp_schema_owner'
    UNION ALL
    SELECT format('table %s.%s is missing', t.schema_name, t.table_name) FROM granted_table t
     WHERE NOT EXISTS (SELECT 1 FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                        WHERE n.nspname = t.schema_name AND c.relname = t.table_name AND c.relkind = 'r')
    UNION ALL
    SELECT format('table %s.%s is owned by %s, not lp_schema_owner', n.nspname, c.relname, pg_catalog.pg_get_userbyid(c.relowner))
      FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
      JOIN granted_table t ON t.schema_name = n.nspname AND t.table_name = c.relname
     WHERE pg_catalog.pg_get_userbyid(c.relowner) <> 'lp_schema_owner'
    UNION ALL
    SELECT format('column %s.%s.%s is missing', e.schema_name, e.table_name, e.column_name) FROM expected e
     WHERE NOT EXISTS (SELECT 1 FROM pg_catalog.pg_attribute a JOIN pg_catalog.pg_class c ON c.oid = a.attrelid
                         JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace
                        WHERE n.nspname = e.schema_name AND c.relname = e.table_name AND a.attname = e.column_name
                          AND a.attnum > 0 AND NOT a.attisdropped)
    UNION ALL
    -- Database: lp_worker may hold CONNECT only; PUBLIC never CREATE.
    SELECT format('database %s: %s has %s%s', d.datname, CASE x.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_catalog.pg_get_userbyid(x.grantee) END,
                  x.privilege_type, CASE WHEN x.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM pg_catalog.pg_database d CROSS JOIN LATERAL pg_catalog.aclexplode(d.datacl) x
     WHERE d.datname = current_database()
       AND ((x.grantee = (SELECT oid FROM worker) AND (x.privilege_type <> 'CONNECT' OR x.is_grantable))
         OR (x.grantee = 0 AND x.privilege_type = 'CREATE'))
    UNION ALL
    -- Schemas outside hangfire: lp_worker USAGE on the four only; PUBLIC nothing except USAGE on schema public.
    SELECT format('schema %s: %s has %s%s', s.nspname, CASE x.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_catalog.pg_get_userbyid(x.grantee) END,
                  x.privilege_type, CASE WHEN x.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM app_schema s CROSS JOIN LATERAL pg_catalog.aclexplode(s.nspacl) x
     WHERE (x.grantee = (SELECT oid FROM worker)
            AND NOT (x.privilege_type = 'USAGE' AND NOT x.is_grantable AND s.nspname IN (SELECT name FROM granted_schema)))
        OR (x.grantee = 0 AND NOT (s.nspname = 'public' AND x.privilege_type = 'USAGE' AND NOT x.is_grantable))
    UNION ALL
    -- Relations outside hangfire: no table-level privilege for lp_worker or PUBLIC at all.
    SELECT format('%s: %s has %s%s (table level)', c.oid::regclass, CASE x.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_catalog.pg_get_userbyid(x.grantee) END,
                  x.privilege_type, CASE WHEN x.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM app_schema s JOIN pg_catalog.pg_class c ON c.relnamespace = s.oid CROSS JOIN LATERAL pg_catalog.aclexplode(c.relacl) x
     WHERE x.grantee = (SELECT oid FROM worker) OR x.grantee = 0
    UNION ALL
    -- Columns outside hangfire: lp_worker exactly the expected set, never grantable; PUBLIC nothing.
    SELECT format('%s.%s.%s: %s has %s%s', ca.nspname, ca.relname, ca.attname,
                  CASE ca.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_catalog.pg_get_userbyid(ca.grantee) END,
                  ca.privilege_type, CASE WHEN ca.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM column_acl ca
     WHERE ca.grantee = 0
        OR (ca.grantee = (SELECT oid FROM worker)
            AND (ca.is_grantable OR NOT EXISTS (SELECT 1 FROM expected e
                                                 WHERE e.schema_name = ca.nspname AND e.table_name = ca.relname
                                                   AND e.column_name = ca.attname AND e.privilege = ca.privilege_type)))
    UNION ALL
    -- Functions: lp_worker only EXECUTE, never grantable, on its five OB-61 and two L3.2a B2 functions. Types, large objects and
    -- foreign objects: no explicit privilege for lp_worker.
    SELECT format('function %s: lp_worker has %s%s', p.oid::regprocedure, x.privilege_type, CASE WHEN x.is_grantable THEN ' WITH GRANT OPTION' ELSE '' END)
      FROM pg_catalog.pg_proc p CROSS JOIN LATERAL pg_catalog.aclexplode(p.proacl) x
     WHERE x.grantee = (SELECT oid FROM worker)
       AND NOT (x.privilege_type = 'EXECUTE' AND NOT x.is_grantable AND p.oid IN (SELECT oid FROM executes WHERE oid IS NOT NULL))
    UNION ALL
    SELECT format('type %s: lp_worker has %s', t.oid::regtype, x.privilege_type)
      FROM pg_catalog.pg_type t CROSS JOIN LATERAL pg_catalog.aclexplode(t.typacl) x WHERE x.grantee = (SELECT oid FROM worker)
    UNION ALL
    SELECT format('large object %s: lp_worker has %s', l.oid, x.privilege_type)
      FROM pg_catalog.pg_largeobject_metadata l CROSS JOIN LATERAL pg_catalog.aclexplode(l.lomacl) x WHERE x.grantee = (SELECT oid FROM worker)
    UNION ALL
    SELECT format('foreign data wrapper %s: lp_worker has %s', f.fdwname, x.privilege_type)
      FROM pg_catalog.pg_foreign_data_wrapper f CROSS JOIN LATERAL pg_catalog.aclexplode(f.fdwacl) x WHERE x.grantee = (SELECT oid FROM worker)
    UNION ALL
    SELECT format('foreign server %s: lp_worker has %s', f.srvname, x.privilege_type)
      FROM pg_catalog.pg_foreign_server f CROSS JOIN LATERAL pg_catalog.aclexplode(f.srvacl) x WHERE x.grantee = (SELECT oid FROM worker)
    UNION ALL
    -- Default privileges: none of lp_worker's own, none for lp_worker outside schema hangfire.
    SELECT format('default privileges of %s in %s for %s: %s has %s',
                  pg_catalog.pg_get_userbyid(d.defaclrole), coalesce(n.nspname, 'every schema'), d.defaclobjtype,
                  CASE x.grantee WHEN 0 THEN 'PUBLIC' ELSE pg_catalog.pg_get_userbyid(x.grantee) END, x.privilege_type)
      FROM pg_catalog.pg_default_acl d
      LEFT JOIN pg_catalog.pg_namespace n ON n.oid = d.defaclnamespace
      CROSS JOIN LATERAL pg_catalog.aclexplode(d.defaclacl) x
     WHERE d.defaclrole = (SELECT oid FROM worker)
        OR (x.grantee = (SELECT oid FROM worker) AND coalesce(n.nspname, '') <> 'hangfire')
    UNION ALL
    -- SECURITY DEFINER: only the fourteen approved functions (PUBLIC may EXECUTE functions by default) ...
    SELECT format('function %s is SECURITY DEFINER and not approved', p.oid::regprocedure)
      FROM pg_catalog.pg_proc p JOIN pg_catalog.pg_namespace n ON n.oid = p.pronamespace
     WHERE p.prosecdef AND n.nspname NOT IN ('pg_catalog', 'information_schema')
       AND p.oid NOT IN (SELECT oid FROM definer WHERE oid IS NOT NULL)
    UNION ALL
    -- ... each present, SECURITY DEFINER, owned by lp_schema_owner, with exactly the hardened search_path ...
    SELECT format('approved function %s is missing', d.signature) FROM definer d WHERE d.oid IS NULL
    UNION ALL
    SELECT format('approved function %s is not SECURITY DEFINER, not owned by lp_schema_owner or not hardened', p.oid::regprocedure)
      FROM definer d JOIN pg_catalog.pg_proc p ON p.oid = d.oid
     WHERE NOT p.prosecdef OR pg_catalog.pg_get_userbyid(p.proowner) <> 'lp_schema_owner'
        OR p.proconfig IS DISTINCT FROM ARRAY['search_path=pg_catalog, pg_temp']::text[]
    UNION ALL
    -- ... and never executable by PUBLIC (a NULL ACL means the default, which includes PUBLIC EXECUTE).
    SELECT format('approved function %s: PUBLIC has EXECUTE', p.oid::regprocedure)
      FROM definer d JOIN pg_catalog.pg_proc p ON p.oid = d.oid
      CROSS JOIN LATERAL pg_catalog.aclexplode(coalesce(p.proacl, pg_catalog.acldefault('f', p.proowner))) x
     WHERE x.grantee = 0
    UNION ALL
    -- After granting: every expected privilege is present, at column level and not grantable.
    SELECT format('missing: %s on %s.%s.%s', e.privilege, e.schema_name, e.table_name, e.column_name)
      FROM expected e
     WHERE complete AND NOT EXISTS (SELECT 1 FROM column_acl ca
                                     WHERE ca.nspname = e.schema_name AND ca.relname = e.table_name AND ca.attname = e.column_name
                                       AND ca.privilege_type = e.privilege AND ca.grantee = (SELECT oid FROM worker)
                                       AND NOT ca.is_grantable)
    UNION ALL
    SELECT format('missing: USAGE on schema %s', g.name) FROM granted_schema g
     WHERE complete AND NOT pg_catalog.has_schema_privilege('lp_worker', g.name, 'USAGE')
    UNION ALL
    SELECT format('missing: EXECUTE on function %s', e.signature)
      FROM executes e
     WHERE complete AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_proc p CROSS JOIN LATERAL pg_catalog.aclexplode(p.proacl) x
                                     WHERE p.oid = e.oid AND x.grantee = (SELECT oid FROM worker)
                                       AND x.privilege_type = 'EXECUTE' AND NOT x.is_grantable)
    UNION ALL
    SELECT format('missing: CONNECT on database %s', current_database())
     WHERE complete AND NOT EXISTS (SELECT 1 FROM pg_catalog.pg_database d CROSS JOIN LATERAL pg_catalog.aclexplode(d.datacl) x
                                     WHERE d.datname = current_database() AND x.grantee = (SELECT oid FROM worker)
                                       AND x.privilege_type = 'CONNECT')
$violations$;

-- 1. Refuse an unexpected existing state before changing anything.
DO $precheck$
DECLARE
    found text;
BEGIN
    SELECT string_agg(v, '; ' ORDER BY v) INTO found FROM pg_temp.lp_worker_violations(false) v;
    IF found IS NOT NULL THEN
        RAISE EXCEPTION 'grant-g1-6-worker: the existing state differs from the proposed model; nothing was changed. Review: %', found;
    END IF;
END
$precheck$;

-- 2. The grants. CONNECT explicitly, so the Worker still connects if PUBLIC's default CONNECT is revoked later.
DO $connect$
BEGIN
    EXECUTE format('GRANT CONNECT ON DATABASE %I TO lp_worker', current_database());
END
$connect$;

GRANT USAGE ON SCHEMA platform, identity, notification, content TO lp_worker;

-- OB-61 object tracking: the Worker's five SECURITY DEFINER functions (no privilege on any content table).
GRANT EXECUTE ON FUNCTION content.quarantine_inconsistent_asset_objects(), content.claim_asset_objects(integer),
    content.complete_asset_object_delete(text, uuid), content.complete_asset_object_purge(text, uuid),
    content.record_asset_object_failure(text, uuid, text) TO lp_worker;

-- L3.2a B2 video status synchronization: claim, then the audited and fenced record (no table privilege, no EXECUTE on
-- content.record_video_status).
GRANT EXECUTE ON FUNCTION content.claim_video_status_checks(integer),
    content.record_video_status_check(uuid, uuid, text, bigint, integer, text, timestamp with time zone, text, text) TO lp_worker;

GRANT SELECT (id, friendly_name, xml) ON platform.data_protection_keys TO lp_worker;
GRANT SELECT (code, english_name, native_name, is_enabled, sort_order) ON platform.languages TO lp_worker;
GRANT SELECT (key, value) ON platform.settings TO lp_worker;

GRANT SELECT (token_hash, purpose, user_id, consumed_at, expires_at) ON identity.account_tokens TO lp_worker;
GRANT SELECT (id, is_deleted, email, full_name, preferred_language_code, role_id, status, suspended_until,
              email_confirmed, has_password) ON identity.users TO lp_worker;

GRANT SELECT (id, status, kind, recipient_user_id, protected_payload, created_at, expires_at, next_attempt_at,
              lease_until, claim_id, attempts) ON notification.outbox_messages TO lp_worker;
GRANT UPDATE (status, protected_payload, next_attempt_at, lease_until, claim_id, attempts, status_changed_at)
    ON notification.outbox_messages TO lp_worker;

-- 3. Verify: no deviation, and every proposed privilege is present.
DO $postcheck$
DECLARE
    found text;
BEGIN
    SELECT string_agg(v, '; ' ORDER BY v) INTO found FROM pg_temp.lp_worker_violations(true) v;
    IF found IS NOT NULL THEN
        RAISE EXCEPTION 'grant-g1-6-worker: verification failed: %', found;
    END IF;
END
$postcheck$;

DROP FUNCTION pg_temp.lp_worker_violations(boolean);
DROP FUNCTION pg_temp.lp_worker_executes();
DROP FUNCTION pg_temp.lp_worker_definer_functions();
DROP FUNCTION pg_temp.lp_worker_expected();

COMMIT;
