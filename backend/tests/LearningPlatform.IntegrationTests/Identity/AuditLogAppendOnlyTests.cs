using LearningPlatform.Domain.Audit;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Identity;

/// <summary>security-zone §9: <c>audit.audit_logs</c> accepts inserts but rejects updates and deletes.</summary>
public sealed class AuditLogAppendOnlyTests(ContainersApiFactory factory) : IClassFixture<ContainersApiFactory>
{
    [Fact]
    public async Task Insert_IsAllowed()
    {
        var log = await InsertAsync();

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Set<AuditLog>().AnyAsync(entry => entry.Id == log.Id));
    }

    [Fact]
    public async Task Update_IsRejectedByTheTrigger()
    {
        var log = await InsertAsync();

        var exception = await ExecuteAsync($"UPDATE audit.audit_logs SET action = 'tampered' WHERE id = '{log.Id}'");

        Assert.Equal(PostgresErrorCodes.RaiseException, exception.SqlState);
        Assert.Contains("append-only", exception.MessageText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Delete_IsRejectedByTheTrigger()
    {
        var log = await InsertAsync();

        var exception = await ExecuteAsync($"DELETE FROM audit.audit_logs WHERE id = '{log.Id}'");

        Assert.Equal(PostgresErrorCodes.RaiseException, exception.SqlState);
    }

    private async Task<AuditLog> InsertAsync()
    {
        var log = new AuditLog(
            DateTimeOffset.UtcNow,
            "tests.audit_insert",
            AuditOutcome.Success,
            metadataJson: """{"source":"tests"}""");

        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Set<AuditLog>().Add(log);
        await db.SaveChangesAsync();
        return log;
    }

    private async Task<PostgresException> ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
    }
}
