namespace LearningPlatform.Infrastructure.Persistence.Migrations;

/// <summary>
/// The SQL of <c>Content_AssetObjects</c> (OB-61 object tracking): <c>content.asset_objects</c> records every stored
/// object of <c>content-assets/</c> for its whole life, and only database functions change it.
/// <list type="bullet">
/// <item><b>Lifecycle:</b> Pending (reserved before the write, with a database-enforced expiry) → Attached (in the
/// transaction that inserts the asset row, only before the expiry) → Released (in the transaction that deletes the
/// asset row) → Deleting (claimed by the cleanup) → Deleted (a tombstone) → Purging (claimed again after the retention:
/// the object is deleted a second time) → removed. Pending can also go to Deleting (expired and never attached) or to
/// Quarantined (different content, or an inconsistency), which nothing ever changes or removes automatically, or
/// straight to Deleted (a tombstone) when the upload was refused before its store write started (review fix M1).</item>
/// <item><b>Fixed safety windows</b> (configuration cannot shorten them): claim a Pending row 30 minutes after its
/// expiry, a Released row 10 minutes after the release; a claim lease of 15 minutes; a tombstone retention of
/// 24 hours; a reservation lifetime of at most 4 hours; at most 10 rows per claim.</item>
/// <item><b>Access:</b> the table is not in the EF Core model and no application role has any privilege on it. Every
/// change goes through a SECURITY DEFINER function owned by the schema owner, with <c>search_path</c> pinned to
/// <c>pg_catalog, pg_temp</c>, every name schema-qualified, no dynamic SQL, and no EXECUTE for PUBLIC. The PROPOSED
/// grant scripts give lp_api and lp_worker EXECUTE on their functions only.</item>
/// <item><b>Races:</b> attaching and claiming both update the same row, so its row lock orders them: a claim takes only
/// expired Pending rows (which can no longer attach) and skips locked ones; an attach after a committed claim finds the
/// row no longer Pending and fails. The guard trigger allows only the transitions above.</item>
/// <item><b>Migration (review fix M2):</b> <c>content.version_assets</c> is locked (SHARE ROW EXCLUSIVE, which conflicts
/// with every INSERT, UPDATE and DELETE) before the backfill and held until the migration's transaction commits, so no
/// asset row can appear between the backfill and the triggers. API instances that do not reserve keys must be stopped
/// before this migration: after it, their uploads are refused (LPA01).</item>
/// <item><b>Errors:</b> a refused attachment raises SQLSTATE LPA01, a release of an untracked object LPA02 (both roll
/// the transaction back); a refused transition, check_violation.</item>
/// </list>
/// </summary>
internal static class ContentAssetObjectsSql
{
    public const string Up = """
        -- M2: no concurrent writer between the backfill and the triggers (held until this transaction commits).
        LOCK TABLE content.version_assets IN SHARE ROW EXCLUSIVE MODE;

        CREATE TABLE content.asset_objects (
            storage_key character varying(47) NOT NULL,
            state character varying(20) NOT NULL,
            expires_at timestamp with time zone NOT NULL,
            state_changed_at timestamp with time zone NOT NULL,
            claim_id uuid NULL,
            claimed_at timestamp with time zone NULL,
            purge_after timestamp with time zone NULL,
            attempts integer NOT NULL DEFAULT 0,
            last_error_code character varying(64) NULL,
            created_at timestamp with time zone NOT NULL,
            CONSTRAINT pk_asset_objects PRIMARY KEY (storage_key),
            CONSTRAINT ck_asset_objects_storage_key CHECK (storage_key ~ '^content-assets/[0-9a-f]{32}$'),
            CONSTRAINT ck_asset_objects_state CHECK (state IN ('Pending', 'Attached', 'Released', 'Deleting', 'Deleted', 'Purging', 'Quarantined')),
            CONSTRAINT ck_asset_objects_claim CHECK ((state IN ('Deleting', 'Purging')) = (claim_id IS NOT NULL) AND (claim_id IS NULL) = (claimed_at IS NULL)),
            CONSTRAINT ck_asset_objects_purge_after CHECK ((state IN ('Deleted', 'Purging')) = (purge_after IS NOT NULL)),
            CONSTRAINT ck_asset_objects_attempts CHECK (attempts >= 0),
            CONSTRAINT ck_asset_objects_last_error_code CHECK (last_error_code ~ '^[a-z0-9_.-]{1,64}$')
        );
        CREATE INDEX ix_asset_objects_state_state_changed_at ON content.asset_objects (state, state_changed_at);

        -- Every existing asset row's object is attached (its expiry, long past, is never used again).
        INSERT INTO content.asset_objects (storage_key, state, expires_at, state_changed_at, created_at)
        SELECT a.storage_key, 'Attached', a.created_at, pg_catalog.clock_timestamp(), a.created_at FROM content.version_assets a;

        -- The guard: only the documented transitions; a Quarantined row is never changed or removed; only a Purging row
        -- is removed; the key never changes. It applies to the functions below as well.
        CREATE FUNCTION content.asset_objects_guard() RETURNS trigger LANGUAGE plpgsql
            SET search_path = pg_catalog, pg_temp AS $fn$
        BEGIN
            IF OLD.state = 'Quarantined' THEN
                RAISE EXCEPTION 'content.asset_objects: a quarantined object is never changed or removed automatically' USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP = 'DELETE' THEN
                IF OLD.state <> 'Purging' THEN
                    RAISE EXCEPTION 'content.asset_objects: only a purged object is removed' USING ERRCODE = 'check_violation';
                END IF;
                RETURN OLD;
            END IF;
            IF NEW.storage_key <> OLD.storage_key THEN
                RAISE EXCEPTION 'content.asset_objects: the key never changes' USING ERRCODE = 'check_violation';
            END IF;
            IF (OLD.state, NEW.state) NOT IN (VALUES
                    ('Pending', 'Attached'), ('Pending', 'Quarantined'), ('Pending', 'Deleting'), ('Pending', 'Deleted'),
                    ('Attached', 'Released'),
                    ('Released', 'Deleted'), ('Released', 'Deleting'), ('Released', 'Quarantined'),
                    ('Deleting', 'Deleting'), ('Deleting', 'Deleted'),
                    ('Deleted', 'Purging'),
                    ('Purging', 'Purging')) THEN
                RAISE EXCEPTION 'content.asset_objects: % to % is not an allowed transition', OLD.state, NEW.state USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $fn$;
        CREATE TRIGGER trg_asset_objects_guard BEFORE UPDATE OR DELETE ON content.asset_objects
            FOR EACH ROW EXECUTE FUNCTION content.asset_objects_guard();

        -- API: reserve a new key before its object is written. The expiry is the operation's remaining time, measured from
        -- the database clock now; at most 4 hours.
        CREATE FUNCTION content.reserve_asset_object(p_storage_key text, p_lifetime interval) RETURNS void LANGUAGE plpgsql
            SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
        DECLARE
            v_now timestamp with time zone := pg_catalog.clock_timestamp();
        BEGIN
            IF p_storage_key IS NULL OR p_storage_key !~ '^content-assets/[0-9a-f]{32}$' THEN
                RAISE EXCEPTION 'content.reserve_asset_object: invalid storage key' USING ERRCODE = 'invalid_parameter_value';
            END IF;
            IF p_lifetime IS NULL OR p_lifetime <= interval '0' OR p_lifetime > interval '4 hours' THEN
                RAISE EXCEPTION 'content.reserve_asset_object: the lifetime must be more than 0 and at most 4 hours' USING ERRCODE = 'invalid_parameter_value';
            END IF;
            INSERT INTO content.asset_objects (storage_key, state, expires_at, state_changed_at, created_at)
            VALUES (p_storage_key, 'Pending', v_now + p_lifetime, v_now, v_now);
        END;
        $fn$;

        -- Trigger (AFTER INSERT on content.version_assets): attach the reserved object, only before its expiry. AFTER, so
        -- the Draft rule and the table's checks report first.
        CREATE FUNCTION content.version_assets_attach_object() RETURNS trigger LANGUAGE plpgsql
            SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
        BEGIN
            UPDATE content.asset_objects
               SET state = 'Attached', state_changed_at = pg_catalog.clock_timestamp()
             WHERE storage_key = NEW.storage_key AND state = 'Pending' AND expires_at > pg_catalog.clock_timestamp();
            IF NOT FOUND THEN
                RAISE EXCEPTION 'content.version_assets: the stored object has no live reservation' USING ERRCODE = 'LPA01';
            END IF;
            RETURN NULL;
        END;
        $fn$;
        CREATE TRIGGER trg_version_assets_track_object_insert AFTER INSERT ON content.version_assets
            FOR EACH ROW EXECUTE FUNCTION content.version_assets_attach_object();

        -- Trigger (AFTER DELETE on content.version_assets): release the object in the same transaction.
        CREATE FUNCTION content.version_assets_release_object() RETURNS trigger LANGUAGE plpgsql
            SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
        BEGIN
            UPDATE content.asset_objects
               SET state = 'Released', state_changed_at = pg_catalog.clock_timestamp()
             WHERE storage_key = OLD.storage_key AND state = 'Attached';
            IF NOT FOUND THEN
                RAISE EXCEPTION 'content.version_assets: the stored object is not tracked as attached' USING ERRCODE = 'LPA02';
            END IF;
            RETURN NULL;
        END;
        $fn$;
        CREATE TRIGGER trg_version_assets_track_object_delete AFTER DELETE ON content.version_assets
            FOR EACH ROW EXECUTE FUNCTION content.version_assets_release_object();

        -- API: the store found different content under a new key; keep it for investigation.
        CREATE FUNCTION content.quarantine_asset_object(p_storage_key text) RETURNS boolean LANGUAGE plpgsql
            SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
        BEGIN
            UPDATE content.asset_objects
               SET state = 'Quarantined', state_changed_at = pg_catalog.clock_timestamp()
             WHERE storage_key = p_storage_key AND state = 'Pending';
            RETURN FOUND;
        END;
        $fn$;

        -- API (M1): the upload was refused BEFORE its store write started, so no object exists; the reservation becomes a
        -- tombstone at once (the object is still deleted once, after 24 hours, then the row is removed). Only a Pending
        -- key without an asset row; a claimed, attached or quarantined row is never touched.
        CREATE FUNCTION content.retire_unwritten_asset_object(p_storage_key text) RETURNS boolean LANGUAGE plpgsql
            SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
        DECLARE
            v_now timestamp with time zone := pg_catalog.clock_timestamp();
        BEGIN
            UPDATE content.asset_objects o
               SET state = 'Deleted', purge_after = v_now + interval '24 hours', state_changed_at = v_now
             WHERE o.storage_key = p_storage_key AND o.state = 'Pending'
               AND NOT EXISTS (SELECT 1 FROM content.version_assets a WHERE a.storage_key = o.storage_key);
            RETURN FOUND;
        END;
        $fn$;

        -- API: the object of a removed file was deleted right after the commit; keep a tombstone for 24 hours.
        CREATE FUNCTION content.complete_asset_object_release(p_storage_key text) RETURNS boolean LANGUAGE plpgsql
            SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
        DECLARE
            v_now timestamp with time zone := pg_catalog.clock_timestamp();
        BEGIN
            UPDATE content.asset_objects
               SET state = 'Deleted', purge_after = v_now + interval '24 hours', state_changed_at = v_now
             WHERE storage_key = p_storage_key AND state = 'Released';
            RETURN FOUND;
        END;
        $fn$;

        -- Worker: a Pending or Released row whose key has an asset row is inconsistent; quarantine it, never delete it.
        CREATE FUNCTION content.quarantine_inconsistent_asset_objects() RETURNS integer LANGUAGE plpgsql
            SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
        DECLARE
            v_count integer;
        BEGIN
            WITH inconsistent AS (
                SELECT o.storage_key FROM content.asset_objects o
                 WHERE o.state IN ('Pending', 'Released')
                   AND EXISTS (SELECT 1 FROM content.version_assets a WHERE a.storage_key = o.storage_key)
                 FOR UPDATE OF o SKIP LOCKED)
            UPDATE content.asset_objects t
               SET state = 'Quarantined', state_changed_at = pg_catalog.clock_timestamp()
              FROM inconsistent i
             WHERE t.storage_key = i.storage_key;
            GET DIAGNOSTICS v_count = ROW_COUNT;
            RETURN v_count;
        END;
        $fn$;

        -- Worker: claim at most p_limit (1..10) due rows, skipping locked ones, never a key with an asset row. Due: Pending
        -- 30 minutes after its expiry; Released 10 minutes after the release; Deleting or Purging whose 15-minute lease
        -- ended; Deleted after its retention. Deleted and Purging rows are claimed for the purge (the second DELETE).
        CREATE FUNCTION content.claim_asset_objects(p_limit integer)
            RETURNS TABLE (storage_key text, claim_id uuid, purge boolean) LANGUAGE plpgsql
            SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
        DECLARE
            v_now timestamp with time zone := pg_catalog.clock_timestamp();
            v_claim uuid := pg_catalog.gen_random_uuid();
        BEGIN
            IF p_limit IS NULL OR p_limit < 1 OR p_limit > 10 THEN
                RAISE EXCEPTION 'content.claim_asset_objects: the limit must be 1 to 10' USING ERRCODE = 'invalid_parameter_value';
            END IF;
            RETURN QUERY
            WITH due AS (
                SELECT o.storage_key AS due_key FROM content.asset_objects o
                 WHERE ((o.state = 'Pending' AND o.expires_at + interval '30 minutes' < v_now)
                     OR (o.state = 'Released' AND o.state_changed_at + interval '10 minutes' < v_now)
                     OR (o.state IN ('Deleting', 'Purging') AND o.claimed_at + interval '15 minutes' < v_now)
                     OR (o.state = 'Deleted' AND o.purge_after < v_now))
                   AND NOT EXISTS (SELECT 1 FROM content.version_assets a WHERE a.storage_key = o.storage_key)
                 ORDER BY o.state_changed_at
                 LIMIT p_limit
                 FOR UPDATE OF o SKIP LOCKED),
            claimed AS (
                UPDATE content.asset_objects t
                   SET state = CASE WHEN t.state IN ('Deleted', 'Purging') THEN 'Purging' ELSE 'Deleting' END,
                       claim_id = v_claim, claimed_at = v_now, state_changed_at = v_now
                  FROM due d
                 WHERE t.storage_key = d.due_key
                RETURNING t.storage_key, t.claim_id, t.state)
            SELECT c.storage_key::text, c.claim_id, c.state = 'Purging' FROM claimed c;
        END;
        $fn$;

        -- Worker: the claimed object was deleted (or was already gone); keep a tombstone for 24 hours.
        CREATE FUNCTION content.complete_asset_object_delete(p_storage_key text, p_claim_id uuid) RETURNS boolean LANGUAGE plpgsql
            SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
        DECLARE
            v_now timestamp with time zone := pg_catalog.clock_timestamp();
        BEGIN
            UPDATE content.asset_objects
               SET state = 'Deleted', purge_after = v_now + interval '24 hours', claim_id = NULL, claimed_at = NULL, state_changed_at = v_now
             WHERE storage_key = p_storage_key AND state = 'Deleting' AND claim_id = p_claim_id;
            RETURN FOUND;
        END;
        $fn$;

        -- Worker: the object was deleted a second time after the retention; the row is removed.
        CREATE FUNCTION content.complete_asset_object_purge(p_storage_key text, p_claim_id uuid) RETURNS boolean LANGUAGE plpgsql
            SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
        BEGIN
            DELETE FROM content.asset_objects
             WHERE storage_key = p_storage_key AND state = 'Purging' AND claim_id = p_claim_id;
            RETURN FOUND;
        END;
        $fn$;

        -- Worker: a delete failed; the row stays claimed until its lease ends (then it is claimed again).
        CREATE FUNCTION content.record_asset_object_failure(p_storage_key text, p_claim_id uuid, p_error_code text) RETURNS boolean
            LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
        BEGIN
            IF p_error_code IS NULL OR p_error_code !~ '^[a-z0-9_.-]{1,64}$' THEN
                RAISE EXCEPTION 'content.record_asset_object_failure: invalid error code' USING ERRCODE = 'invalid_parameter_value';
            END IF;
            UPDATE content.asset_objects
               SET attempts = attempts + 1, last_error_code = p_error_code
             WHERE storage_key = p_storage_key AND state IN ('Deleting', 'Purging') AND claim_id = p_claim_id;
            RETURN FOUND;
        END;
        $fn$;

        REVOKE ALL ON FUNCTION content.asset_objects_guard() FROM PUBLIC;
        REVOKE ALL ON FUNCTION content.reserve_asset_object(text, interval) FROM PUBLIC;
        REVOKE ALL ON FUNCTION content.version_assets_attach_object() FROM PUBLIC;
        REVOKE ALL ON FUNCTION content.version_assets_release_object() FROM PUBLIC;
        REVOKE ALL ON FUNCTION content.quarantine_asset_object(text) FROM PUBLIC;
        REVOKE ALL ON FUNCTION content.retire_unwritten_asset_object(text) FROM PUBLIC;
        REVOKE ALL ON FUNCTION content.complete_asset_object_release(text) FROM PUBLIC;
        REVOKE ALL ON FUNCTION content.quarantine_inconsistent_asset_objects() FROM PUBLIC;
        REVOKE ALL ON FUNCTION content.claim_asset_objects(integer) FROM PUBLIC;
        REVOKE ALL ON FUNCTION content.complete_asset_object_delete(text, uuid) FROM PUBLIC;
        REVOKE ALL ON FUNCTION content.complete_asset_object_purge(text, uuid) FROM PUBLIC;
        REVOKE ALL ON FUNCTION content.record_asset_object_failure(text, uuid, text) FROM PUBLIC;
        """;

    public const string Down = """
        DROP TRIGGER trg_version_assets_track_object_delete ON content.version_assets;
        DROP TRIGGER trg_version_assets_track_object_insert ON content.version_assets;
        DROP FUNCTION content.record_asset_object_failure(text, uuid, text);
        DROP FUNCTION content.complete_asset_object_purge(text, uuid);
        DROP FUNCTION content.complete_asset_object_delete(text, uuid);
        DROP FUNCTION content.claim_asset_objects(integer);
        DROP FUNCTION content.quarantine_inconsistent_asset_objects();
        DROP FUNCTION content.complete_asset_object_release(text);
        DROP FUNCTION content.retire_unwritten_asset_object(text);
        DROP FUNCTION content.quarantine_asset_object(text);
        DROP FUNCTION content.version_assets_release_object();
        DROP FUNCTION content.version_assets_attach_object();
        DROP FUNCTION content.reserve_asset_object(text, interval);
        DROP TABLE content.asset_objects;
        DROP FUNCTION content.asset_objects_guard();
        """;
}
