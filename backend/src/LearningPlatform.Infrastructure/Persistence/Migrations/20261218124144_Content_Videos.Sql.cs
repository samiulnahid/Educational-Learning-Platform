namespace LearningPlatform.Infrastructure.Persistence.Migrations;

/// <summary>
/// The SQL part of <c>Content_Videos</c> (L3.1; owner decisions D1-D3, 2026-12-18): the invariants EF Core cannot
/// model. Violations raise SQLSTATE 23514 (check_violation) with a message naming the rule.
/// <list type="bullet">
/// <item><b>Reservations</b> (<c>content.videos</c>): a new row is a bare <c>Reserved</c> reservation of a Draft of an
/// Active Video item, in the item's class. Its status changes only along Reserved -> AwaitingUpload | Abandoned,
/// AwaitingUpload -> Processing | Ready | Failed, Processing -> Ready | Failed; Ready and Failed are final, and an
/// Abandoned row may only record a late provider id once. The provider id is written once. Rows are never deleted.
/// Status changes go through <c>content.record_video_status</c> (SECURITY DEFINER, idempotent; the API and, from L3.2,
/// the Worker call it, and neither has UPDATE on the table); it turns a report over the reservation's limits into
/// Failed (TooLarge / TooLong).</item>
/// <item><b>Links</b> (<c>content.version_videos</c>): a version's video changes only while the version is a Draft of a
/// Video item, to a video of the same item that is not finished badly (a link racing with a failure is harmless: the
/// version then cannot be submitted).</item>
/// <item><b>Governance</b>: a Video version is submitted, approved and published (also restored) only with a Ready
/// video. A Ready video is final and a submitted version's link never changes, so a published video stays ready.</item>
/// </list>
/// <see cref="DownGuard"/> refuses the rollback while any video item or reservation exists (they are never deleted).
/// </summary>
internal static class ContentVideosSql
{
    public const string Up = """
        -- ---- Reservations -------------------------------------------------------------------------------------------
        CREATE FUNCTION content.videos_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            version_state text;
            version_item uuid;
            item_type text;
            item_status text;
            item_class uuid;
        BEGIN
            IF NEW.status <> 'Reserved' OR NEW.provider_video_id IS NOT NULL OR NEW.failure_code IS NOT NULL
               OR NEW.size_bytes IS NOT NULL OR NEW.duration_seconds IS NOT NULL OR NEW.upload_expires_at IS NOT NULL
               OR NEW.ready_at IS NOT NULL OR NEW.status_changed_at <> NEW.created_at THEN
                RAISE EXCEPTION 'content.videos: a new video is a bare Reserved reservation' USING ERRCODE = 'check_violation';
            END IF;
            -- FOR SHARE waits for a concurrent submit or archive and then sees the committed state.
            SELECT v.state, v.item_id, i.content_type, i.status, i.class_id
              INTO version_state, version_item, item_type, item_status, item_class
              FROM content.versions v JOIN content.items i ON i.id = v.item_id
             WHERE v.id = NEW.version_id FOR SHARE OF v, i;
            IF version_state IS DISTINCT FROM 'Draft' OR version_item IS DISTINCT FROM NEW.item_id
               OR item_type IS DISTINCT FROM 'Video' OR item_status IS DISTINCT FROM 'Active' OR item_class IS DISTINCT FROM NEW.class_id THEN
                RAISE EXCEPTION 'content.videos: a reservation belongs to a Draft of an Active Video item, in its class' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_videos_before_insert BEFORE INSERT ON content.videos FOR EACH ROW EXECUTE FUNCTION content.videos_before_insert();

        CREATE FUNCTION content.videos_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF (to_jsonb(NEW) - ARRAY['status', 'provider_video_id', 'failure_code', 'size_bytes', 'duration_seconds',
                                      'upload_expires_at', 'status_changed_at', 'ready_at'])
               IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['status', 'provider_video_id', 'failure_code', 'size_bytes', 'duration_seconds',
                                                       'upload_expires_at', 'status_changed_at', 'ready_at']) THEN
                RAISE EXCEPTION 'content.videos: the item, version, class, limits and creation of a video are immutable' USING ERRCODE = 'check_violation';
            END IF;
            IF OLD.provider_video_id IS NOT NULL AND NEW.provider_video_id IS DISTINCT FROM OLD.provider_video_id THEN
                RAISE EXCEPTION 'content.videos: the provider id is written once' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.status = OLD.status THEN
                -- Only an abandoned reservation may record its late provider id, and nothing else.
                IF OLD.status = 'Abandoned' AND OLD.provider_video_id IS NULL
                   AND (to_jsonb(NEW) - 'provider_video_id') = (to_jsonb(OLD) - 'provider_video_id') THEN
                    RETURN NEW;
                END IF;
                RAISE EXCEPTION 'content.videos: a % video does not change', OLD.status USING ERRCODE = 'check_violation';
            END IF;
            IF NOT (OLD.status = 'Reserved' AND NEW.status IN ('AwaitingUpload', 'Abandoned')
                    OR OLD.status = 'AwaitingUpload' AND NEW.status IN ('Processing', 'Ready', 'Failed')
                    OR OLD.status = 'Processing' AND NEW.status IN ('Ready', 'Failed')) THEN
                RAISE EXCEPTION 'content.videos: a % video cannot become %', OLD.status, NEW.status USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_videos_before_update BEFORE UPDATE ON content.videos FOR EACH ROW EXECUTE FUNCTION content.videos_before_update();
        CREATE TRIGGER trg_videos_no_delete BEFORE DELETE ON content.videos FOR EACH ROW EXECUTE FUNCTION content.reject_change();
        CREATE TRIGGER trg_videos_no_truncate BEFORE TRUNCATE ON content.videos FOR EACH STATEMENT EXECUTE FUNCTION content.reject_change();

        -- The one way a video's status changes (the API now, the Worker from L3.2). Idempotent: a repeated report, and any
        -- report about a final video, changes nothing; an abandoned reservation records a late provider id once.
        CREATE FUNCTION content.record_video_status(
            p_video_id uuid, p_status text, p_provider_video_id text, p_upload_expires_at timestamptz,
            p_size_bytes bigint, p_duration_seconds integer, p_failure text, p_at timestamptz)
        RETURNS TABLE (previous_status text, current_status text, failure_code text)
        LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
        #variable_conflict use_column
        DECLARE
            current content.videos%ROWTYPE;
            target text := p_status;
            failure text := p_failure;
        BEGIN
            IF p_video_id IS NULL OR p_status IS NULL OR p_at IS NULL THEN
                RAISE EXCEPTION 'content.record_video_status: the video, status and time are required' USING ERRCODE = 'check_violation';
            END IF;
            SELECT * INTO current FROM content.videos v WHERE v.id = p_video_id FOR UPDATE;
            IF NOT FOUND THEN
                RAISE EXCEPTION 'content.record_video_status: unknown video' USING ERRCODE = 'no_data_found';
            END IF;
            IF current.provider_video_id IS NOT NULL AND p_provider_video_id IS NOT NULL
               AND p_provider_video_id <> current.provider_video_id THEN
                RAISE EXCEPTION 'content.record_video_status: the provider id is written once' USING ERRCODE = 'check_violation';
            END IF;

            IF current.status = 'Abandoned' THEN
                IF current.provider_video_id IS NULL AND p_provider_video_id IS NOT NULL THEN
                    UPDATE content.videos v SET provider_video_id = p_provider_video_id WHERE v.id = current.id;
                END IF;
                RETURN QUERY SELECT current.status::text, current.status::text, current.failure_code::text;
                RETURN;
            END IF;

            -- A report over the reservation's limits fails the video.
            IF target IN ('Processing', 'Ready') AND p_size_bytes > current.max_bytes THEN
                target := 'Failed';
                failure := 'TooLarge';
            ELSIF target = 'Ready' AND p_duration_seconds > current.max_duration_seconds THEN
                target := 'Failed';
                failure := 'TooLong';
            END IF;

            IF current.status IN ('Ready', 'Failed') OR target = current.status THEN
                RETURN QUERY SELECT current.status::text, current.status::text, current.failure_code::text;
                RETURN;
            END IF;

            IF target = 'AwaitingUpload' AND (p_provider_video_id IS NULL OR p_upload_expires_at IS NULL) THEN
                RAISE EXCEPTION 'content.record_video_status: an upload needs the provider id and its expiry' USING ERRCODE = 'check_violation';
            ELSIF target = 'Ready' AND (p_size_bytes IS NULL OR p_duration_seconds IS NULL) THEN
                RAISE EXCEPTION 'content.record_video_status: a ready video needs its size and duration' USING ERRCODE = 'check_violation';
            ELSIF target = 'Failed' AND failure IS DISTINCT FROM 'ProviderError' AND failure IS DISTINCT FROM 'Missing'
                  AND failure IS DISTINCT FROM 'TooLarge' AND failure IS DISTINCT FROM 'TooLong' THEN
                RAISE EXCEPTION 'content.record_video_status: a failed video needs its failure code' USING ERRCODE = 'check_violation';
            ELSIF target = 'Abandoned' THEN
                failure := 'NotAttached';
            END IF;

            -- The update trigger checks the transition itself.
            UPDATE content.videos v SET
                status = target,
                provider_video_id = COALESCE(current.provider_video_id, p_provider_video_id),
                upload_expires_at = CASE WHEN target = 'AwaitingUpload' THEN p_upload_expires_at ELSE current.upload_expires_at END,
                size_bytes = COALESCE(p_size_bytes, current.size_bytes),
                duration_seconds = COALESCE(p_duration_seconds, current.duration_seconds),
                failure_code = CASE WHEN target IN ('Failed', 'Abandoned') THEN failure END,
                status_changed_at = p_at,
                ready_at = CASE WHEN target = 'Ready' THEN p_at END
            WHERE v.id = current.id;
            RETURN QUERY SELECT current.status::text, target, CASE WHEN target IN ('Failed', 'Abandoned') THEN failure END;
        END;
        $$;
        REVOKE ALL ON FUNCTION content.record_video_status(uuid, text, text, timestamptz, bigint, integer, text, timestamptz) FROM PUBLIC;

        -- ---- Links ---------------------------------------------------------------------------------------------------
        CREATE FUNCTION content.version_videos_require_draft() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            target uuid;
            version_state text;
            version_item uuid;
            item_type text;
            video_item uuid;
            video_status text;
        BEGIN
            IF TG_OP = 'DELETE' THEN
                target := OLD.version_id;
            ELSE
                target := NEW.version_id;
            END IF;
            IF TG_OP = 'UPDATE' AND NEW.version_id IS DISTINCT FROM OLD.version_id THEN
                RAISE EXCEPTION 'content.version_videos: the version of a link is immutable' USING ERRCODE = 'check_violation';
            END IF;
            -- FOR SHARE waits for a concurrent submit of the version and then sees its committed state.
            SELECT v.state, v.item_id, i.content_type INTO version_state, version_item, item_type
              FROM content.versions v JOIN content.items i ON i.id = v.item_id WHERE v.id = target FOR SHARE OF v;
            IF version_state IS DISTINCT FROM 'Draft' OR item_type IS DISTINCT FROM 'Video' THEN
                RAISE EXCEPTION 'content.version_videos: a version''s video changes only while it is a Draft of a Video item' USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP = 'DELETE' THEN
                RETURN OLD;
            END IF;
            SELECT v.item_id, v.status INTO video_item, video_status FROM content.videos v WHERE v.id = NEW.video_id;
            IF video_item IS DISTINCT FROM version_item OR video_status IS NULL
               OR video_status NOT IN ('AwaitingUpload', 'Processing', 'Ready') THEN
                RAISE EXCEPTION 'content.version_videos: a version''s video belongs to its item and is uploading, processing or ready' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_version_videos_require_draft BEFORE INSERT OR UPDATE OR DELETE ON content.version_videos
            FOR EACH ROW EXECUTE FUNCTION content.version_videos_require_draft();
        CREATE TRIGGER trg_version_videos_no_truncate BEFORE TRUNCATE ON content.version_videos FOR EACH STATEMENT EXECUTE FUNCTION content.reject_change();

        -- ---- Governance: a video lesson is submitted and published only with a ready video ---------------------------
        CREATE FUNCTION content.versions_video_ready() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF (SELECT i.content_type FROM content.items i WHERE i.id = NEW.item_id) = 'Video'
               AND NOT EXISTS (SELECT 1 FROM content.version_videos l JOIN content.videos v ON v.id = l.video_id
                               WHERE l.version_id = NEW.id AND v.status = 'Ready') THEN
                RAISE EXCEPTION 'content.versions: a video lesson is submitted and published only with a ready video' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_versions_video_ready BEFORE UPDATE ON content.versions
            FOR EACH ROW WHEN (OLD.state IS DISTINCT FROM NEW.state AND NEW.state IN ('Submitted', 'Published'))
            EXECUTE FUNCTION content.versions_video_ready();
        """;

    public const string DownGuard = """
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM content.items WHERE content_type = 'Video') OR EXISTS (SELECT 1 FROM content.videos) THEN
                RAISE EXCEPTION 'Content_Videos cannot be rolled back: video lessons or video reservations exist (they are never deleted)' USING ERRCODE = 'check_violation';
            END IF;
        END;
        $$;
        """;

    public const string Down = """
        DROP TRIGGER trg_versions_video_ready ON content.versions;
        DROP FUNCTION content.versions_video_ready();
        DROP TRIGGER trg_version_videos_require_draft ON content.version_videos;
        DROP TRIGGER trg_version_videos_no_truncate ON content.version_videos;
        DROP FUNCTION content.version_videos_require_draft();
        DROP FUNCTION content.record_video_status(uuid, text, text, timestamptz, bigint, integer, text, timestamptz);
        DROP TRIGGER trg_videos_before_insert ON content.videos;
        DROP TRIGGER trg_videos_before_update ON content.videos;
        DROP TRIGGER trg_videos_no_delete ON content.videos;
        DROP TRIGGER trg_videos_no_truncate ON content.videos;
        DROP FUNCTION content.videos_before_insert();
        DROP FUNCTION content.videos_before_update();
        """;
}
