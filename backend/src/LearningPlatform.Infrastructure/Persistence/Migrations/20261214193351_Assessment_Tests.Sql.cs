namespace LearningPlatform.Infrastructure.Persistence.Migrations;

/// <summary>
/// The SQL part of <c>Assessment_Tests</c> (L6.1): the cross-row and cross-table invariants EF Core cannot model.
/// Violations raise SQLSTATE 23514 (check_violation) with a message naming the rule.
/// <list type="bullet">
/// <item>A test's class is its anchor's class; its texts, settings and questions change only while it is a Draft; the
/// status changes are whitelisted; Archived is final; its publisher is assigned only by publishing (never its author) and
/// cleared by leaving Published; a test is published only with every question pinned to the Published version of an
/// active, reserved McqQuestion item of its class; a test with attempts never returns to Draft; nothing is deleted.</item>
/// <item>An attempt starts InProgress on a Published test of its class inside the window, numbered after the Student's
/// earlier attempts and within the limit, with the deadline <c>least(started_at + duration, closes_at)</c>; its answers
/// show the test's pinned questions with a permutation of each version's options; a selection changes only while the
/// attempt is InProgress and its grade is unset; a grade is written once; the attempt finishes once with every question
/// graded and the matching correct count; a finished attempt is final; nothing is deleted.</item>
/// <item>A reserved question is an McqQuestion item; it is released only when no Published test whose window has not
/// closed (at the release instant) uses it; reservations are never deleted. A practice quiz attempt never pins a
/// reserved question (the L5 attempt trigger is extended; Down restores it).</item>
/// </list>
/// </summary>
internal static class AssessmentTestsSql
{
    public const string Up = """
        -- ---- nothing is deleted -------------------------------------------------------------------------------------
        CREATE TRIGGER trg_tests_no_delete BEFORE DELETE ON assessment.tests FOR EACH ROW EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_tests_no_truncate BEFORE TRUNCATE ON assessment.tests FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_test_translations_no_truncate BEFORE TRUNCATE ON assessment.test_translations FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_test_questions_no_truncate BEFORE TRUNCATE ON assessment.test_questions FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_test_attempts_no_delete BEFORE DELETE ON assessment.test_attempts FOR EACH ROW EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_test_attempts_no_truncate BEFORE TRUNCATE ON assessment.test_attempts FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_test_attempt_answers_no_delete BEFORE DELETE ON assessment.test_attempt_answers FOR EACH ROW EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_test_attempt_answers_no_truncate BEFORE TRUNCATE ON assessment.test_attempt_answers FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_reserved_questions_no_delete BEFORE DELETE ON assessment.reserved_questions FOR EACH ROW EXECUTE FUNCTION assessment.reject_change();
        CREATE TRIGGER trg_reserved_questions_no_truncate BEFORE TRUNCATE ON assessment.reserved_questions FOR EACH STATEMENT EXECUTE FUNCTION assessment.reject_change();

        -- ---- composite keys ------------------------------------------------------------------------------------------
        -- A pinned test question is a version of its own item; an answer shows exactly a pinned question of its test.
        ALTER TABLE assessment.test_questions ADD CONSTRAINT fk_test_questions_versions_item_id_version_id
            FOREIGN KEY (item_id, version_id) REFERENCES content.versions (item_id, id) ON DELETE RESTRICT;
        ALTER TABLE assessment.test_attempt_answers ADD CONSTRAINT fk_test_attempt_answers_test_questions
            FOREIGN KEY (test_id, question_position, version_id) REFERENCES assessment.test_questions (test_id, position, version_id) ON DELETE RESTRICT;

        -- ---- tests ---------------------------------------------------------------------------------------------------
        CREATE FUNCTION assessment.tests_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW.status <> 'Draft' OR NEW.is_preview OR NEW.published_at IS NOT NULL OR NEW.published_by IS NOT NULL OR NEW.archived_at IS NOT NULL THEN
                RAISE EXCEPTION 'assessment.tests: a new test is an unpublished Draft' USING ERRCODE = 'check_violation';
            END IF;
            IF content.anchor_class_id(NEW.anchor_kind, NEW.subject_id, NEW.chapter_id, NEW.topic_id, NEW.subtopic_id, NEW.class_id)
                IS DISTINCT FROM NEW.class_id THEN
                RAISE EXCEPTION 'assessment.tests: class_id must be the class of an existing, non-deleted anchor' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_tests_before_insert BEFORE INSERT ON assessment.tests FOR EACH ROW EXECUTE FUNCTION assessment.tests_before_insert();

        CREATE FUNCTION assessment.tests_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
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
        CREATE TRIGGER trg_tests_before_update BEFORE UPDATE ON assessment.tests FOR EACH ROW EXECUTE FUNCTION assessment.tests_before_update();

        CREATE FUNCTION assessment.test_children_require_draft() RETURNS trigger LANGUAGE plpgsql AS $$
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
        CREATE TRIGGER trg_test_translations_require_draft BEFORE INSERT OR UPDATE OR DELETE ON assessment.test_translations
            FOR EACH ROW EXECUTE FUNCTION assessment.test_children_require_draft();
        CREATE TRIGGER trg_test_questions_require_draft BEFORE INSERT OR UPDATE OR DELETE ON assessment.test_questions
            FOR EACH ROW EXECUTE FUNCTION assessment.test_children_require_draft();

        -- ---- reservations --------------------------------------------------------------------------------------------
        CREATE FUNCTION assessment.reserved_questions_before_write() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF TG_OP = 'UPDATE' AND NEW.item_id IS DISTINCT FROM OLD.item_id THEN
                RAISE EXCEPTION 'assessment.reserved_questions: the item of a reservation is immutable' USING ERRCODE = 'check_violation';
            END IF;
            IF NOT EXISTS (SELECT 1 FROM content.items i WHERE i.id = NEW.item_id AND i.content_type = 'McqQuestion') THEN
                RAISE EXCEPTION 'assessment.reserved_questions: only McqQuestion items are reserved' USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP = 'UPDATE' AND OLD.is_reserved AND NOT NEW.is_reserved
               AND EXISTS (
                    SELECT 1 FROM assessment.test_questions q JOIN assessment.tests t ON t.id = q.test_id
                    WHERE q.item_id = NEW.item_id AND t.status = 'Published' AND t.closes_at > NEW.changed_at) THEN
                RAISE EXCEPTION 'assessment.reserved_questions: a question used by a Published test whose window has not closed stays reserved' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_reserved_questions_before_write BEFORE INSERT OR UPDATE ON assessment.reserved_questions
            FOR EACH ROW EXECUTE FUNCTION assessment.reserved_questions_before_write();

        -- ---- attempts ------------------------------------------------------------------------------------------------
        CREATE FUNCTION assessment.test_attempts_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            t assessment.tests%ROWTYPE;
            earlier int;
            questions int;
        BEGIN
            IF NEW.status <> 'InProgress' OR NEW.correct_count IS NOT NULL OR NEW.finished_at IS NOT NULL THEN
                RAISE EXCEPTION 'assessment.test_attempts: a new attempt is InProgress' USING ERRCODE = 'check_violation';
            END IF;
            SELECT * INTO t FROM assessment.tests WHERE id = NEW.test_id;
            IF t.status IS DISTINCT FROM 'Published' OR t.class_id <> NEW.class_id THEN
                RAISE EXCEPTION 'assessment.test_attempts: an attempt starts on a Published test of its class' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.started_at < t.opens_at OR NEW.started_at >= t.closes_at THEN
                RAISE EXCEPTION 'assessment.test_attempts: an attempt starts inside the test''s window' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.deadline_at IS DISTINCT FROM LEAST(NEW.started_at + make_interval(mins => t.duration_minutes), t.closes_at) THEN
                RAISE EXCEPTION 'assessment.test_attempts: the deadline is the earlier of the start plus the duration and the window close' USING ERRCODE = 'check_violation';
            END IF;
            SELECT count(*) INTO earlier FROM assessment.test_attempts a WHERE a.test_id = NEW.test_id AND a.student_id = NEW.student_id;
            IF NEW.attempt_number <> earlier + 1 OR NEW.attempt_number > t.max_attempts THEN
                RAISE EXCEPTION 'assessment.test_attempts: attempts are numbered in order within the test''s attempt limit' USING ERRCODE = 'check_violation';
            END IF;
            SELECT count(*) INTO questions FROM assessment.test_questions q WHERE q.test_id = NEW.test_id;
            IF NEW.question_count <> questions THEN
                RAISE EXCEPTION 'assessment.test_attempts: an attempt has every question of its test' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_test_attempts_before_insert BEFORE INSERT ON assessment.test_attempts FOR EACH ROW EXECUTE FUNCTION assessment.test_attempts_before_insert();

        CREATE FUNCTION assessment.test_attempts_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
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
        CREATE TRIGGER trg_test_attempts_before_update BEFORE UPDATE ON assessment.test_attempts FOR EACH ROW EXECUTE FUNCTION assessment.test_attempts_before_update();

        CREATE FUNCTION assessment.test_attempt_answers_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            attempt_status text;
            attempt_test uuid;
            attempt_count int;
        BEGIN
            SELECT a.status, a.test_id, a.question_count INTO attempt_status, attempt_test, attempt_count
            FROM assessment.test_attempts a WHERE a.id = NEW.attempt_id;
            IF attempt_status IS DISTINCT FROM 'InProgress' OR attempt_test IS DISTINCT FROM NEW.test_id OR NEW.position > attempt_count THEN
                RAISE EXCEPTION 'assessment.test_attempt_answers: questions are added to an InProgress attempt of the same test within its count' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.selected_option_ids IS NOT NULL OR NEW.is_correct IS NOT NULL THEN
                RAISE EXCEPTION 'assessment.test_attempt_answers: a new question is unanswered' USING ERRCODE = 'check_violation';
            END IF;
            IF (SELECT array_agg(o.id ORDER BY o.id) FROM content.question_options o WHERE o.version_id = NEW.version_id)
               IS DISTINCT FROM (SELECT array_agg(x ORDER BY x) FROM unnest(NEW.option_order) AS x) THEN
                RAISE EXCEPTION 'assessment.test_attempt_answers: the option order is a permutation of the version''s options' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_test_attempt_answers_before_insert BEFORE INSERT ON assessment.test_attempt_answers FOR EACH ROW EXECUTE FUNCTION assessment.test_attempt_answers_before_insert();

        CREATE FUNCTION assessment.test_attempt_answers_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF (to_jsonb(NEW) - ARRAY['selected_option_ids', 'is_correct']) IS DISTINCT FROM (to_jsonb(OLD) - ARRAY['selected_option_ids', 'is_correct']) THEN
                RAISE EXCEPTION 'assessment.test_attempt_answers: only the selection and the grade change' USING ERRCODE = 'check_violation';
            END IF;
            IF OLD.is_correct IS NOT NULL THEN
                RAISE EXCEPTION 'assessment.test_attempt_answers: a graded answer is final' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.is_correct IS NOT NULL AND NEW.selected_option_ids IS DISTINCT FROM OLD.selected_option_ids THEN
                RAISE EXCEPTION 'assessment.test_attempt_answers: grading never changes the selection' USING ERRCODE = 'check_violation';
            END IF;
            IF (SELECT a.status FROM assessment.test_attempts a WHERE a.id = NEW.attempt_id) IS DISTINCT FROM 'InProgress' THEN
                RAISE EXCEPTION 'assessment.test_attempt_answers: answers change only while the attempt is InProgress' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_test_attempt_answers_before_update BEFORE UPDATE ON assessment.test_attempt_answers FOR EACH ROW EXECUTE FUNCTION assessment.test_attempt_answers_before_update();

        -- ---- L5: a practice attempt never pins a reserved question ----------------------------------------------------
        CREATE OR REPLACE FUNCTION assessment.attempt_questions_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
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
            IF EXISTS (SELECT 1 FROM assessment.reserved_questions r WHERE r.item_id = NEW.item_id AND r.is_reserved) THEN
                RAISE EXCEPTION 'assessment.attempt_questions: a question reserved for tests is never offered in practice' USING ERRCODE = 'check_violation';
            END IF;
            IF (SELECT array_agg(o.id ORDER BY o.id) FROM content.question_options o WHERE o.version_id = NEW.version_id)
               IS DISTINCT FROM (SELECT array_agg(x ORDER BY x) FROM unnest(NEW.option_order) AS x) THEN
                RAISE EXCEPTION 'assessment.attempt_questions: the option order is a permutation of the version''s options' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        """;

    /// <summary>
    /// Run first in Down. Tests, attempts and reservations are never deleted, so a database that holds any refuses the
    /// rollback with a clear message.
    /// </summary>
    public const string DownGuard = """
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM assessment.tests) OR EXISTS (SELECT 1 FROM assessment.reserved_questions) THEN
                RAISE EXCEPTION 'Assessment_Tests cannot be rolled back: tests or question reservations exist (they are never deleted)' USING ERRCODE = 'check_violation';
            END IF;
        END;
        $$;
        """;

    public const string Down = """
        -- The L5 attempt trigger as Assessment_QuestionBank created it.
        CREATE OR REPLACE FUNCTION assessment.attempt_questions_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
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
        DROP TRIGGER trg_test_attempt_answers_before_update ON assessment.test_attempt_answers;
        DROP FUNCTION assessment.test_attempt_answers_before_update();
        DROP TRIGGER trg_test_attempt_answers_before_insert ON assessment.test_attempt_answers;
        DROP FUNCTION assessment.test_attempt_answers_before_insert();
        DROP TRIGGER trg_test_attempts_before_update ON assessment.test_attempts;
        DROP FUNCTION assessment.test_attempts_before_update();
        DROP TRIGGER trg_test_attempts_before_insert ON assessment.test_attempts;
        DROP FUNCTION assessment.test_attempts_before_insert();
        DROP TRIGGER trg_reserved_questions_before_write ON assessment.reserved_questions;
        DROP FUNCTION assessment.reserved_questions_before_write();
        DROP TRIGGER trg_test_translations_require_draft ON assessment.test_translations;
        DROP TRIGGER trg_test_questions_require_draft ON assessment.test_questions;
        DROP FUNCTION assessment.test_children_require_draft();
        DROP TRIGGER trg_tests_before_update ON assessment.tests;
        DROP FUNCTION assessment.tests_before_update();
        DROP TRIGGER trg_tests_before_insert ON assessment.tests;
        DROP FUNCTION assessment.tests_before_insert();
        DROP TRIGGER trg_tests_no_delete ON assessment.tests;
        DROP TRIGGER trg_tests_no_truncate ON assessment.tests;
        DROP TRIGGER trg_test_translations_no_truncate ON assessment.test_translations;
        DROP TRIGGER trg_test_questions_no_truncate ON assessment.test_questions;
        DROP TRIGGER trg_test_attempts_no_delete ON assessment.test_attempts;
        DROP TRIGGER trg_test_attempts_no_truncate ON assessment.test_attempts;
        DROP TRIGGER trg_test_attempt_answers_no_delete ON assessment.test_attempt_answers;
        DROP TRIGGER trg_test_attempt_answers_no_truncate ON assessment.test_attempt_answers;
        DROP TRIGGER trg_reserved_questions_no_delete ON assessment.reserved_questions;
        DROP TRIGGER trg_reserved_questions_no_truncate ON assessment.reserved_questions;
        ALTER TABLE assessment.test_attempt_answers DROP CONSTRAINT fk_test_attempt_answers_test_questions;
        ALTER TABLE assessment.test_questions DROP CONSTRAINT fk_test_questions_versions_item_id_version_id;
        -- Grants of the permissions go before the catalog rows (a delegated exam.manage or exam.grade would block their deletion).
        DELETE FROM identity.role_permissions WHERE permission_id IN ('00000000-0000-7000-8000-000000000117', '00000000-0000-7000-8000-000000000118');
        """;
}
