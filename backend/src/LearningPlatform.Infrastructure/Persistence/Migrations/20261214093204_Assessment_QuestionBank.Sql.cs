namespace LearningPlatform.Infrastructure.Persistence.Migrations;

/// <summary>
/// The SQL part of <c>Assessment_QuestionBank</c> (L4/L5): the cross-row and cross-table invariants EF Core cannot
/// model. Violations raise SQLSTATE 23514 (check_violation) with a message naming the rule.
/// <list type="bullet">
/// <item>Question rows (details, options, option texts, explanations) exist only for McqQuestion items and change only
/// while their version is a Draft; a version is submitted only with a complete question (2–8 options, one correct at
/// least, every option text in the required language). So a submitted version's key never changes (OB-42).</item>
/// <item>A quiz's class is its anchor's class; its texts and rules change only while it is a Draft; the status changes
/// are whitelisted; Archived is final; only a Published quiz is a preview; its publisher is assigned only by publishing,
/// is never its author (<c>ck_quizzes_publisher_not_author</c>, reviewer ≠ author) and is held exactly while the quiz is
/// Published (cleared by unpublish and archive); nothing is deleted.</item>
/// <item>An attempt starts InProgress on a Published quiz of its class; its questions pin a Published McqQuestion
/// version of the same class with a permutation of that version's options; each answer is written once, only while the
/// attempt is InProgress; it is submitted once, with every question answered and the matching correct count; a
/// Submitted attempt is final; nothing is deleted.</item>
/// </list>
/// </summary>
internal static class AssessmentQuestionBankSql
{
    public const string Up = """
        -- ---- L4: question rows -------------------------------------------------------------------------------------
        CREATE FUNCTION content.question_rows_require_draft() RETURNS trigger LANGUAGE plpgsql AS $$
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
        CREATE TRIGGER trg_question_details_require_draft BEFORE INSERT OR UPDATE OR DELETE ON content.question_details
            FOR EACH ROW EXECUTE FUNCTION content.question_rows_require_draft();
        CREATE TRIGGER trg_question_options_require_draft BEFORE INSERT OR UPDATE OR DELETE ON content.question_options
            FOR EACH ROW EXECUTE FUNCTION content.question_rows_require_draft();
        CREATE TRIGGER trg_question_option_translations_require_draft BEFORE INSERT OR UPDATE OR DELETE ON content.question_option_translations
            FOR EACH ROW EXECUTE FUNCTION content.question_rows_require_draft();
        CREATE TRIGGER trg_question_explanations_require_draft BEFORE INSERT OR UPDATE OR DELETE ON content.question_explanations
            FOR EACH ROW EXECUTE FUNCTION content.question_rows_require_draft();
        CREATE TRIGGER trg_question_details_no_truncate BEFORE TRUNCATE ON content.question_details FOR EACH STATEMENT EXECUTE FUNCTION content.reject_change();
        CREATE TRIGGER trg_question_options_no_truncate BEFORE TRUNCATE ON content.question_options FOR EACH STATEMENT EXECUTE FUNCTION content.reject_change();
        CREATE TRIGGER trg_question_option_translations_no_truncate BEFORE TRUNCATE ON content.question_option_translations FOR EACH STATEMENT EXECUTE FUNCTION content.reject_change();
        CREATE TRIGGER trg_question_explanations_no_truncate BEFORE TRUNCATE ON content.question_explanations FOR EACH STATEMENT EXECUTE FUNCTION content.reject_change();

        -- A question is submitted complete (the application checks the same first).
        CREATE FUNCTION content.versions_question_complete() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            option_count int;
            correct_count int;
        BEGIN
            IF (SELECT i.content_type FROM content.items i WHERE i.id = NEW.item_id) = 'McqQuestion' THEN
                SELECT count(*), count(*) FILTER (WHERE o.is_correct) INTO option_count, correct_count
                FROM content.question_options o WHERE o.version_id = NEW.id;
                IF NOT EXISTS (SELECT 1 FROM content.question_details d WHERE d.version_id = NEW.id)
                   OR option_count < 2 OR option_count > 8 OR correct_count < 1
                   OR EXISTS (SELECT 1 FROM content.question_options o WHERE o.version_id = NEW.id AND NOT EXISTS (
                        SELECT 1 FROM content.question_option_translations t
                        WHERE t.option_id = o.id AND t.language_code = NEW.required_language_code)) THEN
                    RAISE EXCEPTION 'content.versions: a question is submitted with 2-8 options, one correct at least, every option in the required language' USING ERRCODE = 'check_violation';
                END IF;
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_versions_question_complete BEFORE UPDATE ON content.versions
            FOR EACH ROW WHEN (OLD.state = 'Draft' AND NEW.state = 'Submitted') EXECUTE FUNCTION content.versions_question_complete();

        -- ---- L5: quizzes -------------------------------------------------------------------------------------------
        CREATE FUNCTION assessment.reject_change() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'assessment: % on %.% is not allowed', TG_OP, TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
        END;
        $$;
        CREATE TRIGGER trg_quizzes_no_delete BEFORE DELETE ON assessment.quizzes FOR EACH ROW EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_quizzes_no_truncate BEFORE TRUNCATE ON assessment.quizzes FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_quiz_translations_no_truncate BEFORE TRUNCATE ON assessment.quiz_translations FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_quiz_rules_no_truncate BEFORE TRUNCATE ON assessment.quiz_rules FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_quiz_attempts_no_delete BEFORE DELETE ON assessment.quiz_attempts FOR EACH ROW EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_quiz_attempts_no_truncate BEFORE TRUNCATE ON assessment.quiz_attempts FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_attempt_questions_no_delete BEFORE DELETE ON assessment.attempt_questions FOR EACH ROW EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_attempt_questions_no_truncate BEFORE TRUNCATE ON assessment.attempt_questions FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();

        -- Only a Published quiz is a free preview.
        ALTER TABLE assessment.quizzes ADD CONSTRAINT ck_quizzes_preview_published CHECK (NOT is_preview OR status = 'Published');

        CREATE FUNCTION assessment.quizzes_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW.status <> 'Draft' OR NEW.is_preview OR NEW.published_at IS NOT NULL OR NEW.published_by IS NOT NULL OR NEW.archived_at IS NOT NULL THEN
                RAISE EXCEPTION 'assessment.quizzes: a new quiz is an unpublished Draft' USING ERRCODE = 'check_violation';
            END IF;
            IF content.anchor_class_id(NEW.anchor_kind, NEW.subject_id, NEW.chapter_id, NEW.topic_id, NEW.subtopic_id, NEW.class_id)
                IS DISTINCT FROM NEW.class_id THEN
                RAISE EXCEPTION 'assessment.quizzes: class_id must be the class of an existing, non-deleted anchor' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_quizzes_before_insert BEFORE INSERT ON assessment.quizzes FOR EACH ROW EXECUTE FUNCTION assessment.quizzes_before_insert();

        CREATE FUNCTION assessment.quizzes_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF (to_jsonb(NEW) - ARRAY['status', 'is_preview', 'updated_at', 'published_at', 'published_by', 'archived_at'])
               IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['status', 'is_preview', 'updated_at', 'published_at', 'published_by', 'archived_at']) THEN
                RAISE EXCEPTION 'assessment.quizzes: the anchor, class and creation are immutable' USING ERRCODE = 'check_violation';
            END IF;
            IF OLD.status = 'Archived' THEN
                RAISE EXCEPTION 'assessment.quizzes: an Archived quiz is final' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.status IS DISTINCT FROM OLD.status AND (OLD.status || '>' || NEW.status) NOT IN
               ('Draft>Published', 'Published>Draft', 'Draft>Archived', 'Published>Archived') THEN
                RAISE EXCEPTION 'assessment.quizzes: % to % is not a valid change', OLD.status, NEW.status USING ERRCODE = 'check_violation';
            END IF;
            -- The publisher (reviewer) is assigned only by publishing (ck_quizzes_publisher_not_author keeps it different from
            -- the author) and cleared only by leaving Published (unpublish or archive); ck_quizzes_status_fields requires it
            -- exactly while Published, so a republish always assigns a new reviewer.
            IF NEW.published_by IS DISTINCT FROM OLD.published_by
               AND NOT (OLD.status = 'Draft' AND NEW.status = 'Published')
               AND NOT (OLD.status = 'Published' AND NEW.status IN ('Draft', 'Archived') AND NEW.published_by IS NULL) THEN
                RAISE EXCEPTION 'assessment.quizzes: published_by is set only by publishing and cleared only by leaving Published' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.archived_at IS DISTINCT FROM OLD.archived_at AND NEW.status <> 'Archived' THEN
                RAISE EXCEPTION 'assessment.quizzes: archived_at is set only by archiving' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_quizzes_before_update BEFORE UPDATE ON assessment.quizzes FOR EACH ROW EXECUTE FUNCTION assessment.quizzes_before_update();

        CREATE FUNCTION assessment.quiz_children_require_draft() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            target uuid;
            quiz_status text;
        BEGIN
            IF TG_OP = 'DELETE' THEN
                target := OLD.quiz_id;
            ELSE
                target := NEW.quiz_id;
            END IF;
            IF TG_OP = 'UPDATE' AND NEW.quiz_id IS DISTINCT FROM OLD.quiz_id THEN
                RAISE EXCEPTION '%.%: the quiz of a row is immutable', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            SELECT q.status INTO quiz_status FROM assessment.quizzes q WHERE q.id = target FOR SHARE;
            IF quiz_status IS DISTINCT FROM 'Draft' THEN
                RAISE EXCEPTION '%.%: texts and rules change only while the quiz is a Draft', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP = 'DELETE' THEN
                RETURN OLD;
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_quiz_translations_require_draft BEFORE INSERT OR UPDATE OR DELETE ON assessment.quiz_translations
            FOR EACH ROW EXECUTE FUNCTION assessment.quiz_children_require_draft();
        CREATE TRIGGER trg_quiz_rules_require_draft BEFORE INSERT OR UPDATE OR DELETE ON assessment.quiz_rules
            FOR EACH ROW EXECUTE FUNCTION assessment.quiz_children_require_draft();

        -- ---- L5: attempts ------------------------------------------------------------------------------------------
        -- An attempt question pins a version of its item (composite key: never another item's version).
        ALTER TABLE assessment.attempt_questions ADD CONSTRAINT fk_attempt_questions_versions_item_id_version_id
            FOREIGN KEY (item_id, version_id) REFERENCES content.versions (item_id, id) ON DELETE RESTRICT;

        CREATE FUNCTION assessment.quiz_attempts_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW.status <> 'InProgress' OR NEW.correct_count IS NOT NULL OR NEW.submitted_at IS NOT NULL THEN
                RAISE EXCEPTION 'assessment.quiz_attempts: a new attempt is InProgress' USING ERRCODE = 'check_violation';
            END IF;
            IF NOT EXISTS (SELECT 1 FROM assessment.quizzes q WHERE q.id = NEW.quiz_id AND q.status = 'Published' AND q.class_id = NEW.class_id) THEN
                RAISE EXCEPTION 'assessment.quiz_attempts: an attempt starts on a Published quiz of its class' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_quiz_attempts_before_insert BEFORE INSERT ON assessment.quiz_attempts FOR EACH ROW EXECUTE FUNCTION assessment.quiz_attempts_before_insert();

        CREATE FUNCTION assessment.quiz_attempts_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            unanswered int;
            correct int;
            total int;
        BEGIN
            IF OLD.status <> 'InProgress' OR NEW.status <> 'Submitted'
               OR (to_jsonb(NEW) - ARRAY['status', 'correct_count', 'submitted_at']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['status', 'correct_count', 'submitted_at']) THEN
                RAISE EXCEPTION 'assessment.quiz_attempts: an attempt changes only once, from InProgress to Submitted' USING ERRCODE = 'check_violation';
            END IF;
            SELECT count(*), count(*) FILTER (WHERE a.selected_option_ids IS NULL), count(*) FILTER (WHERE a.is_correct)
            INTO total, unanswered, correct
            FROM assessment.attempt_questions a WHERE a.attempt_id = NEW.id;
            IF total <> NEW.question_count OR unanswered <> 0 OR correct <> NEW.correct_count THEN
                RAISE EXCEPTION 'assessment.quiz_attempts: a submitted attempt has every question answered and its correct count' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_quiz_attempts_before_update BEFORE UPDATE ON assessment.quiz_attempts FOR EACH ROW EXECUTE FUNCTION assessment.quiz_attempts_before_update();

        CREATE FUNCTION assessment.attempt_questions_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            attempt_status text;
            attempt_class uuid;
            attempt_count int;
        BEGIN
            SELECT a.status, a.class_id, a.question_count INTO attempt_status, attempt_class, attempt_count
            FROM assessment.quiz_attempts a WHERE a.id = NEW.attempt_id;
            IF attempt_status IS DISTINCT FROM 'InProgress' OR NEW.position > attempt_count THEN
                RAISE EXCEPTION 'assessment.attempt_questions: questions are added to an InProgress attempt within its count' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.selected_option_ids IS NOT NULL OR NEW.is_correct IS NOT NULL THEN
                RAISE EXCEPTION 'assessment.attempt_questions: a new question is unanswered' USING ERRCODE = 'check_violation';
            END IF;
            -- FOR SHARE: a concurrent withdrawal or supersede of the version waits, then this insert sees its result.
            PERFORM 1 FROM content.versions v JOIN content.items i ON i.id = v.item_id
            WHERE v.id = NEW.version_id AND v.item_id = NEW.item_id AND v.state = 'Published'
              AND i.content_type = 'McqQuestion' AND i.status = 'Active' AND i.class_id = attempt_class
            FOR SHARE OF v;
            IF NOT FOUND THEN
                RAISE EXCEPTION 'assessment.attempt_questions: a question is a Published McqQuestion version of the attempt''s class' USING ERRCODE = 'check_violation';
            END IF;
            IF (SELECT array_agg(o.id ORDER BY o.id) FROM content.question_options o WHERE o.version_id = NEW.version_id)
               IS DISTINCT FROM (SELECT array_agg(x ORDER BY x) FROM unnest(NEW.option_order) AS x) THEN
                RAISE EXCEPTION 'assessment.attempt_questions: the option order is a permutation of the version''s options' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_attempt_questions_before_insert BEFORE INSERT ON assessment.attempt_questions FOR EACH ROW EXECUTE FUNCTION assessment.attempt_questions_before_insert();

        CREATE FUNCTION assessment.attempt_questions_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF OLD.selected_option_ids IS NOT NULL OR NEW.selected_option_ids IS NULL
               OR (to_jsonb(NEW) - ARRAY['selected_option_ids', 'is_correct']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['selected_option_ids', 'is_correct']) THEN
                RAISE EXCEPTION 'assessment.attempt_questions: an answer is written once and nothing else changes' USING ERRCODE = 'check_violation';
            END IF;
            IF (SELECT a.status FROM assessment.quiz_attempts a WHERE a.id = NEW.attempt_id) IS DISTINCT FROM 'InProgress' THEN
                RAISE EXCEPTION 'assessment.attempt_questions: answers are written only while the attempt is InProgress' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_attempt_questions_before_update BEFORE UPDATE ON assessment.attempt_questions FOR EACH ROW EXECUTE FUNCTION assessment.attempt_questions_before_update();
        """;

    /// <summary>
    /// Run first in Down. Questions and quizzes are never deleted, so a database that holds any refuses the rollback
    /// with a clear message instead of failing later on the content-type constraint.
    /// </summary>
    public const string DownGuard = """
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM content.items WHERE content_type <> 'TextNote') OR EXISTS (SELECT 1 FROM assessment.quizzes) THEN
                RAISE EXCEPTION 'Assessment_QuestionBank cannot be rolled back: questions or quizzes exist (they are never deleted)' USING ERRCODE = 'check_violation';
            END IF;
        END;
        $$;
        """;

    public const string Down = """
        DROP TRIGGER trg_versions_question_complete ON content.versions;
        DROP FUNCTION content.versions_question_complete();
        DROP TRIGGER trg_question_details_require_draft ON content.question_details;
        DROP TRIGGER trg_question_options_require_draft ON content.question_options;
        DROP TRIGGER trg_question_option_translations_require_draft ON content.question_option_translations;
        DROP TRIGGER trg_question_explanations_require_draft ON content.question_explanations;
        DROP FUNCTION content.question_rows_require_draft();
        DROP TRIGGER trg_attempt_questions_before_update ON assessment.attempt_questions;
        DROP FUNCTION assessment.attempt_questions_before_update();
        DROP TRIGGER trg_attempt_questions_before_insert ON assessment.attempt_questions;
        DROP FUNCTION assessment.attempt_questions_before_insert();
        DROP TRIGGER trg_quiz_attempts_before_update ON assessment.quiz_attempts;
        DROP FUNCTION assessment.quiz_attempts_before_update();
        DROP TRIGGER trg_quiz_attempts_before_insert ON assessment.quiz_attempts;
        DROP FUNCTION assessment.quiz_attempts_before_insert();
        DROP TRIGGER trg_quiz_translations_require_draft ON assessment.quiz_translations;
        DROP TRIGGER trg_quiz_rules_require_draft ON assessment.quiz_rules;
        DROP FUNCTION assessment.quiz_children_require_draft();
        DROP TRIGGER trg_quizzes_before_update ON assessment.quizzes;
        DROP FUNCTION assessment.quizzes_before_update();
        DROP TRIGGER trg_quizzes_before_insert ON assessment.quizzes;
        DROP FUNCTION assessment.quizzes_before_insert();
        DROP TRIGGER trg_quizzes_no_delete ON assessment.quizzes;
        DROP TRIGGER trg_quizzes_no_truncate ON assessment.quizzes;
        DROP TRIGGER trg_quiz_translations_no_truncate ON assessment.quiz_translations;
        DROP TRIGGER trg_quiz_rules_no_truncate ON assessment.quiz_rules;
        DROP TRIGGER trg_quiz_attempts_no_delete ON assessment.quiz_attempts;
        DROP TRIGGER trg_quiz_attempts_no_truncate ON assessment.quiz_attempts;
        DROP TRIGGER trg_attempt_questions_no_delete ON assessment.attempt_questions;
        DROP TRIGGER trg_attempt_questions_no_truncate ON assessment.attempt_questions;
        DROP FUNCTION assessment.reject_change();
        ALTER TABLE assessment.attempt_questions DROP CONSTRAINT fk_attempt_questions_versions_item_id_version_id;
        ALTER TABLE assessment.quizzes DROP CONSTRAINT ck_quizzes_preview_published;
        -- Grants of the permission go before the catalog row (a delegated quiz.manage would block its deletion).
        DELETE FROM identity.role_permissions WHERE permission_id = '00000000-0000-7000-8000-000000000116';
        """;
}
