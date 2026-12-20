namespace LearningPlatform.Infrastructure.Persistence.Migrations;

/// <summary>
/// The SQL part of <c>Assessment_Revision</c> (L8a): the cross-row and cross-table invariants of revision practice EF
/// Core cannot model. Violations raise SQLSTATE 23514 (check_violation) with a message naming the rule.
/// <list type="bullet">
/// <item>A revision attempt starts InProgress; it is submitted once, with every question answered and the matching correct
/// count; a Submitted attempt is final; nothing is deleted or truncated.</item>
/// <item>Its questions are added only while it is InProgress and within its count, unanswered; each pins a Published
/// McqQuestion version of an active item of the attempt's class (locked <c>FOR SHARE</c>), never a question reserved for
/// tests (decision 5), with a permutation of that version's options; and only a version the Student has answered wrongly
/// before (a graded wrong answer in one of their submitted quizzes, finished tests or submitted revisions; the release
/// rule of a test is the application's).</item>
/// <item>Each answer is written once, only while the attempt is InProgress.</item>
/// </list>
/// </summary>
internal static class AssessmentRevisionSql
{
    public const string Up = """
        CREATE TRIGGER trg_revision_attempts_no_delete BEFORE DELETE ON assessment.revision_attempts FOR EACH ROW EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_revision_attempts_no_truncate BEFORE TRUNCATE ON assessment.revision_attempts FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_revision_attempt_questions_no_delete BEFORE DELETE ON assessment.revision_attempt_questions FOR EACH ROW EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_revision_attempt_questions_no_truncate BEFORE TRUNCATE ON assessment.revision_attempt_questions FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();

        ALTER TABLE assessment.revision_attempt_questions ADD CONSTRAINT fk_revision_attempt_questions_versions_item_id_version_id
            FOREIGN KEY (item_id, version_id) REFERENCES content.versions (item_id, id) ON DELETE RESTRICT;

        CREATE FUNCTION assessment.revision_attempts_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW.status <> 'InProgress' OR NEW.correct_count IS NOT NULL OR NEW.submitted_at IS NOT NULL THEN
                RAISE EXCEPTION 'assessment.revision_attempts: a new revision attempt is InProgress' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_revision_attempts_before_insert BEFORE INSERT ON assessment.revision_attempts FOR EACH ROW EXECUTE FUNCTION assessment.revision_attempts_before_insert();

        CREATE FUNCTION assessment.revision_attempts_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            unanswered int;
            correct int;
            total int;
        BEGIN
            IF OLD.status <> 'InProgress' OR NEW.status <> 'Submitted'
               OR (to_jsonb(NEW) - ARRAY['status', 'correct_count', 'submitted_at']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['status', 'correct_count', 'submitted_at']) THEN
                RAISE EXCEPTION 'assessment.revision_attempts: a revision attempt changes only once, from InProgress to Submitted' USING ERRCODE = 'check_violation';
            END IF;
            SELECT count(*), count(*) FILTER (WHERE q.selected_option_ids IS NULL), count(*) FILTER (WHERE q.is_correct)
            INTO total, unanswered, correct
            FROM assessment.revision_attempt_questions q WHERE q.attempt_id = NEW.id;
            IF total <> NEW.question_count OR unanswered <> 0 OR correct <> NEW.correct_count THEN
                RAISE EXCEPTION 'assessment.revision_attempts: a submitted revision attempt has every question answered and its correct count' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_revision_attempts_before_update BEFORE UPDATE ON assessment.revision_attempts FOR EACH ROW EXECUTE FUNCTION assessment.revision_attempts_before_update();

        CREATE FUNCTION assessment.revision_attempt_questions_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            attempt_status text;
            attempt_class uuid;
            attempt_student uuid;
            attempt_count int;
        BEGIN
            SELECT a.status, a.class_id, a.student_id, a.question_count INTO attempt_status, attempt_class, attempt_student, attempt_count
            FROM assessment.revision_attempts a WHERE a.id = NEW.attempt_id;
            IF attempt_status IS DISTINCT FROM 'InProgress' OR NEW.position > attempt_count THEN
                RAISE EXCEPTION 'assessment.revision_attempt_questions: questions are added to an InProgress revision attempt within its count' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.selected_option_ids IS NOT NULL OR NEW.is_correct IS NOT NULL THEN
                RAISE EXCEPTION 'assessment.revision_attempt_questions: a new question is unanswered' USING ERRCODE = 'check_violation';
            END IF;
            -- FOR SHARE: a concurrent withdrawal or supersede of the version waits, then this insert sees its result.
            PERFORM 1 FROM content.versions v JOIN content.items i ON i.id = v.item_id
            WHERE v.id = NEW.version_id AND v.item_id = NEW.item_id AND v.state = 'Published'
              AND i.content_type = 'McqQuestion' AND i.status = 'Active' AND i.class_id = attempt_class
            FOR SHARE OF v;
            IF NOT FOUND THEN
                RAISE EXCEPTION 'assessment.revision_attempt_questions: a question is a Published McqQuestion version of the attempt''s class' USING ERRCODE = 'check_violation';
            END IF;
            IF EXISTS (SELECT 1 FROM assessment.reserved_questions r WHERE r.item_id = NEW.item_id AND r.is_reserved) THEN
                RAISE EXCEPTION 'assessment.revision_attempt_questions: a question reserved for tests is never offered in revision' USING ERRCODE = 'check_violation';
            END IF;
            IF NOT EXISTS (
                    SELECT 1 FROM assessment.attempt_questions q JOIN assessment.quiz_attempts a ON a.id = q.attempt_id
                    WHERE a.student_id = attempt_student AND a.status = 'Submitted' AND q.version_id = NEW.version_id AND q.is_correct = false)
               AND NOT EXISTS (
                    SELECT 1 FROM assessment.test_attempt_answers t JOIN assessment.test_attempts a ON a.id = t.attempt_id
                    WHERE a.student_id = attempt_student AND a.status <> 'InProgress' AND t.version_id = NEW.version_id AND t.is_correct = false)
               AND NOT EXISTS (
                    SELECT 1 FROM assessment.revision_attempt_questions q JOIN assessment.revision_attempts a ON a.id = q.attempt_id
                    WHERE a.student_id = attempt_student AND a.status = 'Submitted' AND q.version_id = NEW.version_id AND q.is_correct = false) THEN
                RAISE EXCEPTION 'assessment.revision_attempt_questions: a revision question is a version the Student answered wrongly' USING ERRCODE = 'check_violation';
            END IF;
            IF (SELECT array_agg(o.id ORDER BY o.id) FROM content.question_options o WHERE o.version_id = NEW.version_id)
               IS DISTINCT FROM (SELECT array_agg(x ORDER BY x) FROM unnest(NEW.option_order) AS x) THEN
                RAISE EXCEPTION 'assessment.revision_attempt_questions: the option order is a permutation of the version''s options' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_revision_attempt_questions_before_insert BEFORE INSERT ON assessment.revision_attempt_questions FOR EACH ROW EXECUTE FUNCTION assessment.revision_attempt_questions_before_insert();

        CREATE FUNCTION assessment.revision_attempt_questions_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF OLD.selected_option_ids IS NOT NULL OR NEW.selected_option_ids IS NULL
               OR (to_jsonb(NEW) - ARRAY['selected_option_ids', 'is_correct']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['selected_option_ids', 'is_correct']) THEN
                RAISE EXCEPTION 'assessment.revision_attempt_questions: an answer is written once and nothing else changes' USING ERRCODE = 'check_violation';
            END IF;
            IF (SELECT a.status FROM assessment.revision_attempts a WHERE a.id = NEW.attempt_id) IS DISTINCT FROM 'InProgress' THEN
                RAISE EXCEPTION 'assessment.revision_attempt_questions: answers are written only while the revision attempt is InProgress' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_revision_attempt_questions_before_update BEFORE UPDATE ON assessment.revision_attempt_questions FOR EACH ROW EXECUTE FUNCTION assessment.revision_attempt_questions_before_update();
        """;

    /// <summary>Run first in Down: revision attempts are never deleted, so a database that holds any refuses the rollback.</summary>
    public const string DownGuard = """
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM assessment.revision_attempts) THEN
                RAISE EXCEPTION 'Assessment_Revision cannot be rolled back: revision attempts exist (they are never deleted)' USING ERRCODE = 'check_violation';
            END IF;
        END;
        $$;
        """;

    public const string Down = """
        DROP TRIGGER trg_revision_attempt_questions_before_update ON assessment.revision_attempt_questions;
        DROP FUNCTION assessment.revision_attempt_questions_before_update();
        DROP TRIGGER trg_revision_attempt_questions_before_insert ON assessment.revision_attempt_questions;
        DROP FUNCTION assessment.revision_attempt_questions_before_insert();
        DROP TRIGGER trg_revision_attempts_before_update ON assessment.revision_attempts;
        DROP FUNCTION assessment.revision_attempts_before_update();
        DROP TRIGGER trg_revision_attempts_before_insert ON assessment.revision_attempts;
        DROP FUNCTION assessment.revision_attempts_before_insert();
        DROP TRIGGER trg_revision_attempts_no_delete ON assessment.revision_attempts;
        DROP TRIGGER trg_revision_attempts_no_truncate ON assessment.revision_attempts;
        DROP TRIGGER trg_revision_attempt_questions_no_delete ON assessment.revision_attempt_questions;
        DROP TRIGGER trg_revision_attempt_questions_no_truncate ON assessment.revision_attempt_questions;
        ALTER TABLE assessment.revision_attempt_questions DROP CONSTRAINT fk_revision_attempt_questions_versions_item_id_version_id;
        """;
}
