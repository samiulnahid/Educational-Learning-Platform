using System.Net;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Academic;

/// <summary>
/// A test-only class scope: only Class 6. It replaces the development implementation in THIS test host only
/// (<c>ConfigureTestServices</c>); the production registration is unchanged.
/// </summary>
public sealed class OnlyClass6Access : IClassAccessService
{
    public static readonly Guid Allowed = AcademicReferenceData.ClassId(6);

    public Task<ClassScope> GetScopeAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new ClassScope(false, new HashSet<Guid> { Allowed }));

    public Task<bool> CanAccessClassAsync(Guid classId, CancellationToken cancellationToken = default) => Task.FromResult(classId == Allowed);
}

/// <summary>Own container and host: the class scope is restricted to Class 6.</summary>
public sealed class AcademicRestrictedScopeApiFactory : ContainersApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services => services.AddScoped<IClassAccessService, OnlyClass6Access>());
    }
}

/// <summary>
/// L1.2b (review M2): with a restricted class scope, every academic read and write on another class is answered exactly
/// like a missing item (the level's 404), changes nothing and records no audit event, on every level; the same
/// operations inside the scope work. Against a DISPOSABLE database; the data is inserted by SQL.
/// </summary>
public sealed class AcademicClassScopeTests(AcademicRestrictedScopeApiFactory factory) : IClassFixture<AcademicRestrictedScopeApiFactory>
{
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    [Fact]
    public async Task ClassList_IsFilteredToTheScope()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);

        var classes = await ReadAsync<PagedResponse<ClassSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, "/api/v1/academic/classes", admin));

        Assert.Equal([OnlyClass6Access.Allowed], classes.Items.Select(item => item.Id));
        Assert.Equal(1, classes.TotalCount);
    }

    [Fact]
    public async Task EveryOperation_OutsideTheScope_Is404_AndChangesNothing()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var (subject, chapter, topic, subtopic) = InsertTree(Class9, "OUT");
        var before = Snapshot();
        var floor = _api.Db.Single("SELECT coalesce(max(occurred_at), '-infinity')::text FROM audit.audit_logs");

        foreach (var (method, path, body, code) in Operations(Class9, subject, chapter, topic, subtopic))
        {
            await AssertProblemAsync(await _api.SendAsync(method, path, admin, body), HttpStatusCode.NotFound, code);
        }

        Assert.Equal(before, Snapshot());
        Assert.Equal("0", _api.Db.Single($"SELECT count(*) FROM audit.audit_logs WHERE action LIKE 'academic.%' AND occurred_at > '{floor}'"));
    }

    [Fact]
    public async Task TheSameOperations_InsideTheScope_Work()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var (subject, chapter, topic, subtopic) = InsertTree(OnlyClass6Access.Allowed, "IN");

        foreach (var path in new[]
        {
            $"/api/v1/academic/classes/{OnlyClass6Access.Allowed}/subjects", $"/api/v1/academic/subjects/{subject}",
            $"/api/v1/academic/subjects/{subject}/chapters", $"/api/v1/academic/chapters/{chapter}",
            $"/api/v1/academic/chapters/{chapter}/topics", $"/api/v1/academic/topics/{topic}",
            $"/api/v1/academic/topics/{topic}/subtopics", $"/api/v1/academic/subtopics/{subtopic}",
        })
        {
            using var response = await _api.SendAsync(HttpMethod.Get, path, admin);
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {response.StatusCode}");
        }

        await _api.CreateSubjectAsync(admin, OnlyClass6Access.Allowed, NewSubject("NEW"));
        await _api.CreateChildAsync(admin, "topics", topic, "subtopics", NewNode("নতুন"));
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
