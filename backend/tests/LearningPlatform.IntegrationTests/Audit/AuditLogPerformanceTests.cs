using System.Collections.Concurrent;
using System.Data.Common;
using System.Net;
using System.Text.Json;
using LearningPlatform.IntegrationTests.Infrastructure;
using LearningPlatform.IntegrationTests.Security;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit.Abstractions;

namespace LearningPlatform.IntegrationTests.Audit;

/// <summary>
/// Runs <c>EXPLAIN (ANALYZE, FORMAT JSON)</c> on exactly the SQL and parameters EF Core sends for the audit list
/// (test-only), so the plans checked are the real queries' plans.
/// </summary>
public sealed class AuditListExplainer : DbCommandInterceptor
{
    public ConcurrentQueue<string> Plans { get; } = new();

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default)
    {
        if (command is NpgsqlCommand npgsql
            && command.CommandText.Contains("FROM audit.audit_logs", StringComparison.Ordinal)
            && command.CommandText.Contains("ORDER BY", StringComparison.Ordinal))
        {
            await using var explain = npgsql.Clone();
            explain.CommandText = "EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) " + command.CommandText;
            Plans.Enqueue((string)(await explain.ExecuteScalarAsync(cancellationToken))!);
        }

        return await base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }
}

/// <summary>Own container with a seeded audit log of <see cref="AuditLogPerformanceTests.Rows"/> rows.</summary>
public sealed class AuditLogVolumeFactory : AuthApiFactory
{
    public AuditListExplainer Explainer { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<LearningPlatform.Infrastructure.Persistence.AppDbContext>(options => options.AddInterceptors(Explainer)));
    }
}

/// <summary>
/// S2.3 seeded-volume verification (decision D4): with 50,000 audit rows (a year of events, 10 actions, 200 actors,
/// 1,000 entities, 10 % failures) and fresh statistics, every list query shape (first page, a later page by cursor,
/// each filter, a time range, a combination) is planned without a sequential scan of <c>audit.audit_logs</c>, uses
/// the existing indexes, and runs quickly. No new index or migration is needed.
/// </summary>
public sealed class AuditLogPerformanceTests(AuditLogVolumeFactory factory, ITestOutputHelper output)
    : IClassFixture<AuditLogVolumeFactory>
{
    public const int Rows = 50_000;
    private const double MaxExecutionMilliseconds = 100;
    private static readonly Guid Actor = Guid.Parse("7a7a7a7a-0000-4000-8000-000000000007");

    [Fact]
    public async Task EveryListQueryShape_UsesAnIndex_AndRunsQuickly()
    {
        await SeedOnceAsync();
        var admin = await TestSessions.CreateAsync(factory);
        var first = await GetAsync("pageSize=100", admin);
        using var firstPage = JsonDocument.Parse(first);
        var cursor = firstPage.RootElement.GetProperty("nextCursor").GetString()!;

        var shapes = new (string Name, string Query)[]
        {
            ("first page (no filter)", "pageSize=20"),
            ("later page (cursor)", $"pageSize=100&cursor={Uri.EscapeDataString(cursor)}"),
            ("action", "action=perf.action_3"),
            ("outcome", "outcome=Failure"),
            ("actor", $"actorUserId={Actor}"),
            ("entity", "entityType=entity_2&entityId=e42"),
            ("time range (one week)", "from=2026-03-01T00:00:00Z&to=2026-03-08T00:00:00Z"),
            ("combination", "action=perf.action_1&outcome=Success&from=2026-01-01T00:00:00Z&to=2026-06-30T00:00:00Z"),
        };

        var problems = new List<string>();
        foreach (var (name, query) in shapes)
        {
            while (factory.Explainer.Plans.TryDequeue(out _))
            {
            }

            await GetAsync(query, admin);
            Assert.True(factory.Explainer.Plans.TryDequeue(out var plan), name);
            using var json = JsonDocument.Parse(plan!);
            var root = json.RootElement[0];
            var milliseconds = root.GetProperty("Execution Time").GetDouble();
            var nodes = Nodes(root.GetProperty("Plan")).ToList();
            var scans = nodes.Where(node => node.Relation == "audit_logs").Select(node => $"{node.Type}{(node.Index is null ? "" : $" ({node.Index})")}").ToList();
            var indexes = nodes.Where(node => node.Index is not null).Select(node => $"{node.Type} {node.Index}").Distinct();
            output.WriteLine($"{name,-28} {milliseconds,8:F2} ms  {string.Join("; ", scans)} | indexes: {string.Join(", ", indexes)}");

            if (nodes.Any(node => node.Relation == "audit_logs" && node.Type == "Seq Scan"))
            {
                problems.Add($"{name}: sequential scan");
            }

            if (!nodes.Any(node => node.Index is not null && node.Index.StartsWith("ix_audit_logs_", StringComparison.Ordinal)))
            {
                problems.Add($"{name}: no audit index used");
            }

            if (milliseconds > MaxExecutionMilliseconds)
            {
                problems.Add($"{name}: {milliseconds:F1} ms");
            }
        }

        Assert.Empty(problems);
    }

    private static IEnumerable<(string Type, string? Relation, string? Index)> Nodes(JsonElement plan)
    {
        yield return (
            plan.GetProperty("Node Type").GetString()!,
            plan.TryGetProperty("Relation Name", out var relation) ? relation.GetString() : null,
            plan.TryGetProperty("Index Name", out var index) ? index.GetString() : null);
        if (plan.TryGetProperty("Plans", out var children))
        {
            foreach (var child in children.EnumerateArray())
            {
                foreach (var node in Nodes(child))
                {
                    yield return node;
                }
            }
        }
    }

    private static readonly SemaphoreSlim SeedLock = new(1, 1);
    private static bool _seeded;

    private async Task SeedOnceAsync()
    {
        await SeedLock.WaitAsync();
        try
        {
            if (_seeded)
            {
                return;
            }

            await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
            await connection.OpenAsync();
            await using var seed = new NpgsqlCommand(
                $"""
                INSERT INTO audit.audit_logs (id, occurred_at, actor_user_id, actor_role, action, entity_type, entity_id, outcome, ip_address, user_agent, correlation_id, changes, metadata)
                SELECT gen_random_uuid(),
                       timestamptz '2026-01-01 00:00:00+00' + (n * interval '631 seconds'),
                       CASE WHEN n % 200 = 7 THEN '{Actor}'::uuid ELSE md5('actor' || (n % 200))::uuid END,
                       'SuperAdmin',
                       'perf.action_' || (n % 10),
                       'entity_' || (n % 5),
                       'e' || (n % 1000),
                       CASE WHEN n % 10 = 0 THEN 'Failure' ELSE 'Success' END,
                       '203.0.113.' || (n % 250),
                       'PerfAgent/1.0',
                       md5(n::text),
                       jsonb_build_object('n', n),
                       jsonb_build_object('traceId', md5(n::text))
                FROM generate_series(1, {Rows}) AS n;
                ANALYZE audit.audit_logs;
                """,
                connection);
            seed.CommandTimeout = 300;
            await seed.ExecuteNonQueryAsync();
            _seeded = true;
        }
        finally
        {
            SeedLock.Release();
        }
    }

    private async Task<string> GetAsync(string query, TestSessions.SignedIn caller)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/audit-logs?{query}");
        request.Headers.Add("Cookie", caller.Cookie);
        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{query}: {response.StatusCode} {body}");
        return body;
    }
}
