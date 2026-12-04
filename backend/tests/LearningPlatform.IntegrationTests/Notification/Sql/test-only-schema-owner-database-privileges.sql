-- =====================================================================================================================
-- TEST ONLY. NOT A DEPLOYMENT STEP FOR ANY ENVIRONMENT.
-- =====================================================================================================================
-- G1-6a, the proposed migration model (backend-architecture.md section 8.1.14): the EF Core migrations run as
-- lp_migrator with SET ROLE lp_schema_owner, so the objects they create belong to the NOLOGIN schema owner. For that
-- the schema owner needs, in the database being migrated:
--   * CREATE on the database (the migrations create the application schemas);
--   * CREATE on schema public (EF Core's history table is public.__ef_migrations_history).
-- TEMPORARY is NOT granted here: PostgreSQL's PUBLIC default still provides it in these disposable databases (the
-- Hangfire installer needs it; whether the migrations do is an open question). No runtime identity gets anything.
-- Run as the disposable container's superuser, after provision-g1-s4b-roles.sql and before the migrations.
-- =====================================================================================================================

\set ON_ERROR_STOP on
SET client_min_messages = warning;

DO $grant$
BEGIN
    EXECUTE format('GRANT CREATE ON DATABASE %I TO lp_schema_owner', current_database());
END
$grant$;

GRANT CREATE ON SCHEMA public TO lp_schema_owner;
