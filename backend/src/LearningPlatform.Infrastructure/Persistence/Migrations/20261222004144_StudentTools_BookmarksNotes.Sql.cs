namespace LearningPlatform.Infrastructure.Persistence.Migrations;

/// <summary>
/// The SQL part of <c>StudentTools_BookmarksNotes</c> (L9a): the cross-table rules of bookmarks and notes EF Core cannot
/// model. Violations raise SQLSTATE 23514 (check_violation) with a message naming the rule (never a note's text).
/// <list type="bullet">
/// <item>A bookmark or note belongs to a Student account; its class is its target's class (a lesson is a TextNote or
/// Video item, never a question); at most 1000 of each per Student, counted under the same transaction-scoped lock the
/// API takes (<c>student_tools.student:&lt;id&gt;</c>), so concurrent inserts cannot pass the limit.</item>
/// <item>A bookmark never changes (removed and added again instead). A note changes only its text, one version step and
/// a later <c>updated_at</c> at a time; it starts at version 1.</item>
/// <item>Bookmarks and notes are deleted only one by one by their Student (the API's DELETE); TRUNCATE is refused.</item>
/// </list>
/// Whether the Student may see the target now (approved class, anchor visible, entitlement) is the application's rule.
/// </summary>
internal static class StudentToolsSql
{
    public const string Up = """
        CREATE FUNCTION student_tools.reject_change() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'student_tools.%: % is not allowed', TG_TABLE_NAME, TG_OP USING ERRCODE = 'check_violation';
        END;
        $$;

        CREATE TRIGGER trg_bookmarks_no_update BEFORE UPDATE ON student_tools.bookmarks FOR EACH ROW EXECUTE FUNCTION student_tools.reject_change();
        CREATE TRIGGER trg_bookmarks_no_truncate BEFORE TRUNCATE ON student_tools.bookmarks FOR EACH STATEMENT EXECUTE FUNCTION student_tools.reject_change();
        CREATE TRIGGER trg_notes_no_truncate BEFORE TRUNCATE ON student_tools.notes FOR EACH STATEMENT EXECUTE FUNCTION student_tools.reject_change();

        CREATE FUNCTION student_tools.bookmarks_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            target_class uuid;
        BEGIN
            PERFORM pg_advisory_xact_lock(hashtextextended('student_tools.student:' || NEW.student_id::text, 0));
            IF NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.id = NEW.student_id AND u.role_id = '00000000-0000-7000-8000-000000000004') THEN
                RAISE EXCEPTION 'student_tools.bookmarks: a bookmark belongs to a Student account' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.target_kind = 'Lesson' THEN
                SELECT i.class_id INTO target_class FROM content.items i WHERE i.id = NEW.content_item_id AND i.content_type IN ('TextNote', 'Video');
            ELSIF NEW.target_kind = 'Quiz' THEN
                SELECT q.class_id INTO target_class FROM assessment.quizzes q WHERE q.id = NEW.quiz_id;
            ELSE
                SELECT t.class_id INTO target_class FROM assessment.tests t WHERE t.id = NEW.test_id;
            END IF;
            IF target_class IS DISTINCT FROM NEW.class_id THEN
                RAISE EXCEPTION 'student_tools.bookmarks: the class is the target''s class, and a lesson is a TextNote or Video item' USING ERRCODE = 'check_violation';
            END IF;
            IF (SELECT count(*) FROM student_tools.bookmarks b WHERE b.student_id = NEW.student_id) >= 1000 THEN
                RAISE EXCEPTION 'student_tools.bookmarks: at most 1000 bookmarks per Student' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_bookmarks_before_insert BEFORE INSERT ON student_tools.bookmarks FOR EACH ROW EXECUTE FUNCTION student_tools.bookmarks_before_insert();

        CREATE FUNCTION student_tools.notes_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            PERFORM pg_advisory_xact_lock(hashtextextended('student_tools.student:' || NEW.student_id::text, 0));
            IF NOT EXISTS (SELECT 1 FROM identity.users u WHERE u.id = NEW.student_id AND u.role_id = '00000000-0000-7000-8000-000000000004') THEN
                RAISE EXCEPTION 'student_tools.notes: a note belongs to a Student account' USING ERRCODE = 'check_violation';
            END IF;
            IF NOT EXISTS (SELECT 1 FROM content.items i
                           WHERE i.id = NEW.content_item_id AND i.class_id = NEW.class_id AND i.content_type IN ('TextNote', 'Video')) THEN
                RAISE EXCEPTION 'student_tools.notes: a note is on a lesson (a TextNote or Video item) of its class' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.version <> 1 OR NEW.updated_at <> NEW.created_at THEN
                RAISE EXCEPTION 'student_tools.notes: a new note is version 1' USING ERRCODE = 'check_violation';
            END IF;
            IF (SELECT count(*) FROM student_tools.notes n WHERE n.student_id = NEW.student_id) >= 1000 THEN
                RAISE EXCEPTION 'student_tools.notes: at most 1000 notes per Student' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_notes_before_insert BEFORE INSERT ON student_tools.notes FOR EACH ROW EXECUTE FUNCTION student_tools.notes_before_insert();

        CREATE FUNCTION student_tools.notes_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            IF NEW.id <> OLD.id OR NEW.student_id <> OLD.student_id OR NEW.content_item_id <> OLD.content_item_id
               OR NEW.class_id <> OLD.class_id OR NEW.created_at <> OLD.created_at THEN
                RAISE EXCEPTION 'student_tools.notes: only a note''s text changes' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.version <> OLD.version + 1 OR NEW.updated_at < OLD.updated_at THEN
                RAISE EXCEPTION 'student_tools.notes: a change is one version step with a later updated_at' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_notes_before_update BEFORE UPDATE ON student_tools.notes FOR EACH ROW EXECUTE FUNCTION student_tools.notes_before_update();
        """;

    /// <summary>Run first in Down: bookmarks and notes are the Students' own data, so a database that holds any refuses the rollback.</summary>
    public const string DownGuard = """
        DO $$
        BEGIN
            IF EXISTS (SELECT 1 FROM student_tools.bookmarks) OR EXISTS (SELECT 1 FROM student_tools.notes) THEN
                RAISE EXCEPTION 'StudentTools_BookmarksNotes cannot be rolled back: Students'' bookmarks or notes exist' USING ERRCODE = 'check_violation';
            END IF;
        END;
        $$;
        """;

    public const string Down = """
        DROP TRIGGER trg_notes_before_update ON student_tools.notes;
        DROP FUNCTION student_tools.notes_before_update();
        DROP TRIGGER trg_notes_before_insert ON student_tools.notes;
        DROP FUNCTION student_tools.notes_before_insert();
        DROP TRIGGER trg_bookmarks_before_insert ON student_tools.bookmarks;
        DROP FUNCTION student_tools.bookmarks_before_insert();
        DROP TRIGGER trg_notes_no_truncate ON student_tools.notes;
        DROP TRIGGER trg_bookmarks_no_truncate ON student_tools.bookmarks;
        DROP TRIGGER trg_bookmarks_no_update ON student_tools.bookmarks;
        DROP FUNCTION student_tools.reject_change();
        """;
}
