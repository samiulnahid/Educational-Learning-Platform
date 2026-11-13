using System.Text.Json;
using LearningPlatform.Application.Audit;
using LearningPlatform.Application.Audit.AuditLogs;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Contracts.Audit;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Application.Audit;

/// <summary>
/// S2.3: the audit-log query validation, the cursor (content, filter binding, lifetime), the email masking of detail
/// JSON, and the handlers' access rule and paging, with fakes (no database).
/// </summary>
public sealed class AuditLogTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 12, 6, 0, 0, TimeSpan.Zero);
    private static readonly AuditLogFilter NoFilter = new(null, null, null, null, null, null, null);

    // ---- Validation ---------------------------------------------------------------------------------------------

    public static TheoryData<string, Action<AuditLogListRequest>> InvalidRequests() => new()
    {
        { "page size 0", request => request.PageSize = 0 },
        { "page size 101", request => request.PageSize = 101 },
        { "malformed action", request => request.Action = "Not An Action" },
        { "action too long", request => request.Action = "a." + new string('b', 100) },
        { "unknown outcome", request => request.Outcome = "success" },
        { "empty actor id", request => request.ActorUserId = Guid.Empty },
        { "entity id without type", request => request.EntityId = "42" },
        { "entity type too long", request => request.EntityType = new string('x', AuditLog.EntityTypeMaxLength + 1) },
        { "entity id too long", request => { request.EntityType = "user"; request.EntityId = new string('x', AuditLog.EntityIdMaxLength + 1); } },
        { "from not UTC", request => request.From = new DateTimeOffset(2026, 11, 12, 6, 0, 0, TimeSpan.FromHours(6)) },
        { "to not UTC", request => request.To = new DateTimeOffset(2026, 11, 12, 6, 0, 0, TimeSpan.FromHours(-3)) },
        { "from after to", request => { request.From = Now; request.To = Now.AddSeconds(-1); } },
        { "empty cursor", request => request.Cursor = "" },
        { "cursor too long", request => request.Cursor = new string('a', AuditLogListRequestValidator.CursorMaxLength + 1) },
    };

    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public void Validator_RefusesInvalidQueries(string name, Action<AuditLogListRequest> change)
    {
        var request = new AuditLogListRequest();
        change(request);

        Assert.False(new AuditLogListRequestValidator().Validate(request).IsValid, name);
    }

    [Fact]
    public void Validator_AcceptsTheDefaultsAndEveryFilterTogether()
    {
        Assert.True(new AuditLogListRequestValidator().Validate(new AuditLogListRequest()).IsValid);
        Assert.True(new AuditLogListRequestValidator().Validate(new AuditLogListRequest
        {
            PageSize = 100,
            Action = "identity.role_permissions_changed",
            Outcome = "Failure",
            ActorUserId = Guid.NewGuid(),
            EntityType = "role",
            EntityId = "00000000-0000-7000-8000-000000000002",
            From = Now.AddDays(-1),
            To = Now,
            Cursor = "opaque",
        }).IsValid);
        Assert.True(new AuditLogListRequestValidator().Validate(new AuditLogListRequest { From = Now, To = Now }).IsValid);
    }

    // ---- Cursor content -----------------------------------------------------------------------------------------

    [Fact]
    public void Cursor_RoundTripsExactly()
    {
        var position = new AuditLogPosition(new DateTimeOffset(2026, 11, 12, 4, 31, 49, TimeSpan.Zero).AddTicks(9_306_020), Guid.NewGuid());
        var cursor = new AuditLogCursor(position, AuditLogCursor.FingerprintOf(NoFilter), Now);

        Assert.True(AuditLogCursor.TryParse(cursor.Serialize(), out var parsed));
        Assert.Equal(cursor, parsed);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"v":2,"t":1,"i":"8f8f8f8f-0000-4000-8000-000000000001","f":"x","s":1}""")]
    [InlineData("""{"v":1,"t":1,"i":"00000000-0000-0000-0000-000000000000","f":"x","s":1}""")]
    [InlineData("""{"v":1,"t":1,"i":"8f8f8f8f-0000-4000-8000-000000000001","f":"","s":1}""")]
    [InlineData("""{"v":1,"t":-5,"i":"8f8f8f8f-0000-4000-8000-000000000001","f":"x","s":1}""")]
    public void Cursor_RefusesForeignOrDamagedContent(string payload)
    {
        Assert.False(AuditLogCursor.TryParse(payload, out _));
    }

    [Fact]
    public void Fingerprint_CoversEveryFilter_ButNotThePageSize()
    {
        var full = new AuditLogFilter("a.b", AuditOutcome.Success, Guid.NewGuid(), "user", "1", Now.AddDays(-1), Now);
        var variants = new[]
        {
            full with { Action = "a.c" },
            full with { Outcome = AuditOutcome.Failure },
            full with { ActorUserId = Guid.NewGuid() },
            full with { EntityType = "role" },
            full with { EntityId = "2" },
            full with { From = Now.AddDays(-2) },
            full with { To = Now.AddTicks(10) },
            NoFilter,
        };

        var fingerprint = AuditLogCursor.FingerprintOf(full);
        Assert.Equal(fingerprint, AuditLogCursor.FingerprintOf(full with { }));
        Assert.All(variants, variant => Assert.NotEqual(fingerprint, AuditLogCursor.FingerprintOf(variant)));
        Assert.Equal(variants.Length, variants.Select(AuditLogCursor.FingerprintOf).Distinct().Count());
    }

    [Fact]
    public void Cursor_IsValidOnlyForItsFilters_AndWithinItsLifetime()
    {
        var fingerprint = AuditLogCursor.FingerprintOf(NoFilter);
        var cursor = new AuditLogCursor(new AuditLogPosition(Now, Guid.NewGuid()), fingerprint, Now);

        Assert.True(cursor.IsValidFor(fingerprint, Now));
        Assert.True(cursor.IsValidFor(fingerprint, Now + AuditLogCursor.Lifetime));
        Assert.False(cursor.IsValidFor(fingerprint, Now + AuditLogCursor.Lifetime + TimeSpan.FromSeconds(1)));
        Assert.True(cursor.IsValidFor(fingerprint, Now - AuditLogCursor.ClockSkew));
        Assert.False(cursor.IsValidFor(fingerprint, Now - AuditLogCursor.ClockSkew - TimeSpan.FromSeconds(1)));
        Assert.False(cursor.IsValidFor(AuditLogCursor.FingerprintOf(NoFilter with { Action = "a.b" }), Now));
    }

    // ---- Email masking ------------------------------------------------------------------------------------------

    [Fact]
    public void EmailMasking_MasksAddressesInStringValues_AtAnyDepth_AndNothingElse()
    {
        const string stored = """
            {"note":"Contact alice.smith@example.com or bob@test.org.","nested":{"list":["carol@example.net",5,true,null,"no email here","x***@masked.com"]},"count":3,"owner@example.com":"key is not a value","redacted":"[REDACTED]","local":"user@localhost"}
            """;

        var masked = AuditEmailMasking.MaskJson(stored)!.Value;

        Assert.Equal(
            """{"note":"Contact a***@example.com or b***@test.org.","nested":{"list":["c***@example.net",5,true,null,"no email here","x***@masked.com"]},"count":3,"owner@example.com":"key is not a value","redacted":"[REDACTED]","local":"user@localhost"}""",
            JsonSerializer.Serialize(masked));
    }

    [Fact]
    public void EmailMasking_IsIdempotent_AndHandlesEmptyValues()
    {
        var once = JsonSerializer.Serialize(AuditEmailMasking.MaskJson("""["a.b@example.com"]""")!.Value);
        Assert.Equal(once, JsonSerializer.Serialize(AuditEmailMasking.MaskJson(once)!.Value));
        Assert.Null(AuditEmailMasking.MaskJson(null));
        Assert.Null(AuditEmailMasking.MaskJson(" "));
        Assert.Null(AuditEmailMasking.MaskJson("null"));
        Assert.Equal("\"plain\"", JsonSerializer.Serialize(AuditEmailMasking.MaskJson("\"plain\"")!.Value));
        Assert.Equal("Reach x***@y.org now", AuditEmailMasking.MaskText("Reach xy@y.org now"));
    }

    // ---- Handlers -----------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    [InlineData(null)]
    public async Task Handlers_ForAnyoneButSuperAdmin_AreForbidden_WithoutReadingAnything(string? role)
    {
        var f = new Fixture(role);

        var list = await f.List().HandleAsync(new AuditLogListRequest());
        var detail = await f.Get().HandleAsync(Guid.NewGuid());

        Assert.Equal(("auth.forbidden", ErrorType.Forbidden), (list.Error!.Code, list.Error.Type));
        Assert.Equal(("auth.forbidden", ErrorType.Forbidden), (detail.Error!.Code, detail.Error.Type));
        Assert.Equal(0, f.Queries.Calls);
    }

    [Fact]
    public async Task List_ReadsOneExtraRow_AndIssuesACursorOnlyWhenAnotherPageExists()
    {
        var f = new Fixture(SystemRoles.SuperAdmin);
        f.Queries.Rows.AddRange(Enumerable.Range(0, 3).Select(i => Summary(Now.AddMinutes(-i))));

        var full = (await f.List().HandleAsync(new AuditLogListRequest { PageSize = 2 })).Value;
        var last = (await f.List().HandleAsync(new AuditLogListRequest { PageSize = 3 })).Value;

        Assert.Equal(2, full.Items.Count);
        Assert.NotNull(full.NextCursor);
        Assert.Equal(3, last.Items.Count);
        Assert.Null(last.NextCursor);
        Assert.Equal(4, f.Queries.LastQuery!.Take);

        Assert.True(f.Protector.TryUnprotect(full.NextCursor!, out var payload));
        Assert.True(AuditLogCursor.TryParse(payload, out var cursor));
        Assert.Equal(new AuditLogPosition(full.Items[1].OccurredAt, full.Items[1].Id), cursor.Position);
        Assert.Equal(Now, cursor.IssuedAt);
    }

    [Fact]
    public async Task List_WithACursor_ContinuesAfterItsPosition_ButRefusesOtherFiltersAndTampering()
    {
        var f = new Fixture(SystemRoles.SuperAdmin);
        f.Queries.Rows.AddRange(Enumerable.Range(0, 3).Select(i => Summary(Now.AddMinutes(-i))));
        var first = (await f.List().HandleAsync(new AuditLogListRequest { PageSize = 1 })).Value;

        var next = await f.List().HandleAsync(new AuditLogListRequest { PageSize = 1, Cursor = first.NextCursor });
        Assert.True(next.IsSuccess);
        Assert.Equal(new AuditLogPosition(first.Items[0].OccurredAt, first.Items[0].Id), f.Queries.LastQuery!.After);

        var otherFilter = await f.List().HandleAsync(new AuditLogListRequest { PageSize = 1, Cursor = first.NextCursor, Outcome = "Success" });
        var tampered = await f.List().HandleAsync(new AuditLogListRequest { PageSize = 1, Cursor = first.NextCursor + "x" });
        Assert.Equal(AuditErrorCodes.CursorInvalid, otherFilter.Error!.Code);
        Assert.Equal(AuditErrorCodes.CursorInvalid, tampered.Error!.Code);
        Assert.Equal(ErrorType.Validation, tampered.Error.Type);
    }

    [Fact]
    public async Task Get_MasksEmails_AndReportsUnknownIds()
    {
        var f = new Fixture(SystemRoles.SuperAdmin);
        var id = Guid.NewGuid();
        f.Queries.Detail = new AuditLogDetailRow(
            id, Now, "auth.sign_in", AuditOutcome.Success, Guid.NewGuid(), "SuperAdmin", "user", "1",
            "203.0.113.10", "Agent/1.0", "corr", """{"to":"dave@example.com"}""", """{"traceId":"t"}""");

        var found = (await f.Get().HandleAsync(id)).Value;
        var missing = await f.Get().HandleAsync(Guid.NewGuid());

        Assert.Equal("""{"to":"d***@example.com"}""", JsonSerializer.Serialize(found.Changes!.Value));
        Assert.Equal(("203.0.113.10", "Agent/1.0", "corr", "Success"), (found.IpAddress, found.UserAgent, found.CorrelationId, found.Outcome));
        Assert.Equal((AuditErrorCodes.LogNotFound, ErrorType.NotFound), (missing.Error!.Code, missing.Error.Type));
    }

    private static AuditLogSummaryResponse Summary(DateTimeOffset at) =>
        new(Guid.NewGuid(), at, "auth.sign_in", "Success", null, null, null, null);

    private sealed class Fixture(string? role)
    {
        public FakeQueries Queries { get; } = new();

        public FakeProtector Protector { get; } = new();

        public ListAuditLogsHandler List() => new(Queries, Protector, new Caller(role), new FixedTime());

        public GetAuditLogHandler Get() => new(Queries, new Caller(role));
    }

    private sealed class FakeQueries : IAuditLogReadQueries
    {
        public List<AuditLogSummaryResponse> Rows { get; } = [];

        public AuditLogDetailRow? Detail { get; set; }

        public AuditLogQuery? LastQuery { get; private set; }

        public int Calls { get; private set; }

        public Task<IReadOnlyList<AuditLogSummaryResponse>> ListAsync(AuditLogQuery query, CancellationToken cancellationToken = default)
        {
            Calls++;
            LastQuery = query;
            IEnumerable<AuditLogSummaryResponse> rows = Rows.OrderByDescending(row => row.OccurredAt);
            if (query.After is { } after)
            {
                rows = rows.Where(row => row.OccurredAt < after.OccurredAt);
            }

            return Task.FromResult<IReadOnlyList<AuditLogSummaryResponse>>(rows.Take(query.Take).ToArray());
        }

        public Task<AuditLogDetailRow?> GetAsync(Guid id, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(Detail?.Id == id ? Detail : null);
        }
    }

    /// <summary>Reversible but integrity-checked like the real one: any change is refused.</summary>
    private sealed class FakeProtector : IAuditCursorProtector
    {
        private const string Prefix = "protected:";

        public string Protect(string payload) => Prefix + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(payload));

        public bool TryUnprotect(string cursor, out string payload)
        {
            payload = string.Empty;
            if (!cursor.StartsWith(Prefix, StringComparison.Ordinal))
            {
                return false;
            }

            try
            {
                payload = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(cursor[Prefix.Length..]));
                return true;
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }

    private sealed class Caller(string? role) : ICurrentUser
    {
        public Guid? UserId => role is null ? null : Guid.Parse("5a5a5a5a-0000-4000-8000-000000000001");

        public Guid? SessionId => null;

        public string? Role => role;

        public bool IsAuthenticated => role is not null;
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
