namespace LearningPlatform.Infrastructure.Persistence.Migrations;

/// <summary>
/// The SQL part of <c>Content_Preview</c> (C.2): the item update trigger of <c>Content_Initial</c> also lets the
/// free-preview designation (<c>is_preview</c>) change. Everything else is unchanged: the anchor, class, type and
/// creation stay immutable and an Archived item stays final (so its designation can no longer change either).
/// <see cref="Down"/> restores the original function exactly.
/// </summary>
internal static class ContentPreviewSql
{
    public const string Up = """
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
        """;

    public const string Down = """
        CREATE OR REPLACE FUNCTION content.items_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            -- The anchor, class, type and creation are immutable.
            IF (to_jsonb(NEW) - ARRAY['status', 'published_version_id', 'archived_by', 'archived_at'])
               IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['status', 'published_version_id', 'archived_by', 'archived_at']) THEN
                RAISE EXCEPTION 'content.items: only the status, the published pointer and the archive fields can change' USING ERRCODE = 'check_violation';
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
        """;
}
