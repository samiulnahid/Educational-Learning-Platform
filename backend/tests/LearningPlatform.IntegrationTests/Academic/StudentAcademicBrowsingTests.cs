using System.Net;
using LearningPlatform.Application.Academic;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Academic;

/// <summary>Own containers: these tests insert academic items, editions and Student class access.</summary>
public sealed class StudentAcademicBrowsingApiFactory : ContainersApiFactory;

/// <summary>
/// C.1a Student academic browsing (<c>/api/v1/me/academic/…</c>) against a DISPOSABLE database: Student role only
/// (401 without a session, 403 for staff), the Student's own approved classes only (declared, revoked, unconfirmed,
/// suspended, blocked or disabled give nothing), the scope applied inside the reader's queries, 404 for every item
/// outside it, only items whose whole ancestor chain is Published and translated in the Student fallback chain, exact
/// counts, bounded pages and the Student language fallback. The academic data is inserted and published by SQL.
/// </summary>
public sealed class StudentAcademicBrowsingTests(StudentAcademicBrowsingApiFactory factory) : IClassFixture<StudentAcademicBrowsingApiFactory>
{
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class7 = AcademicReferenceData.ClassId(7);
    private static readonly Guid Class8 = AcademicReferenceData.ClassId(8);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    private TestDatabase Db => _api.Db;

    // ---- Authorization ----

    [Fact]
    public async Task EveryRoute_WithoutASession_Is401()
    {
        foreach (var path in Paths(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()))
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, path, caller: null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        }
    }

    [Theory]
    [InlineData(SystemRoles.SuperAdmin)]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    public async Task EveryRoute_ForStaff_Is403_EvenWithClassAccess(string role)
    {
        var granter = await TestSessions.CreateAsync(factory);
        var staff = await TestSessions.CreateAsync(factory, role);
        if (role != SystemRoles.SuperAdmin)
        {
            TestClassAccess.Assign(Db, staff, granter.UserId, Class6);
        }

        var (subject, chapter) = VisibleSubjectWithChapter(Class6, "STF");
        foreach (var path in Paths(Class6, subject, chapter))
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, path, staff), HttpStatusCode.Forbidden, "auth.forbidden");
        }
    }

    // ---- The Student's own approved classes ----

    [Fact]
    public async Task Classes_AreExactlyTheApprovedOnes_NeverDeclaredOrRevoked()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await StudentAsync(superAdmin, Class6, Class9, Class8);
        TestClassAccess.Revoke(Db, student.UserId, superAdmin.UserId, Class8);
        Declare(student, superAdmin, Class7);

        var classes = await ReadAsync<PagedResponse<StudentClassResponse>>(await _api.SendAsync(HttpMethod.Get, "/api/v1/me/academic/classes", student));

        Assert.Equal([Class6, Class9], classes.Items.Select(item => item.Id));
        Assert.Equal([(short)6, (short)9], classes.Items.Select(item => item.Grade));
        Assert.Equal(2, classes.TotalCount);
    }

    [Fact]
    public async Task Classes_WithoutApprovedAccess_AreAnEmptyList()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await StudentAsync(superAdmin);

        var classes = await ReadAsync<PagedResponse<StudentClassResponse>>(await _api.SendAsync(HttpMethod.Get, "/api/v1/me/academic/classes", student));

        Assert.Empty(classes.Items);
        Assert.Equal(0, classes.TotalCount);
    }

    [Fact]
    public async Task DeclaredAndRevokedClasses_AndEverythingInThem_Are404()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await StudentAsync(superAdmin, Class6, Class8);
        TestClassAccess.Revoke(Db, student.UserId, superAdmin.UserId, Class8);
        Declare(student, superAdmin, Class7);

        foreach (var classId in new[] { Class7, Class8 })
        {
            var (subject, chapter) = VisibleSubjectWithChapter(classId, "OUT");
            await AssertOutOfScopeAsync(student, classId, subject, chapter);
        }
    }

    [Fact]
    public async Task AnUnconfirmedEmail_GivesNoClass_AndEveryItemIs404()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student); // email not confirmed
        TestClassAccess.Approve(Db, student.UserId, superAdmin.UserId, Class6);
        var (subject, chapter) = VisibleSubjectWithChapter(Class6, "UNC");

        Assert.Empty((await ReadAsync<PagedResponse<StudentClassResponse>>(await _api.SendAsync(HttpMethod.Get, "/api/v1/me/academic/classes", student))).Items);
        await AssertOutOfScopeAsync(student, Class6, subject, chapter);
    }

    [Theory]
    [InlineData("Suspended")]
    [InlineData("Blocked")]
    [InlineData("Disabled")]
    public async Task AnAccountThatIsNotActive_GetsNoAcademicData(string status)
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await StudentAsync(superAdmin, Class6);
        var (subject, chapter) = VisibleSubjectWithChapter(Class6, "INA");
        Db.Execute($"UPDATE identity.users SET status = '{status}', suspended_until = NULL WHERE id = '{student.UserId}'");

        // The session check refuses an account that is not usable on every request, before any academic read.
        foreach (var path in Paths(Class6, subject, chapter))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await _api.SendAsync(HttpMethod.Get, path, student)).StatusCode);
        }
    }

    [Fact]
    public async Task AccessRevokedBetweenRequests_AppliesFromTheNextRequest()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await StudentAsync(superAdmin, Class6);
        var (subject, chapter) = VisibleSubjectWithChapter(Class6, "RVK");
        foreach (var path in Paths(Class6, subject, chapter))
        {
            Assert.Equal(HttpStatusCode.OK, (await _api.SendAsync(HttpMethod.Get, path, student)).StatusCode);
        }

        TestClassAccess.Revoke(Db, student.UserId, superAdmin.UserId, Class6);

        Assert.Empty((await ReadAsync<PagedResponse<StudentClassResponse>>(await _api.SendAsync(HttpMethod.Get, "/api/v1/me/academic/classes", student))).Items);
        await AssertOutOfScopeAsync(student, Class6, subject, chapter);
    }

    [Fact]
    public async Task AnotherStudentsClassAndItems_Are404_AndNothingCrossesClasses()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var owner = await StudentAsync(superAdmin, Class6);
        var other = await StudentAsync(superAdmin, Class9);
        var (subject, chapter) = VisibleSubjectWithChapter(Class6, "OWN");

        Assert.Equal(HttpStatusCode.OK, (await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/chapters/{chapter}", owner)).StatusCode);
        await AssertOutOfScopeAsync(other, Class6, subject, chapter);
        await AssertProblemAsync(
            await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/subjects/{Guid.NewGuid()}", other), HttpStatusCode.NotFound, "academic.subject.not_found");
        await AssertProblemAsync(
            await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/chapters/{Guid.NewGuid()}/topics", other), HttpStatusCode.NotFound, "academic.chapter.not_found");
    }

    [Fact]
    public async Task TheReader_NeverLoadsAnItemOutsideTheApprovedClasses()
    {
        var (subject, chapter) = VisibleSubjectWithChapter(Class9, "RDR");
        await using var scope = factory.Services.CreateAsyncScope();
        var reader = scope.ServiceProvider.GetRequiredService<IAcademicTreeReader>();
        string[] languages = ["bn"];

        Assert.Null(await reader.GetVisibleSubjectAsync(subject, [Class6], languages));
        Assert.Null(await reader.GetVisibleChapterAsync(chapter, [Class6], languages));
        Assert.Empty((await reader.ListVisibleSubjectsAsync(Class9, [Class6], languages, 1, 100)).Items);
        Assert.Null(await reader.GetVisibleSubjectAsync(subject, [], languages));

        // Control: with the class approved, the same calls find them.
        var visible = await reader.GetVisibleSubjectAsync(subject, [Class9], languages);
        Assert.NotNull(visible);
        Assert.NotNull(await reader.GetVisibleChapterAsync(chapter, [Class9], languages));
        Assert.Empty((await reader.ListVisibleChaptersAsync(visible, [Class6], languages, 1, 100)).Items);
    }

    // ---- Visibility, exact counts and order ----

    [Fact]
    public async Task Subjects_AreOnlyTheVisibleOnes_InDisplayOrder_WithAnExactCount()
    {
        _api.Reset();
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await StudentAsync(superAdmin, Class6);
        var second = Publish("subjects", _api.InsertSubject(Class6, Code("PB"), order: 2));
        var first = Publish("subjects", _api.InsertSubject(Class6, Code("PA"), order: 1));
        var draft = _api.InsertSubject(Class6, Code("DR"), order: 3);
        var archived = Archive("subjects", _api.InsertSubject(Class6, Code("AR"), order: 4));
        var untranslated = Publish("subjects", _api.InsertSubject(Class6, Code("UT"), order: 5));
        Db.Execute($"DELETE FROM academic.subject_translations WHERE subject_id = '{untranslated}'");
        var retiredEdition = InsertEdition("Retired", "bn");
        var retired = Publish("subjects", InsertSubjectIn(retiredEdition, Class6, Code("RE"), 6, "bn", "অবসর"));

        var subjects = await ReadAsync<PagedResponse<StudentSubjectResponse>>(
            await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/classes/{Class6}/subjects?pageSize=100", student));

        Assert.Equal([first, second], subjects.Items.Select(item => item.Id));
        Assert.Equal(2, subjects.TotalCount);
        foreach (var hidden in new[] { draft, archived, untranslated, retired })
        {
            await AssertProblemAsync(
                await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/subjects/{hidden}", student), HttpStatusCode.NotFound, "academic.subject.not_found");
            await AssertProblemAsync(
                await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/subjects/{hidden}/chapters", student), HttpStatusCode.NotFound, "academic.subject.not_found");
        }
    }

    [Fact]
    public async Task Chapters_ArePagedInDisplayOrder_AcrossPages_WithHiddenOnesNeitherListedNorCounted()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await StudentAsync(superAdmin, Class6);
        var subject = Publish("subjects", _api.InsertSubject(Class6, Code("PG")));
        var visible = new[] { 5, 1, 4, 2, 3 }
            .Select(order => (Order: order, Id: Publish("chapters", _api.InsertChild("chapters", "subject_id", subject, order))))
            .OrderBy(chapter => chapter.Order).Select(chapter => chapter.Id).ToArray();
        var draft = _api.InsertChild("chapters", "subject_id", subject, 6);
        var archived = Archive("chapters", _api.InsertChild("chapters", "subject_id", subject, 7));
        var untranslated = Publish("chapters", _api.InsertChild("chapters", "subject_id", subject, 8));
        Db.Execute($"DELETE FROM academic.chapter_translations WHERE chapter_id = '{untranslated}'");

        var pages = new List<Guid>();
        for (var page = 1; page <= 4; page++)
        {
            var response = await ReadAsync<PagedResponse<StudentChapterResponse>>(
                await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/subjects/{subject}/chapters?page={page}&pageSize=2", student));
            Assert.Equal(5, response.TotalCount);
            Assert.Equal(page <= 2 ? 2 : page == 3 ? 1 : 0, response.Items.Count);
            pages.AddRange(response.Items.Select(item => item.Id));
        }

        Assert.Equal(visible, pages);
        foreach (var hidden in new[] { draft, archived, untranslated })
        {
            await AssertProblemAsync(
                await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/chapters/{hidden}", student), HttpStatusCode.NotFound, "academic.chapter.not_found");
            await AssertProblemAsync(
                await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/chapters/{hidden}/topics", student), HttpStatusCode.NotFound, "academic.chapter.not_found");
        }
    }

    [Fact]
    public async Task Topics_AndSubtopics_AreOnlyTheVisibleOnes_InDisplayOrder()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await StudentAsync(superAdmin, Class6);
        var subject = Publish("subjects", _api.InsertSubject(Class6, Code("TOP")));
        var chapter = Publish("chapters", _api.InsertChild("chapters", "subject_id", subject));
        var draftChapter = _api.InsertChild("chapters", "subject_id", subject, 2);
        Publish("topics", _api.InsertChild("topics", "chapter_id", draftChapter)); // published under a Draft chapter
        var topicB = Publish("topics", _api.InsertChild("topics", "chapter_id", chapter, 2));
        var topicA = Publish("topics", _api.InsertChild("topics", "chapter_id", chapter, 1));
        var draftTopic = _api.InsertChild("topics", "chapter_id", chapter, 3);
        var untranslatedTopic = Publish("topics", _api.InsertChild("topics", "chapter_id", chapter, 4));
        Db.Execute($"DELETE FROM academic.topic_translations WHERE topic_id = '{untranslatedTopic}'");
        var subtopic2 = Publish("subtopics", _api.InsertChild("subtopics", "topic_id", topicA, 2));
        var subtopic1 = Publish("subtopics", _api.InsertChild("subtopics", "topic_id", topicA, 1));
        var draftSubtopic = _api.InsertChild("subtopics", "topic_id", topicA, 3);
        var hiddenSubtopic = Publish("subtopics", _api.InsertChild("subtopics", "topic_id", draftTopic)); // under a Draft topic
        var orphanedSubtopic = Publish("subtopics", _api.InsertChild("subtopics", "topic_id", untranslatedTopic)); // under an untranslated topic

        var response = await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/chapters/{chapter}/topics?pageSize=100", student);
        var json = await response.Content.ReadAsStringAsync();
        var topics = await ReadAsync<PagedResponse<StudentTopicResponse>>(response);

        Assert.Equal([topicA, topicB], topics.Items.Select(topic => topic.Id));
        Assert.Equal(2, topics.TotalCount);
        Assert.Equal([subtopic1, subtopic2], topics.Items[0].Subtopics.Select(subtopic => subtopic.Id));
        Assert.Empty(topics.Items[1].Subtopics);
        foreach (var hidden in new[] { draftTopic, untranslatedTopic, draftSubtopic, hiddenSubtopic, orphanedSubtopic })
        {
            Assert.DoesNotContain(hidden.ToString(), json, StringComparison.Ordinal);
        }

        await AssertProblemAsync(
            await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/chapters/{draftChapter}/topics", student), HttpStatusCode.NotFound, "academic.chapter.not_found");
    }

    [Fact]
    public async Task ATopic_CarriesAtMostTheChildLimitOfSubtopics_InDisplayOrder()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await StudentAsync(superAdmin, Class6);
        var (_, chapter) = VisibleSubjectWithChapter(Class6, "CAP");
        var topic = Publish("topics", _api.InsertChild("topics", "chapter_id", chapter));
        // One more than the limit: only possible through direct SQL, since creating a 101st child is refused.
        Db.Execute("INSERT INTO academic.subtopics (id, topic_id, display_order, created_at, status, published_at, first_published_at) " +
            $"SELECT gen_random_uuid(), '{topic}', g, now(), 'Published', now(), now() FROM generate_series(1, {AcademicNode.MaxChildren + 1}) AS g; " +
            "INSERT INTO academic.subtopic_translations (subtopic_id, language_code, name, created_at) " +
            $"SELECT id, 'bn', 'উপবিষয় ' || display_order, now() FROM academic.subtopics WHERE topic_id = '{topic}';");

        var topics = await ReadAsync<PagedResponse<StudentTopicResponse>>(
            await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/chapters/{chapter}/topics", student, language: "bn"));

        var subtopics = topics.Items.Single().Subtopics;
        Assert.Equal(AcademicNode.MaxChildren, subtopics.Count);
        Assert.Equal(Enumerable.Range(1, AcademicNode.MaxChildren).Select(order => $"উপবিষয় {order}"), subtopics.Select(subtopic => subtopic.Text.Name));
    }

    [Theory]
    [InlineData("page=0")]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    public async Task InvalidPaging_Is400_OnEveryList(string query)
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await StudentAsync(superAdmin, Class6);
        var (subject, chapter) = VisibleSubjectWithChapter(Class6, "BAD");

        foreach (var path in new[]
        {
            "/api/v1/me/academic/classes",
            $"/api/v1/me/academic/classes/{Class6}/subjects",
            $"/api/v1/me/academic/subjects/{subject}/chapters",
            $"/api/v1/me/academic/chapters/{chapter}/topics",
        })
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"{path}?{query}", student), HttpStatusCode.BadRequest, "validation.failed");
        }
    }

    [Fact]
    public async Task Responses_CarryNoAdministrativeFields_AndAreNeverCached()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await StudentAsync(superAdmin, Class6);
        var (subject, chapter) = VisibleSubjectWithChapter(Class6, "ADM");
        Publish("subtopics", _api.InsertChild("subtopics", "topic_id", Publish("topics", _api.InsertChild("topics", "chapter_id", chapter))));

        foreach (var path in Paths(Class6, subject, chapter))
        {
            var response = await _api.SendAsync(HttpMethod.Get, path, student);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            var json = await response.Content.ReadAsStringAsync();
            foreach (var field in new[] { "\"status\"", "\"version\"", "\"publishedAt\"", "\"createdAt\"", "\"code\"", "\"translations\"", "\"displayOrder\"" })
            {
                Assert.DoesNotContain(field, json, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    // ---- Languages ----

    [Fact]
    public async Task Names_FallBackToTheDefault_OnEveryLevel_AndOnlyTheShownTextIsReturned()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await StudentAsync(superAdmin, Class6);
        var (subject, chapter) = VisibleSubjectWithChapter(Class6, "LNG");
        var topic = Publish("topics", _api.InsertChild("topics", "chapter_id", chapter));
        Db.Execute($"INSERT INTO academic.subject_translations (subject_id, language_code, name, created_at) VALUES ('{subject}', 'en', 'Physics', now())");

        var english = await ReadAsync<StudentChapterDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/chapters/{chapter}", student, language: "en"));
        Assert.Equal(new StudentAcademicTextResponse("Physics", null, "en", false), english.SubjectText);
        Assert.Equal(("bn", true), (english.Text.Language, english.Text.IsFallback));

        var topics = await ReadAsync<PagedResponse<StudentTopicResponse>>(
            await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/chapters/{chapter}/topics", student, language: "en"));
        Assert.Equal(("bn", true), (topics.Items.Single(item => item.Id == topic).Text.Language, topics.Items.Single(item => item.Id == topic).Text.IsFallback));

        var bangla = await ReadAsync<StudentSubjectDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/subjects/{subject}", student, language: "bn"));
        Assert.Equal(("bn", false), (bangla.Text.Language, bangla.Text.IsFallback));
        Assert.NotEqual("Physics", bangla.Text.Name);
        Assert.Equal((short)6, bangla.ClassGrade);
    }

    [Fact]
    public async Task Names_FallBackToTheEditionsPrimaryLanguage_WhenNeitherTheRequestedNorTheDefaultExists()
    {
        var superAdmin = await TestSessions.CreateAsync(factory);
        var student = await StudentAsync(superAdmin, Class6);
        var englishEdition = InsertEdition("Active", "en"); // the platform default stays Bangla
        var subject = Publish("subjects", InsertSubjectIn(englishEdition, Class6, Code("ENP"), 1, "en", "English subject"));
        var chapter = Publish("chapters", InsertChildIn("chapters", "subject_id", subject, "en", "English chapter"));

        var detail = await ReadAsync<StudentChapterDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/chapters/{chapter}", student, language: "bn"));

        Assert.Equal(new StudentAcademicTextResponse("English chapter", null, "en", true), detail.Text);
        Assert.Equal(new StudentAcademicTextResponse("English subject", null, "en", true), detail.SubjectText);
    }

    // ---- Helpers ----

    private static string[] Paths(Guid classId, Guid subjectId, Guid chapterId) =>
    [
        "/api/v1/me/academic/classes",
        $"/api/v1/me/academic/classes/{classId}/subjects",
        $"/api/v1/me/academic/subjects/{subjectId}",
        $"/api/v1/me/academic/subjects/{subjectId}/chapters",
        $"/api/v1/me/academic/chapters/{chapterId}",
        $"/api/v1/me/academic/chapters/{chapterId}/topics",
    ];

    /// <summary>Every class-, subject- and chapter-level route answers exactly like a missing item.</summary>
    private async Task AssertOutOfScopeAsync(TestSessions.SignedIn student, Guid classId, Guid subject, Guid chapter)
    {
        await AssertProblemAsync(
            await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/classes/{classId}/subjects", student), HttpStatusCode.NotFound, "academic.class.not_found");
        foreach (var path in new[] { $"/api/v1/me/academic/subjects/{subject}", $"/api/v1/me/academic/subjects/{subject}/chapters" })
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, path, student), HttpStatusCode.NotFound, "academic.subject.not_found");
        }

        foreach (var path in new[] { $"/api/v1/me/academic/chapters/{chapter}", $"/api/v1/me/academic/chapters/{chapter}/topics" })
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, path, student), HttpStatusCode.NotFound, "academic.chapter.not_found");
        }
    }

    /// <summary>A unique subject code per call (subject codes are unique per class and edition).</summary>
    private static string Code(string prefix) => $"{prefix}{Guid.NewGuid():N}"[..12].ToUpperInvariant();

    private async Task<TestSessions.SignedIn> StudentAsync(TestSessions.SignedIn approver, params Guid[] classes)
    {
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.ConfirmEmail(Db, student.UserId);
        if (classes.Length > 0)
        {
            TestClassAccess.Approve(Db, student.UserId, approver.UserId, classes);
        }

        return student;
    }

    private void Declare(TestSessions.SignedIn student, TestSessions.SignedIn creator, Guid classId) =>
        Db.Execute("INSERT INTO identity.student_profiles (user_id, created_by_user_id, created_at, declared_class_id) " +
            $"VALUES ('{student.UserId}', '{creator.UserId}', now(), '{classId}')");

    private (Guid Subject, Guid Chapter) VisibleSubjectWithChapter(Guid classId, string code)
    {
        var subject = Publish("subjects", _api.InsertSubject(classId, Code(code)));
        return (subject, Publish("chapters", _api.InsertChild("chapters", "subject_id", subject)));
    }

    private Guid Publish(string table, Guid id)
    {
        Db.Execute($"UPDATE academic.{table} SET status = 'Published', published_at = now(), first_published_at = now() WHERE id = '{id}'");
        return id;
    }

    private Guid Archive(string table, Guid id)
    {
        Db.Execute($"UPDATE academic.{table} SET status = 'Archived', first_published_at = now() WHERE id = '{id}'");
        return id;
    }

    private Guid InsertEdition(string status, string primaryLanguage)
    {
        var id = Guid.NewGuid();
        var code = $"TEST-{id:N}".ToUpperInvariant();
        Db.Execute("INSERT INTO academic.curriculum_editions (id, code, label, board, stream, primary_language_code, status, is_provisional, created_at) " +
            $"VALUES ('{id}', '{code}', 'Test edition', 'NCTB', 'BanglaVersion', '{primaryLanguage}', '{status}', true, now())");
        return id;
    }

    private Guid InsertSubjectIn(Guid edition, Guid classId, string code, int order, string language, string name)
    {
        var id = Guid.NewGuid();
        Db.Execute($"INSERT INTO academic.subjects (id, edition_id, class_id, code, display_order, created_at) VALUES ('{id}', '{edition}', '{classId}', '{code}', {order}, now()); " +
            $"INSERT INTO academic.subject_translations (subject_id, language_code, name, created_at) VALUES ('{id}', '{language}', '{name}', now());");
        return id;
    }

    private Guid InsertChildIn(string table, string parentColumn, Guid parentId, string language, string name)
    {
        var id = Guid.NewGuid();
        var singular = table.TrimEnd('s');
        Db.Execute($"INSERT INTO academic.{table} (id, {parentColumn}, display_order, created_at) VALUES ('{id}', '{parentId}', 1, now()); " +
            $"INSERT INTO academic.{singular}_translations ({singular}_id, language_code, name, created_at) VALUES ('{id}', '{language}', '{name}', now());");
        return id;
    }
}
