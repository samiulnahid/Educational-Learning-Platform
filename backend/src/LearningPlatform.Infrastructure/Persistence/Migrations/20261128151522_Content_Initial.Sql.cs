namespace LearningPlatform.Infrastructure.Persistence.Migrations;

/// <summary>
/// The SQL part of <c>Content_Initial</c> (C0): the cross-row and cross-table invariants EF Core cannot model. Every
/// rule is enforced by PostgreSQL itself, so a bug or a hand-written statement cannot break it:
/// <list type="bullet">
/// <item>Composite keys: a decision copies its version's author (<c>(version_id, author_id)</c>), so
/// <c>actor_id &lt;&gt; author_id</c> is a plain CHECK (I-11, reviewer ≠ author, SuperAdmin included); a version's
/// approval, revision and restore references name a decision OF THAT VERSION with the right kind; a source version
/// belongs to the same item.</item>
/// <item>The published-version pointer (G4) is a DEFERRABLE INITIALLY DEFERRED composite foreign key to
/// <c>versions(item_id, id, state)</c> with the constant state <c>'Published'</c>, and a deferred constraint trigger
/// checks the other direction (a Published version is the item's pointer) and the archived-item rule (C5) at
/// commit, after the ordered statements of one change.</item>
/// <item>Row triggers: the state machine (whitelisted transitions, and only the columns each transition sets),
/// immutable and write-once columns, submit needs a translation in the required language (C1), translations change
/// only while their version is a Draft, decisions are append-only and only for a version in the right state,
/// versions are archived by their authors, an item's class is its anchor's class, nothing is ever deleted.</item>
/// </list>
/// Violations raise SQLSTATE 23514 (check_violation) with a message naming the rule; immediate ones fail the
/// statement, deferred ones fail the COMMIT. Either way the whole transaction rolls back.
/// </summary>
internal static class ContentInitialSql
{
    public const string Up = """
        -- ---- Keys for the composite foreign keys -----------------------------------------------------------------
        ALTER TABLE content.versions ADD CONSTRAINT ux_versions_item_id_id_state UNIQUE (item_id, id, state);
        ALTER TABLE content.versions ADD CONSTRAINT ux_versions_item_id_id UNIQUE (item_id, id);
        ALTER TABLE content.versions ADD CONSTRAINT ux_versions_id_author_id UNIQUE (id, author_id);
        ALTER TABLE content.version_decisions ADD CONSTRAINT ux_version_decisions_id_version_id_kind UNIQUE (id, version_id, kind);

        -- A decision belongs to a version and copies its author (I-11 through ck_version_decisions_actor_not_author).
        ALTER TABLE content.version_decisions ADD CONSTRAINT fk_version_decisions_versions_version_id_author_id
            FOREIGN KEY (version_id, author_id) REFERENCES content.versions (id, author_id) ON UPDATE RESTRICT ON DELETE RESTRICT;
        CREATE INDEX ix_version_decisions_version_id_author_id ON content.version_decisions (version_id, author_id);

        -- The decision references of a version: a decision of this version, of the matching kind.
        ALTER TABLE content.versions ADD CONSTRAINT fk_versions_approval_decision
            FOREIGN KEY (approval_decision_id, id, approval_kind) REFERENCES content.version_decisions (id, version_id, kind) ON DELETE RESTRICT;
        ALTER TABLE content.versions ADD CONSTRAINT fk_versions_revision_decision
            FOREIGN KEY (revision_decision_id, id, revision_kind) REFERENCES content.version_decisions (id, version_id, kind) ON DELETE RESTRICT;
        ALTER TABLE content.versions ADD CONSTRAINT fk_versions_restore_decision
            FOREIGN KEY (restore_decision_id, id, restore_kind) REFERENCES content.version_decisions (id, version_id, kind) ON DELETE RESTRICT;

        -- A revision starts from a version of the same item.
        ALTER TABLE content.versions ADD CONSTRAINT fk_versions_source_version
            FOREIGN KEY (item_id, source_version_id) REFERENCES content.versions (item_id, id) ON DELETE RESTRICT;
        CREATE INDEX ix_versions_item_id_source_version_id ON content.versions (item_id, source_version_id) WHERE source_version_id IS NOT NULL;

        -- G4: the pointer names a Published version of the same item (checked at commit).
        ALTER TABLE content.items ADD CONSTRAINT fk_items_published_version
            FOREIGN KEY (id, published_version_id, published_state) REFERENCES content.versions (item_id, id, state)
            ON DELETE RESTRICT DEFERRABLE INITIALLY DEFERRED;

        -- ---- Shared --------------------------------------------------------------------------------------------
        CREATE FUNCTION content.reject_change() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            RAISE EXCEPTION 'content: % on %.% is not allowed', TG_OP, TG_TABLE_SCHEMA, TG_TABLE_NAME USING ERRCODE = 'check_violation';
        END;
        $$;

        -- Nothing is ever deleted (OB-39: every version and decision is kept); decisions are append-only.
        CREATE TRIGGER trg_items_no_delete BEFORE DELETE ON content.items FOR EACH ROW EXECUTE FUNCTION content.reject_change();
        CREATE TRIGGER trg_items_no_truncate BEFORE TRUNCATE ON content.items FOR EACH STATEMENT EXECUTE FUNCTION content.reject_change();
        CREATE TRIGGER trg_versions_no_delete BEFORE DELETE ON content.versions FOR EACH ROW EXECUTE FUNCTION content.reject_change();
        CREATE TRIGGER trg_versions_no_truncate BEFORE TRUNCATE ON content.versions FOR EACH STATEMENT EXECUTE FUNCTION content.reject_change();
        CREATE TRIGGER trg_version_decisions_append_only BEFORE UPDATE OR DELETE ON content.version_decisions FOR EACH ROW EXECUTE FUNCTION content.reject_change();
        CREATE TRIGGER trg_version_decisions_no_truncate BEFORE TRUNCATE ON content.version_decisions FOR EACH STATEMENT EXECUTE FUNCTION content.reject_change();
        CREATE TRIGGER trg_text_note_translations_no_truncate BEFORE TRUNCATE ON content.text_note_translations FOR EACH STATEMENT EXECUTE FUNCTION content.reject_change();

        -- ---- Items ---------------------------------------------------------------------------------------------
        -- The class of an anchor (NULL when the anchor or any ancestor is missing or deleted).
        CREATE FUNCTION content.anchor_class_id(kind text, subject uuid, chapter uuid, topic uuid, subtopic uuid, class uuid)
        RETURNS uuid LANGUAGE sql STABLE AS $$
            SELECT CASE kind
                WHEN 'Class' THEN (SELECT k.id FROM academic.classes k WHERE k.id = class)
                WHEN 'Subject' THEN (SELECT s.class_id FROM academic.subjects s WHERE s.id = subject AND NOT s.is_deleted)
                WHEN 'Chapter' THEN (SELECT s.class_id FROM academic.chapters c JOIN academic.subjects s ON s.id = c.subject_id
                                     WHERE c.id = chapter AND NOT c.is_deleted AND NOT s.is_deleted)
                WHEN 'Topic' THEN (SELECT s.class_id FROM academic.topics t JOIN academic.chapters c ON c.id = t.chapter_id
                                   JOIN academic.subjects s ON s.id = c.subject_id
                                   WHERE t.id = topic AND NOT t.is_deleted AND NOT c.is_deleted AND NOT s.is_deleted)
                WHEN 'Subtopic' THEN (SELECT s.class_id FROM academic.subtopics st JOIN academic.topics t ON t.id = st.topic_id
                                      JOIN academic.chapters c ON c.id = t.chapter_id JOIN academic.subjects s ON s.id = c.subject_id
                                      WHERE st.id = subtopic AND NOT st.is_deleted AND NOT t.is_deleted AND NOT c.is_deleted AND NOT s.is_deleted)
            END
        $$;

        CREATE FUNCTION content.items_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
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
        CREATE TRIGGER trg_items_before_insert BEFORE INSERT ON content.items FOR EACH ROW EXECUTE FUNCTION content.items_before_insert();

        CREATE FUNCTION content.items_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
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
        CREATE TRIGGER trg_items_before_update BEFORE UPDATE ON content.items FOR EACH ROW EXECUTE FUNCTION content.items_before_update();

        -- ---- Versions ------------------------------------------------------------------------------------------
        CREATE FUNCTION content.versions_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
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
        CREATE TRIGGER trg_versions_before_insert BEFORE INSERT ON content.versions FOR EACH ROW EXECUTE FUNCTION content.versions_before_insert();

        CREATE FUNCTION content.versions_before_update() RETURNS trigger LANGUAGE plpgsql AS $$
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
        CREATE TRIGGER trg_versions_before_update BEFORE UPDATE ON content.versions FOR EACH ROW EXECUTE FUNCTION content.versions_before_update();

        -- ---- Translations: only while the version is a Draft -----------------------------------------------------
        CREATE FUNCTION content.translations_require_draft() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            target uuid;
            version_state text;
        BEGIN
            IF TG_OP = 'DELETE' THEN
                target := OLD.version_id;
            ELSE
                target := NEW.version_id;
            END IF;
            IF TG_OP = 'UPDATE' THEN
                IF NEW.version_id IS DISTINCT FROM OLD.version_id OR NEW.language_code IS DISTINCT FROM OLD.language_code
                   OR NEW.created_at IS DISTINCT FROM OLD.created_at THEN
                    RAISE EXCEPTION 'content.text_note_translations: the key and creation time are immutable' USING ERRCODE = 'check_violation';
                END IF;
            END IF;
            -- FOR SHARE waits for a concurrent submit of the version and then sees its committed state.
            SELECT state INTO version_state FROM content.versions WHERE id = target FOR SHARE;
            IF version_state IS DISTINCT FROM 'Draft' THEN
                RAISE EXCEPTION 'content.text_note_translations: translations change only while the version is a Draft' USING ERRCODE = 'check_violation';
            END IF;
            IF TG_OP = 'DELETE' THEN
                RETURN OLD;
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_text_note_translations_require_draft BEFORE INSERT OR UPDATE OR DELETE ON content.text_note_translations
            FOR EACH ROW EXECUTE FUNCTION content.translations_require_draft();

        -- ---- Decisions: only for a version in the matching state ----------------------------------------------------
        CREATE FUNCTION content.decisions_before_insert() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            version_state text;
        BEGIN
            SELECT state INTO version_state FROM content.versions WHERE id = NEW.version_id FOR SHARE;
            IF NEW.kind IN ('Approved', 'RevisionRequested') AND version_state IS DISTINCT FROM 'Submitted' THEN
                RAISE EXCEPTION 'content.version_decisions: a review decision is for a Submitted version' USING ERRCODE = 'check_violation';
            END IF;
            IF NEW.kind = 'Restored' AND (version_state IS DISTINCT FROM 'Superseded' OR NOT EXISTS (
                SELECT 1 FROM content.version_decisions d WHERE d.version_id = NEW.version_id AND d.kind = 'Approved')) THEN
                RAISE EXCEPTION 'content.version_decisions: only an approved, Superseded version is restored' USING ERRCODE = 'check_violation';
            END IF;
            RETURN NEW;
        END;
        $$;
        CREATE TRIGGER trg_version_decisions_before_insert BEFORE INSERT ON content.version_decisions
            FOR EACH ROW EXECUTE FUNCTION content.decisions_before_insert();

        -- ---- Deferred: item and version consistency at COMMIT ---------------------------------------------------------
        CREATE FUNCTION content.check_item_consistency() RETURNS trigger LANGUAGE plpgsql AS $$
        DECLARE
            -- Through jsonb: the function serves both tables, whose rows have different fields.
            target uuid := (to_jsonb(NEW) ->> CASE WHEN TG_TABLE_NAME = 'items' THEN 'id' ELSE 'item_id' END)::uuid;
            item_row content.items%ROWTYPE;
        BEGIN
            SELECT * INTO item_row FROM content.items WHERE id = target;
            -- G4: a Published version is the item's pointer (the pointer FK checks the other direction).
            IF EXISTS (SELECT 1 FROM content.versions v WHERE v.item_id = target AND v.state = 'Published'
                       AND v.id IS DISTINCT FROM item_row.published_version_id) THEN
                RAISE EXCEPTION 'content: the Published version of item % is not its published_version_id', target USING ERRCODE = 'check_violation';
            END IF;
            -- C5: an Archived item has no Draft, Submitted or Published version.
            IF item_row.status = 'Archived' AND EXISTS (SELECT 1 FROM content.versions v WHERE v.item_id = target
                                                    AND v.state IN ('Draft', 'Submitted', 'Published')) THEN
                RAISE EXCEPTION 'content: Archived item % has an open or Published version', target USING ERRCODE = 'check_violation';
            END IF;
            RETURN NULL;
        END;
        $$;
        CREATE CONSTRAINT TRIGGER trg_items_consistency AFTER INSERT OR UPDATE ON content.items
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION content.check_item_consistency();
        CREATE CONSTRAINT TRIGGER trg_versions_consistency AFTER INSERT OR UPDATE ON content.versions
            DEFERRABLE INITIALLY DEFERRED FOR EACH ROW EXECUTE FUNCTION content.check_item_consistency();
        """;

    public const string Down = """
        DROP TRIGGER trg_versions_consistency ON content.versions;
        DROP TRIGGER trg_items_consistency ON content.items;
        DROP FUNCTION content.check_item_consistency();
        DROP TRIGGER trg_version_decisions_before_insert ON content.version_decisions;
        DROP FUNCTION content.decisions_before_insert();
        DROP TRIGGER trg_text_note_translations_require_draft ON content.text_note_translations;
        DROP FUNCTION content.translations_require_draft();
        DROP TRIGGER trg_versions_before_update ON content.versions;
        DROP FUNCTION content.versions_before_update();
        DROP TRIGGER trg_versions_before_insert ON content.versions;
        DROP FUNCTION content.versions_before_insert();
        DROP TRIGGER trg_items_before_update ON content.items;
        DROP FUNCTION content.items_before_update();
        DROP TRIGGER trg_items_before_insert ON content.items;
        DROP FUNCTION content.items_before_insert();
        DROP FUNCTION content.anchor_class_id(text, uuid, uuid, uuid, uuid, uuid);
        DROP TRIGGER trg_text_note_translations_no_truncate ON content.text_note_translations;
        DROP TRIGGER trg_version_decisions_no_truncate ON content.version_decisions;
        DROP TRIGGER trg_version_decisions_append_only ON content.version_decisions;
        DROP TRIGGER trg_versions_no_truncate ON content.versions;
        DROP TRIGGER trg_versions_no_delete ON content.versions;
        DROP TRIGGER trg_items_no_truncate ON content.items;
        DROP TRIGGER trg_items_no_delete ON content.items;
        DROP FUNCTION content.reject_change();

        ALTER TABLE content.items DROP CONSTRAINT fk_items_published_version;
        ALTER TABLE content.versions DROP CONSTRAINT fk_versions_source_version;
        DROP INDEX content.ix_versions_item_id_source_version_id;
        ALTER TABLE content.versions DROP CONSTRAINT fk_versions_restore_decision;
        ALTER TABLE content.versions DROP CONSTRAINT fk_versions_revision_decision;
        ALTER TABLE content.versions DROP CONSTRAINT fk_versions_approval_decision;
        DROP INDEX content.ix_version_decisions_version_id_author_id;
        ALTER TABLE content.version_decisions DROP CONSTRAINT fk_version_decisions_versions_version_id_author_id;
        ALTER TABLE content.version_decisions DROP CONSTRAINT ux_version_decisions_id_version_id_kind;
        ALTER TABLE content.versions DROP CONSTRAINT ux_versions_id_author_id;
        ALTER TABLE content.versions DROP CONSTRAINT ux_versions_item_id_id;
        ALTER TABLE content.versions DROP CONSTRAINT ux_versions_item_id_id_state;

        -- The grants of the three content permissions (role_permissions references the eligibility rows).
        DELETE FROM identity.role_permissions WHERE permission_id IN (
            '00000000-0000-7000-8000-000000000112', '00000000-0000-7000-8000-000000000113', '00000000-0000-7000-8000-000000000114');
        """;
}
