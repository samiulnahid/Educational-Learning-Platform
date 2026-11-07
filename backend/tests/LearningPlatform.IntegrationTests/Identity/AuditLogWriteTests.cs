using System.Diagnostics;
using System.Net;
using LearningPlatform.API.Common.Middleware;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Identity;

/// <summary>
/// <see cref="IAuditLog"/> against PostgreSQL (security-zone §9): audit rows are written in the same
/// transaction as the change, redacted, and carry the request context. Each test uses its own entity id.
/// </summary>
public sealed class AuditLogWriteTests(ContainersApiFactory factory) : IClassFixture<ContainersApiFactory>
{
    [Fact]
    public async Task Record_InsideATransaction_IsCommittedTogetherWithTheChange()
    {
        var user = NewUser();

        await RunAsync((db, audit) =>
        {
            db.Users.Add(user);
            audit.Record(Event(user.Id.ToString()));
        });

        Assert.True(await UserExistsAsync(user.Id));
        Assert.Single(await AuditRowsAsync(user.Id.ToString()));
    }

    [Fact]
    public async Task Record_TransactionFails_DiscardsTheAuditRowWithTheChange()
    {
        var user = NewUser();

        await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync((db, audit) =>
        {
            db.Users.Add(user);
            audit.Record(Event(user.Id.ToString()));
            throw new InvalidOperationException("simulated failure");
        }));

        Assert.False(await UserExistsAsync(user.Id));
        Assert.Empty(await AuditRowsAsync(user.Id.ToString()));
    }

    [Fact]
    public async Task Record_TwoEvents_WritesTwoRows()
    {
        var entityId = Guid.NewGuid().ToString();

        await RunAsync((_, audit) =>
        {
            audit.Record(Event(entityId));
            audit.Record(Event(entityId) with { Outcome = AuditOutcome.Failure });
        });

        Assert.Equal(
            [AuditOutcome.Success, AuditOutcome.Failure],
            (await AuditRowsAsync(entityId)).Select(row => row.Outcome).Order());
    }

    [Fact]
    public async Task Record_SensitiveValues_AreRedactedBeforeTheyAreStored()
    {
        var entityId = Guid.NewGuid().ToString();
        const string secret = "never-store-this-password-123";

        await RunAsync((_, audit) => audit.Record(Event(entityId) with
        {
            Changes = new Dictionary<string, object?> { ["email"] = "admin@example.com", ["password"] = secret },
            Metadata = new Dictionary<string, object?> { ["source"] = "test", ["headers"] = new Dictionary<string, object?> { ["Authorization"] = "Bearer abc" } },
        }));

        var row = Assert.Single(await AuditRowsAsync(entityId));
        Assert.Contains("admin@example.com", row.Changes, StringComparison.Ordinal);
        Assert.Contains(AuditRedactor.RedactedValue, row.Changes, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, row.Changes, StringComparison.Ordinal);
        using var metadata = System.Text.Json.JsonDocument.Parse(row.Metadata!);
        Assert.Equal("test", metadata.RootElement.GetProperty("source").GetString());
        Assert.Equal(AuditRedactor.RedactedValue, metadata.RootElement.GetProperty("headers").GetProperty("Authorization").GetString());
        Assert.DoesNotContain("Bearer", row.Metadata, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Record_DuringAnHttpRequest_StoresIpUserAgentCorrelationAndTraceId()
    {
        var entityId = Guid.NewGuid().ToString();
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse("::ffff:203.0.113.7");
        context.Request.Headers.UserAgent = "AuditTests/1.0";
        context.Items[CorrelationIdMiddleware.ItemKey] = "corr-audit-test";
        using var activity = new Activity("audit-test").Start();

        var accessor = factory.Services.GetRequiredService<IHttpContextAccessor>();
        accessor.HttpContext = context;
        try
        {
            await RunAsync((_, audit) => audit.Record(Event(entityId)));
        }
        finally
        {
            accessor.HttpContext = null;
        }

        var row = Assert.Single(await AuditRowsAsync(entityId));
        Assert.Equal("203.0.113.7", row.IpAddress);
        Assert.Equal("AuditTests/1.0", row.UserAgent);
        Assert.Equal("corr-audit-test", row.CorrelationId);
        Assert.Contains(activity.TraceId.ToString(), row.Metadata, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Record_InvalidActionName_Throws()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLog>();

        Assert.Throws<ArgumentException>(() => audit.Record(new AuditEvent("Not A Valid Action", AuditOutcome.Success)));
    }

    private async Task RunAsync(Action<AppDbContext, IAuditLog> operation)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLog>();
        await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(_ =>
        {
            operation(db, audit);
            return Task.CompletedTask;
        });
    }

    private async Task<bool> UserExistsAsync(Guid id)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.IgnoreQueryFilters().AnyAsync(user => user.Id == id);
    }

    private async Task<List<AuditLog>> AuditRowsAsync(string entityId)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Set<AuditLog>()
            .AsNoTracking()
            .Where(row => row.EntityId == entityId)
            .ToListAsync();
    }

    private static AuditEvent Event(string entityId) =>
        new("tests.audit_written", AuditOutcome.Success) { EntityType = "user", EntityId = entityId };

    private static ApplicationUser NewUser() =>
        new($"audit-{Guid.NewGuid():N}@example.com", "Audit Test", SystemRoles.AcademicAdminId, null);
}
