namespace LearningPlatform.Infrastructure.Persistence.Migrations;

/// <summary>
/// The SQL part of <c>Content_LessonStructure</c> (L2.1; owner decisions A and B, 2026-12-17).
/// <list type="bullet">
/// <item><b>Lesson kind</b> (<c>content.versions.kind</c>): every TextNote version has one, a question version never
/// (insert trigger: it needs the item's content type); a new version starts with its source's kind (given or
/// defaulted); it changes only while the version is a Draft, and never between set and unset (update trigger).
/// Existing TextNote versions become <c>Note</c>: the one backfill runs while the version update function allows that
/// change only (the migration holds the table lock from adding the column), because the final function refuses any
/// change to a submitted version. No <c>ALTER TABLE</c> follows a backfill: the deferred consistency triggers leave
/// pending events that PostgreSQL would refuse it for.</item>
/// <item><b>Order</b> (<c>content.items.sort_order</c>): the insert trigger puts a new item after the last item of its
/// anchor (the class lock serializes the content writes of a class); the item update trigger lets it change (an
/// Archived item stays final). Existing Active items are numbered per anchor by creation; Archived items keep 0
/// (they are never ordered or shown).</item>
/// </list>
/// <see cref="DownGuard"/> refuses a rollback that would lose authored kinds or a custom order; <see cref="Down"/> restores the
/// functions exactly as they were (Content_Initial, and Content_Preview for the item update function).
/// </summary>
internal static class ContentLessonStructureSql
{
    public const string Up = """
        -- ---- Items: order ------------------------------------------------------------------------------------------
        CREATE OR REPLACE FUNCTION content.items_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW.status <> 'Active' OR NEW.published_version_id IS NOT NULL THEN
                RAISE EXCEPTION 'content.items: a new item is Active and unpublished' USING ERRCODE = 'check_violation';
            END IF;
            IF content.anchor_class_id(NEW.anchor_kind, NEW.subject_id, NEW.chapter_id, NEW.topic_id, NEW.subtopic_id, NEW.class_id)
                IS DISTINCT FROM NEW.class_id THEN
                RAISE EXCEPTION 'content.items: class_id must be the class of an existing, non-deleted anchor' USING ERRCODE = 'check_violation';
            END IF;
            -- L2.1: a new item goes after the last item of its anchor.
            IF NEW.sort_order IS NULL THEN
                SELECT COALESCE(max(i.sort_order), 0) + 1 INTO NEW.sort_order
                  FROM content.items i
                 WHERE i.anchor_kind = NEW.anchor_kind AND i.class_id = NEW.class_id
                   AND i.subject_id IS NOT DISTINCT FROM NEW.subject_id AND i.chapter_id IS NOT DISTINCT FROM NEW.chapter_id
                   AND i.topic_id IS NOT DISTINCT FROM NEW.topic_id AND i.subtopic_id IS NOT DISTINCT FROM NEW.subtopic_id;
            END IF;
            RETURN NEW;
        END;
        $$;

        CREATE OR REPLACE FUNCTION content.items_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            -- The anchor, class, type and creation are immutable (C.2: the free-preview designation may change too;
            -- L2.1: and the position).
            IF (to_jsonb(NEW) - ARRAY['status', 'published_version_id', 'archived_by', 'archived_at', 'is_preview', 'sort_order'])
               IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['status', 'published_version_id', 'archived_by', 'archived_at', 'is_preview', 'sort_order']) THEN
                RAISE EXCEPTION 'content.items: only the status, the published pointer, the archive fields, the preview designation and the position can change' USING ERRCODE = 'check_violation';
            END IF;
            -- Archived is final.
            IF OLD.status = 'Archived' AND NEW IS DISTINCT FROM OLD THEN
                RAISE EXCEPTION 'content.items: an Archived item is final' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.status = 'Archived' AND OLD.status = 'Active' AND NEW.published_version_id IS DISTINCT FROM OLD.published_version_id THEN
                RAISE EXCEPTION 'content.items: archiving does not move the published pointer' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.status = 'Active' AND (NEW.archived_by IS DISTINCT FROM OLD.archived_by OR NEW.archived_at IS DISTINCT FROM OLD.archived_at) THEN
                RAISE EXCEPTION 'content.items: the archive fields are set only by archiving' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;

        -- From now on the insert trigger sets the position: an insert never names it. (Before the backfill: an ALTER TABLE
        -- after it would meet the pending events of the deferred consistency trigger.)
        ALTER TABLE content.items ALTER COLUMN sort_order DROP DEFAULT;
        UPDATE content.items i SET sort_order = o.position
          FROM (SELECT id, row_number() OVER (PARTITION BY anchor_kind, class_id, subject_id, chapter_id, topic_id, subtopic_id
                                              ORDER BY created_at, id) AS position
                  FROM content.items WHERE status = 'Active') o
         WHERE i.id = o.id;

        -- ---- Versions: lesson kind -------------------------------------------------------------------------------
        CREATE OR REPLACE FUNCTION content.versions_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            item_status text;
            item_type text;
            source_kind text;
        BEGIN
            IF NEW.state <> 'Draft' THEN
                RAISE EXCEPTION 'content.versions: a new version is a Draft' USING ERRCODE = 'check_violation';
            END IF;
            -- FOR SHARE waits for a concurrent archive of the item and then sees its committed status.
            SELECT status, content_type INTO item_status, item_type FROM content.items WHERE id = NEW.item_id FOR SHARE;
            IF item_status IS DISTINCT FROM 'Active' THEN
                RAISE EXCEPTION 'content.versions: versions are added only to an Active item' USING ERRCODE = 'check_violation';
            END IF;
            -- L2.1: every lesson version has a kind, a question version never; a new version starts with its source's kind.
            IF item_type = 'TextNote' THEN
                IF NEW.source_version_id IS NOT NULL THEN
                    SELECT v.kind INTO source_kind FROM content.versions v WHERE v.id = NEW.source_version_id AND v.item_id = NEW.item_id;
                    IF NEW.kind IS NULL THEN
                        NEW.kind := source_kind;
                    ELSIF NEW.kind IS DISTINCT FROM source_kind THEN
                        RAISE EXCEPTION 'content.versions: a new version starts with the kind of its source version' USING ERRCODE = 'check_violation';
                    END IF;
                END IF;
                NEW.kind := COALESCE(NEW.kind, 'Note');
            ELSIF NEW.kind IS NOT NULL THEN
                RAISE EXCEPTION 'content.versions: only a TextNote version has a kind' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;

        -- Existing lessons are Notes. The update function refuses any change to a submitted version, so for this one
        -- statement it allows exactly this backfill and nothing else (the migration holds the table lock).
        CREATE OR REPLACE FUNCTION content.versions_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF OLD.kind IS NULL AND NEW.kind = 'Note' AND (to_jsonb(NEW) - 'kind') = (to_jsonb(OLD) - 'kind') THEN
                RETURN NEW;
            END IF;
            RAISE EXCEPTION 'content.versions: only the Content_LessonStructure backfill may change a version now' USING ERRCODE = 'check_violation';
        END;
        $$;
        UPDATE content.versions v SET kind = 'Note'
          FROM content.items i
         WHERE i.id = v.item_id AND i.content_type = 'TextNote' AND v.kind IS NULL;

        CREATE OR REPLACE FUNCTION content.versions_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            allowed text[];
        BEGIN
            allowed := CASE OLD.state || '>' || NEW.state
                -- A Draft's row is rewritten when its translations change, so its xmin token moves; L2.1: and its kind
                -- may change, only here (every other transition keeps it).
                WHEN 'Draft>Draft' THEN ARRAY['kind']
                WHEN 'Draft>Submitted' THEN ARRAY['submitted_at', 'required_language_code']
                WHEN 'Draft>Archived' THEN ARRAY['archived_by', 'archived_at']
                WHEN 'Retracted>Archived' THEN ARRAY['archived_by', 'archived_at']
                WHEN 'Submitted>Retracted' THEN ARRAY['retracted_at']
                WHEN 'Submitted>RevisionRequested' THEN ARRAY['revision_decision_id']
                WHEN 'Submitted>Published' THEN ARRAY['published_at', 'approval_decision_id']
                WHEN 'Published>Superseded' THEN ARRAY['superseded_at']
                WHEN 'Published>Withdrawn' THEN ARRAY['withdrawn_by', 'withdrawn_at', 'withdrawal_reason_category', 'withdrawal_reason']
                WHEN 'Superseded>Published' THEN ARRAY['published_at', 'restore_decision_id']
                ELSE NULL
            END;
            IF allowed IS NULL THEN
                RAISE EXCEPTION 'content.versions: transition % -> % is not allowed', OLD.state, NEW.state USING ERRCODE = 'check_violation';
            END IF;
            -- Every other column (the author, the item, the number, the content snapshot and the write-once references)
            -- keeps its value; a submitted version is never edited (G7).
            IF (to_jsonb(NEW) - (allowed || ARRAY['state'])) IS DISTINCT FROM (to_jsonb(OLD) - (allowed || ARRAY['state'])) THEN
                RAISE EXCEPTION 'content.versions: transition % -> % may change only %', OLD.state, NEW.state, allowed USING ERRCODE = 'check_violation';
            END IF;
            -- L2.1: a lesson keeps a kind and a question never gets one (the item's content type never changes).
            IF (NEW.kind IS NULL) <> (OLD.kind IS NULL) THEN
                RAISE EXCEPTION 'content.versions: a kind is never set on or removed from a version' USING ERRCODE = 'check_violation';
            END IF;
            -- Write-once references and timestamps (a restore keeps the approval and sets a new restore decision).
            IF OLD.approval_decision_id IS NOT NULL AND NEW.approval_decision_id IS DISTINCT FROM OLD.approval_decision_id
               OR OLD.revision_decision_id IS NOT NULL AND NEW.revision_decision_id IS DISTINCT FROM OLD.revision_decision_id
               OR OLD.submitted_at IS NOT NULL AND NEW.submitted_at IS DISTINCT FROM OLD.submitted_at
               OR OLD.required_language_code IS NOT NULL AND NEW.required_language_code IS DISTINCT FROM OLD.required_language_code
               OR NEW.state = 'Published' AND OLD.state = 'Superseded' AND NEW.restore_decision_id IS NOT DISTINCT FROM OLD.restore_decision_id THEN
                RAISE EXCEPTION 'content.versions: write-once fields cannot change' USING ERRCODE = 'check_violation';
            END IF;
            -- The author archives their own version.
            IF NEW.state = 'Archived' AND NEW.archived_by IS DISTINCT FROM NEW.author_id THEN
                RAISE EXCEPTION 'content.versions: only the author archives a version' USING ERRCODE = 'check_violation';
            END IF;
            -- C1: a version is submitted only with a translation in its required language.
            IF NEW.state = 'Submitted' AND NOT EXISTS (
                SELECT 1 FROM content.text_note_translations t WHERE t.version_id = NEW.id AND t.language_code = NEW.required_language_code) THEN
                RAISE EXCEPTION 'content.versions: a version is submitted with a translation in its required language' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;

        """;

    /// <summary>
    /// Run first in Down: a rollback would drop authored lesson kinds and the authors' order, so it is refused while a
    /// kind other than Note exists or while any anchor's Active items are not in creation order (the order the backfill
    /// and the insert trigger give; only a reorder changes it). The relative order is compared, not the numbers, so the
    /// gaps an archive leaves do not count as a custom order.
    /// </summary>
    public const string DownGuard = """
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM content.versions WHERE kind IS NOT NULL AND kind <> 'Note') THEN
                RAISE EXCEPTION 'Content_LessonStructure cannot be rolled back: lesson kinds other than Note exist' USING ERRCODE = 'check_violation';
            END IF;
            IF EXISTS (
                SELECT 1
                  FROM (SELECT row_number() OVER (PARTITION BY anchor_kind, class_id, subject_id, chapter_id, topic_id, subtopic_id
                                                  ORDER BY sort_order, created_at, id) AS by_position,
                               row_number() OVER (PARTITION BY anchor_kind, class_id, subject_id, chapter_id, topic_id, subtopic_id
                                                  ORDER BY created_at, id) AS by_creation
                          FROM content.items WHERE status = 'Active') o
                 WHERE o.by_position <> o.by_creation) THEN
                RAISE EXCEPTION 'Content_LessonStructure cannot be rolled back: a custom lesson order exists' USING ERRCODE = 'check_violation';
            END IF;
        END;
        $$;
        """;

    public const string Down = """
        CREATE OR REPLACE FUNCTION content.versions_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            allowed text[];
        BEGIN
            allowed := CASE OLD.state || '>' || NEW.state
                -- A Draft's row is rewritten without changes when its translations change, so its xmin token moves.
                WHEN 'Draft>Draft' THEN ARRAY[]::text[]
                WHEN 'Draft>Submitted' THEN ARRAY['submitted_at', 'required_language_code']
                WHEN 'Draft>Archived' THEN ARRAY['archived_by', 'archived_at']
                WHEN 'Retracted>Archived' THEN ARRAY['archived_by', 'archived_at']
                WHEN 'Submitted>Retracted' THEN ARRAY['retracted_at']
                WHEN 'Submitted>RevisionRequested' THEN ARRAY['revision_decision_id']
                WHEN 'Submitted>Published' THEN ARRAY['published_at', 'approval_decision_id']
                WHEN 'Published>Superseded' THEN ARRAY['superseded_at']
                WHEN 'Published>Withdrawn' THEN ARRAY['withdrawn_by', 'withdrawn_at', 'withdrawal_reason_category', 'withdrawal_reason']
                WHEN 'Superseded>Published' THEN ARRAY['published_at', 'restore_decision_id']
                ELSE NULL
            END;
            IF allowed IS NULL THEN
                RAISE EXCEPTION 'content.versions: transition % -> % is not allowed', OLD.state, NEW.state USING ERRCODE = 'check_violation';
            END IF;
            -- Every other column (the author, the item, the number, the content snapshot and the write-once references)
            -- keeps its value; a submitted version is never edited (G7).
            IF (to_jsonb(NEW) - (allowed || ARRAY['state'])) IS DISTINCT FROM (to_jsonb(OLD) - (allowed || ARRAY['state'])) THEN
                RAISE EXCEPTION 'content.versions: transition % -> % may change only %', OLD.state, NEW.state, allowed USING ERRCODE = 'check_violation';
            END IF;
            -- Write-once references and timestamps (a restore keeps the approval and sets a new restore decision).
            IF OLD.approval_decision_id IS NOT NULL AND NEW.approval_decision_id IS DISTINCT FROM OLD.approval_decision_id
               OR OLD.revision_decision_id IS NOT NULL AND NEW.revision_decision_id IS DISTINCT FROM OLD.revision_decision_id
               OR OLD.submitted_at IS NOT NULL AND NEW.submitted_at IS DISTINCT FROM OLD.submitted_at
               OR OLD.required_language_code IS NOT NULL AND NEW.required_language_code IS DISTINCT FROM OLD.required_language_code
               OR NEW.state = 'Published' AND OLD.state = 'Superseded' AND NEW.restore_decision_id IS NOT DISTINCT FROM OLD.restore_decision_id THEN
                RAISE EXCEPTION 'content.versions: write-once fields cannot change' USING ERRCODE = 'check_violation';
            END IF;
            -- The author archives their own version.
            IF NEW.state = 'Archived' AND NEW.archived_by IS DISTINCT FROM NEW.author_id THEN
                RAISE EXCEPTION 'content.versions: only the author archives a version' USING ERRCODE = 'check_violation';
            END IF;
            -- C1: a version is submitted only with a translation in its required language.
            IF NEW.state = 'Submitted' AND NOT EXISTS (
                SELECT 1 FROM content.text_note_translations t WHERE t.version_id = NEW.id AND t.language_code = NEW.required_language_code) THEN
                RAISE EXCEPTION 'content.versions: a version is submitted with a translation in its required language' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;

        CREATE OR REPLACE FUNCTION content.versions_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            item_status text;
        BEGIN
            IF NEW.state <> 'Draft' THEN
                RAISE EXCEPTION 'content.versions: a new version is a Draft' USING ERRCODE = 'check_violation';
            END IF;
            -- FOR SHARE waits for a concurrent archive of the item and then sees its committed status.
            SELECT status INTO item_status FROM content.items WHERE id = NEW.item_id FOR SHARE;
            IF item_status IS DISTINCT FROM 'Active' THEN
                RAISE EXCEPTION 'content.versions: versions are added only to an Active item' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;

        CREATE OR REPLACE FUNCTION content.items_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            -- The anchor, class, type and creation are immutable (C.2: the free-preview designation may change too).
            IF (to_jsonb(NEW) - ARRAY['status', 'published_version_id', 'archived_by', 'archived_at', 'is_preview'])
               IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['status', 'published_version_id', 'archived_by', 'archived_at', 'is_preview']) THEN
                RAISE EXCEPTION 'content.items: only the status, the published pointer, the archive fields and the preview designation can change' USING ERRCODE = 'check_violation';
            END IF;
            -- Archived is final.
            IF OLD.status = 'Archived' AND NEW IS DISTINCT FROM OLD THEN
                RAISE EXCEPTION 'content.items: an Archived item is final' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.status = 'Archived' AND OLD.status = 'Active' AND NEW.published_version_id IS DISTINCT FROM OLD.published_version_id THEN
                RAISE EXCEPTION 'content.items: archiving does not move the published pointer' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.status = 'Active' AND (NEW.archived_by IS DISTINCT FROM OLD.archived_by OR NEW.archived_at IS DISTINCT FROM OLD.archived_at) THEN
                RAISE EXCEPTION 'content.items: the archive fields are set only by archiving' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;

        CREATE OR REPLACE FUNCTION content.items_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW.status <> 'Active' OR NEW.published_version_id IS NOT NULL THEN
                RAISE EXCEPTION 'content.items: a new item is Active and unpublished' USING ERRCODE = 'check_violation';
            END IF;
            IF content.anchor_class_id(NEW.anchor_kind, NEW.subject_id, NEW.chapter_id, NEW.topic_id, NEW.subtopic_id, NEW.class_id)
                IS DISTINCT FROM NEW.class_id THEN
                RAISE EXCEPTION 'content.items: class_id must be the class of an existing, non-deleted anchor' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        """;
}
