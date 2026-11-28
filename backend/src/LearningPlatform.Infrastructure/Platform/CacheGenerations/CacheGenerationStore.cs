using System.Text.Json;
using LearningPlatform.Application.Platform.CacheGenerations;
using LearningPlatform.Domain.Platform;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Platform.CacheGenerations;

/// <summary>
/// <see cref="ICacheGenerationStore"/> over <c>platform.settings</c> (C.1b): one row per generation, its value a JSON
/// string holding a random GUID. Raw SQL on the request's <see cref="AppDbContext"/>, so a rotation inside an academic
/// write transaction commits or rolls back with it. Nothing is kept in memory.
/// </summary>
internal sealed class CacheGenerationStore(AppDbContext db, TimeProvider timeProvider) : ICacheGenerationStore
{
    public async Task<Guid> GetAsync(CacheGeneration generation, CancellationToken cancellationToken = default)
    {
        var key = KeyOf(generation);
        if (await ReadAsync(key, cancellationToken) is { } current)
        {
            return current;
        }

        // Missing: only the first of concurrent inserts wins; everyone then reads the committed winner.
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO platform.settings (key, value, updated_at, updated_by)
            VALUES ({key}, CAST({Json(Guid.NewGuid())} AS jsonb), {timeProvider.GetUtcNow()}, NULL)
            ON CONFLICT (key) DO NOTHING
            """,
            cancellationToken);
        if (await ReadAsync(key, cancellationToken) is { } created)
        {
            return created;
        }

        // Present but not a token (edited by hand): replace it, so the cache never runs without a valid generation.
        var replacement = Guid.NewGuid();
        await UpsertAsync(key, replacement, cancellationToken);
        return replacement;
    }

    public Task RotateAsync(CacheGeneration generation, CancellationToken cancellationToken = default) =>
        UpsertAsync(KeyOf(generation), Guid.NewGuid(), cancellationToken);

    internal static string KeyOf(CacheGeneration generation) => generation switch
    {
        CacheGeneration.StudentAcademic => PlatformSettingKeys.StudentAcademicCacheGeneration,
        _ => throw new ArgumentOutOfRangeException(nameof(generation), generation, "Unknown cache generation."),
    };

    private async Task<Guid?> ReadAsync(string key, CancellationToken cancellationToken)
    {
        var value = await db.Database
            .SqlQuery<string>($"SELECT value #>> '{{}}' AS \"Value\" FROM platform.settings WHERE key = {key}")
            .FirstOrDefaultAsync(cancellationToken);
        return Guid.TryParse(value, out var token) && token != Guid.Empty ? token : null;
    }

    private Task<int> UpsertAsync(string key, Guid token, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO platform.settings (key, value, updated_at, updated_by)
            VALUES ({key}, CAST({Json(token)} AS jsonb), {timeProvider.GetUtcNow()}, NULL)
            ON CONFLICT (key) DO UPDATE SET value = EXCLUDED.value, updated_at = EXCLUDED.updated_at, updated_by = NULL
            """,
            cancellationToken);

    private static string Json(Guid token) => JsonSerializer.Serialize(token.ToString("D"));
}
