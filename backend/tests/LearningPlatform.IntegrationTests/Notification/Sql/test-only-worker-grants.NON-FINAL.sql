-- =====================================================================================================================
-- NON-FINAL. TEST ONLY. NOT A GRANT LIST FOR ANY ENVIRONMENT.
-- =====================================================================================================================
-- SUPERSEDED (G1-6a, 2026-12-04): no test fixture applies this file any more. The Worker tests use the PROPOSED
-- least-privilege grants in database/scripts/roles/grant-g1-6-worker.PROPOSED.sql (backend-architecture.md section
-- 8.1.14). This file is kept only so a test can prove that the proposed script refuses a database that has it.
-- =====================================================================================================================
-- G1 S4b-1, owner decision D-4: a minimal proposal of the Worker's grants OUTSIDE the Hangfire schema, used only so the
-- integration tests can run the whole Worker host as lp_worker in disposable Testcontainers databases. The final G1-6
-- grants (Worker database identity) belong to the Deployment Readiness milestone and need their own review and
-- approval; nothing here is approved for the Development database or any real environment.
--
-- Each grant is the least the Worker host needed in the tests (it fails closed without it); none is DDL.
-- Run as the test container's superuser after the EF Core migrations and provision-g1-s4b-roles.sql.
-- =====================================================================================================================

\set ON_ERROR_STOP on

GRANT USAGE ON SCHEMA platform, identity, notification TO lp_worker;

-- Data Protection: read the shared key ring (G1-9; the Worker never writes keys).
GRANT SELECT ON platform.data_protection_keys TO lp_worker;

-- Localization settings refresh (a hosted service of the shared Infrastructure registration).
GRANT SELECT ON platform.settings, platform.languages TO lp_worker;

-- The outbox: sweep, attempt limit, claim, outcome writes and payload purge are reads and updates only.
GRANT SELECT, UPDATE ON notification.outbox_messages TO lp_worker;

-- Dispatch-time token validity and recipient lookup (G1-10): reads only.
GRANT SELECT ON identity.users, identity.account_tokens TO lp_worker;
