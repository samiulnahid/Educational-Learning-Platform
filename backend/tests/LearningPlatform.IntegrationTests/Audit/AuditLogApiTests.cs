using System.Net;
using System.Text.Json;
using LearningPlatform.Application.Audit.AuditLogs;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using LearningPlatform.IntegrationTests.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Audit;

/// <summary>Own container: these tests seed audit rows and role mappings.</summary>
public sealed class AuditLogApiFactory : AuthApiFactory;

/// <summary>
/// S2.3: <c>GET /api/v1/audit-logs</c> and <c>GET /api/v1/audit-logs/{id}</c> against a disposable database:
/// SuperAdmin-only access, the list/detail field separation, stable keyset paging (also while rows are added), every
/// filter, validation, the integrity-protected cursor (tampering, other filters, foreign payloads, expiry), email
/// masking in the detail without changing stored rows, and reads that never write. Each test uses its own time window
/// or action codes, so tests sharing the database never see each other's rows.
/// </summary>
public sealed class AuditLogApiTests(AuditLogApiFactory factory) : IClassFixture<AuditLogApiFactory>, IDisposable
{
    private const string ListPath = "/api/v1/audit-logs";
    private static readonly string[] SummaryFields = ["id", "occurredAt", "action", "outcome", "actorUserId", "actorRole", "entityType", "entityId"];
    private static readonly string[] DetailOnlyFields = ["ipAddress", "userAgent", "correlationId", "changes", "metadata"];

    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    public void Dispose() => factory.Clock.Reset();

    // ---- Authorization ------------------------------------------------------------------------------------------

    [Fact]
    public async Task WithoutASession_BothEndpointsAre401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(ListPath, caller: null)).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync($"{ListPath}/{Guid.NewGuid()}", caller: null)).Status);
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    public async Task AnyRoleButSuperAdmin_Is403_EvenWithEveryDelegablePermission(string role)
    {
        // Every permission each role may hold under the per-role delegation policy (OB-59).
        foreach (var entry in Permissions.Catalog.Where(entry => entry.IsDelegable))
        {
            foreach (var roleId in RolePermission.AssignableRoleIds.Where(entry.IsDelegableTo))
            {
                _db.Execute($"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{roleId}', '{entry.Id}') ON CONFLICT DO NOTHING");
            }
        }

        try
        {
            var caller = await TestSessions.CreateAsync(factory, role);
            var id = Seed(new Row(Action: "test.forbidden"));

            foreach (var path in new[] { ListPath, $"{ListPath}/{id}" })
            {
                var response = await GetAsync(path, caller);
                Assert.Equal(HttpStatusCode.Forbidden, response.Status);
                Assert.Equal("auth.forbidden", response.Code);
                Assert.DoesNotContain("test.forbidden", response.Body, StringComparison.Ordinal);
            }
        }
        finally
        {
            _db.Execute("DELETE FROM identity.role_permissions");
        }
    }

    // ---- Contract -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task List_ContainsSummaryFieldsOnly_AndDetail_AddsTheRest()
    {
        var window = Window();
        var id = Seed(new Row(window.Start, Action: "test.contract", IpAddress: "203.0.113.77", UserAgent: "SecretAgent/1.0", CorrelationId: "corr-contract",
            Changes: """{"status":{"from":"Active","to":"Blocked"}}""", Metadata: """{"reason":"marker-7f3c"}"""));
        var admin = await TestSessions.CreateAsync(factory);

        var list = await GetAsync($"{ListPath}?{window.Query}", admin);

        Assert.Equal(HttpStatusCode.OK, list.Status);
        Assert.Equal("no-store", list.CacheControl);
        using (var page = JsonDocument.Parse(list.Body))
        {
            Assert.Equal(["items", "nextCursor", "pageSize"], page.RootElement.EnumerateObject().Select(p => p.Name));
            var item = Assert.Single(page.RootElement.GetProperty("items").EnumerateArray());
            Assert.Equal(SummaryFields, item.EnumerateObject().Select(p => p.Name));
            Assert.Equal(id.ToString(), item.GetProperty("id").GetString());
        }

        foreach (var secret in new[] { "203.0.113.77", "SecretAgent", "corr-contract", "Blocked", "marker-7f3c" })
        {
            Assert.DoesNotContain(secret, list.Body, StringComparison.Ordinal);
        }

        var detail = await GetAsync($"{ListPath}/{id}", admin);
        Assert.Equal(HttpStatusCode.OK, detail.Status);
        Assert.Equal("no-store", detail.CacheControl);
        using var body = JsonDocument.Parse(detail.Body);
        Assert.Equal([.. SummaryFields, .. DetailOnlyFields], body.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal("203.0.113.77", body.RootElement.GetProperty("ipAddress").GetString());
        Assert.Equal("SecretAgent/1.0", body.RootElement.GetProperty("userAgent").GetString());
        Assert.Equal("Blocked", body.RootElement.GetProperty("changes").GetProperty("status").GetProperty("to").GetString());
    }

    [Fact]
    public async Task Detail_UnknownId_Is404_InBothLanguages()
    {
        var admin = await TestSessions.CreateAsync(factory);

        var en = await GetAsync($"{ListPath}/{Guid.NewGuid()}", admin, "en");
        var bn = await GetAsync($"{ListPath}/{Guid.NewGuid()}", admin, "bn");

        Assert.Equal((HttpStatusCode.NotFound, "audit.log.not_found"), (en.Status, en.Code));
        Assert.Equal("Audit event not found", en.Title);
        Assert.Equal((HttpStatusCode.NotFound, "audit.log.not_found"), (bn.Status, bn.Code));
        Assert.Equal("অডিট ঘটনা পাওয়া যায়নি", bn.Title);
    }

    // ---- Order and paging ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Paging_IsNewestFirst_WithStableTies_AndCoversEveryRowExactlyOnce()
    {
        var window = Window();
        // 25 rows, several with the same time: the id breaks ties.
        var ids = Enumerable.Range(0, 25).Select(i => Seed(new Row(window.Start.AddSeconds(i / 3), Action: "test.paging"))).ToList();
        var expected = Expected(window);
        var admin = await TestSessions.CreateAsync(factory);

        var pages = await ReadAllAsync($"{window.Query}&pageSize=10", admin);

        Assert.Equal([10, 10, 5], pages.Select(page => page.Count));
        Assert.Equal(expected, pages.SelectMany(page => page).ToList());
        Assert.Equal(ids.Order().ToList(), expected.Order().ToList());
    }

    [Fact]
    public async Task Paging_WhileRowsAreAdded_NeverSkipsOrRepeats()
    {
        var window = Window();
        for (var i = 0; i < 12; i++)
        {
            Seed(new Row(window.Start.AddMinutes(10 + i), Action: "test.concurrent"));
        }

        var admin = await TestSessions.CreateAsync(factory);
        var first = await PageAsync($"{window.Query}&pageSize=5", admin);
        var seen = first.Ids.ToList();

        // Newer rows (before the cursor) and an older row (after it) arrive between pages.
        for (var i = 0; i < 3; i++)
        {
            Seed(new Row(window.Start.AddMinutes(30 + i), Action: "test.concurrent"));
        }

        var older = Seed(new Row(window.Start.AddMinutes(1), Action: "test.concurrent"));

        var cursor = first.NextCursor;
        while (cursor is not null)
        {
            var page = await PageAsync($"{window.Query}&pageSize=5&cursor={Uri.EscapeDataString(cursor)}", admin);
            seen.AddRange(page.Ids);
            cursor = page.NextCursor;
        }

        Assert.Equal(seen.Count, seen.Distinct().Count());
        Assert.Contains(older, seen);
        Assert.Equal(13, seen.Count); // the 12 originals plus the older row; the 3 newer ones belong before page 1
    }

    // ---- Filters ------------------------------------------------------------------------------------------------

    [Fact]
    public async Task EveryFilter_SelectsExactlyTheMatchingRows()
    {
        var window = Window();
        var actor = Guid.NewGuid();
        var other = Guid.NewGuid();
        var a = Seed(new Row(window.Start.AddMinutes(1), Action: "test.filter_one", Outcome: "Success", Actor: actor, EntityType: "user", EntityId: "u1"));
        var b = Seed(new Row(window.Start.AddMinutes(2), Action: "test.filter_two", Outcome: "Failure", Actor: other, EntityType: "user", EntityId: "u2"));
        var c = Seed(new Row(window.Start.AddMinutes(3), Action: "test.filter_one", Outcome: "Failure", Actor: actor, EntityType: "role", EntityId: "u1"));
        var admin = await TestSessions.CreateAsync(factory);

        async Task<List<Guid>> Ids(string query) => (await PageAsync($"{window.Query}&{query}", admin)).Ids;
        async Task<List<Guid>> Between(DateTimeOffset from, DateTimeOffset to) =>
            (await PageAsync($"from={Utc(from)}&to={Utc(to)}", admin)).Ids;

        Assert.Equal([c, a], await Ids("action=test.filter_one"));
        Assert.Equal([c, b], await Ids("outcome=Failure"));
        Assert.Equal([a], await Ids("outcome=Success"));
        Assert.Equal([c, a], await Ids($"actorUserId={actor}"));
        Assert.Equal([b, a], await Ids("entityType=user"));
        Assert.Equal([a], await Ids("entityType=user&entityId=u1"));
        Assert.Equal([c], await Ids("entityType=role&entityId=u1"));
        Assert.Equal([c, b], await Between(window.Start.AddMinutes(2), window.End));
        Assert.Equal([b, a], await Between(window.Start, window.Start.AddMinutes(2)));
        Assert.Equal([b], await Between(window.Start.AddMinutes(2), window.Start.AddMinutes(2)));
        Assert.Empty(await Between(window.Start.AddMinutes(2).AddTicks(10), window.Start.AddMinutes(3).AddTicks(-10)));
        Assert.Equal([c], await Ids("action=test.filter_one&outcome=Failure&entityType=role"));

        // Non-matching values return nothing.
        Assert.Empty(await Ids("action=test.filter_none"));
        Assert.Empty(await Ids($"actorUserId={Guid.NewGuid()}"));
        Assert.Empty(await Ids("entityType=user&entityId=nobody"));
    }

    [Theory]
    [InlineData("pageSize=0")]
    [InlineData("pageSize=101")]
    [InlineData("pageSize=abc")]
    [InlineData("action=Not%20An%20Action")]
    [InlineData("outcome=success")]
    [InlineData("actorUserId=00000000-0000-0000-0000-000000000000")]
    [InlineData("actorUserId=not-a-guid")]
    [InlineData("entityId=42")]
    [InlineData("from=2026-11-12T06:00:00%2B06:00")]
    [InlineData("from=not-a-date")]
    [InlineData("from=2026-11-12T06:00:00Z&to=2026-11-12T05:59:59Z")]
    public async Task InvalidFilters_Are400ValidationFailed(string query)
    {
        var admin = await TestSessions.CreateAsync(factory);

        var response = await GetAsync($"{ListPath}?{query}", admin);

        Assert.Equal((HttpStatusCode.BadRequest, "validation.failed"), (response.Status, response.Code));
    }

    [Fact]
    public async Task EntityTypeTooLong_AndCursorTooLong_Are400ValidationFailed()
    {
        var admin = await TestSessions.CreateAsync(factory);

        Assert.Equal("validation.failed", (await GetAsync($"{ListPath}?entityType={new string('x', 101)}", admin)).Code);
        Assert.Equal("validation.failed", (await GetAsync($"{ListPath}?cursor={new string('a', 2049)}", admin)).Code);
    }

    // ---- Cursor integrity ---------------------------------------------------------------------------------------

    [Fact]
    public async Task Cursor_ChangedForeignOrForOtherFilters_Is400CursorInvalid()
    {
        var window = Window();
        for (var i = 0; i < 4; i++)
        {
            Seed(new Row(window.Start.AddMinutes(i), Action: "test.cursor"));
        }

        var admin = await TestSessions.CreateAsync(factory);
        var cursor = (await PageAsync($"{window.Query}&pageSize=2", admin)).NextCursor!;

        // Every single-character change is refused (sampled across the whole cursor).
        for (var index = 0; index < cursor.Length; index += Math.Max(1, cursor.Length / 25))
        {
            var changed = cursor[..index] + (cursor[index] == 'A' ? 'B' : 'A') + cursor[(index + 1)..];
            await AssertCursorInvalidAsync($"{window.Query}&pageSize=2&cursor={Uri.EscapeDataString(changed)}", admin);
        }

        await AssertCursorInvalidAsync($"{window.Query}&pageSize=2&cursor={Uri.EscapeDataString(cursor[..^4])}", admin);
        await AssertCursorInvalidAsync($"{window.Query}&pageSize=2&cursor=bm90LWEtY3Vyc29y", admin);
        await AssertCursorInvalidAsync($"{window.Query}&pageSize=2&cursor=%25%25%25", admin);

        // The same cursor with other filters is refused; another page size is allowed.
        await AssertCursorInvalidAsync($"{window.Query}&pageSize=2&outcome=Success&cursor={Uri.EscapeDataString(cursor)}", admin);
        await AssertCursorInvalidAsync($"from={Utc(window.Start.AddMinutes(-1))}&to={Utc(window.End)}&pageSize=2&cursor={Uri.EscapeDataString(cursor)}", admin);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync($"{ListPath}?{window.Query}&pageSize=3&cursor={Uri.EscapeDataString(cursor)}", admin)).Status);

        // Data protected for another purpose is not a cursor, even with a well-formed payload.
        var provider = factory.Services.GetRequiredService<IDataProtectionProvider>();
        var forged = new AuditLogCursor(new AuditLogPosition(window.End, Guid.NewGuid()), "x", factory.Clock.GetUtcNow()).Serialize();
        var otherPurpose = provider.CreateProtector("LearningPlatform.SomethingElse").Protect(forged);
        await AssertCursorInvalidAsync($"{window.Query}&cursor={Uri.EscapeDataString(otherPurpose)}", admin);

        // Correctly protected but bound to other filters: refused.
        var protector = factory.Services.GetRequiredService<IAuditCursorProtector>();
        await AssertCursorInvalidAsync($"{window.Query}&cursor={Uri.EscapeDataString(protector.Protect(forged))}", admin);
    }

    [Fact]
    public async Task Cursor_IsValidFor24Hours_ThenRefused()
    {
        var window = Window();
        for (var i = 0; i < 3; i++)
        {
            Seed(new Row(window.Start.AddMinutes(i), Action: "test.expiry"));
        }

        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var cursor = (await PageAsync($"{window.Query}&pageSize=1", await TestSessions.CreateAsync(factory))).NextCursor!;
        var query = $"{window.Query}&pageSize=1&cursor={Uri.EscapeDataString(cursor)}";

        factory.Clock.FreezeAt(start.AddHours(23).AddMinutes(59));
        Assert.Equal(HttpStatusCode.OK, (await GetAsync($"{ListPath}?{query}", await TestSessions.CreateAsync(factory))).Status);

        factory.Clock.FreezeAt(start.AddHours(24).AddSeconds(1));
        await AssertCursorInvalidAsync(query, await TestSessions.CreateAsync(factory));
    }

    [Fact]
    public async Task CursorInvalid_IsLocalized()
    {
        var admin = await TestSessions.CreateAsync(factory);

        var en = await GetAsync($"{ListPath}?cursor=bm90LWEtY3Vyc29y", admin, "en");
        var bn = await GetAsync($"{ListPath}?cursor=bm90LWEtY3Vyc29y", admin, "bn");

        Assert.Equal(("audit.cursor_invalid", "Invalid page link"), (en.Code, en.Title));
        Assert.Equal(("audit.cursor_invalid", "পৃষ্ঠার লিংক সঠিক নয়"), (bn.Code, bn.Title));
    }

    // ---- Privacy and read-only behaviour ------------------------------------------------------------------------

    [Fact]
    public async Task Detail_MasksEmailsInChangesAndMetadata_WithoutChangingTheStoredRow()
    {
        const string metadata = """{"note":"Contact alice.smith@example.com or bob@test.org.","nested":{"list":["carol@example.net",5,true,null,"no email here"]},"count":3,"secret":"[REDACTED]"}""";
        const string changes = """{"email":{"from":"old@example.com","to":"new@example.com"}}""";
        var id = Seed(new Row(Window().Start, Action: "test.masking", Changes: changes, Metadata: metadata));
        var stored = StoredJson(id);
        var admin = await TestSessions.CreateAsync(factory);

        var detail = await GetAsync($"{ListPath}/{id}", admin);

        // jsonb stores object keys in its own order, so the values are compared, not the text.
        using var body = JsonDocument.Parse(detail.Body);
        var masked = body.RootElement.GetProperty("metadata");
        Assert.Equal("Contact a***@example.com or b***@test.org.", masked.GetProperty("note").GetString());
        Assert.Equal(
            """["c***@example.net",5,true,null,"no email here"]""",
            JsonSerializer.Serialize(masked.GetProperty("nested").GetProperty("list")));
        Assert.Equal(3, masked.GetProperty("count").GetInt32());
        Assert.Equal("[REDACTED]", masked.GetProperty("secret").GetString());
        Assert.Equal(["count", "nested", "note", "secret"], masked.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        var email = body.RootElement.GetProperty("changes").GetProperty("email");
        Assert.Equal(("o***@example.com", "n***@example.com"), (email.GetProperty("from").GetString(), email.GetProperty("to").GetString()));
        foreach (var address in new[] { "alice.smith@", "bob@", "carol@", "old@", "new@" })
        {
            Assert.DoesNotContain(address, detail.Body, StringComparison.Ordinal);
        }

        Assert.Equal(stored, StoredJson(id)); // the stored event is unchanged
    }

    [Fact]
    public async Task Reads_WriteNothing_AndAreNotAudited()
    {
        var window = Window();
        var id = Seed(new Row(window.Start, Action: "test.readonly"));
        var admin = await TestSessions.CreateAsync(factory);
        var before = _db.Rows("SELECT count(*)::text, coalesce(max(xmin::text::bigint), 0)::text FROM audit.audit_logs").Single();

        factory.Commands.Reset();
        await GetAsync($"{ListPath}?{window.Query}", admin);
        await GetAsync($"{ListPath}/{id}", admin);

        Assert.Equal(before, _db.Rows("SELECT count(*)::text, coalesce(max(xmin::text::bigint), 0)::text FROM audit.audit_logs").Single());
        Assert.DoesNotContain(factory.Commands.Commands, command =>
            command.TrimStart().StartsWith("INSERT", StringComparison.OrdinalIgnoreCase)
            || command.TrimStart().StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase)
            || command.TrimStart().StartsWith("DELETE", StringComparison.OrdinalIgnoreCase));
    }

    // ---- Helpers ------------------------------------------------------------------------------------------------

    private sealed record Row(
        DateTimeOffset? OccurredAt = null,
        string Action = "test.row",
        string Outcome = "Success",
        Guid? Actor = null,
        string? ActorRole = null,
        string? EntityType = null,
        string? EntityId = null,
        string? IpAddress = null,
        string? UserAgent = null,
        string? CorrelationId = null,
        string? Changes = null,
        string? Metadata = null);

    /// <summary>A one-hour window far in the past, unique to the calling test.</summary>
    private static (DateTimeOffset Start, DateTimeOffset End, string Query) Window()
    {
        var start = new DateTimeOffset(2001, 1, 1, 0, 0, 0, TimeSpan.Zero).AddHours(Random.Shared.Next(1, 200_000));
        var end = start.AddHours(1);
        return (start, end, $"from={Utc(start)}&to={Utc(end)}");
    }

    private static string Utc(DateTimeOffset value) => Uri.EscapeDataString(value.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ"));

    private Guid Seed(Row row)
    {
        var id = Guid.CreateVersion7();
        using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        connection.Open();
        using var command = new NpgsqlCommand(
            """
            INSERT INTO audit.audit_logs (id, occurred_at, actor_user_id, actor_role, action, entity_type, entity_id, outcome, ip_address, user_agent, correlation_id, changes, metadata)
            VALUES (@id, @at, @actor, @role, @action, @etype, @eid, @outcome, @ip, @ua, @corr, @changes::jsonb, @metadata::jsonb)
            """,
            connection);
        command.Parameters.AddWithValue("id", id);
        command.Parameters.AddWithValue("at", (row.OccurredAt ?? new DateTimeOffset(2001, 1, 1, 0, 0, 0, TimeSpan.Zero)).UtcDateTime);
        command.Parameters.AddWithValue("actor", (object?)row.Actor ?? DBNull.Value);
        command.Parameters.AddWithValue("role", (object?)row.ActorRole ?? DBNull.Value);
        command.Parameters.AddWithValue("action", row.Action);
        command.Parameters.AddWithValue("etype", (object?)row.EntityType ?? DBNull.Value);
        command.Parameters.AddWithValue("eid", (object?)row.EntityId ?? DBNull.Value);
        command.Parameters.AddWithValue("outcome", row.Outcome);
        command.Parameters.AddWithValue("ip", (object?)row.IpAddress ?? DBNull.Value);
        command.Parameters.AddWithValue("ua", (object?)row.UserAgent ?? DBNull.Value);
        command.Parameters.AddWithValue("corr", (object?)row.CorrelationId ?? DBNull.Value);
        command.Parameters.AddWithValue("changes", (object?)row.Changes ?? DBNull.Value);
        command.Parameters.AddWithValue("metadata", (object?)row.Metadata ?? DBNull.Value);
        command.ExecuteNonQuery();
        return id;
    }

    /// <summary>The window's rows in the expected order, computed by PostgreSQL itself.</summary>
    private List<Guid> Expected((DateTimeOffset Start, DateTimeOffset End, string Query) window) =>
        _db.Column($"SELECT id::text FROM audit.audit_logs WHERE occurred_at BETWEEN '{window.Start.UtcDateTime:O}' AND '{window.End.UtcDateTime:O}' ORDER BY occurred_at DESC, id DESC")
            .Select(Guid.Parse)
            .ToList();

    private string StoredJson(Guid id) =>
        string.Join("|", _db.Rows($"SELECT coalesce(changes::text, ''), coalesce(metadata::text, ''), xmin::text FROM audit.audit_logs WHERE id = '{id}'").Single());

    private async Task<List<List<Guid>>> ReadAllAsync(string query, TestSessions.SignedIn caller)
    {
        var pages = new List<List<Guid>>();
        var page = await PageAsync(query, caller);
        pages.Add(page.Ids);
        while (page.NextCursor is { } cursor)
        {
            page = await PageAsync($"{query}&cursor={Uri.EscapeDataString(cursor)}", caller);
            pages.Add(page.Ids);
        }

        return pages;
    }

    private async Task<(List<Guid> Ids, string? NextCursor)> PageAsync(string query, TestSessions.SignedIn caller)
    {
        var response = await GetAsync($"{ListPath}?{query}", caller);
        Assert.True(response.Status == HttpStatusCode.OK, response.Body);
        using var body = JsonDocument.Parse(response.Body);
        var ids = body.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid()).ToList();
        var next = body.RootElement.GetProperty("nextCursor");
        return (ids, next.ValueKind == JsonValueKind.Null ? null : next.GetString());
    }

    private async Task AssertCursorInvalidAsync(string query, TestSessions.SignedIn caller)
    {
        var response = await GetAsync($"{ListPath}?{query}", caller);
        Assert.True(
            response.Status == HttpStatusCode.BadRequest && response.Code == "audit.cursor_invalid",
            $"{query[..Math.Min(query.Length, 120)]} -> {response.Status} {response.Code}");
    }

    private sealed record Reply(HttpStatusCode Status, string Body, string? Code, string? Title, string? CacheControl);

    private async Task<Reply> GetAsync(string path, TestSessions.SignedIn? caller, string language = "en")
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Accept-Language", language);
        if (caller is not null)
        {
            request.Headers.Add("Cookie", caller.Cookie);
        }

        using var response = await client.SendAsync(request);
        var body = await response.Content.ReadAsStringAsync();
        string? code = null;
        string? title = null;
        if (body.StartsWith('{') && (int)response.StatusCode >= 400)
        {
            using var problem = JsonDocument.Parse(body);
            code = problem.RootElement.TryGetProperty("code", out var c) ? c.GetString() : null;
            title = problem.RootElement.TryGetProperty("title", out var t) ? t.GetString() : null;
        }

        return new Reply(response.StatusCode, body, code, title, response.Headers.CacheControl?.ToString());
    }
}
