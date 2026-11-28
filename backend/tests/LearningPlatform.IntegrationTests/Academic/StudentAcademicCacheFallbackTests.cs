using System.Net;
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

/// <summary>Own containers; the Student academic cache keeps its default (disabled); Redis is available.</summary>
public sealed class StudentAcademicCacheDisabledApiFactory : ContainersApiFactory;

/// <summary>Real PostgreSQL, unreachable Redis, the Student academic cache enabled.</summary>
public sealed class StudentAcademicCacheRedisUnavailableApiFactory : ContainersApiFactory
{
    protected override bool StartRedis => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("StudentAcademicCache:Enabled", "true");
    }
}

/// <summary>
/// C.1b with the cache disabled (the default): nothing is written to Redis for Student browsing, and every academic
/// write still rotates the PostgreSQL generation token, so enabling the cache later can never serve older entries.
/// </summary>
public sealed class StudentAcademicCacheDisabledTests(StudentAcademicCacheDisabledApiFactory factory) : IClassFixture<StudentAcademicCacheDisabledApiFactory>
{
    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    [Fact]
    public async Task DisabledCache_WritesNoRedisKeys_ButEveryWriteStillRotatesTheToken()
    {
        var (admin, student, subject) = await CacheTestTree.CreateAsync(factory, _api);
        var before = CacheTestTree.Generation(_api);

        var en = subject.Translations.Single(translation => translation.LanguageCode == "en");
        await ReadAsync<AcademicNodeDetailResponse>(await _api.SendAsync(HttpMethod.Put, $"/api/v1/academic/subjects/{subject.Node.Id}/translations/en", admin, new SaveAcademicTranslationRequest("Renamed", null, en.Version)));
        for (var i = 0; i < 2; i++)
        {
            Assert.Equal("Renamed", (await ReadAsync<StudentSubjectDetailResponse>(await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/subjects/{subject.Node.Id}", student))).Text.Name);
        }

        Assert.NotEqual(before, CacheTestTree.Generation(_api));
        var redis = factory.Services.GetRequiredService<IConnectionMultiplexer>();
        Assert.Empty(redis.GetServer(redis.GetEndPoints()[0]).Keys(pattern: "lp:v1:academic:student:*"));
    }
}

/// <summary>
/// C.1b with the cache enabled and Redis unreachable: Student browsing answers exactly as without a cache (the same
/// 200 and 404 answers, from the database), and academic writes commit and rotate the token.
/// </summary>
public sealed class StudentAcademicCacheRedisUnavailableTests(StudentAcademicCacheRedisUnavailableApiFactory factory) : IClassFixture<StudentAcademicCacheRedisUnavailableApiFactory>
{
    private readonly AcademicTestClient _api = new(factory, factory.PostgresConnectionString);

    [Fact]
    public async Task RedisUnreachable_BrowsingAnswersFromTheDatabase_AndWritesCommit()
    {
        var (admin, student, subject) = await CacheTestTree.CreateAsync(factory, _api);
        var subjectPath = $"/api/v1/me/academic/subjects/{subject.Node.Id}";
        Assert.Equal("Subject", (await ReadAsync<StudentSubjectDetailResponse>(await _api.SendAsync(HttpMethod.Get, subjectPath, student))).Text.Name);
        Assert.Single((await ReadAsync<PagedResponse<StudentSubjectResponse>>(await _api.SendAsync(HttpMethod.Get, $"/api/v1/me/academic/classes/{subject.Node.ClassId}/subjects?page=1&pageSize=20", student))).Items);

        var before = CacheTestTree.Generation(_api);
        var en = subject.Translations.Single(translation => translation.LanguageCode == "en");
        await ReadAsync<AcademicNodeDetailResponse>(await _api.SendAsync(HttpMethod.Put, $"/api/v1/academic/subjects/{subject.Node.Id}/translations/en", admin, new SaveAcademicTranslationRequest("Renamed", null, en.Version)));
        Assert.NotEqual(before, CacheTestTree.Generation(_api));
        Assert.Equal("Renamed", (await ReadAsync<StudentSubjectDetailResponse>(await _api.SendAsync(HttpMethod.Get, subjectPath, student))).Text.Name);

        // Out of scope stays 404, exactly as without the cache.
        var outsider = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.ConfirmEmail(_api.Db, outsider.UserId);
        TestClassAccess.Approve(_api.Db, outsider.UserId, admin.UserId, AcademicReferenceData.ClassId(9));
        await AssertProblemAsync(await _api.SendAsync(HttpMethod.Get, subjectPath, outsider), HttpStatusCode.NotFound, "academic.subject.not_found");
    }
}

/// <summary>A published subject with an English name in Class 6, created through the admin API, and a Student who has the class.</summary>
internal static class CacheTestTree
{
    public static async Task<(TestSessions.SignedIn Admin, TestSessions.SignedIn Student, AcademicNodeDetailResponse Subject)> CreateAsync(
        ContainersApiFactory factory, AcademicTestClient api)
    {
        var classId = AcademicReferenceData.ClassId(6);
        var admin = await TestSessions.CreateAsync(factory);
        var student = await TestSessions.CreateAsync(factory, SystemRoles.Student);
        TestClassAccess.ConfirmEmail(api.Db, student.UserId);
        TestClassAccess.Approve(api.Db, student.UserId, admin.UserId, classId);
        var code = $"F{Guid.NewGuid():N}"[..12].ToUpperInvariant();
        var created = await api.CreateSubjectAsync(admin, classId, new CreateSubjectRequest(Edition, code, [], [new("bn", "বিষয়", null), new("en", "Subject", null)]));
        var subject = await ReadAsync<AcademicNodeDetailResponse>(await api.LifecycleAsync(admin, "subjects", created, "publish"));
        return (admin, student, subject);
    }

    public static Guid Generation(AcademicTestClient api) =>
        Guid.Parse(api.Db.Single("SELECT value #>> '{}' FROM platform.settings WHERE key = 'academic.student_cache_generation'"));
}
