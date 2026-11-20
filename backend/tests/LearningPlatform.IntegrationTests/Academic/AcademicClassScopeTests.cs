using System.Net;
using System.Text.Json;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Academic;

/// <summary>Own container: these tests change the AcademicAdmin role's permissions and assign classes.</summary>
public sealed class AcademicClassScopeApiFactory : ContainersApiFactory;

/// <summary>
/// L1.2b (review M2), with the REAL class scope since S4.2 (owner decision D4; L1.4 finding I1 resolved): an
/// AcademicAdmin holding both academic permissions sees and changes only its assigned classes. Every academic read and
/// write on another class is answered exactly like a missing item (the level's 404), changes nothing and records no
/// audit event, on every level; the same operations inside the scope work. SuperAdmin sees every class without stored
/// rows; an AcademicAdmin without assignments sees none (default deny, S4-D4); permissions and scope are independent.
/// Against a DISPOSABLE database; the data is inserted by SQL.
/// </summary>
public sealed class AcademicClassScopeTests(AcademicClassScopeApiFactory factory) : IClassFixture<AcademicClassScopeApiFactory>
{
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    [Fact]
    public async Task ClassList_IsFilteredToTheAssignedClasses()
    {
        var onlySix = await EditorAsync(Class6);
        var classes = await ReadAsync<PagedResponse<ClassSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, "/api/v1/academic/classes", onlySix));
        Assert.Equal([Class6], classes.Items.Select(item => item.Id));
        Assert.Equal(1, classes.TotalCount);

        var sixAndNine = await EditorAsync(Class6, Class9);
        var both = await ReadAsync<PagedResponse<ClassSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, "/api/v1/academic/classes", sixAndNine));
        Assert.Equal([Class6, Class9], both.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task SuperAdmin_SeesEveryClass_WithoutStoredRows()
    {
        _api.Reset();
        var superAdmin = await TestSessions.CreateAsync(factory);

        var classes = await ReadAsync<PagedResponse<ClassSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, "/api/v1/academic/classes", superAdmin));

        Assert.Equal(AcademicReferenceData.Classes.Select(schoolClass => schoolClass.Id), classes.Items.Select(item => item.Id));
        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM identity.user_class_access WHERE user_id = '{superAdmin.UserId}'"));
    }

    [Fact]
    public async Task AcademicAdmin_WithPermissionsButNoAssignment_SeesNoClass_AndEveryClassIs404()
    {
        var unassigned = await EditorAsync();

        var classes = await ReadAsync<PagedResponse<ClassSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, "/api/v1/academic/classes", unassigned));
        Assert.Empty(classes.Items);
        Assert.Equal(0, classes.TotalCount);
        foreach (var schoolClass in AcademicReferenceData.Classes)
        {
            await AssertProblemAsync(
                await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/classes/{schoolClass.Id}/subjects", unassigned),
                HttpStatusCode.NotFound,
                "academic.class.not_found");
        }
    }

    [Fact]
    public async Task AnAssignment_WithoutTheAcademicPermission_Is403_PermissionAndScopeAreIndependent()
    {
        _api.Reset(); // no AcademicAdmin permissions
        var assigned = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        var granter = await TestSessions.CreateAsync(factory);
        TestClassAccess.Assign(_api.Db, assigned, granter.UserId, Class6);

        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, "/api/v1/academic/classes", assigned), HttpStatusCode.Forbidden, "auth.forbidden");
        await AssertProblemAsync(
            await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/classes/{Class6}/subjects", assigned), HttpStatusCode.Forbidden, "auth.forbidden");
    }

    [Fact]
    public async Task EveryOperation_OutsideTheScope_Is404_AndChangesNothing()
    {
        var editor = await EditorAsync(Class6);
        var (subject, chapter, topic, subtopic) = InsertTree(Class9, "OUT");
        var before = Snapshot();
        var floor = _api.Db.Single("SELECT coalesce(max(occurred_at), '-infinity')::text FROM audit.audit_logs");

        foreach (var (method, path, body, code) in Operations(Class9, subject, chapter, topic, subtopic))
        {
            await AssertProblemAsync(await _api.SendAsync(method, path, editor, body), HttpStatusCode.NotFound, code);
        }

        Assert.Equal(before, Snapshot());
        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action LIKE 'academic.%' AND occurred_at > '{floor}'"));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("bn")]
    public async Task OutsideTheScope_TheAnswerIsIdenticalToAMissingItem_OnEveryLevel(string language)
    {
        // S4-D6: an out-of-scope item must not be distinguishable from one that does not exist.
        var editor = await EditorAsync(Class6);
        var (subject, chapter, topic, subtopic) = InsertTree(Class9, "HID");
        var missing = Guid.NewGuid();

        foreach (var (outside, absent, code) in new[]
        {
            ($"/api/v1/academic/classes/{Class9}/subjects", $"/api/v1/academic/classes/{missing}/subjects", "academic.class.not_found"),
            ($"/api/v1/academic/subjects/{subject}", $"/api/v1/academic/subjects/{missing}", "academic.subject.not_found"),
            ($"/api/v1/academic/subjects/{subject}/chapters", $"/api/v1/academic/subjects/{missing}/chapters", "academic.subject.not_found"),
            ($"/api/v1/academic/chapters/{chapter}", $"/api/v1/academic/chapters/{missing}", "academic.chapter.not_found"),
            ($"/api/v1/academic/topics/{topic}", $"/api/v1/academic/topics/{missing}", "academic.topic.not_found"),
            ($"/api/v1/academic/subtopics/{subtopic}", $"/api/v1/academic/subtopics/{missing}", "academic.subtopic.not_found"),
        })
        {
            var hidden = Visible(await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, outside, editor, language: language), HttpStatusCode.NotFound, code));
            var none = Visible(await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, absent, editor, language: language), HttpStatusCode.NotFound, code));
            Assert.Equal(none, hidden);
        }
    }

    [Fact]
    public async Task TheSameOperations_InsideTheScope_Work()
    {
        var editor = await EditorAsync(Class6);
        var (subject, chapter, topic, subtopic) = InsertTree(Class6, "IN");

        foreach (var path in new[]
        {
            $"/api/v1/academic/classes/{Class6}/subjects", $"/api/v1/academic/subjects/{subject}",
            $"/api/v1/academic/subjects/{subject}/chapters", $"/api/v1/academic/chapters/{chapter}",
            $"/api/v1/academic/chapters/{chapter}/topics", $"/api/v1/academic/topics/{topic}",
            $"/api/v1/academic/topics/{topic}/subtopics", $"/api/v1/academic/subtopics/{subtopic}",
        })
        {
            using var response = await _api.SendAsync(HttpMethod.Get, path, editor);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {response.StatusCode}");
        }

        await _api.CreateSubjectAsync(editor, Class6, NewSubject("NEW"));
        await _api.CreateChildAsync(editor, "topics", topic, "subtopics", NewNode("নতুন"));
    }

    /// <summary>A fresh AcademicAdmin with both academic permissions and exactly <paramref name="classes"/>.</summary>
    private async Task<TestSessions.SignedIn> EditorAsync(params Guid[] classes)
    {
        _api.Reset();
        foreach (var code in new[] { Permissions.AcademicManage, Permissions.AcademicPublish })
        {
            _api.Db.Execute(
                "INSERT INTO identity.role_permissions (role_id, permission_id) " +
                $"VALUES ('{SystemRoles.AcademicAdminId}', '{Permissions.Catalog.Single(entry => entry.Code == code).Id}')");
        }

        var editor = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);
        var granter = await TestSessions.CreateAsync(factory);
        TestClassAccess.Assign(_api.Db, editor, granter.UserId, classes);
        return editor;
    }

    /// <summary>What a client sees of a problem: everything but the per-request trace and correlation ids.</summary>
    private static string Visible(string json)
    {
        using var body = JsonDocument.Parse(json);
        return string.Join("|", body.RootElement.EnumerateObject()
            .Where(property => property.Name is not ("traceId" or "correlationId" or "instance"))
            .OrderBy(property => property.Name, StringComparer.Ordinal)
            .Select(property => $"{property.Name}={property.Value.GetRawText()}"));
    }

    /// <summary>Every list, read, create, update, translation, lifecycle, delete and reorder route on another class.</summary>
    private static IEnumerable<(HttpMethod, string, object?, string)> Operations(Guid classId, Guid subject, Guid chapter, Guid topic, Guid subtopic)
    {
        var version = new AcademicVersionRequest("1");
        var translation = new SaveAcademicTranslationRequest("Name", null, null);
        yield return (HttpMethod.Get, $"/api/v1/academic/classes/{classId}/subjects", null, "academic.class.not_found");
        yield return (HttpMethod.Post, $"/api/v1/academic/classes/{classId}/subjects", NewSubject("NEW"), "academic.class.not_found");
        yield return (HttpMethod.Put, $"/api/v1/academic/classes/{classId}/subjects/order", new ReorderSubjectsRequest(Edition, [new(subject, "1")]), "academic.class.not_found");
        yield return (HttpMethod.Get, $"/api/v1/academic/subjects/{subject}", null, "academic.subject.not_found");
        yield return (HttpMethod.Put, $"/api/v1/academic/subjects/{subject}", new UpdateSubjectRequest("X", [], "1"), "academic.subject.not_found");
        yield return (HttpMethod.Put, $"/api/v1/academic/subjects/{subject}/translations/en", translation, "academic.subject.not_found");
        yield return (HttpMethod.Delete, $"/api/v1/academic/subjects/{subject}/translations/bn?version=1", null, "academic.subject.not_found");
        yield return (HttpMethod.Delete, $"/api/v1/academic/subjects/{subject}?version=1", null, "academic.subject.not_found");

        foreach (var (segment, id, code, childSegment) in new[]
        {
            ("subjects", subject, "academic.subject.not_found", "chapters"),
            ("chapters", chapter, "academic.chapter.not_found", "topics"),
            ("topics", topic, "academic.topic.not_found", "subtopics"),
        })
        {
            yield return (HttpMethod.Get, $"/api/v1/academic/{segment}/{id}/{childSegment}", null, code);
            yield return (HttpMethod.Post, $"/api/v1/academic/{segment}/{id}/{childSegment}", NewNode("নতুন"), code);
            yield return (HttpMethod.Put, $"/api/v1/academic/{segment}/{id}/{childSegment}/order", new ReorderAcademicNodesRequest([new(Guid.NewGuid(), "1")]), code);
        }

        foreach (var (segment, id, code) in new[]
        {
            ("subjects", subject, "academic.subject.not_found"),
            ("chapters", chapter, "academic.chapter.not_found"),
            ("topics", topic, "academic.topic.not_found"),
            ("subtopics", subtopic, "academic.subtopic.not_found"),
        })
        {
            foreach (var operation in new[] { "publish", "unpublish", "archive", "restore" })
            {
                yield return (HttpMethod.Post, $"/api/v1/academic/{segment}/{id}/{operation}", version, code);
            }

            if (segment != "subjects")
            {
                yield return (HttpMethod.Get, $"/api/v1/academic/{segment}/{id}", null, code);
                yield return (HttpMethod.Put, $"/api/v1/academic/{segment}/{id}/translations/en", translation, code);
                yield return (HttpMethod.Delete, $"/api/v1/academic/{segment}/{id}/translations/bn?version=1", null, code);
                yield return (HttpMethod.Delete, $"/api/v1/academic/{segment}/{id}?version=1", null, code);
            }
        }
    }

    private (Guid Subject, Guid Chapter, Guid Topic, Guid Subtopic) InsertTree(Guid classId, string code)
    {
        var subject = _api.InsertSubject(classId, code);
        var chapter = _api.InsertChild("chapters", "subject_id", subject);
        var topic = _api.InsertChild("topics", "chapter_id", chapter);
        var subtopic = _api.InsertChild("subtopics", "topic_id", topic);
        return (subject, chapter, topic, subtopic);
    }

    /// <summary>Every academic row with its status, order, deletion flag and translations.</summary>
    private List<string> Snapshot() => _api.Db.Column(
        """
        SELECT 's|' || id || '|' || code || '|' || status || '|' || display_order || '|' || is_deleted FROM academic.subjects
        UNION ALL SELECT 'c|' || id || '|' || status || '|' || display_order || '|' || is_deleted FROM academic.chapters
        UNION ALL SELECT 't|' || id || '|' || status || '|' || display_order || '|' || is_deleted FROM academic.topics
        UNION ALL SELECT 'u|' || id || '|' || status || '|' || display_order || '|' || is_deleted FROM academic.subtopics
        UNION ALL SELECT 'st|' || subject_id || '|' || language_code || '|' || name FROM academic.subject_translations
        UNION ALL SELECT 'ct|' || chapter_id || '|' || language_code || '|' || name FROM academic.chapter_translations
        UNION ALL SELECT 'tt|' || topic_id || '|' || language_code || '|' || name FROM academic.topic_translations
        UNION ALL SELECT 'ut|' || subtopic_id || '|' || language_code || '|' || name FROM academic.subtopic_translations
        ORDER BY 1
        """);
}
