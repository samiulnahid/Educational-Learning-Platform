using System.Net;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Domain.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Academic;

/// <summary>Own container: a temporary trigger makes academic audit inserts fail.</summary>
public sealed class AcademicAuditRollbackApiFactory : ContainersApiFactory;

/// <summary>
/// L1.2b (review L2) and L1.2b.1 (review L3): the audit event is written in the same transaction as the academic change.
/// When the audit insert fails, the API answers 500 without internal details, and neither the change nor any audit row
/// remains, on every write path and level: subject create and update, child create on all three levels, translation
/// save and removal, publish, unpublish, archive, restore, reorder and delete. DISPOSABLE database only.
/// </summary>
public sealed class AcademicAuditRollbackTests(AcademicAuditRollbackApiFactory factory) : IClassFixture<AcademicAuditRollbackApiFactory>
{
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    [Fact]
    public async Task FailingAuditInsert_RollsBackEveryAcademicWrite()
    {
        _api.Reset();
        var admin = await TestSessions.CreateAsync(factory);
        var subject = await _api.CreateSubjectAsync(admin, Class6, NewSubject("MATH"));
        var first = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", new CreateAcademicNodeRequest([new("bn", "এক", null), new("en", "One", null)]));
        var second = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("দুই"));
        var publishedChapter = await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("তিন"));
        publishedChapter = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "chapters", publishedChapter, "publish"));
        var topic = await _api.CreateChildAsync(admin, "chapters", first.Node.Id, "topics", new CreateAcademicNodeRequest([new("bn", "টপিক", null), new("en", "Topic", null)]));
        var archivedTopic = await _api.CreateChildAsync(admin, "chapters", first.Node.Id, "topics", NewNode("পুরোনো"));
        archivedTopic = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "topics", archivedTopic, "archive"));
        var subtopicA = await _api.CreateChildAsync(admin, "topics", topic.Node.Id, "subtopics", NewNode("ক"));
        var subtopicB = await _api.CreateChildAsync(admin, "topics", topic.Node.Id, "subtopics", NewNode("খ"));
        var firstEn = first.Translations.Single(t => t.LanguageCode == "en");
        var topicEn = topic.Translations.Single(t => t.LanguageCode == "en");
        var before = Snapshot();
        var audits = AcademicAuditCount();

        _api.Db.Execute("""
            CREATE FUNCTION public.test_fail_academic_audit() RETURNS trigger LANGUAGE plpgsql AS
            $$ BEGIN IF NEW.action LIKE 'academic.%' THEN RAISE EXCEPTION 'test: academic audit write failed'; END IF; RETURN NEW; END $$;
            CREATE TRIGGER test_fail_academic_audit BEFORE INSERT ON audit.audit_logs FOR EACH ROW EXECUTE FUNCTION public.test_fail_academic_audit();
            """);
        try
        {
            var writes = new (HttpMethod Method, string Path, object? Body)[]
            {
                // Subjects.
                (HttpMethod.Post, $"/api/v1/academic/classes/{Class6}/subjects", NewSubject("NEW")),
                (HttpMethod.Put, $"/api/v1/academic/subjects/{subject.Node.Id}", new UpdateSubjectRequest("MATH-2", [], subject.Node.Version)),
                // Create on every lower level.
                (HttpMethod.Post, $"/api/v1/academic/subjects/{subject.Node.Id}/chapters", NewNode("চার")),
                (HttpMethod.Post, $"/api/v1/academic/chapters/{first.Node.Id}/topics", NewNode("নতুন")),
                (HttpMethod.Post, $"/api/v1/academic/topics/{topic.Node.Id}/subtopics", NewNode("নতুন")),
                // Translations: save and removal, chapter and topic.
                (HttpMethod.Put, $"/api/v1/academic/chapters/{second.Node.Id}/translations/en", new SaveAcademicTranslationRequest("Two", null, null)),
                (HttpMethod.Delete, $"/api/v1/academic/chapters/{first.Node.Id}/translations/en?version={firstEn.Version}", null),
                (HttpMethod.Delete, $"/api/v1/academic/topics/{topic.Node.Id}/translations/en?version={topicEn.Version}", null),
                (HttpMethod.Put, $"/api/v1/academic/subtopics/{subtopicA.Node.Id}/translations/en", new SaveAcademicTranslationRequest("A", null, null)),
                // Lifecycle: publish, unpublish, archive, restore, on chapter, topic and subtopic.
                (HttpMethod.Post, $"/api/v1/academic/chapters/{first.Node.Id}/publish", new AcademicVersionRequest(first.Node.Version)),
                (HttpMethod.Post, $"/api/v1/academic/chapters/{publishedChapter.Node.Id}/unpublish", new AcademicVersionRequest(publishedChapter.Node.Version)),
                (HttpMethod.Post, $"/api/v1/academic/subtopics/{subtopicA.Node.Id}/archive", new AcademicVersionRequest(subtopicA.Node.Version)),
                (HttpMethod.Post, $"/api/v1/academic/topics/{archivedTopic.Node.Id}/restore", new AcademicVersionRequest(archivedTopic.Node.Version)),
                (HttpMethod.Post, $"/api/v1/academic/subtopics/{subtopicB.Node.Id}/publish", new AcademicVersionRequest(subtopicB.Node.Version)),
                // Reorder on two levels, delete on two levels.
                (HttpMethod.Put, $"/api/v1/academic/subjects/{subject.Node.Id}/chapters/order", new ReorderAcademicNodesRequest(
                    [new(second.Node.Id, second.Node.Version), new(first.Node.Id, first.Node.Version), new(publishedChapter.Node.Id, publishedChapter.Node.Version)])),
                (HttpMethod.Put, $"/api/v1/academic/topics/{topic.Node.Id}/subtopics/order", new ReorderAcademicNodesRequest(
                    [new(subtopicB.Node.Id, subtopicB.Node.Version), new(subtopicA.Node.Id, subtopicA.Node.Version)])),
                (HttpMethod.Delete, $"/api/v1/academic/chapters/{second.Node.Id}?version={second.Node.Version}", null),
                (HttpMethod.Delete, $"/api/v1/academic/subtopics/{subtopicB.Node.Id}?version={subtopicB.Node.Version}", null),
            };

            foreach (var (method, path, body) in writes)
            {
                using var response = await _api.SendAsync(method, path, admin, body);
                var text = await response.Content.ReadAsStringAsync();
                Assert.True(response.StatusCode == HttpStatusCode.InternalServerError, $"{method} {path}: {response.StatusCode} {text}");
                Assert.DoesNotContain("audit write failed", text, StringComparison.Ordinal);
                Assert.Equal(before, Snapshot());
                Assert.Equal(audits, AcademicAuditCount());
            }
        }
        finally
        {
            _api.Db.Execute("DROP TRIGGER test_fail_academic_audit ON audit.audit_logs; DROP FUNCTION public.test_fail_academic_audit();");
        }

        // Without the failure the same writes succeed and are audited.
        await _api.CreateChildAsync(admin, "topics", topic.Node.Id, "subtopics", NewNode("নতুন"));
        Assert.Equal(HttpStatusCode.OK, (await _api.SendAsync(HttpMethod.Delete, $"/api/v1/academic/topics/{topic.Node.Id}/translations/en?version={topicEn.Version}", admin)).StatusCode);
        Assert.Equal(audits + 2, AcademicAuditCount());
    }

    private int AcademicAuditCount() => int.Parse(_api.Db.Single("SELECT count(*) FROM audit.audit_logs WHERE action LIKE 'academic.%'"), System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Every academic row with status, order, deletion flag and version, and every translation with its version.</summary>
    private List<string> Snapshot() => _api.Db.Column(
        """
        SELECT 's|' || id || '|' || code || '|' || status || '|' || display_order || '|' || is_deleted || '|' || xmin FROM academic.subjects
        UNION ALL SELECT 'c|' || id || '|' || status || '|' || display_order || '|' || is_deleted || '|' || xmin FROM academic.chapters
        UNION ALL SELECT 't|' || id || '|' || status || '|' || display_order || '|' || is_deleted || '|' || xmin FROM academic.topics
        UNION ALL SELECT 'u|' || id || '|' || status || '|' || display_order || '|' || is_deleted || '|' || xmin FROM academic.subtopics
        UNION ALL SELECT 'st|' || subject_id || '|' || language_code || '|' || name || '|' || xmin FROM academic.subject_translations
        UNION ALL SELECT 'ct|' || chapter_id || '|' || language_code || '|' || name || '|' || xmin FROM academic.chapter_translations
        UNION ALL SELECT 'tt|' || topic_id || '|' || language_code || '|' || name || '|' || xmin FROM academic.topic_translations
        UNION ALL SELECT 'ut|' || subtopic_id || '|' || language_code || '|' || name || '|' || xmin FROM academic.subtopic_translations
        ORDER BY 1
        """);
}
