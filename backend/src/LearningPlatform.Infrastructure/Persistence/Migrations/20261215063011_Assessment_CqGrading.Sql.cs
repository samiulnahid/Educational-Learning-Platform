namespace LearningPlatform.Infrastructure.Persistence.Migrations;

/// <summary>
/// The SQL part of <c>Assessment_CqGrading</c> (L6.3): the cross-row and cross-table invariants EF Core cannot model.
/// Violations raise SQLSTATE 23514 (check_violation) with a message naming the rule.
/// <list type="bullet">
/// <item>A test may hold CqQuestion items (L6-D16); only its McqQuestion items need a reservation (CQs are never in
/// practice quizzes). A finished attempt has every MCQ graded and every part of each CQ.</item>
/// <item>A CQ part row of an attempt is inserted only when the attempt starts, copying the part's position and marks; its
/// answer changes only while the attempt is InProgress; its grade only once it finished, by the attempt's assigned grader,
/// never the CQ's author, and never after the test's results are released (L6-D13).</item>
/// <item>A release is final and needs a test with CQs, a closed window, no attempt in progress and every CQ part graded
/// (L6-D17). Students read model answers only through <c>assessment.released_cq_model_answers</c>, which returns them
/// only for the Student's own finished attempt after the release and never returns a marking guide (L6-D18).</item>
/// <item>Nothing is deleted or truncated.</item>
/// </list>
/// </summary>
internal static class AssessmentCqGradingSql
{
    public const string Up = """
        -- ---- L6.1 functions extended for CQs (Down restores the L6.1 versions exactly) -------------------------------
        CREATE OR REPLACE FUNCTION assessment.tests_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF (to_jsonb(NEW) - ARRAY['status', 'is_preview', 'updated_at', 'published_at', 'published_by', 'archived_at',
                                      'duration_minutes', 'opens_at', 'closes_at', 'max_attempts'])
               IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['status', 'is_preview', 'updated_at', 'published_at', 'published_by', 'archived_at',
                                                       'duration_minutes', 'opens_at', 'closes_at', 'max_attempts']) THEN
                RAISE EXCEPTION 'assessment.tests: the anchor, class and creation are immutable' USING ERRCODE = 'check_violation';
            END IF;
            IF OLD.status = 'Archived' THEN
                RAISE EXCEPTION 'assessment.tests: an Archived test is final' USING ERRCODE = 'check_violation';
            END IF;
            IF (NEW.duration_minutes, NEW.opens_at, NEW.closes_at, NEW.max_attempts) IS DISTINCT FROM (OLD.duration_minutes, OLD.opens_at, OLD.closes_at, OLD.max_attempts)
               AND NOT (OLD.status = 'Draft' AND NEW.status = 'Draft') THEN
                RAISE EXCEPTION 'assessment.tests: the schedule and attempt limit change only while the test is a Draft' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.status IS DISTINCT FROM OLD.status AND (OLD.status || '>' || NEW.status) NOT IN
               ('Draft>Published', 'Published>Draft', 'Draft>Archived', 'Published>Archived') THEN
                RAISE EXCEPTION 'assessment.tests: % to % is not a valid change', OLD.status, NEW.status USING ERRCODE = 'check_violation';
            END IF;
            -- The publisher (reviewer) is assigned only by publishing (ck_tests_publisher_not_author keeps it different from
            -- the author) and cleared only by leaving Published; ck_tests_status_fields requires it exactly while Published.
            IF NEW.published_by IS DISTINCT FROM OLD.published_by
               AND NOT (OLD.status = 'Draft' AND NEW.status = 'Published')
               AND NOT (OLD.status = 'Published' AND NEW.status IN ('Draft', 'Archived') AND NEW.published_by IS NULL) THEN
                RAISE EXCEPTION 'assessment.tests: published_by is set only by publishing and cleared only by leaving Published' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.archived_at IS DISTINCT FROM OLD.archived_at AND NEW.status <> 'Archived' THEN
                RAISE EXCEPTION 'assessment.tests: archived_at is set only by archiving' USING ERRCODE = 'check_violation';
            END IF;
            IF OLD.status = 'Published' AND NEW.status = 'Draft'
               AND EXISTS (SELECT 1 FROM assessment.test_attempts a WHERE a.test_id = NEW.id) THEN
                RAISE EXCEPTION 'assessment.tests: a test with attempts never returns to Draft' USING ERRCODE = 'check_violation';
            END IF;
            IF OLD.status = 'Draft' AND NEW.status = 'Published' THEN
                -- L6.3: every question pinned to the Published version of an active question item of the class: a reserved
                -- McqQuestion, or a CqQuestion (never offered in practice, so never reserved).
                IF NOT EXISTS (SELECT 1 FROM assessment.test_questions q WHERE q.test_id = NEW.id)
                   OR EXISTS (
                        SELECT 1 FROM assessment.test_questions q
                        WHERE q.test_id = NEW.id AND NOT EXISTS (
                            SELECT 1 FROM content.versions v
                            JOIN content.items i ON i.id = v.item_id
                            WHERE v.id = q.version_id AND v.item_id = q.item_id AND v.state = 'Published'
                              AND i.status = 'Active' AND i.class_id = NEW.class_id
                              AND (i.content_type = 'CqQuestion'
                                   OR (i.content_type = 'McqQuestion'
                                       AND EXISTS (SELECT 1 FROM assessment.reserved_questions r WHERE r.item_id = i.id AND r.is_reserved))))) THEN
                    RAISE EXCEPTION 'assessment.tests: a test is published with every question pinned to the Published version of a reserved McqQuestion or a CqQuestion of its class' USING ERRCODE = 'check_violation';
                END IF;
            END IF;
            RETURN NEW;
        END;
        $$;

        CREATE OR REPLACE FUNCTION assessment.test_children_require_draft() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            target uuid;
            test_status text;
            test_class uuid;
        BEGIN
            IF TG_OP = 'DELETE' THEN
                target := OLD.test_id;
            ELSE
                target := NEW.test_id;
            END IF;
            IF TG_OP = 'UPDATE' AND NEW.test_id IS DISTINCT FROM OLD.test_id THEN
                RAISE EXCEPTION '%.%: the test of a row is immutable', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            SELECT t.status, t.class_id INTO test_status, test_class FROM assessment.tests t WHERE t.id = target FOR SHARE;
            IF test_status IS DISTINCT FROM 'Draft' THEN
                RAISE EXCEPTION '%.%: texts and questions change only while the test is a Draft', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            IF TG_TABLE_NAME = 'test_questions' AND TG_OP = 'INSERT' THEN
                IF NEW.version_id IS NOT NULL THEN
                    RAISE EXCEPTION 'assessment.test_questions: a question is pinned only when its test is published' USING ERRCODE = 'check_violation';
                END IF;
                IF NOT EXISTS (SELECT 1 FROM content.items i WHERE i.id = NEW.item_id AND i.content_type IN ('McqQuestion', 'CqQuestion') AND i.status = 'Active' AND i.class_id = test_class) THEN
                    RAISE EXCEPTION 'assessment.test_questions: a question is an active McqQuestion or CqQuestion item of the test''s class' USING ERRCODE = 'check_violation';
                END IF;
            END IF;
            -- (Nested: a record field is resolved only when its statement runs; test_translations has no item_id.)
            IF TG_TABLE_NAME = 'test_questions' AND TG_OP = 'UPDATE' THEN
                IF NEW.item_id IS DISTINCT FROM OLD.item_id THEN
                    RAISE EXCEPTION 'assessment.test_questions: the item of a question is immutable' USING ERRCODE = 'check_violation';
                END IF;
            END IF;
            IF TG_OP = 'DELETE' THEN
                RETURN OLD;
            END IF;
            RETURN NEW;
        END;
        $$;

        -- A finished attempt: every MCQ question graded with the matching correct count; every CQ question with all its
        -- parts (CQ questions are graded by people, after the finish, in test_attempt_cq_parts).
        CREATE OR REPLACE FUNCTION assessment.test_attempts_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            ungraded int;
            correct int;
            total int;
        BEGIN
            IF OLD.status <> 'InProgress' OR NEW.status NOT IN ('Submitted', 'Expired')
               OR (to_jsonb(NEW) - ARRAY['status', 'correct_count', 'finished_at']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['status', 'correct_count', 'finished_at']) THEN
                RAISE EXCEPTION 'assessment.test_attempts: an attempt changes only once, from InProgress to Submitted or Expired' USING ERRCODE = 'check_violation';
            END IF;
            SELECT count(*), count(*) FILTER (WHERE a.is_correct IS NULL AND cardinality(a.option_order) > 0), count(*) FILTER (WHERE a.is_correct)
            INTO total, ungraded, correct
            FROM assessment.test_attempt_answers a WHERE a.attempt_id = NEW.id;
            IF total <> NEW.question_count OR ungraded <> 0 OR correct <> NEW.correct_count THEN
                RAISE EXCEPTION 'assessment.test_attempts: a finished attempt has every question graded and its correct count' USING ERRCODE = 'check_violation';
            END IF;
            IF EXISTS (
                SELECT 1 FROM assessment.test_attempt_answers a
                WHERE a.attempt_id = NEW.id AND cardinality(a.option_order) = 0
                  AND (SELECT count(*) FROM assessment.test_attempt_cq_parts p WHERE p.attempt_id = a.attempt_id AND p.position = a.position)
                      <> (SELECT count(*) FROM content.cq_parts c WHERE c.version_id = a.version_id)) THEN
                RAISE EXCEPTION 'assessment.test_attempts: a finished attempt has every part of each of its CQs' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;

        -- ---- L6.3: CQ parts of attempts --------------------------------------------------------------------------------
        CREATE TRIGGER trg_test_attempt_cq_parts_no_delete BEFORE DELETE ON assessment.test_attempt_cq_parts FOR EACH ROW EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_test_attempt_cq_parts_no_truncate BEFORE TRUNCATE ON assessment.test_attempt_cq_parts FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_test_attempt_graders_no_delete BEFORE DELETE ON assessment.test_attempt_graders FOR EACH ROW EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_test_attempt_graders_no_truncate BEFORE TRUNCATE ON assessment.test_attempt_graders FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_test_result_releases_no_change BEFORE UPDATE OR DELETE ON assessment.test_result_releases FOR EACH ROW EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_test_result_releases_no_truncate BEFORE TRUNCATE ON assessment.test_result_releases FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();

        -- A part row is inserted only when its attempt starts: a part of the pinned CQ version, its marks copied, unanswered.
        CREATE FUNCTION assessment.test_attempt_cq_parts_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF (SELECT a.status FROM assessment.test_attempts a WHERE a.id = NEW.attempt_id) IS DISTINCT FROM 'InProgress' THEN
                RAISE EXCEPTION 'assessment.test_attempt_cq_parts: parts are added to an InProgress attempt' USING ERRCODE = 'check_violation';
            END IF;
            IF NOT EXISTS (SELECT 1 FROM content.cq_parts c WHERE c.id = NEW.part_id AND c.version_id = NEW.version_id
                                                              AND c.position = NEW.part_position AND c.marks = NEW.max_marks) THEN
                RAISE EXCEPTION 'assessment.test_attempt_cq_parts: a part copies the position and marks of its CQ part' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.answer_text IS NOT NULL OR NEW.marks IS NOT NULL THEN
                RAISE EXCEPTION 'assessment.test_attempt_cq_parts: a new part is unanswered and ungraded' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_test_attempt_cq_parts_before_insert BEFORE INSERT ON assessment.test_attempt_cq_parts
            FOR EACH ROW EXECUTE FUNCTION assessment.test_attempt_cq_parts_before_insert();

        -- The answer changes only while the attempt is InProgress; the grade only once it finished, by its assigned grader
        -- (never the CQ's author), and never after the test's results are released. Never both in one change.
        CREATE FUNCTION assessment.test_attempt_cq_parts_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            attempt_status text;
            attempt_test uuid;
            answer_changed boolean;
            grade_changed boolean;
        BEGIN
            IF (NEW.attempt_id, NEW.position, NEW.part_id, NEW.version_id, NEW.part_position, NEW.max_marks)
               IS DISTINCT FROM (OLD.attempt_id, OLD.position, OLD.part_id, OLD.version_id, OLD.part_position, OLD.max_marks) THEN
                RAISE EXCEPTION 'assessment.test_attempt_cq_parts: only the answer and the grade change' USING ERRCODE = 'check_violation';
            END IF;
            answer_changed := (NEW.answer_text, NEW.answered_at) IS DISTINCT FROM (OLD.answer_text, OLD.answered_at);
            grade_changed := (NEW.marks, NEW.comment, NEW.graded_by, NEW.graded_at) IS DISTINCT FROM (OLD.marks, OLD.comment, OLD.graded_by, OLD.graded_at);
            SELECT a.status, a.test_id INTO attempt_status, attempt_test FROM assessment.test_attempts a WHERE a.id = NEW.attempt_id;
            IF answer_changed AND (grade_changed OR attempt_status IS DISTINCT FROM 'InProgress') THEN
                RAISE EXCEPTION 'assessment.test_attempt_cq_parts: an answer changes only while the attempt is InProgress' USING ERRCODE = 'check_violation';
            END IF;
            IF grade_changed THEN
                IF attempt_status IS NOT DISTINCT FROM 'InProgress' OR NEW.marks IS NULL THEN
                    RAISE EXCEPTION 'assessment.test_attempt_cq_parts: a part is graded only once its attempt has finished' USING ERRCODE = 'check_violation';
                END IF;
                -- FOR SHARE: a concurrent release (FOR UPDATE) waits for this grade, or this grade sees the release.
                PERFORM 1 FROM assessment.tests t WHERE t.id = attempt_test FOR SHARE;
                IF EXISTS (SELECT 1 FROM assessment.test_result_releases r WHERE r.test_id = attempt_test) THEN
                    RAISE EXCEPTION 'assessment.test_attempt_cq_parts: grades are final once the results are released' USING ERRCODE = 'check_violation';
                END IF;
                IF NOT EXISTS (SELECT 1 FROM assessment.test_attempt_graders g WHERE g.attempt_id = NEW.attempt_id AND g.grader_id = NEW.graded_by) THEN
                    RAISE EXCEPTION 'assessment.test_attempt_cq_parts: only the attempt''s assigned grader grades it' USING ERRCODE = 'check_violation';
                END IF;
                IF EXISTS (SELECT 1 FROM content.versions v WHERE v.id = NEW.version_id AND v.author_id = NEW.graded_by) THEN
                    RAISE EXCEPTION 'assessment.test_attempt_cq_parts: the author of a CQ never grades answers to it' USING ERRCODE = 'check_violation';
                END IF;
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_test_attempt_cq_parts_before_update BEFORE UPDATE ON assessment.test_attempt_cq_parts
            FOR EACH ROW EXECUTE FUNCTION assessment.test_attempt_cq_parts_before_update();

        -- ---- L6.3: the grader of an attempt ----------------------------------------------------------------------------
        -- Assigned (or unassigned) only for a finished attempt with CQs whose results are not released; never the author of
        -- one of its CQs.
        CREATE FUNCTION assessment.test_attempt_graders_before_write() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            attempt_status text;
            attempt_test uuid;
        BEGIN
            IF TG_OP = 'UPDATE' AND NEW.attempt_id IS DISTINCT FROM OLD.attempt_id THEN
                RAISE EXCEPTION 'assessment.test_attempt_graders: the attempt of a grader is immutable' USING ERRCODE = 'check_violation';
            END IF;
            SELECT a.status, a.test_id INTO attempt_status, attempt_test FROM assessment.test_attempts a WHERE a.id = NEW.attempt_id;
            IF attempt_status IS NOT DISTINCT FROM 'InProgress'
               OR NOT EXISTS (SELECT 1 FROM assessment.test_attempt_cq_parts p WHERE p.attempt_id = NEW.attempt_id) THEN
                RAISE EXCEPTION 'assessment.test_attempt_graders: a grader is assigned to a finished attempt with CQs' USING ERRCODE = 'check_violation';
            END IF;
            PERFORM 1 FROM assessment.tests t WHERE t.id = attempt_test FOR SHARE;
            IF EXISTS (SELECT 1 FROM assessment.test_result_releases r WHERE r.test_id = attempt_test) THEN
                RAISE EXCEPTION 'assessment.test_attempt_graders: graders change only until the results are released' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.grader_id IS NOT NULL AND EXISTS (
                SELECT 1 FROM assessment.test_attempt_cq_parts p JOIN content.versions v ON v.id = p.version_id
                WHERE p.attempt_id = NEW.attempt_id AND v.author_id = NEW.grader_id) THEN
                RAISE EXCEPTION 'assessment.test_attempt_graders: the author of a CQ of the attempt never grades it' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_test_attempt_graders_before_write BEFORE INSERT OR UPDATE ON assessment.test_attempt_graders
            FOR EACH ROW EXECUTE FUNCTION assessment.test_attempt_graders_before_write();

        -- ---- L6.3: the release of a test's results --------------------------------------------------------------------
        -- Only for a test with CQs, once its window has closed, with no attempt still InProgress and every CQ part of every
        -- attempt graded. Final (no update, delete or truncate).
        CREATE FUNCTION assessment.test_result_releases_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            closes timestamptz;
        BEGIN
            -- FOR UPDATE: a concurrent grade or grader change (FOR SHARE) finishes first, or waits and then sees the release.
            SELECT t.closes_at INTO closes FROM assessment.tests t WHERE t.id = NEW.test_id FOR UPDATE;
            IF NOT EXISTS (
                SELECT 1 FROM assessment.test_questions q JOIN content.items i ON i.id = q.item_id
                WHERE q.test_id = NEW.test_id AND i.content_type = 'CqQuestion') THEN
                RAISE EXCEPTION 'assessment.test_result_releases: only the results of a test with CQs are released explicitly' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.released_at < closes THEN
                RAISE EXCEPTION 'assessment.test_result_releases: results are released after the test''s window has closed' USING ERRCODE = 'check_violation';
            END IF;
            IF EXISTS (SELECT 1 FROM assessment.test_attempts a WHERE a.test_id = NEW.test_id AND a.status = 'InProgress') THEN
                RAISE EXCEPTION 'assessment.test_result_releases: results are released when no attempt is in progress' USING ERRCODE = 'check_violation';
            END IF;
            IF EXISTS (
                SELECT 1 FROM assessment.test_attempt_cq_parts p JOIN assessment.test_attempts a ON a.id = p.attempt_id
                WHERE a.test_id = NEW.test_id AND p.marks IS NULL) THEN
                RAISE EXCEPTION 'assessment.test_result_releases: results are released when every CQ answer is graded' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_test_result_releases_before_insert BEFORE INSERT ON assessment.test_result_releases
            FOR EACH ROW EXECUTE FUNCTION assessment.test_result_releases_before_insert();

        -- ---- L6.3: the only Student read of model answers ---------------------------------------------------------------
        -- A Student's model answers: only for their own finished attempt of a test whose results are released, and never a
        -- marking guide. The API reads model answers for Students through this function only.
        CREATE FUNCTION assessment.released_cq_model_answers(p_attempt_id uuid, p_student_id uuid)
            RETURNS TABLE (part_id uuid, language_code text, model_answer text)
            LANGUAGE sql STABLE AS $$
            SELECT ans.part_id, ans.language_code::text, ans.model_answer
            FROM assessment.test_attempts a
            JOIN assessment.test_result_releases r ON r.test_id = a.test_id
            JOIN assessment.test_attempt_cq_parts p ON p.attempt_id = a.id
            JOIN content.cq_part_answers ans ON ans.part_id = p.part_id AND ans.version_id = p.version_id
            WHERE a.id = p_attempt_id AND a.student_id = p_student_id AND a.status <> 'InProgress' AND ans.model_answer IS NOT NULL
        $$;
        """;

    /// <summary>
    /// Run first in Down. CQ answers, graders, releases and tests with CQs are never deleted, so a database that holds any
    /// refuses the rollback with a clear message.
    /// </summary>
    public const string DownGuard = """
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM assessment.test_attempt_cq_parts) OR EXISTS (SELECT 1 FROM assessment.test_attempt_graders)
               OR EXISTS (SELECT 1 FROM assessment.test_result_releases)
               OR EXISTS (SELECT 1 FROM assessment.test_attempt_answers WHERE cardinality(option_order) = 0)
               OR EXISTS (SELECT 1 FROM assessment.test_questions q JOIN content.items i ON i.id = q.item_id WHERE i.content_type = 'CqQuestion') THEN
                RAISE EXCEPTION 'Assessment_CqGrading cannot be rolled back: tests with CQs, CQ answers, graders or releases exist (they are never deleted)' USING ERRCODE = 'check_violation';
            END IF;
        END;
        $$;
        """;

    public const string Down = """
        DROP FUNCTION assessment.released_cq_model_answers(uuid, uuid);
        DROP TRIGGER trg_test_result_releases_before_insert ON assessment.test_result_releases;
        DROP FUNCTION assessment.test_result_releases_before_insert();
        DROP TRIGGER trg_test_attempt_graders_before_write ON assessment.test_attempt_graders;
        DROP FUNCTION assessment.test_attempt_graders_before_write();
        DROP TRIGGER trg_test_attempt_cq_parts_before_update ON assessment.test_attempt_cq_parts;
        DROP FUNCTION assessment.test_attempt_cq_parts_before_update();
        DROP TRIGGER trg_test_attempt_cq_parts_before_insert ON assessment.test_attempt_cq_parts;
        DROP FUNCTION assessment.test_attempt_cq_parts_before_insert();
        DROP TRIGGER trg_test_attempt_cq_parts_no_delete ON assessment.test_attempt_cq_parts;
        DROP TRIGGER trg_test_attempt_cq_parts_no_truncate ON assessment.test_attempt_cq_parts;
        DROP TRIGGER trg_test_attempt_graders_no_delete ON assessment.test_attempt_graders;
        DROP TRIGGER trg_test_attempt_graders_no_truncate ON assessment.test_attempt_graders;
        DROP TRIGGER trg_test_result_releases_no_change ON assessment.test_result_releases;
        DROP TRIGGER trg_test_result_releases_no_truncate ON assessment.test_result_releases;

        -- The L6.1 functions as Assessment_Tests created them.
        CREATE OR REPLACE FUNCTION assessment.tests_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF (to_jsonb(NEW) - ARRAY['status', 'is_preview', 'updated_at', 'published_at', 'published_by', 'archived_at',
                                      'duration_minutes', 'opens_at', 'closes_at', 'max_attempts'])
               IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['status', 'is_preview', 'updated_at', 'published_at', 'published_by', 'archived_at',
                                                       'duration_minutes', 'opens_at', 'closes_at', 'max_attempts']) THEN
                RAISE EXCEPTION 'assessment.tests: the anchor, class and creation are immutable' USING ERRCODE = 'check_violation';
            END IF;
            IF OLD.status = 'Archived' THEN
                RAISE EXCEPTION 'assessment.tests: an Archived test is final' USING ERRCODE = 'check_violation';
            END IF;
            IF (NEW.duration_minutes, NEW.opens_at, NEW.closes_at, NEW.max_attempts) IS DISTINCT FROM (OLD.duration_minutes, OLD.opens_at, OLD.closes_at, OLD.max_attempts)
               AND NOT (OLD.status = 'Draft' AND NEW.status = 'Draft') THEN
                RAISE EXCEPTION 'assessment.tests: the schedule and attempt limit change only while the test is a Draft' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.status IS DISTINCT FROM OLD.status AND (OLD.status || '>' || NEW.status) NOT IN
               ('Draft>Published', 'Published>Draft', 'Draft>Archived', 'Published>Archived') THEN
                RAISE EXCEPTION 'assessment.tests: % to % is not a valid change', OLD.status, NEW.status USING ERRCODE = 'check_violation';
            END IF;
            -- The publisher (reviewer) is assigned only by publishing (ck_tests_publisher_not_author keeps it different from
            -- the author) and cleared only by leaving Published; ck_tests_status_fields requires it exactly while Published.
            IF NEW.published_by IS DISTINCT FROM OLD.published_by
               AND NOT (OLD.status = 'Draft' AND NEW.status = 'Published')
               AND NOT (OLD.status = 'Published' AND NEW.status IN ('Draft', 'Archived') AND NEW.published_by IS NULL) THEN
                RAISE EXCEPTION 'assessment.tests: published_by is set only by publishing and cleared only by leaving Published' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.archived_at IS DISTINCT FROM OLD.archived_at AND NEW.status <> 'Archived' THEN
                RAISE EXCEPTION 'assessment.tests: archived_at is set only by archiving' USING ERRCODE = 'check_violation';
            END IF;
            IF OLD.status = 'Published' AND NEW.status = 'Draft'
               AND EXISTS (SELECT 1 FROM assessment.test_attempts a WHERE a.test_id = NEW.id) THEN
                RAISE EXCEPTION 'assessment.tests: a test with attempts never returns to Draft' USING ERRCODE = 'check_violation';
            END IF;
            IF OLD.status = 'Draft' AND NEW.status = 'Published' THEN
                -- Every question pinned to the Published version of an active, reserved McqQuestion item of the class.
                IF NOT EXISTS (SELECT 1 FROM assessment.test_questions q WHERE q.test_id = NEW.id)
                   OR EXISTS (
                        SELECT 1 FROM assessment.test_questions q
                        WHERE q.test_id = NEW.id AND NOT EXISTS (
                            SELECT 1 FROM content.versions v
                            JOIN content.items i ON i.id = v.item_id
                            JOIN assessment.reserved_questions r ON r.item_id = i.id AND r.is_reserved
                            WHERE v.id = q.version_id AND v.item_id = q.item_id AND v.state = 'Published'
                              AND i.content_type = 'McqQuestion' AND i.status = 'Active' AND i.class_id = NEW.class_id)) THEN
                    RAISE EXCEPTION 'assessment.tests: a test is published with every question pinned to the Published version of a reserved McqQuestion of its class' USING ERRCODE = 'check_violation';
                END IF;
            END IF;
            RETURN NEW;
        END;
        $$;

        CREATE OR REPLACE FUNCTION assessment.test_children_require_draft() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            target uuid;
            test_status text;
            test_class uuid;
        BEGIN
            IF TG_OP = 'DELETE' THEN
                target := OLD.test_id;
            ELSE
                target := NEW.test_id;
            END IF;
            IF TG_OP = 'UPDATE' AND NEW.test_id IS DISTINCT FROM OLD.test_id THEN
                RAISE EXCEPTION '%.%: the test of a row is immutable', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            SELECT t.status, t.class_id INTO test_status, test_class FROM assessment.tests t WHERE t.id = target FOR SHARE;
            IF test_status IS DISTINCT FROM 'Draft' THEN
                RAISE EXCEPTION '%.%: texts and questions change only while the test is a Draft', TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
            END IF;
            IF TG_TABLE_NAME = 'test_questions' AND TG_OP = 'INSERT' THEN
                IF NEW.version_id IS NOT NULL THEN
                    RAISE EXCEPTION 'assessment.test_questions: a question is pinned only when its test is published' USING ERRCODE = 'check_violation';
                END IF;
                IF NOT EXISTS (SELECT 1 FROM content.items i WHERE i.id = NEW.item_id AND i.content_type = 'McqQuestion' AND i.status = 'Active' AND i.class_id = test_class) THEN
                    RAISE EXCEPTION 'assessment.test_questions: a question is an active McqQuestion item of the test''s class' USING ERRCODE = 'check_violation';
                END IF;
            END IF;
            -- (Nested: a record field is resolved only when its statement runs; test_translations has no item_id.)
            IF TG_TABLE_NAME = 'test_questions' AND TG_OP = 'UPDATE' THEN
                IF NEW.item_id IS DISTINCT FROM OLD.item_id THEN
                    RAISE EXCEPTION 'assessment.test_questions: the item of a question is immutable' USING ERRCODE = 'check_violation';
                END IF;
            END IF;
            IF TG_OP = 'DELETE' THEN
                RETURN OLD;
            END IF;
            RETURN NEW;
        END;
        $$;

        CREATE OR REPLACE FUNCTION assessment.test_attempts_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            ungraded int;
            correct int;
            total int;
        BEGIN
            IF OLD.status <> 'InProgress' OR NEW.status NOT IN ('Submitted', 'Expired')
               OR (to_jsonb(NEW) - ARRAY['status', 'correct_count', 'finished_at']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['status', 'correct_count', 'finished_at']) THEN
                RAISE EXCEPTION 'assessment.test_attempts: an attempt changes only once, from InProgress to Submitted or Expired' USING ERRCODE = 'check_violation';
            END IF;
            SELECT count(*), count(*) FILTER (WHERE a.is_correct IS NULL), count(*) FILTER (WHERE a.is_correct)
            INTO total, ungraded, correct
            FROM assessment.test_attempt_answers a WHERE a.attempt_id = NEW.id;
            IF total <> NEW.question_count OR ungraded <> 0 OR correct <> NEW.correct_count THEN
                RAISE EXCEPTION 'assessment.test_attempts: a finished attempt has every question graded and its correct count' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        """;
}
