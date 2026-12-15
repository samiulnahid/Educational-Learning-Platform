namespace LearningPlatform.Infrastructure.Persistence.Migrations;

/// <summary>
/// The SQL part of <c>Content_CqQuestions</c> (L6.2): the cross-row and cross-table invariants EF Core cannot model.
/// Violations raise SQLSTATE 23514 (check_violation) with a message naming the rule.
/// <list type="bullet">
/// <item>CQ rows (parts, prompts, answers) exist only for CqQuestion items and change only while their version is a
/// Draft; a version is submitted only with a complete CQ (1–10 parts at positions 1..n, each with a prompt and a model
/// answer in the required language). So a submitted version's model answers and marks never change.</item>
/// <item><c>content.question_details</c> (difficulty and tags) now also holds CqQuestion versions; every other L4
/// question table stays McqQuestion-only.</item>
/// <item>Nothing is truncated.</item>
/// </list>
/// </summary>
internal static class ContentCqQuestionsSql
{
    public const string Up = """
        -- ---- L4 question rows: question_details also for CqQuestion items --------------------------------------------
        CREATE OR REPLACE FUNCTION content.question_rows_require_draft() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            target uuid;
            version_state text;
            item_type text;
        BEGIN
            IF TG_OP = 'DELETE' THEN
                target := OLD.version_id;
            ELSE
                target := NEW.version_id;
            END IF;
            IF TG_OP = 'UPDATE' AND NEW.version_id IS DISTINCT FROM OLD.version_id THEN
                RAISE EXCEPTION '%.%: the version of a question row is immutable', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            -- FOR SHARE waits for a concurrent submit of the version and then sees its committed state.
            SELECT v.state, i.content_type INTO version_state, item_type
            FROM content.versions v JOIN content.items i ON i.id = v.item_id WHERE v.id = target FOR SHARE OF v;
            IF version_state IS DISTINCT FROM 'Draft' THEN
                RAISE EXCEPTION '%.%: question rows change only while the version is a Draft', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP <> 'DELETE' AND item_type IS DISTINCT FROM 'McqQuestion'
               AND NOT (TG_TABLE_NAME = 'question_details' AND item_type = 'CqQuestion') THEN
                RAISE EXCEPTION '%.%: question rows belong to McqQuestion items only (details also to CqQuestion items)', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP = 'DELETE' THEN
                RETURN OLD;
            END IF;
            RETURN NEW;
        END;
        $$;

        -- ---- L6.2: CQ rows -------------------------------------------------------------------------------------------
        CREATE FUNCTION content.cq_rows_require_draft() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            target uuid;
            version_state text;
            item_type text;
        BEGIN
            IF TG_OP = 'DELETE' THEN
                target := OLD.version_id;
            ELSE
                target := NEW.version_id;
            END IF;
            IF TG_OP = 'UPDATE' AND NEW.version_id IS DISTINCT FROM OLD.version_id THEN
                RAISE EXCEPTION '%.%: the version of a CQ row is immutable', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            -- FOR SHARE waits for a concurrent submit of the version and then sees its committed state.
            SELECT v.state, i.content_type INTO version_state, item_type
            FROM content.versions v JOIN content.items i ON i.id = v.item_id WHERE v.id = target FOR SHARE OF v;
            IF version_state IS DISTINCT FROM 'Draft' THEN
                RAISE EXCEPTION '%.%: CQ rows change only while the version is a Draft', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP <> 'DELETE' AND item_type IS DISTINCT FROM 'CqQuestion' THEN
                RAISE EXCEPTION '%.%: CQ rows belong to CqQuestion items only', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP = 'DELETE' THEN
                RETURN OLD;
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_cq_parts_require_draft BEFORE INSERT OR UPDATE OR DELETE ON content.cq_parts
            FOR EACH ROW EXECUTE FUNCTION content.cq_rows_require_draft();
        CREATE TRIGGER trg_cq_part_prompts_require_draft BEFORE INSERT OR UPDATE OR DELETE ON content.cq_part_prompts
            FOR EACH ROW EXECUTE FUNCTION content.cq_rows_require_draft();
        CREATE TRIGGER trg_cq_part_answers_require_draft BEFORE INSERT OR UPDATE OR DELETE ON content.cq_part_answers
            FOR EACH ROW EXECUTE FUNCTION content.cq_rows_require_draft();
        CREATE TRIGGER trg_cq_parts_no_truncate BEFORE TRUNCATE ON content.cq_parts FOR EACH STATEMENT EXECUTE FUNCTION content.reject_change();
        CREATE TRIGGER trg_cq_part_prompts_no_truncate BEFORE TRUNCATE ON content.cq_part_prompts FOR EACH STATEMENT EXECUTE FUNCTION content.reject_change();
        CREATE TRIGGER trg_cq_part_answers_no_truncate BEFORE TRUNCATE ON content.cq_part_answers FOR EACH STATEMENT EXECUTE FUNCTION content.reject_change();

        -- A CQ is submitted complete (the application checks the same first).
        CREATE FUNCTION content.versions_cq_question_complete() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            part_count int;
            max_position int;
        BEGIN
            IF (SELECT i.content_type FROM content.items i WHERE i.id = NEW.item_id) = 'CqQuestion' THEN
                SELECT count(*), coalesce(max(p.position), 0) INTO part_count, max_position
                FROM content.cq_parts p WHERE p.version_id = NEW.id;
                IF NOT EXISTS (SELECT 1 FROM content.question_details d WHERE d.version_id = NEW.id)
                   OR part_count < 1 OR part_count > 10 OR max_position <> part_count
                   OR EXISTS (SELECT 1 FROM content.cq_parts p WHERE p.version_id = NEW.id AND (
                        NOT EXISTS (SELECT 1 FROM content.cq_part_prompts t
                                    WHERE t.part_id = p.id AND t.language_code = NEW.required_language_code)
                        OR NOT EXISTS (SELECT 1 FROM content.cq_part_answers a
                                       WHERE a.part_id = p.id AND a.language_code = NEW.required_language_code AND a.model_answer IS NOT NULL))) THEN
                    RAISE EXCEPTION 'content.versions: a CQ is submitted with 1-10 parts, each with a prompt and a model answer in the required language' USING ERRCODE = 'check_violation';
                END IF;
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_versions_cq_question_complete BEFORE UPDATE ON content.versions
            FOR EACH ROW WHEN (OLD.state = 'Draft' AND NEW.state = 'Submitted') EXECUTE FUNCTION content.versions_cq_question_complete();
        """;

    public const string DownGuard = """
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM content.items WHERE content_type = 'CqQuestion') THEN
                RAISE EXCEPTION 'Content_CqQuestions cannot be rolled back: CQ questions exist (they are never deleted)' USING ERRCODE = 'check_violation';
            END IF;
        END;
        $$;
        """;

    public const string Down = """
        DROP TRIGGER trg_versions_cq_question_complete ON content.versions;
        DROP FUNCTION content.versions_cq_question_complete();
        DROP TRIGGER trg_cq_parts_require_draft ON content.cq_parts;
        DROP TRIGGER trg_cq_part_prompts_require_draft ON content.cq_part_prompts;
        DROP TRIGGER trg_cq_part_answers_require_draft ON content.cq_part_answers;
        DROP TRIGGER trg_cq_parts_no_truncate ON content.cq_parts;
        DROP TRIGGER trg_cq_part_prompts_no_truncate ON content.cq_part_prompts;
        DROP TRIGGER trg_cq_part_answers_no_truncate ON content.cq_part_answers;
        DROP FUNCTION content.cq_rows_require_draft();

        -- The L4 function as Assessment_QuestionBank created it (question rows for McqQuestion items only).
        CREATE OR REPLACE FUNCTION content.question_rows_require_draft() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            target uuid;
            version_state text;
            item_type text;
        BEGIN
            IF TG_OP = 'DELETE' THEN
                target := OLD.version_id;
            ELSE
                target := NEW.version_id;
            END IF;
            IF TG_OP = 'UPDATE' AND NEW.version_id IS DISTINCT FROM OLD.version_id THEN
                RAISE EXCEPTION '%.%: the version of a question row is immutable', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            -- FOR SHARE waits for a concurrent submit of the version and then sees its committed state.
            SELECT v.state, i.content_type INTO version_state, item_type
            FROM content.versions v JOIN content.items i ON i.id = v.item_id WHERE v.id = target FOR SHARE OF v;
            IF version_state IS DISTINCT FROM 'Draft' THEN
                RAISE EXCEPTION '%.%: question rows change only while the version is a Draft', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP <> 'DELETE' AND item_type IS DISTINCT FROM 'McqQuestion' THEN
                RAISE EXCEPTION '%.%: question rows belong to McqQuestion items only', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP = 'DELETE' THEN
                RETURN OLD;
            END IF;
            RETURN NEW;
        END;
        $$;
        """;
}
