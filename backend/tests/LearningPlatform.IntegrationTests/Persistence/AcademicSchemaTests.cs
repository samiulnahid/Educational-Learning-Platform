using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Persistence;

/// <summary>Own container: these tests roll M3 back and forth.</summary>
public sealed class AcademicSchemaApiFactory : ContainersApiFactory;

/// <summary>
/// L1.1, migration M3 <c>Academic_Initial</c>, against a DISPOSABLE database only (Testcontainers; never the owner's
/// database):
/// <list type="bullet">
/// <item>exactly the 11 tables of L1-B §3, the fixed seed (8 classes, the provisional <c>NCTB-BN-INITIAL</c>
/// edition) and the two academic permissions, identical to the code constants;</item>
/// <item>the database itself enforces the checks, the partial unique index and restrict foreign keys (direct SQL,
/// every write rolled back);</item>
/// <item>EF Core: the soft-delete query filters, the audit columns, <c>xmin</c> optimistic concurrency, groups and
/// translations;</item>
/// <item>Down removes only M3 (also the role mappings of the academic permissions) and Up works again.</item>
/// </list>
/// </summary>
public sealed class AcademicSchemaTests(AcademicSchemaApiFactory factory) : IClassFixture<AcademicSchemaApiFactory>
{
    private const string TwoFactorMigration = "20261112115626_Identity_TwoFactor";
    private const string AcademicInitialMigration = "20261113091934_Academic_Initial";

    private static readonly string[] AcademicTables =
    [
        "chapter_translations", "chapters", "classes", "curriculum_editions", "subject_groups", "subject_translations",
        "subjects", "subtopic_translations", "subtopics", "topic_translations", "topics",
    ];

    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);
    private static readonly Guid Class5 = AcademicReferenceData.ClassId(5);
    private static readonly Guid Edition = AcademicReferenceData.InitialEditionId;

    // ---- Tables and seed ----

    [Fact]
    public async Task Schema_HasExactlyTheElevenTables()
    {
        Assert.Equal(AcademicTables, await ListAsync(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'academic' ORDER BY table_name"));
    }

    [Fact]
    public async Task Classes_AreTheEightFixedClasses()
    {
        var expected = AcademicReferenceData.Classes.Select(schoolClass => $"{schoolClass.Id}|{schoolClass.Grade}").ToList();

        Assert.Equal(expected, await ListAsync("SELECT id::text || '|' || grade FROM academic.classes ORDER BY grade"));
    }

    [Fact]
    public async Task Edition_IsTheSingleProvisionalBanglaVersionEdition()
    {
        var edition = AcademicReferenceData.InitialEdition;

        Assert.Equal(
            [$"{edition.Id}|NCTB-BN-INITIAL|{AcademicReferenceData.InitialEditionLabel}|NCTB|BanglaVersion|bn|Active|true|<null>|<null>|2026-11-13 00:00:00+00"],
            await ListAsync(
                "SET TIME ZONE 'UTC'; SELECT id::text || '|' || code || '|' || label || '|' || board || '|' || stream || '|' || primary_language_code || '|' || " +
                "status || '|' || is_provisional::text || '|' || coalesce(official_title, '<null>') || '|' || coalesce(official_year::text, '<null>') || '|' || " +
                "created_at::text FROM academic.curriculum_editions"));
    }

    [Fact]
    public async Task Permissions_IncludeTheTwoDelegableAcademicPermissions_WithoutMappings()
    {
        var expected = Permissions.Catalog
            .Where(entry => entry.Group == PermissionGroups.Academic)
            .Select(entry => $"{entry.Id}|{entry.Code}|academic|True|{entry.Description}")
            .ToList();

        Assert.Equal(
            ["00000000-0000-7000-8000-000000000109|academic.manage", "00000000-0000-7000-8000-000000000110|academic.publish"],
            Permissions.Catalog.Where(entry => entry.Group == PermissionGroups.Academic).Select(entry => $"{entry.Id}|{entry.Code}"));
        Assert.Equal(expected, await ListAsync(
            "SELECT id::text || '|' || code || '|' || \"group\" || '|' || CASE WHEN is_delegable THEN 'True' ELSE 'False' END || '|' || description " +
            "FROM identity.permissions WHERE \"group\" = 'academic' ORDER BY code"));
        // 10 after M3; 11 since M4b (users.manage-class-access, S4.1b).
        Assert.Equal([Permissions.Catalog.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)], await ListAsync("SELECT count(*)::text FROM identity.permissions"));
        Assert.Equal(["0"], await ListAsync(
            "SELECT count(*)::text FROM identity.role_permissions WHERE permission_id IN ('00000000-0000-7000-8000-000000000109', '00000000-0000-7000-8000-000000000110')"));
    }

    [Fact]
    public async Task NoEnglishVersion_NoAcademicSessions_NoCacheTables()
    {
        Assert.Equal(["0"], await ListAsync("SELECT count(*)::text FROM academic.curriculum_editions WHERE stream <> 'BanglaVersion'"));
        Assert.Equal(["0"], await ListAsync(
            "SELECT count(*)::text FROM information_schema.tables WHERE table_name LIKE '%session%' AND table_schema = 'academic'"));
    }

    [Fact]
    public async Task ForeignKeys_AreAllRestrict()
    {
        var rules = await ListAsync(
            "SELECT DISTINCT confdeltype::text FROM pg_constraint WHERE contype = 'f' AND connamespace = 'academic'::regnamespace");

        Assert.Equal(["r"], rules);
        Assert.Equal(["15"], await ListAsync(
            "SELECT count(*)::text FROM pg_constraint WHERE contype = 'f' AND connamespace = 'academic'::regnamespace"));
    }

    // ---- Database checks (direct SQL, rolled back) ----

    public static TheoryData<string, string, string> RejectedRows => new()
    {
        { "class grade 4", "INSERT INTO academic.classes (id, grade) VALUES ('00000000-0000-7000-8000-000000001004', 4)", "ck_classes_grade" },
        { "English Version stream", Edition2("'NCTB-EN-X'", "'EnglishVersion'", "true", "NULL"), "ck_curriculum_editions_stream" },
        { "lower-case edition code", Edition2("'nctb-x'", "'BanglaVersion'", "true", "NULL"), "ck_curriculum_editions_code" },
        { "verified edition without title", Edition2("'NCTB-X'", "'BanglaVersion'", "false", "NULL"), "ck_curriculum_editions_verified" },
        { "lower-case subject code", Subject("'phy'"), "ck_subjects_code" },
        { "unknown status", Subject("'CHE'", status: "'Hidden'"), "ck_subjects_status" },
        { "position 0", Subject("'CHE'", order: "0"), "ck_subjects_display_order" },
        { "published without time", Subject("'CHE'", status: "'Published'"), "ck_subjects_published" },
        { "deleted without time", Subject("'CHE'", deleted: "true"), "ck_subjects_deleted_state" },
        { "deleted after publishing", Subject("'CHE'", deleted: "true", deletedAt: "now()", firstPublished: "now()"), "ck_subjects_deleted_never_published" },
        { "unknown group", "INSERT INTO academic.subject_groups (subject_id, group_code) VALUES ('{subject}', 'Arts')", "ck_subject_groups_group_code" },
    };

    [Theory]
    [MemberData(nameof(RejectedRows))]
    public async Task Database_RejectsInvalidRows(string description, string statement, string constraint)
    {
        Assert.False(string.IsNullOrEmpty(description));
        var error = await FailsAsync(SubjectWithId, statement);

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Equal(constraint, error.ConstraintName);
    }

    [Fact]
    public async Task Translation_OfAnUnknownLanguage_IsRejected()
    {
        var error = await FailsAsync(SubjectWithId,
            "INSERT INTO academic.subject_translations (subject_id, language_code, name, created_at) VALUES ('{subject}', 'fr', 'Physique', now())");

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
        Assert.Equal("fk_subject_translations_languages_language_code", error.ConstraintName);
    }

    [Fact]
    public async Task SubjectCode_IsUniquePerEditionAndClass_AmongNonDeletedSubjects()
    {
        var duplicate = await FailsAsync(SubjectWithId, Subject("'PHY'"));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, duplicate.SqlState);
        Assert.Equal("ux_subjects_edition_id_class_id_code", duplicate.ConstraintName);

        // The same code in another class, or after the first was soft-deleted, is accepted.
        await SucceedsAsync(SubjectWithId, Subject("'PHY'", classId: Class5));
        await SucceedsAsync(
            SubjectWithId,
            "UPDATE academic.subjects SET is_deleted = true, deleted_at = now() WHERE id = '{subject}'",
            Subject("'PHY'"));
    }

    [Fact]
    public async Task ReferencedRows_CannotBeHardDeleted()
    {
        var chapter = $"INSERT INTO academic.chapters (id, subject_id, display_order, created_at) VALUES ('{Guid.NewGuid()}', '{{subject}}', 1, now())";

        var subject = await FailsAsync(SubjectWithId, chapter, "DELETE FROM academic.subjects WHERE id = '{subject}'");
        var schoolClass = await FailsAsync(SubjectWithId, $"DELETE FROM academic.classes WHERE id = '{Class9}'");
        var edition = await FailsAsync(SubjectWithId, $"DELETE FROM academic.curriculum_editions WHERE id = '{Edition}'");

        Assert.Equal(("fk_chapters_subjects_subject_id", PostgresErrorCodes.RestrictViolation), (subject.ConstraintName, subject.SqlState));
        Assert.Equal(("fk_subjects_classes_class_id", PostgresErrorCodes.RestrictViolation), (schoolClass.ConstraintName, schoolClass.SqlState));
        Assert.Equal(("fk_subjects_curriculum_editions_edition_id", PostgresErrorCodes.RestrictViolation), (edition.ConstraintName, edition.SqlState));
    }

    [Fact]
    public async Task NewRow_GetsTheDatabaseDefaults()
    {
        await using var connection = await OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        var id = Guid.NewGuid();
        await ExecuteAsync(connection, transaction, SubjectWithId.Replace("{subject}", id.ToString(), StringComparison.Ordinal));

        Assert.Equal(["Draft|false"], await ListAsync(connection, transaction,
            $"SELECT status || '|' || is_deleted::text FROM academic.subjects WHERE id = '{id}'"));
        await transaction.RollbackAsync();
    }

    // ---- EF Core ----

    [Fact]
    public async Task EfCore_RoundTrip_GroupsTranslationsAuditColumns_AndTheSoftDeleteFilter()
    {
        var edition = AcademicReferenceData.InitialEdition;
        var class11 = AcademicReferenceData.Classes.Single(candidate => candidate.Grade == 11);
        var subject = new Subject(edition, class11, $"T{Guid.NewGuid():N}"[..20], 1, [SubjectGroup.Science, SubjectGroup.BusinessStudies]);
        subject.SetTranslation("bn", "হিসাববিজ্ঞান", null);
        subject.SetTranslation("en", "Accounting", "Optional English translation of Bangla Version content.");
        var chapter = new Chapter(subject.Id, 1);
        chapter.SetTranslation("bn", "অধ্যায় এক", null);
        var deleted = new Chapter(subject.Id, 2);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.AddRange(subject, chapter, deleted);
            await db.SaveChangesAsync();
            deleted.MarkDeleted(DateTimeOffset.UtcNow, null);
            await db.SaveChangesAsync();
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loaded = await db.Set<Subject>().AsNoTracking()
                .Include(candidate => candidate.Groups)
                .Include(candidate => candidate.Translations)
                .SingleAsync(candidate => candidate.Id == subject.Id);
            var chapters = await db.Set<Chapter>().AsNoTracking().Where(candidate => candidate.SubjectId == subject.Id).ToListAsync();
            var allChapters = await db.Set<Chapter>().IgnoreQueryFilters().AsNoTracking().Where(candidate => candidate.SubjectId == subject.Id).ToListAsync();

            Assert.Equal([SubjectGroup.Science, SubjectGroup.BusinessStudies], loaded.Groups.Select(group => group.GroupCode).Order());
            Assert.Equal(["bn", "en"], loaded.Translations.Select(translation => translation.LanguageCode).Order(StringComparer.Ordinal));
            Assert.Equal((NodeStatus.Draft, class11.Id, edition.Id), (loaded.Status, loaded.ClassId, loaded.EditionId));
            Assert.NotEqual(default, loaded.CreatedAt);
            Assert.NotEqual(0u, loaded.Version);
            Assert.Equal([chapter.Id], chapters.Select(candidate => candidate.Id));       // the deleted chapter is filtered out
            Assert.Equal(2, allChapters.Count);
            Assert.True(allChapters.Single(candidate => candidate.Id == deleted.Id).IsDeleted);
        }
    }

    [Fact]
    public async Task EfCore_StaleVersion_IsAConcurrencyConflict()
    {
        var subject = new Subject(AcademicReferenceData.InitialEdition, AcademicReferenceData.Classes[0], $"C{Guid.NewGuid():N}"[..20], 1, []);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Add(subject);
            await db.SaveChangesAsync();
        }

        await using var first = factory.Services.CreateAsyncScope();
        await using var second = factory.Services.CreateAsyncScope();
        var firstDb = first.ServiceProvider.GetRequiredService<AppDbContext>();
        var secondDb = second.ServiceProvider.GetRequiredService<AppDbContext>();
        var a = await firstDb.Set<Subject>().SingleAsync(candidate => candidate.Id == subject.Id);
        var b = await secondDb.Set<Subject>().SingleAsync(candidate => candidate.Id == subject.Id);
        var versionBefore = a.Version;

        a.MoveTo(2);
        await firstDb.SaveChangesAsync();
        b.MoveTo(3);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => secondDb.SaveChangesAsync());
        Assert.NotEqual(versionBefore, a.Version);
        Assert.Equal(["2"], await ListAsync($"SELECT display_order::text FROM academic.subjects WHERE id = '{subject.Id}'"));
    }

    // ---- Down and Up ----

    [Fact]
    public async Task DownUp_RemovesOnlyM3_IncludingAcademicRoleMappings_AndUpWorksAgain()
    {
        // Measured at M3: later migrations (OB-59's Identity_PermissionRoleEligibility) are rolled back first and
        // restored at the end for the other tests, so only M3's own objects are compared.
        await MigrateAsync(AcademicInitialMigration);
        await ExecuteAsync(
            $"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{SystemRoles.AcademicAdminId}', '00000000-0000-7000-8000-000000000109'), " +
            $"('{SystemRoles.AcademicAdminId}', '00000000-0000-7000-8000-000000000101')");
        var before = await SchemaOutsideAcademicAsync();

        await MigrateAsync(TwoFactorMigration);

        Assert.False(await ExistsAsync("SELECT 1 FROM pg_namespace WHERE nspname = 'academic'"));
        Assert.DoesNotContain(AcademicInitialMigration, await ListAsync("SELECT migration_id FROM public.__ef_migrations_history"));
        Assert.Equal(["8"], await ListAsync("SELECT count(*)::text FROM identity.permissions"));
        Assert.Equal(["00000000-0000-7000-8000-000000000101"], await ListAsync(
            $"SELECT permission_id::text FROM identity.role_permissions WHERE role_id = '{SystemRoles.AcademicAdminId}'")); // only the academic mapping went
        Assert.Equal(before, await SchemaOutsideAcademicAsync());

        await MigrateAsync(AcademicInitialMigration);

        Assert.Equal(AcademicTables, await ListAsync(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'academic' ORDER BY table_name"));
        Assert.Equal(["10"], await ListAsync("SELECT count(*)::text FROM identity.permissions"));
        Assert.Equal(["8|1"], await ListAsync(
            "SELECT (SELECT count(*) FROM academic.classes) || '|' || (SELECT count(*) FROM academic.curriculum_editions)"));
        Assert.Equal(before, await SchemaOutsideAcademicAsync());

        // Back to the latest migration for the other tests; the remaining users.read mapping is allowed (OB-59).
        await MigrateAsync(null);
        await ExecuteAsync($"DELETE FROM identity.role_permissions WHERE role_id = '{SystemRoles.AcademicAdminId}'");
    }

    // ---- L1.1a: explicit deletion of removed children (RESTRICT kept), concurrency, filters, indexes, names ----

    /// <summary>
    /// Pins the measured EF Core behavior (L1.1a): a translation removed from its item's collection is deleted on save
    /// even without an explicit delete (EF's orphan deletion for a required relationship), while the database foreign
    /// key stays RESTRICT (it restricts deleting the parent, never the child). The L1.1 review finding H1 assumed the
    /// opposite; it is not reproducible. The parent item is never deleted.
    /// </summary>
    [Fact]
    public async Task RemovedTranslation_WithoutAnExplicitDelete_IsStillDeleted_ByEfOrphanDeletion()
    {
        var subject = await SaveNewSubjectAsync(9, [], ("bn", "পদার্থবিজ্ঞান"), ("en", "Physics"));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loaded = await LoadSubjectAsync(db, subject.Id);
            Assert.NotNull(loaded.RemoveTranslation("en"));

            await db.SaveChangesAsync();
        }

        Assert.Equal(["bn"], await ListAsync(
            $"SELECT language_code FROM academic.subject_translations WHERE subject_id = '{subject.Id}' ORDER BY language_code"));
        Assert.Equal(["false"], await ListAsync($"SELECT is_deleted::text FROM academic.subjects WHERE id = '{subject.Id}'"));
    }

    [Fact]
    public async Task RemovedTranslation_DeletedExplicitly_IsRemoved_AndTheLanguageCanBeAddedAgain()
    {
        var subject = await SaveNewSubjectAsync(9, [], ("bn", "রসায়ন"), ("en", "Chemistry"));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loaded = await LoadSubjectAsync(db, subject.Id);
            var removed = loaded.RemoveTranslation("en");
            db.Remove(removed!); // the persistence caller's explicit delete (L1.1a)
            await db.SaveChangesAsync();
        }

        Assert.Equal(["bn"], await ListAsync(
            $"SELECT language_code FROM academic.subject_translations WHERE subject_id = '{subject.Id}' ORDER BY language_code"));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loaded = await LoadSubjectAsync(db, subject.Id);
            loaded.SetTranslation("en", "Chemistry (new)", null);
            await db.SaveChangesAsync();
        }

        Assert.Equal(["bn|রসায়ন", "en|Chemistry (new)"], await ListAsync(
            $"SELECT language_code || '|' || name FROM academic.subject_translations WHERE subject_id = '{subject.Id}' ORDER BY language_code"));
    }

    [Fact]
    public async Task RemovedTranslationsOfEveryLevel_DeletedExplicitly_AreRemoved()
    {
        var subject = await SaveNewSubjectAsync(6, [], ("bn", "গণিত"));
        var chapter = new Chapter(subject.Id, 1);
        chapter.SetTranslation("bn", "সংখ্যা", null);
        chapter.SetTranslation("en", "Numbers", null);
        var topic = new Topic(chapter.Id, 1);
        topic.SetTranslation("bn", "ভগ্নাংশ", null);
        topic.SetTranslation("en", "Fractions", null);
        var subtopic = new Subtopic(topic.Id, 1);
        subtopic.SetTranslation("bn", "দশমিক", null);
        subtopic.SetTranslation("en", "Decimals", null);
        await SaveAsync(chapter, topic, subtopic);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var c = await db.Set<Chapter>().Include(x => x.Translations).SingleAsync(x => x.Id == chapter.Id);
            var t = await db.Set<Topic>().Include(x => x.Translations).SingleAsync(x => x.Id == topic.Id);
            var st = await db.Set<Subtopic>().Include(x => x.Translations).SingleAsync(x => x.Id == subtopic.Id);
            db.Remove(c.RemoveTranslation("en")!);
            db.Remove(t.RemoveTranslation("en")!);
            db.Remove(st.RemoveTranslation("en")!);
            await db.SaveChangesAsync();
        }

        Assert.Equal(["bn|bn|bn"], await ListAsync(
            $"SELECT (SELECT string_agg(language_code, ',') FROM academic.chapter_translations WHERE chapter_id = '{chapter.Id}') || '|' || " +
            $"(SELECT string_agg(language_code, ',') FROM academic.topic_translations WHERE topic_id = '{topic.Id}') || '|' || " +
            $"(SELECT string_agg(language_code, ',') FROM academic.subtopic_translations WHERE subtopic_id = '{subtopic.Id}')"));
    }

    [Fact]
    public async Task ReplacedGroups_RemovedAssignmentsDeletedExplicitly_LeaveExactlyTheNewSet_AndARemovedGroupCanReturn()
    {
        var subject = await SaveNewSubjectAsync(11, [SubjectGroup.Science, SubjectGroup.BusinessStudies, SubjectGroup.Humanities], ("bn", "আইসিটি"));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loaded = await LoadSubjectAsync(db, subject.Id);
            var removed = loaded.SetGroups(Grade(11), [SubjectGroup.Science]);
            Assert.Equal(2, removed.Count);
            db.RemoveRange(removed);
            await db.SaveChangesAsync();
        }

        Assert.Equal(["Science"], await GroupsAsync(subject.Id));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loaded = await LoadSubjectAsync(db, subject.Id);
            Assert.Empty(loaded.SetGroups(Grade(11), [SubjectGroup.Humanities, SubjectGroup.Science]));
            await db.SaveChangesAsync();
        }

        Assert.Equal(["Humanities", "Science"], await GroupsAsync(subject.Id));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loaded = await LoadSubjectAsync(db, subject.Id);
            db.RemoveRange(loaded.SetGroups(Grade(11), []));
            await db.SaveChangesAsync();
        }

        Assert.Empty(await GroupsAsync(subject.Id)); // common to every group
    }

    /// <summary>The same measured behavior for subject groups (see the translation test above).</summary>
    [Fact]
    public async Task ReplacedGroups_WithoutAnExplicitDelete_AreStillDeleted_ByEfOrphanDeletion()
    {
        var subject = await SaveNewSubjectAsync(10, [SubjectGroup.Science, SubjectGroup.Humanities], ("bn", "ভূগোল"));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loaded = await LoadSubjectAsync(db, subject.Id);
            Assert.Single(loaded.SetGroups(Grade(10), [SubjectGroup.Science]));
            await db.SaveChangesAsync();
        }

        Assert.Equal(["Science"], await GroupsAsync(subject.Id));
    }

    /// <summary>L1.2a (review F2): removing a translation and adding the same language again in ONE unit of work.</summary>
    [Fact]
    public async Task RemovedTranslation_ReAddedInTheSameUnitOfWork_IsSaved()
    {
        var subject = await SaveNewSubjectAsync(9, [], ("bn", "জীববিজ্ঞান"), ("en", "Biology"));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loaded = await LoadSubjectAsync(db, subject.Id);
            db.Remove(loaded.RemoveTranslation("en")!);
            loaded.SetTranslation("en", "Biology (revised)", "New text.");
            await db.SaveChangesAsync();
        }

        Assert.Equal(["bn|জীববিজ্ঞান", "en|Biology (revised)"], await ListAsync(
            $"SELECT language_code || '|' || name FROM academic.subject_translations WHERE subject_id = '{subject.Id}' ORDER BY language_code"));
    }

    /// <summary>L1.2a (review F2): removing a group and adding it again in ONE unit of work.</summary>
    [Fact]
    public async Task RemovedGroup_ReAddedInTheSameUnitOfWork_IsSaved()
    {
        var subject = await SaveNewSubjectAsync(12, [SubjectGroup.Science, SubjectGroup.Humanities], ("bn", "উচ্চতর গণিত"));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loaded = await LoadSubjectAsync(db, subject.Id);
            db.RemoveRange(loaded.SetGroups(Grade(12), [SubjectGroup.Science]));
            Assert.Empty(loaded.SetGroups(Grade(12), [SubjectGroup.Science, SubjectGroup.Humanities]));
            await db.SaveChangesAsync();
        }

        Assert.Equal(["Humanities", "Science"], await GroupsAsync(subject.Id));
    }

    /// <summary>
    /// L1.2a (review F3): removal and add-or-update depend on LOADED children. On a subject loaded without its
    /// translations, <c>RemoveTranslation</c> finds nothing (<c>null</c>) and <c>SetTranslation</c> adds a second row for an
    /// existing language, which the primary key refuses. Hence <c>GetSubjectForUpdateAsync</c> always loads them.
    /// </summary>
    [Fact]
    public async Task UnloadedTranslations_RemovalFindsNothing_AndAnUpdateBecomesARefusedDuplicate()
    {
        var subject = await SaveNewSubjectAsync(10, [], ("bn", "রসায়ন"), ("en", "Chemistry"));

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var withoutChildren = await db.Set<Subject>().SingleAsync(x => x.Id == subject.Id);

            Assert.Empty(withoutChildren.Translations);
            Assert.Null(withoutChildren.RemoveTranslation("en"));
            withoutChildren.SetTranslation("en", "Chemistry (duplicate)", null);

            // The untracked existing row is invisible to EF, so it inserts a duplicate: the primary key refuses it.
            var error = await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            Assert.Equal(PostgresErrorCodes.UniqueViolation, Assert.IsType<PostgresException>(error.InnerException).SqlState);
        }

        Assert.Equal(["bn|রসায়ন", "en|Chemistry"], await ListAsync(
            $"SELECT language_code || '|' || name FROM academic.subject_translations WHERE subject_id = '{subject.Id}' ORDER BY language_code"));
    }

    /// <summary>
    /// L1.2b (review L4/F1): the measured EF orphan deletion also holds for chapters, topics and subtopics: a tracked
    /// translation removed through the level's own method is deleted on save, without an explicit delete; the item
    /// itself stays. (The API still deletes removed rows explicitly, the L1.1a convention.)
    /// </summary>
    [Fact]
    public async Task RemovedTranslationsOfLowerLevels_WithoutAnExplicitDelete_AreStillDeleted()
    {
        var subject = await SaveNewSubjectAsync(7, [], ("bn", "বিজ্ঞান"));
        var chapter = new Chapter(subject.Id, 1);
        chapter.SetTranslation("bn", "আলো", null);
        chapter.SetTranslation("en", "Light", null);
        var topic = new Topic(chapter.Id, 1);
        topic.SetTranslation("bn", "প্রতিফলন", null);
        topic.SetTranslation("en", "Reflection", null);
        var subtopic = new Subtopic(topic.Id, 1);
        subtopic.SetTranslation("bn", "দর্পণ", null);
        subtopic.SetTranslation("en", "Mirrors", null);
        await SaveAsync(chapter, topic, subtopic);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            AcademicNode[] loaded =
            [
                await db.Set<Chapter>().Include(x => x.Translations).SingleAsync(x => x.Id == chapter.Id),
                await db.Set<Topic>().Include(x => x.Translations).SingleAsync(x => x.Id == topic.Id),
                await db.Set<Subtopic>().Include(x => x.Translations).SingleAsync(x => x.Id == subtopic.Id),
            ];
            Assert.All(loaded, node => Assert.NotNull(node.RemoveContentTranslation("en")));
            await db.SaveChangesAsync();
        }

        Assert.Equal(["bn|false|bn|false|bn|false"], await ListAsync(
            $"SELECT (SELECT string_agg(language_code, ',') FROM academic.chapter_translations WHERE chapter_id = '{chapter.Id}') || '|' || " +
            $"(SELECT is_deleted::text FROM academic.chapters WHERE id = '{chapter.Id}') || '|' || " +
            $"(SELECT string_agg(language_code, ',') FROM academic.topic_translations WHERE topic_id = '{topic.Id}') || '|' || " +
            $"(SELECT is_deleted::text FROM academic.topics WHERE id = '{topic.Id}') || '|' || " +
            $"(SELECT string_agg(language_code, ',') FROM academic.subtopic_translations WHERE subtopic_id = '{subtopic.Id}') || '|' || " +
            $"(SELECT is_deleted::text FROM academic.subtopics WHERE id = '{subtopic.Id}')"));
    }

    /// <summary>L1.2b (review L4/F2): remove-then-re-add of a translation in ONE unit of work on a lower level.</summary>
    [Fact]
    public async Task LowerLevelTranslation_RemovedAndReAddedInTheSameUnitOfWork_IsSaved()
    {
        var subject = await SaveNewSubjectAsync(7, [], ("bn", "গণিত"));
        var chapter = new Chapter(subject.Id, 1);
        chapter.SetTranslation("bn", "জ্যামিতি", null);
        chapter.SetTranslation("en", "Geometry", null);
        await SaveAsync(chapter);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var loaded = await db.Set<Chapter>().Include(x => x.Translations).SingleAsync(x => x.Id == chapter.Id);
            db.Remove(loaded.RemoveContentTranslation("en")!);
            loaded.SetContentTranslation("en", "Geometry (revised)", null);
            await db.SaveChangesAsync();
        }

        Assert.Equal(["bn|জ্যামিতি", "en|Geometry (revised)"], await ListAsync(
            $"SELECT language_code || '|' || name FROM academic.chapter_translations WHERE chapter_id = '{chapter.Id}' ORDER BY language_code"));
    }

    [Fact]
    public async Task Translation_StaleVersion_IsAConcurrencyConflict_AndKeepsTheNewerValue()
    {
        var subject = await SaveNewSubjectAsync(7, [], ("bn", "বিজ্ঞান"));

        await using var first = factory.Services.CreateAsyncScope();
        await using var second = factory.Services.CreateAsyncScope();
        var firstDb = first.ServiceProvider.GetRequiredService<AppDbContext>();
        var secondDb = second.ServiceProvider.GetRequiredService<AppDbContext>();
        var a = await LoadSubjectAsync(firstDb, subject.Id);
        var b = await LoadSubjectAsync(secondDb, subject.Id);

        a.SetTranslation("bn", "সাধারণ বিজ্ঞান", null);
        await firstDb.SaveChangesAsync();
        b.SetTranslation("bn", "পুরোনো নাম", null);

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => secondDb.SaveChangesAsync());
        Assert.Equal(["সাধারণ বিজ্ঞান"], await ListAsync(
            $"SELECT name FROM academic.subject_translations WHERE subject_id = '{subject.Id}' AND language_code = 'bn'"));
    }

    [Fact]
    public async Task SoftDeletedItems_AreExcluded_ForAllFourLevels()
    {
        var live = await SaveNewSubjectAsync(8, [], ("bn", "ইতিহাস"));
        var deletedSubject = new Subject(AcademicReferenceData.InitialEdition, Grade(8), NewCode(), 2, []);
        var chapter = new Chapter(live.Id, 1);
        var deletedChapter = new Chapter(live.Id, 2);
        var topic = new Topic(chapter.Id, 1);
        var deletedTopic = new Topic(chapter.Id, 2);
        var subtopic = new Subtopic(topic.Id, 1);
        var deletedSubtopic = new Subtopic(topic.Id, 2);
        foreach (var node in new AcademicNode[] { deletedSubject, deletedChapter, deletedTopic, deletedSubtopic })
        {
            node.MarkDeleted(DateTimeOffset.UtcNow, null);
        }

        await SaveAsync(deletedSubject, chapter, deletedChapter, topic, deletedTopic, subtopic, deletedSubtopic);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Guid[] subjects = [live.Id, deletedSubject.Id];
        Assert.Equal([live.Id], await db.Set<Subject>().Where(x => subjects.Contains(x.Id)).Select(x => x.Id).ToListAsync());
        Assert.Equal([chapter.Id], await db.Set<Chapter>().Where(x => x.SubjectId == live.Id).Select(x => x.Id).ToListAsync());
        Assert.Equal([topic.Id], await db.Set<Topic>().Where(x => x.ChapterId == chapter.Id).Select(x => x.Id).ToListAsync());
        Assert.Equal([subtopic.Id], await db.Set<Subtopic>().Where(x => x.TopicId == topic.Id).Select(x => x.Id).ToListAsync());

        // The rows still exist (soft delete, never a hard delete).
        Assert.Equal(["1|1|1|1"], await ListAsync(
            $"SELECT (SELECT count(*) FROM academic.subjects WHERE id = '{deletedSubject.Id}' AND is_deleted) || '|' || " +
            $"(SELECT count(*) FROM academic.chapters WHERE id = '{deletedChapter.Id}' AND is_deleted) || '|' || " +
            $"(SELECT count(*) FROM academic.topics WHERE id = '{deletedTopic.Id}' AND is_deleted) || '|' || " +
            $"(SELECT count(*) FROM academic.subtopics WHERE id = '{deletedSubtopic.Id}' AND is_deleted)"));
    }

    [Fact]
    public async Task PartialIndexes_ExistInPostgreSql_WithTheNotDeletedPredicate()
    {
        var expected = new[]
        {
            "ix_chapters_subject_id_display_order|f|CREATE INDEX ix_chapters_subject_id_display_order ON academic.chapters USING btree (subject_id, display_order) WHERE (is_deleted = false)",
            "ix_subjects_class_id_edition_id_display_order|f|CREATE INDEX ix_subjects_class_id_edition_id_display_order ON academic.subjects USING btree (class_id, edition_id, display_order) WHERE (is_deleted = false)",
            "ix_subtopics_topic_id_display_order|f|CREATE INDEX ix_subtopics_topic_id_display_order ON academic.subtopics USING btree (topic_id, display_order) WHERE (is_deleted = false)",
            "ix_topics_chapter_id_display_order|f|CREATE INDEX ix_topics_chapter_id_display_order ON academic.topics USING btree (chapter_id, display_order) WHERE (is_deleted = false)",
            "ux_subjects_edition_id_class_id_code|t|CREATE UNIQUE INDEX ux_subjects_edition_id_class_id_code ON academic.subjects USING btree (edition_id, class_id, code) WHERE (is_deleted = false)",
        };

        Assert.Equal(expected, await ListAsync(
            "SELECT c.relname || '|' || CASE WHEN i.indisunique THEN 't' ELSE 'f' END || '|' || pg_get_indexdef(i.indexrelid) " +
            "FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid JOIN pg_namespace n ON n.oid = c.relnamespace " +
            "WHERE n.nspname = 'academic' AND i.indpred IS NOT NULL ORDER BY c.relname"));
    }

    /// <summary>Whitespace-only names as SQL expressions (chr(9) tab, chr(10) line feed, chr(13) carriage return).</summary>
    public static TheoryData<string, string> BlankNames => new()
    {
        { "spaces", "'   '" },
        { "tab", "chr(9)" },
        { "newline", "chr(10)" },
        { "mixed whitespace", "' ' || chr(9) || chr(13) || chr(10) || ' '" },
    };

    [Theory]
    [MemberData(nameof(BlankNames))]
    public async Task TranslationName_OfOnlyWhitespace_IsRejected_OnEveryLevel(string description, string name)
    {
        Assert.False(string.IsNullOrEmpty(description));
        foreach (var (table, column, parent) in TranslationTables)
        {
            var error = await FailsAsync(
                SubjectWithId,
                ChapterTopicSubtopic,
                $"INSERT INTO academic.{table} ({column}, language_code, name, created_at) VALUES ('{parent}', 'bn', {name}, now())");

            Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
            Assert.Equal($"ck_{table}_name", error.ConstraintName);
        }
    }

    [Fact]
    public async Task TranslationName_WithVisibleCharacters_IsAccepted_OnEveryLevel()
    {
        foreach (var (table, column, parent) in TranslationTables)
        {
            await SucceedsAsync(
                SubjectWithId,
                ChapterTopicSubtopic,
                $"INSERT INTO academic.{table} ({column}, language_code, name, created_at) VALUES ('{parent}', 'bn', ' ক' || chr(9) || 'খ ', now())");
        }
    }

    private static readonly Guid ChapterIdForChecks = new("00000000-0000-7000-8000-00000000c001");
    private static readonly Guid TopicIdForChecks = new("00000000-0000-7000-8000-00000000c002");
    private static readonly Guid SubtopicIdForChecks = new("00000000-0000-7000-8000-00000000c003");

    private static readonly (string Table, string Column, string Parent)[] TranslationTables =
    [
        ("subject_translations", "subject_id", "{subject}"),
        ("chapter_translations", "chapter_id", ChapterIdForChecks.ToString()),
        ("topic_translations", "topic_id", TopicIdForChecks.ToString()),
        ("subtopic_translations", "subtopic_id", SubtopicIdForChecks.ToString()),
    ];

    /// <summary>One chapter, topic and subtopic under <c>{subject}</c> (inside the rolled-back transaction).</summary>
    private static readonly string ChapterTopicSubtopic =
        $"INSERT INTO academic.chapters (id, subject_id, display_order, created_at) VALUES ('{ChapterIdForChecks}', '{{subject}}', 1, now()); " +
        $"INSERT INTO academic.topics (id, chapter_id, display_order, created_at) VALUES ('{TopicIdForChecks}', '{ChapterIdForChecks}', 1, now()); " +
        $"INSERT INTO academic.subtopics (id, topic_id, display_order, created_at) VALUES ('{SubtopicIdForChecks}', '{TopicIdForChecks}', 1, now())";

    private static Class Grade(int grade) => AcademicReferenceData.Classes.Single(candidate => candidate.Grade == grade);

    private static string NewCode() => $"T{Guid.NewGuid():N}"[..20];

    private async Task<Subject> SaveNewSubjectAsync(int grade, SubjectGroup[] groups, params (string Language, string Name)[] translations)
    {
        var subject = new Subject(AcademicReferenceData.InitialEdition, Grade(grade), NewCode(), 1, groups);
        foreach (var (language, name) in translations)
        {
            subject.SetTranslation(language, name, null);
        }

        await SaveAsync(subject);
        return subject;
    }

    private async Task SaveAsync(params object[] entities)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AddRange(entities);
        await db.SaveChangesAsync();
    }

    /// <summary>Loads a subject for update WITH its translations and groups (required before changing them, L1.1a).</summary>
    private static Task<Subject> LoadSubjectAsync(AppDbContext db, Guid id) =>
        db.Set<Subject>().Include(x => x.Translations).Include(x => x.Groups).SingleAsync(x => x.Id == id);

    private Task<List<string>> GroupsAsync(Guid subjectId) =>
        ListAsync($"SELECT group_code FROM academic.subject_groups WHERE subject_id = '{subjectId}' ORDER BY group_code");

    // ---- Helpers ----

    /// <summary>A valid Draft subject in Class 9 with the placeholder id <c>{subject}</c>.</summary>
    private static readonly string SubjectWithId =
        $"INSERT INTO academic.subjects (id, edition_id, class_id, code, display_order, created_at) VALUES ('{{subject}}', '{Edition}', '{Class9}', 'PHY', 1, now())";

    private static string Subject(
        string code,
        string status = "'Draft'",
        string order = "1",
        string deleted = "false",
        string deletedAt = "NULL",
        string firstPublished = "NULL",
        Guid? classId = null) =>
        "INSERT INTO academic.subjects (id, edition_id, class_id, code, display_order, status, is_deleted, deleted_at, first_published_at, created_at) " +
        $"VALUES ('{Guid.NewGuid()}', '{Edition}', '{classId ?? Class9}', {code}, {order}, {status}, {deleted}, {deletedAt}, {firstPublished}, now())";

    private static string Edition2(string code, string stream, string provisional, string title) =>
        "INSERT INTO academic.curriculum_editions (id, code, label, board, stream, primary_language_code, status, is_provisional, official_title, created_at) " +
        $"VALUES ('{Guid.NewGuid()}', {code}, 'Test', 'NCTB', {stream}, 'bn', 'Active', {provisional}, {title}, now())";

    /// <summary>Every column and constraint outside the academic schema (M3 must not change them).</summary>
    private Task<List<string>> SchemaOutsideAcademicAsync() => ListAsync(
        """
        SELECT 'c|' || table_schema || '.' || table_name || '.' || column_name || '|' || data_type || '|' || is_nullable
        FROM information_schema.columns WHERE table_schema IN ('identity', 'audit', 'platform')
        UNION ALL
        SELECT 'k|' || conrelid::regclass::text || '|' || conname FROM pg_constraint
        WHERE connamespace IN ('identity'::regnamespace, 'audit'::regnamespace, 'platform'::regnamespace)
        UNION ALL
        SELECT 't|' || tgname FROM pg_trigger WHERE NOT tgisinternal
        ORDER BY 1
        """);

    private async Task MigrateAsync(string? target)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().GetService<IMigrator>().MigrateAsync(target);
    }

    /// <summary>Runs the statements (with a fresh <c>{subject}</c> id) in one rolled-back transaction; returns the error.</summary>
    private async Task<PostgresException> FailsAsync(params string[] statements)
    {
        var subject = Guid.NewGuid().ToString();
        await using var connection = await OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            foreach (var statement in statements)
            {
                await ExecuteAsync(connection, transaction, statement.Replace("{subject}", subject, StringComparison.Ordinal));
            }
        }
        catch (PostgresException error)
        {
            return error;
        }

        await transaction.RollbackAsync();
        throw new Xunit.Sdk.XunitException("Expected the database to reject the last statement, but every statement succeeded.");
    }

    /// <summary>Runs the statements (with a fresh <c>{subject}</c> id) in one transaction that is rolled back.</summary>
    private async Task SucceedsAsync(params string[] statements)
    {
        var subject = Guid.NewGuid().ToString();
        await using var connection = await OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var statement in statements)
        {
            await ExecuteAsync(connection, transaction, statement.Replace("{subject}", subject, StringComparison.Ordinal));
        }

        await transaction.RollbackAsync();
    }

    private async Task<bool> ExistsAsync(string sql) => (await ListAsync(sql)).Count > 0;

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = await OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<List<string>> ListAsync(string sql)
    {
        await using var connection = await OpenAsync();
        return await ListAsync(connection, null, sql);
    }

    private static async Task<List<string>> ListAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        do
        {
            while (await reader.ReadAsync())
            {
                values.Add(reader.IsDBNull(0) ? "<null>" : reader.GetValue(0).ToString()!);
            }
        }
        while (await reader.NextResultAsync());

        return values;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, string sql)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        return connection;
    }
}
