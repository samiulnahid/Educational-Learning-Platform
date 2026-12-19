namespace LearningPlatform.Infrastructure.Persistence.Migrations;

/// <summary>
/// The SQL of <c>Content_VideoStatusSync</c> (L3.2a B2; owner decisions A4, A11 and D1-D4 of 2026-12-19): the Worker's
/// video status synchronization.
/// <list type="bullet">
/// <item><b>Checks</b> (<c>content.video_status_checks</c>): one row per video the Worker has claimed at least once,
/// holding its claim (id and time), its last completed check and its next due time. The table is deliberately outside
/// the EF Core model and no application role has any privilege on it (the OB-61 pattern).</item>
/// <item><b>Claim</b> (<c>content.claim_video_status_checks</c>): at most 10 AwaitingUpload or Processing videos with
/// a provider id, never checked first, then the oldest check; a video is due when it has no row, when its next check
/// time has come, or when its claim's 5-minute lease ended. Candidates are locked with SKIP LOCKED, so overlapping
/// runs take different videos; the claim itself is an INSERT ... ON CONFLICT DO UPDATE whose condition PostgreSQL
/// re-checks on the committed row, so concurrent claims are disjoint even when a snapshot is stale.</item>
/// <item><b>Record</b> (<c>content.record_video_status_check</c>): fenced by the claim id (a lost claim changes
/// nothing). It accepts only Processing, Ready, or Failed with ProviderError or Missing (or no status: checked, nothing
/// changed), applies it through <c>content.record_video_status</c> (the same rules as the API; the Worker has no
/// EXECUTE on that function, decision A4) and, only when the status changed, inserts the
/// <c>content.video_status_changed</c> audit row in the same transaction. The row matches the API's (EfAuditLog):
/// the reservation version as the entity (D4), the API's metadata fields plus the trace id, a null actor and actor
/// role, the run's correlation id. Then the claim is released and the next check is due a minute later.</item>
/// <item><b>Locks:</b> always the video row first, then its check row: the claim locks its candidate videos (FOR NO KEY
/// UPDATE, SKIP LOCKED) before writing their check rows, and the record function locks the video (FOR UPDATE) before
/// its check row; item and version are read without locks. The API locks class, item, then video and never a check
/// row, so no two orders invert.</item>
/// <item><b>Indexes:</b> a partial index on the pending videos the claim scans, and one on the next check time.</item>
/// </list>
/// Every function is SECURITY DEFINER, owned by the schema owner, with <c>search_path</c> pinned to
/// <c>pg_catalog, pg_temp</c>, every name schema-qualified, no dynamic SQL and no EXECUTE for PUBLIC. The PROPOSED
/// Worker grant script gives lp_worker EXECUTE on the claim and record functions only.
/// </summary>
internal static class ContentVideoStatusSyncSql
{
    public const string Up = """
        CREATE TABLE content.video_status_checks (
            video_id uuid NOT NULL,
            claim_id uuid NULL,
            claimed_at timestamp with time zone NULL,
            checked_at timestamp with time zone NULL,
            next_check_at timestamp with time zone NOT NULL,
            CONSTRAINT pk_video_status_checks PRIMARY KEY (video_id),
            CONSTRAINT fk_video_status_checks_videos_video_id FOREIGN KEY (video_id) REFERENCES content.videos (id) ON DELETE RESTRICT,
            CONSTRAINT ck_video_status_checks_claim CHECK ((claim_id IS NULL) = (claimed_at IS NULL))
        );
        CREATE INDEX ix_video_status_checks_next_check_at ON content.video_status_checks (next_check_at);

        -- The videos the claim scans: only the pending ones with a provider id (a small, changing set).
        CREATE INDEX ix_videos_pending_status_changed_at ON content.videos (status_changed_at)
            WHERE status IN ('AwaitingUpload', 'Processing') AND provider_video_id IS NOT NULL;

        -- Worker: claim at most p_limit (1..10) due videos. Due: AwaitingUpload or Processing with a provider id, and no
        -- check row, or a released one whose next check has come, or a claim whose 5-minute lease ended.
        CREATE FUNCTION content.claim_video_status_checks(p_limit integer)
            RETURNS TABLE (video_id uuid, claim_id uuid, provider_video_id text, status text, upload_expires_at timestamp with time zone)
            LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
        #variable_conflict use_column
        DECLARE
            v_now timestamp with time zone := pg_catalog.clock_timestamp();
            v_claim uuid := pg_catalog.gen_random_uuid();
        BEGIN
            IF p_limit IS NULL OR p_limit < 1 OR p_limit > 10 THEN
                RAISE EXCEPTION 'content.claim_video_status_checks: the limit must be 1 to 10' USING ERRCODE = 'invalid_parameter_value';
            END IF;
            RETURN QUERY
            WITH due AS (
                SELECT v.id AS due_id
                  FROM content.videos v
                  LEFT JOIN content.video_status_checks c ON c.video_id = v.id
                 WHERE v.status IN ('AwaitingUpload', 'Processing') AND v.provider_video_id IS NOT NULL
                   AND (c.video_id IS NULL
                        OR (c.claim_id IS NULL AND c.next_check_at <= v_now)
                        OR (c.claim_id IS NOT NULL AND c.claimed_at + interval '5 minutes' <= v_now))
                 ORDER BY c.checked_at ASC NULLS FIRST, v.status_changed_at, v.id
                 LIMIT p_limit
                 FOR NO KEY UPDATE OF v SKIP LOCKED),
            claimed AS (
                INSERT INTO content.video_status_checks AS t (video_id, claim_id, claimed_at, next_check_at)
                SELECT d.due_id, v_claim, v_now, v_now FROM due d
                ON CONFLICT ON CONSTRAINT pk_video_status_checks DO UPDATE
                   SET claim_id = excluded.claim_id, claimed_at = excluded.claimed_at
                 WHERE (t.claim_id IS NULL AND t.next_check_at <= v_now)
                    OR (t.claim_id IS NOT NULL AND t.claimed_at + interval '5 minutes' <= v_now)
                RETURNING t.video_id AS claimed_id, t.claim_id AS claimed_claim)
            SELECT v.id, c.claimed_claim, v.provider_video_id::text, v.status::text, v.upload_expires_at
              FROM claimed c JOIN content.videos v ON v.id = c.claimed_id
             ORDER BY v.id;
        END;
        $fn$;

        -- Worker: the result of one check of a claimed video, fenced by the claim id. A status (Processing, Ready, or
        -- Failed with ProviderError or Missing) is applied through content.record_video_status; when the status changed,
        -- the audit row is inserted in the same transaction. NULL status: checked, nothing to change. Then the claim is
        -- released and the next check is due in a minute. Outcome: Changed, Unchanged or LostClaim.
        CREATE FUNCTION content.record_video_status_check(
            p_video_id uuid, p_claim_id uuid, p_status text, p_size_bytes bigint, p_duration_seconds integer, p_failure text,
            p_at timestamp with time zone, p_correlation_id text, p_trace_id text)
            RETURNS TABLE (outcome text, previous_status text, current_status text, failure_code text)
            LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $fn$
        #variable_conflict use_column
        DECLARE
            v_now timestamp with time zone := pg_catalog.clock_timestamp();
            v_previous text;
            v_current text;
            v_failure text;
        BEGIN
            IF p_video_id IS NULL OR p_claim_id IS NULL OR p_at IS NULL THEN
                RAISE EXCEPTION 'content.record_video_status_check: the video, claim and time are required' USING ERRCODE = 'check_violation';
            END IF;
            IF p_status IS NOT NULL
               AND NOT ((p_status IN ('Processing', 'Ready') AND p_failure IS NULL)
                        OR (p_status = 'Failed' AND p_failure IN ('ProviderError', 'Missing'))) THEN
                RAISE EXCEPTION 'content.record_video_status_check: only Processing, Ready, or Failed (ProviderError, Missing)' USING ERRCODE = 'check_violation';
            END IF;
            IF p_status IS NULL AND (p_failure IS NOT NULL OR p_size_bytes IS NOT NULL OR p_duration_seconds IS NOT NULL) THEN
                RAISE EXCEPTION 'content.record_video_status_check: a check without a status carries no values' USING ERRCODE = 'check_violation';
            END IF;
            IF p_correlation_id IS NOT NULL AND p_correlation_id !~ '^[A-Za-z0-9._-]{1,64}$' THEN
                RAISE EXCEPTION 'content.record_video_status_check: invalid correlation id' USING ERRCODE = 'check_violation';
            END IF;
            IF p_trace_id IS NOT NULL AND p_trace_id !~ '^[0-9a-f]{32}$' THEN
                RAISE EXCEPTION 'content.record_video_status_check: invalid trace id' USING ERRCODE = 'check_violation';
            END IF;

            -- The video first (the lock order of the claim), then fencing: only the holder of the claim records a result.
            PERFORM 1 FROM content.videos v WHERE v.id = p_video_id FOR UPDATE;
            PERFORM 1 FROM content.video_status_checks c
              WHERE c.video_id = p_video_id AND c.claim_id = p_claim_id
              FOR UPDATE;
            IF NOT FOUND THEN
                RETURN QUERY SELECT 'LostClaim'::text, NULL::text, NULL::text, NULL::text;
                RETURN;
            END IF;

            IF p_status IS NULL THEN
                SELECT v.status::text, v.status::text, v.failure_code::text INTO v_previous, v_current, v_failure
                  FROM content.videos v WHERE v.id = p_video_id;
            ELSE
                SELECT r.previous_status, r.current_status, r.failure_code INTO v_previous, v_current, v_failure
                  FROM content.record_video_status(p_video_id, p_status, NULL, NULL, p_size_bytes, p_duration_seconds, p_failure, p_at) r;
            END IF;

            IF v_previous IS DISTINCT FROM v_current THEN
                INSERT INTO audit.audit_logs (id, occurred_at, actor_user_id, actor_role, action, entity_type, entity_id, outcome,
                                              ip_address, user_agent, correlation_id, changes, metadata)
                SELECT pg_catalog.uuidv7(), p_at, NULL, NULL, 'content.video_status_changed', 'content_version', v.version_id::text,
                       'Success', NULL, NULL, p_correlation_id,
                       pg_catalog.jsonb_build_object(
                           'videoId', v.id, 'from', v_previous, 'to', v_current, 'failureCode', v_failure,
                           'sizeBytes', p_size_bytes, 'durationSeconds', p_duration_seconds),
                       pg_catalog.jsonb_build_object(
                           'itemId', i.id, 'classId', i.class_id, 'anchorKind', i.anchor_kind,
                           'anchorId', CASE i.anchor_kind WHEN 'Class' THEN i.class_id WHEN 'Subject' THEN i.subject_id
                                                          WHEN 'Chapter' THEN i.chapter_id WHEN 'Topic' THEN i.topic_id
                                                          ELSE i.subtopic_id END,
                           'contentType', i.content_type, 'versionNumber', ver.number)
                       || CASE WHEN p_trace_id IS NULL THEN '{}'::jsonb ELSE pg_catalog.jsonb_build_object('traceId', p_trace_id) END
                  FROM content.videos v
                  JOIN content.versions ver ON ver.id = v.version_id
                  JOIN content.items i ON i.id = v.item_id
                 WHERE v.id = p_video_id;
                IF NOT FOUND THEN
                    RAISE EXCEPTION 'content.record_video_status_check: the video''s version or item is missing' USING ERRCODE = 'no_data_found';
                END IF;
            END IF;

            UPDATE content.video_status_checks c
               SET claim_id = NULL, claimed_at = NULL, checked_at = v_now, next_check_at = v_now + interval '1 minute'
             WHERE c.video_id = p_video_id;
            RETURN QUERY SELECT CASE WHEN v_previous IS DISTINCT FROM v_current THEN 'Changed' ELSE 'Unchanged' END,
                                v_previous, v_current, v_failure;
        END;
        $fn$;

        REVOKE ALL ON FUNCTION content.claim_video_status_checks(integer) FROM PUBLIC;
        REVOKE ALL ON FUNCTION content.record_video_status_check(uuid, uuid, text, bigint, integer, text, timestamptz, text, text) FROM PUBLIC;
        """;

    public const string Down = """
        DROP FUNCTION content.record_video_status_check(uuid, uuid, text, bigint, integer, text, timestamptz, text, text);
        DROP FUNCTION content.claim_video_status_checks(integer);
        DROP INDEX content.ix_videos_pending_status_changed_at;
        DROP TABLE content.video_status_checks;
        """;
}
