using System.Net.Http.Json;
using System.Text.Json;
using LearningPlatform.Contracts.Platform;
using LearningPlatform.Domain.Platform;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.Infrastructure.Platform.Localization;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// Localization settings against a migrated PostgreSQL container. Tests in this class share one
/// database, so each test restores the default-language setting it changes.
/// </summary>
public sealed class LocalizationWithDatabaseTests(ContainersApiFactory factory) : IClassFixture<ContainersApiFactory>
{
    [Fact]
    public async Task Migration_SeedsLanguages_AndDefaultLanguageIsSeededFromConfiguration()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var codes = await db.Set<Language>().OrderBy(l => l.SortOrder).Select(l => l.Code).ToListAsync();
        var stored = await StoredDefaultAsync(db);

        Assert.Equal(["bn", "en"], codes);
        Assert.Equal("\"bn\"", stored);
    }

    [Fact]
    public async Task Seeding_IsIdempotent_AndNeverOverwritesAnExistingValue()
    {
        await SetStoredDefaultAsync("\"en\"");
        try
        {
            var store = factory.Services.GetRequiredService<LocalizationSettingsStore>();
            Assert.True(await store.RefreshAsync());
            Assert.True(await store.RefreshAsync());

            await using var scope = factory.Services.CreateAsyncScope();
            Assert.Equal("\"en\"", await StoredDefaultAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>()));
        }
        finally
        {
            await SetStoredDefaultAsync("\"bn\"");
        }
    }

    [Fact]
    public async Task TheApi_StillSeedsAMissingDefaultLanguage_FromItsConfiguration()
    {
        // G1 finding N1: only the Worker's refresh became read-only; the API seeds and logs as before.
        var configuration = factory.Services.GetRequiredService<LocalizationConfiguration>();
        Assert.True(configuration.SeedsDefaultLanguage);
        Assert.True(configuration.LogsExceptionDetails);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.ExecuteSqlAsync(
                $"DELETE FROM platform.settings WHERE key = {PlatformSettingKeys.DefaultLanguage}");
        }

        Assert.True(await factory.Services.GetRequiredService<LocalizationSettingsStore>().RefreshAsync());

        await using var check = factory.Services.CreateAsyncScope();
        Assert.Equal("\"bn\"", await StoredDefaultAsync(check.ServiceProvider.GetRequiredService<AppDbContext>()));
    }

    [Fact]
    public async Task DatabaseSetting_OverridesConfiguration_ForEndpointAndErrorLanguage()
    {
        await SetStoredDefaultAsync("\"en\"");
        try
        {
            using var client = factory.CreateClient();

            var settings = await client.GetFromJsonAsync<LocalizationSettingsResponse>("/api/v1/localization");
            var notFound = await client.GetAsync("/api/v1/does-not-exist");

            Assert.Equal("en", settings!.DefaultLanguage);
            Assert.Equal("en", notFound.Content.Headers.ContentLanguage.Single());
            using var body = JsonDocument.Parse(await notFound.Content.ReadAsStringAsync());
            Assert.Equal("Not Found", body.RootElement.GetProperty("title").GetString());
        }
        finally
        {
            await SetStoredDefaultAsync("\"bn\"");
        }
    }

    [Fact]
    public async Task InvalidStoredValue_FallsBackToConfiguredDefault()
    {
        await SetStoredDefaultAsync("\"fr\"");
        try
        {
            using var client = factory.CreateClient();

            var settings = await client.GetFromJsonAsync<LocalizationSettingsResponse>("/api/v1/localization");

            Assert.Equal("bn", settings!.DefaultLanguage);
        }
        finally
        {
            await SetStoredDefaultAsync("\"bn\"");
        }
    }

    private async Task SetStoredDefaultAsync(string json)
    {
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.Database.ExecuteSqlAsync(
                $"UPDATE platform.settings SET value = CAST({json} AS jsonb) WHERE key = {PlatformSettingKeys.DefaultLanguage}");
        }

        await factory.Services.GetRequiredService<LocalizationSettingsStore>().RefreshAsync();
    }

    private static Task<string?> StoredDefaultAsync(AppDbContext db) =>
        db.Database
            .SqlQuery<string>($"SELECT value::text AS \"Value\" FROM platform.settings WHERE key = {PlatformSettingKeys.DefaultLanguage}")
            .SingleOrDefaultAsync();
}
