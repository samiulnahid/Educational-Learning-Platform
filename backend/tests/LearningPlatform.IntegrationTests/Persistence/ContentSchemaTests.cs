using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Persistence;

/// <summary>Own container: content rows can never be deleted, so these tests never share a database.</summary>
public sealed class ContentSchemaApiFactory : ContainersApiFactory;

/// <summary>
/// C0 (migration <c>Content_Initial</c>): every cross-row and cross-table invariant of the content schema, checked with
/// direct SQL against a DISPOSABLE PostgreSQL 18.6 database, so the database itself holds each rule whatever the
/// application does. Immediate rules fail the statement; deferred rules (the published-version pointer, the
/// Published ↔ pointer and archived-item consistency) fail the COMMIT, and a repair before the commit succeeds.
/// </summary>
public sealed class ContentSchemaTests(ContentSchemaApiFactory factory) : IClassFixture<ContentSchemaApiFactory>
{
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class7 = AcademicReferenceData.ClassId(7);
    private static readonly Guid Edition = AcademicReferenceData.InitialEditionId;

    private TestDatabase Db => new(factory.PostgresConnectionString);

    // ---------------------------------------------------------------- schema

    [Fact]
    public void Schema_HasTheDeferredPointerKey_TheCompositeKeys_AndTheTriggers()
    {
        Assert.Equal(["true|true"], Db.Column(
            "SELECT condeferrable::text || '|' || condeferred::text FROM pg_constraint WHERE conname = 'fk_items_published_version'"));
        foreach (var key in new[]
                 {
                     "fk_version_decisions_versions_version_id_author_id", "fk_versions_approval_decision", "fk_versions_revision_decision",
                     "fk_versions_restore_decision", "fk_versions_source_version", "ck_version_decisions_actor_not_author",
                 })
        {
            Assert.Equal(["false"], Db.Column($"SELECT condeferrable::text FROM pg_constraint WHERE conname = '{key}'"));
        }

        Assert.Equal(
            ["trg_items_consistency|true", "trg_versions_consistency|true"],
            Db.Column("SELECT tgname || '|' || tginitdeferred::text FROM pg_trigger WHERE tgname LIKE 'trg_%_consistency' ORDER BY tgname"));
        Assert.Equal(["16"], Db.Column("SELECT count(*)::text FROM information_schema.tables WHERE table_schema = 'content'")); // + version_assets, asset_objects (OB-61), four question tables (L4), three CQ tables (L6.2), videos and version_videos (L3.1), video_status_checks (L3.2a B2)
        Assert.Equal(
            ["trg_version_assets_require_draft", "trg_version_assets_track_object_delete", "trg_version_assets_track_object_insert"],
            Db.Column("SELECT tgname FROM pg_trigger WHERE tgrelid = 'content.version_assets'::regclass AND NOT tgisinternal ORDER BY tgname"));
        Assert.Equal(["trg_asset_objects_guard"], Db.Column("SELECT tgname FROM pg_trigger WHERE tgrelid = 'content.asset_objects'::regclass AND NOT tgisinternal"));
    }

    // ---------------------------------------------------------------- the whole workflow, statement by statement

    [Fact]
    public async Task Workflow_PublishSupersedeWithdrawRestore_InTheDocumentedOrder_Commits()
    {
        var (author, reviewer) = await UsersAsync();
        var item = NewItem(Class6, author);
        var v1 = SubmittedVersion(item, 1, author);

        // Approve and publish v1: decision, version, pointer.
        var d1 = Guid.NewGuid();
        await InTransactionAsync(Decision(d1, v1, author, reviewer, "Approved"), Publish(v1, d1), Pointer(item, v1));
        Assert.Equal($"Published|{v1}", Db.Single($"SELECT v.state || '|' || i.published_version_id FROM content.versions v JOIN content.items i ON i.id = v.item_id WHERE v.id = '{v1}'"));

        // v2 supersedes v1: the old version leaves Published first, then the new one is published, then the pointer moves.
        var v2 = SubmittedVersion(item, 2, author, source: v1);
        var d2 = Guid.NewGuid();
        await InTransactionAsync(
            Decision(d2, v2, author, reviewer, "Approved"),
            $"UPDATE content.versions SET state = 'Superseded', superseded_at = now() WHERE id = '{v1}'",
            Publish(v2, d2),
            Pointer(item, v2));

        // Withdraw v2 (pointer cleared), then restore v1 with a Restored decision.
        await InTransactionAsync(
            $"UPDATE content.versions SET state = 'Withdrawn', withdrawn_by = '{reviewer}', withdrawn_at = now(), withdrawal_reason_category = 'FactualError', withdrawal_reason = 'Wrong date.' WHERE id = '{v2}'",
            Pointer(item, null));
        var restore = Guid.NewGuid();
        await InTransactionAsync(
            $"INSERT INTO content.version_decisions (id, version_id, author_id, actor_id, kind, text, created_at) VALUES ('{restore}', '{v1}', '{author}', '{reviewer}', 'Restored', 'Back to v1.', now())",
            $"UPDATE content.versions SET state = 'Published', published_at = now(), restore_decision_id = '{restore}' WHERE id = '{v1}'",
            Pointer(item, v1));

        Assert.Equal(
            [$"1|Published|{d1}|{restore}", "2|Withdrawn|" + d2 + "|<null>"],
            Db.Rows($"SELECT number::text, state, approval_decision_id::text, restore_decision_id::text FROM content.versions WHERE item_id = '{item}' ORDER BY number")
                .Select(row => string.Join('|', row)));
    }

    // ---------------------------------------------------------------- G4: deferred pointer consistency

    [Fact]
    public async Task Pointer_PublishedWithoutMovingThePointer_FailsAtCommit_AndNothingIsKept()
    {
        var (author, reviewer) = await UsersAsync();
        var item = NewItem(Class6, author);
        var v1 = SubmittedVersion(item, 1, author);
        var decision = Guid.NewGuid();

        var refused = await CommitFailsAsync(Decision(decision, v1, author, reviewer, "Approved"), Publish(v1, decision));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Equal("Submitted|<null>|0", Db.Single(
            $"SELECT v.state || '|' || coalesce(i.published_version_id::text, '<null>') || '|' || (SELECT count(*) FROM content.version_decisions WHERE version_id = v.id) FROM content.versions v JOIN content.items i ON i.id = v.item_id WHERE v.id = '{v1}'"));
    }

    [Fact]
    public async Task Pointer_RepairedBeforeCommit_Commits()
    {
        var (author, reviewer) = await UsersAsync();
        var item = NewItem(Class6, author);
        var v1 = SubmittedVersion(item, 1, author);
        var decision = Guid.NewGuid();

        // The pointer first names a Submitted version (invalid until the version is published), then the version is
        // published in the same transaction: the deferred key is checked only at commit, when both agree.
        await InTransactionAsync(Decision(decision, v1, author, reviewer, "Approved"), Pointer(item, v1), Publish(v1, decision));

        Assert.Equal(v1.ToString(), Db.Single($"SELECT published_version_id::text FROM content.items WHERE id = '{item}'"));
    }

    [Fact]
    public async Task Pointer_ToANonPublishedVersion_OrToAnotherItemsVersion_FailsAtCommit()
    {
        var (author, reviewer) = await UsersAsync();
        var item = NewItem(Class6, author);
        var draft = DraftVersion(item, 1, author);
        var refused = await CommitFailsAsync(Pointer(item, draft));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
        Assert.Equal("fk_items_published_version", refused.ConstraintName);

        var other = NewItem(Class6, author);
        var published = PublishedVersion(other, 1, author, reviewer);
        refused = await CommitFailsAsync(Pointer(item, published));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
        Assert.Equal("<null>", Db.Single($"SELECT coalesce(published_version_id::text, '<null>') FROM content.items WHERE id = '{item}'"));
    }

    [Fact]
    public async Task Pointer_ClearedWhileAVersionStaysPublished_FailsAtCommit()
    {
        var (author, reviewer) = await UsersAsync();
        var item = NewItem(Class6, author);
        var v1 = PublishedVersion(item, 1, author, reviewer);

        var refused = await CommitFailsAsync(Pointer(item, null));

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Equal(v1.ToString(), Db.Single($"SELECT published_version_id::text FROM content.items WHERE id = '{item}'"));
    }

    [Fact]
    public async Task Published_TwoVersionsOfOneItem_AreRefusedImmediately()
    {
        var (author, reviewer) = await UsersAsync();
        var item = NewItem(Class6, author);
        PublishedVersion(item, 1, author, reviewer);
        var v2 = SubmittedVersion(item, 2, author);
        var decision = Guid.NewGuid();

        var refused = await StatementFailsAsync(Decision(decision, v2, author, reviewer, "Approved"), Publish(v2, decision));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, refused.SqlState);
        Assert.Equal("ux_versions_item_id_published", refused.ConstraintName);
    }

    [Fact]
    public async Task OpenVersions_TwoDraftsOrSubmittedOfOneItem_AreRefused()
    {
        var (author, _) = await UsersAsync();
        var item = NewItem(Class6, author);
        SubmittedVersion(item, 1, author);

        var refused = await StatementFailsAsync(InsertVersion(Guid.NewGuid(), item, 2, author));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, refused.SqlState);
        Assert.Equal("ux_versions_item_id_open", refused.ConstraintName);
    }

    // ---------------------------------------------------------------- I-11: reviewer ≠ author

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.SuperAdmin)]
    public async Task Decision_ByTheAuthor_IsRefused_ForEveryRole(string role)
    {
        var author = await NewUserAsync(SystemRoles.All.Single(candidate => candidate.Name == role).Id);
        var item = NewItem(Class6, author);
        var v1 = SubmittedVersion(item, 1, author);

        foreach (var kind in new[] { "Approved", "RevisionRequested" })
        {
            var text = kind == "Approved" ? "NULL" : "'Fix it.'";
            var refused = await StatementFailsAsync(
                $"INSERT INTO content.version_decisions (id, version_id, author_id, actor_id, kind, text, created_at) VALUES ('{Guid.NewGuid()}', '{v1}', '{author}', '{author}', '{kind}', {text}, now())");
            Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
            Assert.Equal("ck_version_decisions_actor_not_author", refused.ConstraintName);
        }
    }

    [Fact]
    public async Task Decision_WithAnAuthorThatIsNotTheVersionsAuthor_IsRefused()
    {
        var (author, reviewer) = await UsersAsync();
        var item = NewItem(Class6, author);
        var v1 = SubmittedVersion(item, 1, author);

        // Claiming another author (the reviewer's colleague) cannot bypass actor ≠ author: the author is the version's.
        var stranger = await NewUserAsync(SystemRoles.AcademicAdminId);
        var refused = await StatementFailsAsync(Decision(Guid.NewGuid(), v1, stranger, author, "Approved"));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
        Assert.Equal("fk_version_decisions_versions_version_id_author_id", refused.ConstraintName);
        Assert.Equal("0", Db.Single($"SELECT count(*)::text FROM content.version_decisions WHERE version_id = '{v1}' AND actor_id = '{reviewer}'"));
    }

    [Fact]
    public async Task VersionReferences_ToADecisionOfAnotherVersion_OrOfAnotherKind_AreRefused()
    {
        var (author, reviewer) = await UsersAsync();
        var item = NewItem(Class6, author);
        var other = NewItem(Class6, author);
        var otherVersion = SubmittedVersion(other, 1, author);
        var foreign = Guid.NewGuid();
        Db.Execute(Decision(foreign, otherVersion, author, reviewer, "Approved"));
        var v1 = SubmittedVersion(item, 1, author);

        var refused = await StatementFailsAsync(Publish(v1, foreign));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
        Assert.Equal("fk_versions_approval_decision", refused.ConstraintName);

        // A RevisionRequested decision of this very version cannot serve as its approval.
        var revision = Guid.NewGuid();
        Db.Execute($"INSERT INTO content.version_decisions (id, version_id, author_id, actor_id, kind, text, created_at) VALUES ('{revision}', '{v1}', '{author}', '{reviewer}', 'RevisionRequested', 'Fix it.', now())");
        refused = await StatementFailsAsync(Publish(v1, revision));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, refused.SqlState);
    }

    [Fact]
    public async Task Decisions_AreAppendOnly_AndOneReviewOutcomePerVersion()
    {
        var (author, reviewer) = await UsersAsync();
        var item = NewItem(Class6, author);
        var v1 = SubmittedVersion(item, 1, author);
        var decision = Guid.NewGuid();
        Db.Execute($"INSERT INTO content.version_decisions (id, version_id, author_id, actor_id, kind, text, created_at) VALUES ('{decision}', '{v1}', '{author}', '{reviewer}', 'RevisionRequested', 'Fix it.', now())");

        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync($"UPDATE content.version_decisions SET text = 'Changed.' WHERE id = '{decision}'")).SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync($"DELETE FROM content.version_decisions WHERE id = '{decision}'")).SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync("TRUNCATE content.version_decisions CASCADE")).SqlState);
        var second = await StatementFailsAsync(Decision(Guid.NewGuid(), v1, author, reviewer, "Approved"));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, second.SqlState);
        Assert.Equal("ux_version_decisions_version_id_outcome", second.ConstraintName);
    }

    [Fact]
    public async Task Decisions_OnlyForAVersionInTheMatchingState()
    {
        var (author, reviewer) = await UsersAsync();
        var item = NewItem(Class6, author);
        var draft = DraftVersion(item, 1, author);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync(Decision(Guid.NewGuid(), draft, author, reviewer, "Approved"))).SqlState);

        // A Restored decision needs an approved, Superseded version (never a Withdrawn one).
        var other = NewItem(Class6, author);
        var published = PublishedVersion(other, 1, author, reviewer);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync(
            $"INSERT INTO content.version_decisions (id, version_id, author_id, actor_id, kind, text, created_at) VALUES ('{Guid.NewGuid()}', '{published}', '{author}', '{reviewer}', 'Restored', 'Again.', now())")).SqlState);
        await InTransactionAsync(
            $"UPDATE content.versions SET state = 'Withdrawn', withdrawn_by = '{author}', withdrawn_at = now(), withdrawal_reason_category = 'Other', withdrawal_reason = 'Outdated.' WHERE id = '{published}'",
            Pointer(other, null));
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync(
            $"INSERT INTO content.version_decisions (id, version_id, author_id, actor_id, kind, text, created_at) VALUES ('{Guid.NewGuid()}', '{published}', '{author}', '{reviewer}', 'Restored', 'Again.', now())")).SqlState);
    }

    // ---------------------------------------------------------------- state machine and immutability

    [Theory]
    [InlineData("Draft", "Published")]
    [InlineData("Draft", "Retracted")]
    [InlineData("Submitted", "Draft")]
    [InlineData("Submitted", "Archived")]
    [InlineData("Published", "Draft")]
    [InlineData("Published", "Archived")]
    [InlineData("Withdrawn", "Published")]
    [InlineData("Archived", "Draft")]
    [InlineData("Retracted", "Submitted")]
    [InlineData("RevisionRequested", "Submitted")]
    public async Task Transition_NotInTheWhitelist_IsRefused(string from, string to)
    {
        var (author, reviewer) = await UsersAsync();
        var item = NewItem(Class6, author);
        var version = VersionIn(from, item, author, reviewer);

        var refused = await StatementFailsAsync($"UPDATE content.versions SET state = '{to}' WHERE id = '{version}'");

        Assert.True(refused.SqlState is PostgresErrorCodes.CheckViolation, refused.MessageText);
        Assert.Equal(from, Db.Single($"SELECT state FROM content.versions WHERE id = '{version}'"));
    }

    [Theory]
    [InlineData("author_id = gen_random_uuid()")]
    [InlineData("number = 9")]
    [InlineData("item_id = gen_random_uuid()")]
    [InlineData("created_at = now() - interval '1 day'")]
    [InlineData("source_version_id = id")]
    public async Task Version_ImmutableColumns_CannotChange(string assignment)
    {
        var (author, _) = await UsersAsync();
        var item = NewItem(Class6, author);
        var draft = DraftVersion(item, 1, author);

        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync($"UPDATE content.versions SET {assignment} WHERE id = '{draft}'")).SqlState);
    }

    [Fact]
    public async Task Version_TransitionMayChangeOnlyItsOwnColumns()
    {
        var (author, reviewer) = await UsersAsync();
        var item = NewItem(Class6, author);
        var submitted = SubmittedVersion(item, 1, author);

        // Retracting may not also rewrite the required language.
        var refused = await StatementFailsAsync($"UPDATE content.versions SET state = 'Retracted', retracted_at = now(), required_language_code = 'en' WHERE id = '{submitted}'");
        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);

        // A Published version keeps its approval when superseded.
        var other = NewItem(Class6, author);
        var published = PublishedVersion(other, 1, author, reviewer);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync(
            $"UPDATE content.versions SET state = 'Superseded', superseded_at = now(), approval_decision_id = NULL WHERE id = '{published}'")).SqlState);
    }

    [Fact]
    public async Task Submit_WithoutATranslationInTheRequiredLanguage_IsRefused()
    {
        var (author, _) = await UsersAsync();
        var item = NewItem(Class6, author);
        var draft = DraftVersion(item, 1, author, language: "en");

        var refused = await StatementFailsAsync($"UPDATE content.versions SET state = 'Submitted', submitted_at = now(), required_language_code = 'bn' WHERE id = '{draft}'");

        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
    }

    [Fact]
    public async Task Translations_ChangeOnlyWhileTheVersionIsADraft()
    {
        var (author, _) = await UsersAsync();
        var item = NewItem(Class6, author);
        var submitted = SubmittedVersion(item, 1, author);

        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync($"UPDATE content.text_note_translations SET body = 'Changed' WHERE version_id = '{submitted}'")).SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync($"DELETE FROM content.text_note_translations WHERE version_id = '{submitted}'")).SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync(
            $"INSERT INTO content.text_note_translations (version_id, language_code, title, body, created_at) VALUES ('{submitted}', 'en', 'T', 'B', now())")).SqlState);

        var other = NewItem(Class6, author);
        var draft = DraftVersion(other, 1, author);
        Db.Execute($"UPDATE content.text_note_translations SET body = 'Edited draft' WHERE version_id = '{draft}'");
        Assert.Equal("Edited draft", Db.Single($"SELECT body FROM content.text_note_translations WHERE version_id = '{draft}'"));
    }

    [Fact]
    public async Task VersionsAndItems_AreNeverDeleted()
    {
        var (author, _) = await UsersAsync();
        var item = NewItem(Class6, author);
        var draft = DraftVersion(item, 1, author);

        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync($"DELETE FROM content.versions WHERE id = '{draft}'")).SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync($"DELETE FROM content.items WHERE id = '{item}'")).SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync("TRUNCATE content.items CASCADE")).SqlState);
    }

    [Fact]
    public async Task Archive_ByAnyoneButTheAuthor_IsRefused()
    {
        var (author, reviewer) = await UsersAsync();
        var item = NewItem(Class6, author);
        var draft = DraftVersion(item, 1, author);

        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync(
            $"UPDATE content.versions SET state = 'Archived', archived_by = '{reviewer}', archived_at = now() WHERE id = '{draft}'")).SqlState);
        Db.Execute($"UPDATE content.versions SET state = 'Archived', archived_by = '{author}', archived_at = now() WHERE id = '{draft}'");
    }

    // ---------------------------------------------------------------- items

    [Fact]
    public async Task Item_ClassMustBeTheAnchorsClass_AndTheAnchorMustExist()
    {
        var (author, _) = await UsersAsync();
        var subject = NewSubject(Class6, author);

        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync(InsertItem(Guid.NewGuid(), Class7, "Subject", subject, author))).SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync(InsertItem(Guid.NewGuid(), Class6, "Class", Guid.NewGuid(), author))).SqlState);
        Db.Execute(InsertItem(Guid.NewGuid(), Class6, "Subject", subject, author));

        // A soft-deleted anchor is no anchor.
        var deleted = NewSubject(Class6, author);
        Db.Execute($"UPDATE academic.subjects SET is_deleted = true, deleted_at = now(), deleted_by = '{author}' WHERE id = '{deleted}'");
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync(InsertItem(Guid.NewGuid(), Class6, "Subject", deleted, author))).SqlState);
    }

    [Theory]
    [InlineData("class_id = (SELECT id FROM academic.classes WHERE grade = 7)")]
    [InlineData("anchor_kind = 'Subject'")]
    [InlineData("created_by = gen_random_uuid()")]
    [InlineData("content_type = 'TextNote', created_at = now() - interval '1 day'")]
    public async Task Item_ImmutableColumns_CannotChange(string assignment)
    {
        var (author, _) = await UsersAsync();
        var item = NewItem(Class6, author);

        var refused = await StatementFailsAsync($"UPDATE content.items SET {assignment} WHERE id = '{item}'");

        Assert.True(refused.SqlState is PostgresErrorCodes.CheckViolation or PostgresErrorCodes.ForeignKeyViolation, refused.MessageText);
    }

    [Fact]
    public async Task ArchivedItem_IsFinal_AndAcceptsNoVersion()
    {
        var (author, _) = await UsersAsync();
        var item = NewItem(Class6, author);
        var draft = DraftVersion(item, 1, author);
        Db.Execute($"UPDATE content.versions SET state = 'Archived', archived_by = '{author}', archived_at = now() WHERE id = '{draft}'");
        Db.Execute($"UPDATE content.items SET status = 'Archived', archived_by = '{author}', archived_at = now() WHERE id = '{item}'");

        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync(InsertVersion(Guid.NewGuid(), item, 2, author))).SqlState);
        Assert.Equal(PostgresErrorCodes.CheckViolation, (await StatementFailsAsync(
            $"UPDATE content.items SET status = 'Active', archived_by = NULL, archived_at = NULL WHERE id = '{item}'")).SqlState);
    }

    [Fact]
    public async Task ArchivingAnItemWithADraft_FailsAtCommit_AndArchivingTheDraftFirstRepairsIt()
    {
        var (author, _) = await UsersAsync();
        var item = NewItem(Class6, author);
        var draft = DraftVersion(item, 1, author);
        var archiveItem = $"UPDATE content.items SET status = 'Archived', archived_by = '{author}', archived_at = now() WHERE id = '{item}'";

        var refused = await CommitFailsAsync(archiveItem);
        Assert.Equal(PostgresErrorCodes.CheckViolation, refused.SqlState);
        Assert.Equal("Active", Db.Single($"SELECT status FROM content.items WHERE id = '{item}'"));

        // Archiving the item first and its draft afterwards, in one transaction, satisfies the rule at commit.
        await InTransactionAsync(archiveItem, $"UPDATE content.versions SET state = 'Archived', archived_by = '{author}', archived_at = now() WHERE id = '{draft}'");
        Assert.Equal("Archived", Db.Single($"SELECT status FROM content.items WHERE id = '{item}'"));
    }

    // ---------------------------------------------------------------- helpers: rows

    private async Task<(Guid Author, Guid Reviewer)> UsersAsync() =>
        (await NewUserAsync(SystemRoles.AcademicAdminId), await NewUserAsync(SystemRoles.AcademicAdminId));

    private async Task<Guid> NewUserAsync(Guid roleId)
    {
        var user = new ApplicationUser($"c0-{Guid.NewGuid():N}@example.com", "C0 Test", roleId, null);
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(_ =>
        {
            db.Users.Add(user);
            return Task.CompletedTask;
        });
        return user.Id;
    }

    private Guid NewSubject(Guid classId, Guid by)
    {
        var id = Guid.NewGuid();
        Db.Execute(
            "INSERT INTO academic.subjects (id, edition_id, class_id, code, created_at, created_by, display_order, status) " +
            $"VALUES ('{id}', '{Edition}', '{classId}', 'C0-{id.ToString("N")[..8].ToUpperInvariant()}', now(), '{by}', 1, 'Draft')");
        return id;
    }

    private Guid NewItem(Guid classId, Guid author)
    {
        var id = Guid.NewGuid();
        Db.Execute(InsertItem(id, classId, "Class", classId, author));
        return id;
    }

    /// <summary>An item anchored to a Class (<paramref name="anchor"/> is the class) or to a Subject.</summary>
    private static string InsertItem(Guid id, Guid classId, string kind, Guid anchor, Guid author) =>
        "INSERT INTO content.items (id, class_id, anchor_kind, subject_id, content_type, status, created_by, created_at) " +
        $"VALUES ('{id}', '{(kind == "Class" ? anchor : classId)}', '{kind}', {(kind == "Subject" ? $"'{anchor}'" : "NULL")}, 'TextNote', 'Active', '{author}', now())";

    private static string InsertVersion(Guid id, Guid item, int number, Guid author, Guid? source = null) =>
        "INSERT INTO content.versions (id, item_id, number, state, author_id, source_version_id, created_at) " +
        $"VALUES ('{id}', '{item}', {number}, 'Draft', '{author}', {(source is null ? "NULL" : $"'{source}'")}, now())";

    private Guid DraftVersion(Guid item, int number, Guid author, string language = "bn", Guid? source = null)
    {
        var id = Guid.NewGuid();
        Db.Execute(InsertVersion(id, item, number, author, source));
        Db.Execute($"INSERT INTO content.text_note_translations (version_id, language_code, title, body, created_at) VALUES ('{id}', '{language}', 'শিরোনাম', '# নোট', now())");
        return id;
    }

    private Guid SubmittedVersion(Guid item, int number, Guid author, Guid? source = null)
    {
        var id = DraftVersion(item, number, author, source: source);
        Db.Execute($"UPDATE content.versions SET state = 'Submitted', submitted_at = now(), required_language_code = 'bn' WHERE id = '{id}'");
        return id;
    }

    private Guid PublishedVersion(Guid item, int number, Guid author, Guid reviewer)
    {
        var id = SubmittedVersion(item, number, author);
        var decision = Guid.NewGuid();
        using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        connection.Open();
        using var transaction = connection.BeginTransaction();
        foreach (var sql in new[] { Decision(decision, id, author, reviewer, "Approved"), Publish(id, decision), Pointer(item, id) })
        {
            using var command = new NpgsqlCommand(sql, connection, transaction);
            command.ExecuteNonQuery();
        }

        transaction.Commit();
        return id;
    }

    /// <summary>A version of <paramref name="item"/> in <paramref name="state"/>, reached through allowed transitions.</summary>
    private Guid VersionIn(string state, Guid item, Guid author, Guid reviewer)
    {
        switch (state)
        {
            case "Draft":
                return DraftVersion(item, 1, author);
            case "Submitted":
                return SubmittedVersion(item, 1, author);
            case "Retracted":
            {
                var id = SubmittedVersion(item, 1, author);
                Db.Execute($"UPDATE content.versions SET state = 'Retracted', retracted_at = now() WHERE id = '{id}'");
                return id;
            }

            case "RevisionRequested":
            {
                var id = SubmittedVersion(item, 1, author);
                var decision = Guid.NewGuid();
                Db.Execute($"INSERT INTO content.version_decisions (id, version_id, author_id, actor_id, kind, text, created_at) VALUES ('{decision}', '{id}', '{author}', '{reviewer}', 'RevisionRequested', 'Fix it.', now())");
                Db.Execute($"UPDATE content.versions SET state = 'RevisionRequested', revision_decision_id = '{decision}' WHERE id = '{id}'");
                return id;
            }

            case "Published":
                return PublishedVersion(item, 1, author, reviewer);
            case "Withdrawn":
            {
                var id = PublishedVersion(item, 1, author, reviewer);
                using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
                connection.Open();
                using var transaction = connection.BeginTransaction();
                foreach (var sql in new[]
                         {
                             $"UPDATE content.versions SET state = 'Withdrawn', withdrawn_by = '{reviewer}', withdrawn_at = now(), withdrawal_reason_category = 'Other', withdrawal_reason = 'Old.' WHERE id = '{id}'",
                             Pointer(item, null),
                         })
                {
                    using var command = new NpgsqlCommand(sql, connection, transaction);
                    command.ExecuteNonQuery();
                }

                transaction.Commit();
                return id;
            }

            case "Archived":
            {
                var id = DraftVersion(item, 1, author);
                Db.Execute($"UPDATE content.versions SET state = 'Archived', archived_by = '{author}', archived_at = now() WHERE id = '{id}'");
                return id;
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(state), state, null);
        }
    }

    private static string Decision(Guid id, Guid version, Guid author, Guid actor, string kind) =>
        "INSERT INTO content.version_decisions (id, version_id, author_id, actor_id, kind, text, created_at) " +
        $"VALUES ('{id}', '{version}', '{author}', '{actor}', '{kind}', {(kind == "Approved" ? "NULL" : "'Reason.'")}, now())";

    private static string Publish(Guid version, Guid decision) =>
        $"UPDATE content.versions SET state = 'Published', published_at = now(), approval_decision_id = '{decision}' WHERE id = '{version}'";

    private static string Pointer(Guid item, Guid? version) =>
        $"UPDATE content.items SET published_version_id = {(version is null ? "NULL" : $"'{version}'")} WHERE id = '{item}'";

    // ---------------------------------------------------------------- helpers: transactions

    /// <summary>Runs the statements in one transaction and commits it (every statement and the commit must succeed).</summary>
    private async Task InTransactionAsync(params string[] statements)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var sql in statements)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            await command.ExecuteNonQueryAsync();
        }

        await transaction.CommitAsync();
    }

    /// <summary>Every statement succeeds; the COMMIT fails (a deferred rule), and the transaction is rolled back.</summary>
    private async Task<PostgresException> CommitFailsAsync(params string[] statements)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var sql in statements)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            await command.ExecuteNonQueryAsync();
        }

        return await Assert.ThrowsAsync<PostgresException>(() => transaction.CommitAsync());
    }

    /// <summary>The statements before the last succeed; the last one fails immediately; everything is rolled back.</summary>
    private async Task<PostgresException> StatementFailsAsync(params string[] statements)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        for (var i = 0; i < statements.Length - 1; i++)
        {
            await using var setup = new NpgsqlCommand(statements[i], connection, transaction);
            await setup.ExecuteNonQueryAsync();
        }

        await using var command = new NpgsqlCommand(statements[^1], connection, transaction);
        var refused = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        await transaction.RollbackAsync();
        return refused;
    }
}
