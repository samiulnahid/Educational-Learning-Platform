namespace LearningPlatform.Infrastructure.Persistence.Migrations;

/// <summary>
/// The SQL part of <c>Content_Assets</c> (OB-61): a version's files change only while the version is a Draft (like its
/// translations), and an asset row is never updated (its file, size and digest are fixed at upload). Violations raise
/// SQLSTATE 23514 (check_violation), so the whole transaction rolls back.
/// </summary>
internal static class ContentAssetsSql
{
    public const string Up = """
        CREATE FUNCTION content.version_assets_require_draft() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            target uuid;
            version_state text;
        BEGIN
            IF TG_OP = 'UPDATE' THEN
                RAISE EXCEPTION 'content.version_assets: an asset is immutable' USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP = 'DELETE' THEN
                target := OLD.version_id;
            ELSE
                target := NEW.version_id;
            END IF;
            -- FOR SHARE waits for a concurrent submit of the version and then sees its committed state.
            SELECT state INTO version_state FROM content.versions WHERE id = target FOR SHARE;
            IF version_state IS DISTINCT FROM 'Draft' THEN
                RAISE EXCEPTION 'content.version_assets: files change only while the version is a Draft' USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP = 'DELETE' THEN
                RETURN OLD;
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_version_assets_require_draft BEFORE INSERT OR UPDATE OR DELETE ON content.version_assets
            FOR EACH ROW EXECUTE FUNCTION content.version_assets_require_draft();
        """;

    public const string Down = """
        DROP TRIGGER trg_version_assets_require_draft ON content.version_assets;
        DROP FUNCTION content.version_assets_require_draft();
        """;
}
