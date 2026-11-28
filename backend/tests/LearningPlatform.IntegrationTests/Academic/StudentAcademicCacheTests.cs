using System.Net;
using System.Text.Json;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Platform.CacheGenerations;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.Academic;

/// <summary>Own containers, with the Student academic cache enabled (it is off by default).</summary>
public sealed class StudentAcademicCacheApiFactory : ContainersApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("StudentAcademicCache:Enabled", "true");
    }

    public Task PauseRedisAsync() => RedisContainer!.PauseAsync();

    public Task UnpauseRedisAsync() => RedisContainer!.UnpauseAsync();
}

/// <summary>
/// C.1b: the Student academic browsing cache against DISPOSABLE PostgreSQL and Redis containers. Every change goes
/// through the real admin API (the six write paths), so the PostgreSQL generation token is rotated exactly as in
/// production. Covers: same answers as the database, keys under the current token only, isolation across Students,
/// classes and languages, revocation after warm-up, invalidation by publish, unpublish, delete, translation edits and
/// reorder, a Redis outage during a successful write followed by recovery with the old entries still present,
/// unreadable entries, a missing token, non-cacheable pages, concurrent reads and writes, and token initialization.
/// </summary>
public sealed class StudentAcademicCacheTests(StudentAcademicCacheApiFactory factory) : IClassFixture<StudentAcademicCacheApiFactory>
{
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);
    private const string KeyPattern = "lp:v1:academic:student:*";

    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    // ---- Answers and keys ----

    [Fact]
    public async Task CachedAnswers_EqualTheDatabaseAnswers_AndAreStoredUnderTheCurrentTokenOnly()
    {
        var (admin, student, tree) = await SetUpAsync(Class6);
        var first = await ReadAllAsync(student, tree);
        var second = await ReadAllAsync(student, tree); // served from Redis

        Assert.Equal(first, second);
        var token = Generation();
        var keys = Keys().Where(key => key.Contains(tree.Subject.Node.Id.ToString("N"), StringComparison.Ordinal) || key.Contains(tree.Chapter.Node.Id.ToString("N"), StringComparison.Ordinal)).ToArray();
        Assert.NotEmpty(keys);
        Assert.All(keys, key => Assert.StartsWith($"lp:v1:academic:student:{token:N}:", key, StringComparison.Ordinal));
        Assert.All(Keys(), key => Assert.DoesNotContain(student.UserId.ToString("N"), key, StringComparison.Ordinal));
        Assert.All(Keys(), key => Assert.DoesNotContain(admin.UserId.ToString("N"), key, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AnotherStudentsCachedEntries_AreNeverReturned_WithoutTheClass()
    {
        var (_, owner, tree) = await SetUpAsync(Class6);
        await ReadAllAsync(owner, tree); // the Class 6 Student fills the cache
        var outsider = await StudentAsync(Class9);

        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/classes/{Class6}/subjects", outsider), HttpStatusCode.NotFound, "academic.class.not_found");
        foreach (var path in new[] { $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}", $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}/chapters" })
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, path, outsider), HttpStatusCode.NotFound, "academic.subject.not_found");
        }

        foreach (var path in new[] { $"/api/v1/me/academic/chapters/{tree.Chapter.Node.Id}", $"/api/v1/me/academic/chapters/{tree.Chapter.Node.Id}/topics" })
        {
            await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, path, outsider), HttpStatusCode.NotFound, "academic.chapter.not_found");
        }

        // A Class 9 Student never gets a Class 6 entry even when both classes have cached data.
        var (_, _, class9Tree) = await SetUpAsync(Class9, outsider);
        Assert.Equal(class9Tree.Subject.Node.Id, (await GetAsync<StudentSubjectDetailResponse>(outsider, $"/api/v1/me/academic/subjects/{class9Tree.Subject.Node.Id}")).Id);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}", outsider), HttpStatusCode.NotFound, "academic.subject.not_found");
    }

    [Fact]
    public async Task Languages_AreCachedSeparately_WithTheirFallback()
    {
        var (_, student, tree) = await SetUpAsync(Class6);
        for (var round = 0; round < 2; round++) // the second round is served from Redis
        {
            var english = await GetAsync<PagedResponse<StudentChapterResponse>>(student, $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}/chapters?page=1&pageSize=20", "en");
            var bangla = await GetAsync<PagedResponse<StudentChapterResponse>>(student, $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}/chapters?page=1&pageSize=20", "bn");

            Assert.Equal(new StudentAcademicTextResponse("Chapter A", null, "en", false), english.Items[0].Text);
            Assert.Equal(new StudentAcademicTextResponse("অধ্যায় খ", null, "bn", true), english.Items[1].Text); // Bangla only: the fallback
            Assert.Equal(new StudentAcademicTextResponse("অধ্যায় ক", null, "bn", false), bangla.Items[0].Text);
            Assert.Equal(new StudentAcademicTextResponse("অধ্যায় খ", null, "bn", false), bangla.Items[1].Text);
        }
    }

    [Fact]
    public async Task RevokedAccess_AfterWarmUp_Is404_OnTheNextRequest()
    {
        var (admin, student, tree) = await SetUpAsync(Class6);
        await ReadAllAsync(student, tree);
        await ReadAllAsync(student, tree);

        TestClassAccess.Revoke(_api.Db, student.UserId, admin.UserId, Class6);

        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}", student), HttpStatusCode.NotFound, "academic.subject.not_found");
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/chapters/{tree.Chapter.Node.Id}/topics?page=1&pageSize=20", student), HttpStatusCode.NotFound, "academic.chapter.not_found");
        Assert.Empty((await GetAsync<PagedResponse<StudentClassResponse>>(student, "/api/v1/me/academic/classes")).Items);
    }

    // ---- Invalidation by the six write paths ----

    [Fact]
    public async Task Publish_Unpublish_AndDelete_AreVisibleOnTheNextRead()
    {
        var (admin, student, tree) = await SetUpAsync(Class6);
        var chaptersPath = $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}/chapters?page=1&pageSize=20";
        Assert.Equal(2, (await GetAsync<PagedResponse<StudentChapterResponse>>(student, chaptersPath)).TotalCount);

        // Create (a Draft: still hidden) and publish a third chapter.
        var draft = await _api.CreateChildAsync(admin, "subjects", tree.Subject.Node.Id, "chapters", Names("অধ্যায় গ", "Chapter C"));
        Assert.Equal(2, (await GetAsync<PagedResponse<StudentChapterResponse>>(student, chaptersPath)).TotalCount);
        var published = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "chapters", draft, "publish"));
        Assert.Equal(["Chapter A", "অধ্যায় খ", "Chapter C"], (await GetAsync<PagedResponse<StudentChapterResponse>>(student, chaptersPath)).Items.Select(item => item.Text.Name));

        // Unpublish it again: gone from the list and its own route.
        var unpublished = await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "chapters", published, "unpublish"));
        Assert.Equal(2, (await GetAsync<PagedResponse<StudentChapterResponse>>(student, chaptersPath)).TotalCount);
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/chapters/{published.Node.Id}", student), HttpStatusCode.NotFound, "academic.chapter.not_found");

        // Delete a never-published Draft subtopic that the Student cannot see; then unpublish a visible subtopic.
        var hidden = await _api.CreateChildAsync(admin, "topics", tree.Topic.Node.Id, "subtopics", NewNode("খসড়া"));
        var topicsPath = $"/api/v1/me/academic/chapters/{tree.Chapter.Node.Id}/topics?page=1&pageSize=20";
        Assert.Single((await GetAsync<PagedResponse<StudentTopicResponse>>(student, topicsPath)).Items[0].Subtopics);
        Assert.Equal(HttpStatusCode.NoContent, (await _api.SendAsync(HttpMethod.Delete, $"/api/v1/academic/subtopics/{hidden.Node.Id}?version={hidden.Node.Version}", admin)).StatusCode);
        await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, "subtopics", tree.Subtopic, "unpublish"));
        Assert.Empty((await GetAsync<PagedResponse<StudentTopicResponse>>(student, topicsPath)).Items[0].Subtopics);
        Assert.Equal("Draft", unpublished.Node.Status);
    }

    [Fact]
    public async Task TranslationEdits_AndReorders_AreVisibleOnTheNextRead()
    {
        var (admin, student, tree) = await SetUpAsync(Class6);
        var subjectPath = $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}";
        Assert.Equal("Subject", (await GetAsync<StudentSubjectDetailResponse>(student, subjectPath)).Text.Name);

        var en = tree.Subject.Translations.Single(translation => translation.LanguageCode == "en");
        await ReadAsync<AcademicNodeDetailResponse>(await _api.SendAsync(HttpMethod.Put, $"/api/v1/academic/subjects/{tree.Subject.Node.Id}/translations/en", admin, new SaveAcademicTranslationRequest("Subject renamed", null, en.Version)));
        Assert.Equal("Subject renamed", (await GetAsync<StudentSubjectDetailResponse>(student, subjectPath)).Text.Name);

        var chaptersPath = $"{subjectPath}/chapters?page=1&pageSize=20";
        Assert.Equal([tree.Chapter.Node.Id, tree.BanglaOnlyChapter.Node.Id], (await GetAsync<PagedResponse<StudentChapterResponse>>(student, chaptersPath)).Items.Select(item => item.Id));
        var current = (await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/subjects/{tree.Subject.Node.Id}/chapters", admin))).Items;
        await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(await _api.SendAsync(HttpMethod.Put, $"/api/v1/academic/subjects/{tree.Subject.Node.Id}/chapters/order", admin,
            new ReorderAcademicNodesRequest(current.Reverse().Select(item => new AcademicReorderItem(item.Id, item.Version)).ToArray())));
        Assert.Equal([tree.BanglaOnlyChapter.Node.Id, tree.Chapter.Node.Id], (await GetAsync<PagedResponse<StudentChapterResponse>>(student, chaptersPath)).Items.Select(item => item.Id));
    }

    [Fact]
    public async Task EveryCommittedWrite_RotatesTheToken_AndARejectedOrUnchangedWriteDoesNot()
    {
        var (admin, _, tree) = await SetUpAsync(Class6);
        var path = $"/api/v1/academic/subjects/{tree.Subject.Node.Id}/translations/en";
        var stale = tree.Subject.Translations.Single(translation => translation.LanguageCode == "en").Version;

        // A committed change rotates the token.
        var before = Generation();
        var renamed = await ReadAsync<AcademicNodeDetailResponse>(await _api.SendAsync(HttpMethod.Put, path, admin, new SaveAcademicTranslationRequest("Subject 2", null, stale)));
        var afterChange = Generation();
        Assert.NotEqual(before, afterChange);

        // A rejected write (a stale version) and an unchanged one (the same name again) roll back, the token with them.
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Put, path, admin, new SaveAcademicTranslationRequest("Stale", null, stale)), HttpStatusCode.Conflict, "academic.node.version_conflict");
        Assert.Equal(afterChange, Generation());
        var current = renamed.Translations.Single(translation => translation.LanguageCode == "en").Version;
        await ReadAsync<AcademicNodeDetailResponse>(await _api.SendAsync(HttpMethod.Put, path, admin, new SaveAcademicTranslationRequest("Subject 2", null, current)));
        Assert.Equal(afterChange, Generation());
    }

    // ---- Redis outage and recovery; unreadable entries; a missing token ----

    [Fact]
    public async Task RedisDownDuringASuccessfulWrite_AfterRecoveryTheOldEntriesStillExist_ButTheNextReadIsFresh()
    {
        var (admin, student, tree) = await SetUpAsync(Class6);
        var subjectPath = $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}";
        await GetAsync<StudentSubjectDetailResponse>(student, subjectPath);
        var oldKey = Assert.Single(Keys(), key => key.Contains($":subject:{tree.Subject.Node.Id:N}:", StringComparison.Ordinal));

        await factory.PauseRedisAsync();
        try
        {
            // While Redis does not answer: reads fall back to the database, and the admin write commits.
            Assert.Equal("Subject", (await GetAsync<StudentSubjectDetailResponse>(student, subjectPath)).Text.Name);
            var en = tree.Subject.Translations.Single(translation => translation.LanguageCode == "en");
            await ReadAsync<AcademicNodeDetailResponse>(await _api.SendAsync(HttpMethod.Put, $"/api/v1/academic/subjects/{tree.Subject.Node.Id}/translations/en", admin, new SaveAcademicTranslationRequest("Renamed during the outage", null, en.Version)));
        }
        finally
        {
            await factory.UnpauseRedisAsync();
        }

        await WaitForRedisAsync();
        Assert.True(await Redis.GetDatabase().KeyExistsAsync(oldKey)); // the stale entry is still in Redis…
        Assert.Equal("Renamed during the outage", (await GetAsync<StudentSubjectDetailResponse>(student, subjectPath)).Text.Name); // …but unreachable
        Assert.Contains(Keys(), key => key.StartsWith($"lp:v1:academic:student:{Generation():N}:subject:{tree.Subject.Node.Id:N}:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"Id\":\"00000000-0000-0000-0000-000000000000\"}")]
    public async Task UnreadableOrMalformedEntries_AreMisses(string value)
    {
        var (_, student, tree) = await SetUpAsync(Class6);
        var subjectPath = $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}";
        var expected = await GetAsync<StudentSubjectDetailResponse>(student, subjectPath);
        var key = Assert.Single(Keys(), candidate => candidate.Contains($":subject:{tree.Subject.Node.Id:N}:", StringComparison.Ordinal));

        await Redis.GetDatabase().StringSetAsync(key, value);

        // Records compare lists by reference: compare the fields and the list's contents.
        var actual = await GetAsync<StudentSubjectDetailResponse>(student, subjectPath);
        Assert.Equal((expected.Id, expected.ClassId, expected.ClassGrade, expected.Text), (actual.Id, actual.ClassId, actual.ClassGrade, actual.Text));
        Assert.Equal(expected.Groups, actual.Groups);
    }

    [Theory]
    [InlineData("unrelated-languages")]
    [InlineData("unknown-group")]
    [InlineData("chapter-subject-unrelated-languages")]
    [InlineData("chapter-list-item-unrelated-languages")]
    public async Task WellFormedButUnusableEntries_AreMisses_NeverAServerError(string kind)
    {
        // Valid JSON of the right shape, but no text in the request's fallback chain (en, bn; edition bn) or an
        // unknown subject group: the handler could not show it, so it must be a miss and the database must answer.
        var (_, student, tree) = await SetUpAsync(Class6);
        var languages = new[] { "en", "bn" };
        var generation = Generation();
        var forged = new[] { new VisibleText("zz", "Forged", null) };
        var subjectRow = new VisibleSubjectRow(tree.Subject.Node.Id, Class6, "bn", [], forged);
        var validSubject = new VisibleSubjectRow(tree.Subject.Node.Id, Class6, "bn", [], [new VisibleText("en", "Subject", null)]);
        var (path, key, value) = kind switch
        {
            "unrelated-languages" => ($"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}",
                StudentAcademicCachePolicy.SubjectKey(generation, tree.Subject.Node.Id, languages), JsonSerializer.Serialize(subjectRow)),
            "unknown-group" => ($"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}",
                StudentAcademicCachePolicy.SubjectKey(generation, tree.Subject.Node.Id, languages),
                JsonSerializer.Serialize(validSubject with { Groups = [(SubjectGroup)999] })),
            "chapter-subject-unrelated-languages" => ($"/api/v1/me/academic/chapters/{tree.Chapter.Node.Id}",
                StudentAcademicCachePolicy.ChapterKey(generation, tree.Chapter.Node.Id, languages),
                JsonSerializer.Serialize(new VisibleChapterRow(tree.Chapter.Node.Id, [new VisibleText("en", "Chapter A", null)], subjectRow))),
            _ => ($"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}/chapters?page=1&pageSize=20",
                StudentAcademicCachePolicy.ChaptersKey(generation, tree.Subject.Node.Id, languages, 1),
                $"{{\"Items\":[{{\"Id\":\"{tree.Chapter.Node.Id}\",\"Texts\":[{{\"LanguageCode\":\"zz\",\"Name\":\"Forged\",\"Description\":null}}]}}],\"TotalCount\":1}}"),
        };
        await Redis.GetDatabase().StringSetAsync(key, value, TimeSpan.FromMinutes(5));

        // The database's answer, not the entry (and not a 500).
        switch (kind)
        {
            case "chapter-subject-unrelated-languages":
                var chapter = await GetAsync<StudentChapterDetailResponse>(student, path);
                Assert.Equal(("Chapter A", "Subject"), (chapter.Text.Name, chapter.SubjectText.Name));
                break;
            case "chapter-list-item-unrelated-languages":
                var chapters = await GetAsync<PagedResponse<StudentChapterResponse>>(student, path);
                Assert.Equal((2, "Chapter A"), (chapters.TotalCount, chapters.Items[0].Text.Name));
                break;
            default:
                var subject = await GetAsync<StudentSubjectDetailResponse>(student, path);
                Assert.Equal(("Subject", "en", false), (subject.Text.Name, subject.Text.Language, subject.Text.IsFallback));
                Assert.Empty(subject.Groups);
                break;
        }
    }

    [Fact]
    public async Task AValidFallbackLanguageEntry_IsServedFromTheCache_WithItsFallback()
    {
        // A cached subject with only the platform default's text (bn) is usable for an English request: it is returned
        // from Redis (its distinct name proves it), marked as a fallback, exactly as the database answer would be.
        var (_, student, tree) = await SetUpAsync(Class6);
        var cached = new VisibleSubjectRow(tree.Subject.Node.Id, Class6, "bn", [], [new VisibleText("bn", "ক্যাশ বিষয়", null)]);
        await Redis.GetDatabase().StringSetAsync(
            StudentAcademicCachePolicy.SubjectKey(Generation(), tree.Subject.Node.Id, ["en", "bn"]), JsonSerializer.Serialize(cached), TimeSpan.FromMinutes(5));

        var subject = await GetAsync<StudentSubjectDetailResponse>(student, $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}");

        Assert.Equal(new StudentAcademicTextResponse("ক্যাশ বিষয়", null, "bn", true), subject.Text);
    }

    [Fact]
    public async Task SubjectCreatePublishAndReorder_AreVisibleOnTheNextRead()
    {
        // Class 11 is used by no other test of this class, so its subject list is exactly what this test creates.
        var class11 = AcademicReferenceData.ClassId(11);
        var (admin, student, tree) = await SetUpAsync(class11);
        var listPath = $"/api/v1/me/academic/classes/{class11}/subjects?page=1&pageSize=20";
        Assert.Equal([tree.Subject.Node.Id], (await GetAsync<PagedResponse<StudentSubjectResponse>>(student, listPath)).Items.Select(item => item.Id)); // warm

        // Create (CreateSubjectHandler): a Draft, still hidden, but the token changes in the create transaction.
        var before = Generation();
        var second = await _api.CreateSubjectAsync(admin, class11, new CreateSubjectRequest(Edition, $"S{Guid.NewGuid():N}"[..12].ToUpperInvariant(), [], [new("bn", "দ্বিতীয়", null), new("en", "Second", null)]));
        Assert.NotEqual(before, Generation());
        Assert.Single((await GetAsync<PagedResponse<StudentSubjectResponse>>(student, listPath)).Items);

        // Publish: the new subject appears in the cached list.
        await PublishAsync(admin, "subjects", second);
        Assert.Equal([tree.Subject.Node.Id, second.Node.Id], (await GetAsync<PagedResponse<StudentSubjectResponse>>(student, listPath)).Items.Select(item => item.Id));
        Assert.Equal([tree.Subject.Node.Id, second.Node.Id], (await GetAsync<PagedResponse<StudentSubjectResponse>>(student, listPath)).Items.Select(item => item.Id)); // warm again

        // Reorder (ReorderSubjectsHandler): the next read has the new order.
        var current = (await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(
            await _api.SendAsync(HttpMethod.Get, $"/api/v1/academic/classes/{class11}/subjects?editionId={Edition}", admin))).Items;
        var beforeReorder = Generation();
        await ReadAsync<PagedResponse<AcademicNodeSummaryResponse>>(await _api.SendAsync(HttpMethod.Put, $"/api/v1/academic/classes/{class11}/subjects/order", admin,
            new ReorderSubjectsRequest(Edition, current.Reverse().Select(item => new AcademicReorderItem(item.Id, item.Version)).ToArray())));
        Assert.NotEqual(beforeReorder, Generation());
        Assert.Equal([second.Node.Id, tree.Subject.Node.Id], (await GetAsync<PagedResponse<StudentSubjectResponse>>(student, listPath)).Items.Select(item => item.Id));
    }

    [Fact]
    public async Task AMissingToken_IsCreated_AndEntriesFromBeforeAreNeverReused()
    {
        var (_, student, tree) = await SetUpAsync(Class6);
        var subjectPath = $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}";
        await GetAsync<StudentSubjectDetailResponse>(student, subjectPath);

        // A change made by SQL (outside the API) and the token row removed: the next read gets a new random token.
        _api.Db.Execute($"UPDATE academic.subject_translations SET name = 'Changed by SQL' WHERE subject_id = '{tree.Subject.Node.Id}' AND language_code = 'en'");
        _api.Db.Execute("DELETE FROM platform.settings WHERE key = 'academic.student_cache_generation'");

        Assert.Equal("Changed by SQL", (await GetAsync<StudentSubjectDetailResponse>(student, subjectPath)).Text.Name);
        Assert.NotEqual(Guid.Empty, Generation());
    }

    [Fact]
    public async Task OtherPageSizes_AndPagesBeyondTheLimit_AreNeverCached()
    {
        var (_, student, tree) = await SetUpAsync(Class6);
        var chapters = $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}/chapters";
        await GetAsync<PagedResponse<StudentChapterResponse>>(student, $"{chapters}?page=1&pageSize=10");
        await GetAsync<PagedResponse<StudentChapterResponse>>(student, $"{chapters}?page=6&pageSize=20");

        Assert.DoesNotContain(Keys(), key => key.Contains($":chapters:{tree.Subject.Node.Id:N}:", StringComparison.Ordinal));
        await GetAsync<PagedResponse<StudentChapterResponse>>(student, $"{chapters}?page=1&pageSize=20");
        Assert.Contains(Keys(), key => key.EndsWith($":chapters:{tree.Subject.Node.Id:N}:en,bn:p1:s20", StringComparison.Ordinal));
    }

    // ---- Concurrency and token initialization ----

    [Fact]
    public async Task ConcurrentReadsAndWrites_EndWithTheLastCommittedState()
    {
        var (admin, student, tree) = await SetUpAsync(Class6);
        var subjectPath = $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}";
        using var stop = new CancellationTokenSource();
        var readers = Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            var reads = 0;
            while (!stop.IsCancellationRequested)
            {
                using var response = await _api.SendAsync(HttpMethod.Get, subjectPath, student);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                reads++;
            }

            return reads;
        })).ToArray();

        var version = tree.Subject.Translations.Single(translation => translation.LanguageCode == "en").Version;
        for (var i = 1; i <= 5; i++)
        {
            var saved = await ReadAsync<AcademicNodeDetailResponse>(await _api.SendAsync(HttpMethod.Put, $"/api/v1/academic/subjects/{tree.Subject.Node.Id}/translations/en", admin, new SaveAcademicTranslationRequest($"Name {i}", null, version)));
            version = saved.Translations.Single(translation => translation.LanguageCode == "en").Version;
        }

        await stop.CancelAsync();
        Assert.All(await Task.WhenAll(readers), reads => Assert.True(reads > 0));
        Assert.Equal("Name 5", (await GetAsync<StudentSubjectDetailResponse>(student, subjectPath)).Text.Name);
    }

    [Fact]
    public async Task TokenInitialization_AndConcurrentRotations_AgreeOnOneCommittedToken()
    {
        // The API rotated the token at startup: it exists.
        Assert.NotEqual(Guid.Empty, Generation());

        // Missing, then read by many callers at once (as several instances would): one token wins for everyone.
        _api.Db.Execute("DELETE FROM platform.settings WHERE key = 'academic.student_cache_generation'");
        var read = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => WithStoreAsync(store => store.GetAsync(CacheGeneration.StudentAcademic)))));
        Assert.Single(read.Distinct());
        Assert.Equal(read[0], Generation());

        // Rotations at the same time (several instances starting): every one succeeds; the stored token is one of them.
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => WithStoreAsync(async store =>
        {
            await store.RotateAsync(CacheGeneration.StudentAcademic);
            return true;
        }))));
        var after = await WithStoreAsync(store => store.GetAsync(CacheGeneration.StudentAcademic));
        Assert.NotEqual(read[0], after);
        Assert.Equal(after, Generation());
        Assert.Equal("1", _api.Db.Single("SELECT count(*) FROM platform.settings WHERE key = 'academic.student_cache_generation'"));
    }

    // ---- Helpers ----

    private IConnectionMultiplexer Redis => factory.Services.GetRequiredService<IConnectionMultiplexer>();

    private string[] Keys() =>
        Redis.GetServer(Redis.GetEndPoints()[0]).Keys(pattern: KeyPattern, pageSize: 1000).Select(key => key.ToString()).ToArray();

    private Guid Generation() =>
        Guid.Parse(_api.Db.Single("SELECT value #>> '{}' FROM platform.settings WHERE key = 'academic.student_cache_generation'"));

    private async Task<T> WithStoreAsync<T>(Func<ICacheGenerationStore, Task<T>> action)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<ICacheGenerationStore>());
    }

    private async Task WaitForRedisAsync()
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            try
            {
                if (Redis.IsConnected)
                {
                    await Redis.GetDatabase().PingAsync();
                    return;
                }
            }
            catch (RedisException)
            {
            }

            await Task.Delay(100);
        }

        throw new TimeoutException("Redis did not come back.");
    }

    private async Task<T> GetAsync<T>(TestSessions.SignedIn student, string path, string language = "en") =>
        await ReadAsync<T>(await _api.SendAsync(HttpMethod.Get, path, student, language: language));

    /// <summary>Every Student route of the tree, twice in English and once in Bangla, as JSON text.</summary>
    private async Task<string[]> ReadAllAsync(TestSessions.SignedIn student, Tree tree)
    {
        var paths = new[]
        {
            $"/api/v1/me/academic/classes/{tree.Subject.Node.ClassId}/subjects?page=1&pageSize=20",
            $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}",
            $"/api/v1/me/academic/subjects/{tree.Subject.Node.Id}/chapters?page=1&pageSize=20",
            $"/api/v1/me/academic/chapters/{tree.Chapter.Node.Id}",
            $"/api/v1/me/academic/chapters/{tree.Chapter.Node.Id}/topics?page=1&pageSize=20",
        };
        var answers = new List<string>();
        foreach (var language in new[] { "en", "bn" })
        {
            foreach (var path in paths)
            {
                using var response = await _api.SendAsync(HttpMethod.Get, path, student, language: language);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
                answers.Add(await response.Content.ReadAsStringAsync());
            }
        }

        return [.. answers];
    }

    private sealed record Tree(
        AcademicNodeDetailResponse Subject,
        AcademicNodeDetailResponse Chapter,
        AcademicNodeDetailResponse BanglaOnlyChapter,
        AcademicNodeDetailResponse Topic,
        AcademicNodeDetailResponse Subtopic);

    private static CreateAcademicNodeRequest Names(string bangla, string english) => new([new("bn", bangla, null), new("en", english, null)]);

    /// <summary>An admin, a Student with <paramref name="classId"/> approved, and a published tree created through the admin API.</summary>
    private async Task<(TestSessions.SignedIn Admin, TestSessions.SignedIn Student, Tree Tree)> SetUpAsync(Guid classId, TestSessions.SignedIn? student = null)
    {
        var admin = await TestSessions.CreateAsync(factory);
        student ??= await StudentAsync(classId);
        var code = $"C{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        var subject = await PublishAsync(admin, "subjects", await _api.CreateSubjectAsync(admin, classId,
            new CreateSubjectRequest(Edition, code, [], [new("bn", "বিষয়", null), new("en", "Subject", null)])));
        var chapter = await PublishAsync(admin, "chapters", await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", Names("অধ্যায় ক", "Chapter A")));
        var banglaOnly = await PublishAsync(admin, "chapters", await _api.CreateChildAsync(admin, "subjects", subject.Node.Id, "chapters", NewNode("অধ্যায় খ")));
        var topic = await PublishAsync(admin, "topics", await _api.CreateChildAsync(admin, "chapters", chapter.Node.Id, "topics", Names("বিষয়বস্তু", "Topic")));
        var subtopic = await PublishAsync(admin, "subtopics", await _api.CreateChildAsync(admin, "topics", topic.Node.Id, "subtopics", Names("উপবিষয়", "Subtopic")));
        return (admin, student, new Tree(subject, chapter, banglaOnly, topic, subtopic));
    }

    private async Task<AcademicNodeDetailResponse> PublishAsync(TestSessions.SignedIn admin, string segment, AcademicNodeDetailResponse item) =>
        await ReadAsync<AcademicNodeDetailResponse>(await _api.LifecycleAsync(admin, segment, item, "publish"));

    private async Task<TestSessions.SignedIn> StudentAsync(params Guid[] classes)
    {
        var approver = await TestSessions.CreateAsync(factory);
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.ConfirmEmail(_api.Db, student.UserId);
        TestClassAccess.Approve(_api.Db, student.UserId, approver.UserId, classes);
        return student;
    }
}
