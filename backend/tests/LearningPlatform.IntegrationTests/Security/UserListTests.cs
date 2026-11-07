using System.Net;
using System.Text.Json;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container for the user-list tests.</summary>
public sealed class UserListApiFactory : AuthApiFactory;

/// <summary>
/// S1.5a: <c>GET /api/v1/users</c> and <c>GET /api/v1/users/{id}</c> against a disposable database: SuperAdmin-only
/// access, paging, sorting, filters, search (case-insensitive, wildcards escaped), deleted accounts excluded,
/// validation, and responses without any secret field. Each test isolates its accounts with a unique marker in
/// the names it searches for.
/// </summary>
public sealed class UserListTests(UserListApiFactory factory) : IClassFixture<UserListApiFactory>, IDisposable
{
    private static readonly string[] SummaryFields =
        ["id", "email", "fullName", "role", "status", "suspendedUntil", "emailConfirmed", "invitationPending", "lastLoginAt", "createdAt"];

    private static readonly string[] DetailFields =
    [
        "id", "email", "fullName", "role", "status", "statusReason", "statusChangedAt", "suspendedUntil", "emailConfirmed",
        "invitationPending", "invitationExpiresAt", "preferredLanguage", "lockedOutUntil", "lastLoginAt", "createdAt", "createdBy",
    ];

    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    public void Dispose() => factory.Clock.Reset();

    // ---- Access ---------------------------------------------------------------------------------------------

    [Fact]
    public async Task List_And_Detail_Anonymous_Are401()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(null, "/api/v1/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetAsync(null, $"/api/v1/users/{Guid.NewGuid()}")).StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    public async Task List_And_Detail_WithoutUsersRead_Are403(string role)
    {
        var caller = await TestSessions.CreateAsync(factory, role);

        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(caller, "/api/v1/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(caller, $"/api/v1/users/{caller.UserId}")).StatusCode);
    }

    // ---- List -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task List_BySuperAdmin_ReturnsAPagedResponse_WithOnlyTheDocumentedFields()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var marker = Marker();
        var account = await CreateAsync($"{marker} Alpha");

        using var response = await GetAsync(admin, $"/api/v1/users?search={marker}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.Equal(["items", "page", "pageSize", "totalCount", "totalPages"], root.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal((1, 20, 1, 1), (root.GetProperty("page").GetInt32(), root.GetProperty("pageSize").GetInt32(), root.GetProperty("totalCount").GetInt32(), root.GetProperty("totalPages").GetInt32()));

        var item = Assert.Single(root.GetProperty("items").EnumerateArray().ToList());
        Assert.Equal(SummaryFields.Order(StringComparer.Ordinal), item.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(account.Id, item.GetProperty("id").GetGuid());
        Assert.Equal(account.Email, item.GetProperty("email").GetString());
        Assert.Equal(("AcademicAdmin", "Active", true, false), (item.GetProperty("role").GetString(), item.GetProperty("status").GetString(), item.GetProperty("emailConfirmed").GetBoolean(), item.GetProperty("invitationPending").GetBoolean()));
        AssertNoSecrets(body.RootElement.GetRawText(), account.Id);
    }

    [Fact]
    public async Task List_PagesAreStableAndComplete()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var marker = Marker();
        var start = TestTimeProvider.WholeSecondNow();
        var ids = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            factory.Clock.FreezeAt(start.AddMinutes(i));
            ids.Add((await CreateAsync($"{marker} {i}")).Id);
        }

        factory.Clock.Reset();
        var pages = new List<Guid>();
        for (var page = 1; page <= 3; page++)
        {
            var body = await ListAsync(admin, $"search={marker}&pageSize=2&page={page}");
            Assert.Equal((5, 3), (body.GetProperty("totalCount").GetInt32(), body.GetProperty("totalPages").GetInt32()));
            pages.AddRange(Ids(body));
        }

        // Default order -createdAt: newest first, every account exactly once.
        Assert.Equal(Enumerable.Reverse(ids), pages);
        Assert.Empty(Ids(await ListAsync(admin, $"search={marker}&pageSize=2&page=4")));
    }

    [Fact]
    public async Task List_SortsByEveryWhitelistedField()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var marker = Marker();
        var b = await CreateAsync($"{marker} Bravo", email: $"b-{marker}@example.com");
        var a = await CreateAsync($"{marker} Alpha", email: $"c-{marker}@example.com");
        var c = await CreateAsync($"{marker} Charlie", email: $"a-{marker}@example.com");
        _db.Execute($"UPDATE identity.users SET last_login_at = now() - interval '1 day' WHERE id = '{a.Id}'");
        _db.Execute($"UPDATE identity.users SET last_login_at = now() WHERE id = '{c.Id}'");

        Assert.Equal([a.Id, b.Id, c.Id], Ids(await ListAsync(admin, $"search={marker}&sort=fullName")));
        Assert.Equal([c.Id, b.Id, a.Id], Ids(await ListAsync(admin, $"search={marker}&sort=-fullName")));
        Assert.Equal([c.Id, b.Id, a.Id], Ids(await ListAsync(admin, $"search={marker}&sort=email")));
        Assert.Equal([b.Id, a.Id, c.Id], Ids(await ListAsync(admin, $"search={marker}&sort=createdAt")));

        // Accounts that never signed in come last in both directions.
        Assert.Equal([a.Id, c.Id, b.Id], Ids(await ListAsync(admin, $"search={marker}&sort=lastLoginAt")));
        Assert.Equal([c.Id, a.Id, b.Id], Ids(await ListAsync(admin, $"search={marker}&sort=-lastLoginAt")));
    }

    [Fact]
    public async Task List_FiltersByRoleStatusAndPendingInvitation()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var marker = Marker();
        var academic = await CreateAsync($"{marker} academic");
        var student = await CreateAsync($"{marker} student", role: SystemRoles.Student);
        var suspended = await CreateAsync($"{marker} suspended");
        _db.Execute($"UPDATE identity.users SET status = 'Suspended', status_reason = 'Review' WHERE id = '{suspended.Id}'");
        var pending = await CreateAsync($"{marker} pending", password: false);

        Assert.Equal([student.Id], Ids(await ListAsync(admin, $"search={marker}&role=Student")));
        Assert.Equal([suspended.Id], Ids(await ListAsync(admin, $"search={marker}&status=Suspended")));
        Assert.Equal([pending.Id], Ids(await ListAsync(admin, $"search={marker}&invitationPending=true")));
        Assert.Equal([academic.Id, student.Id, suspended.Id], Ids(await ListAsync(admin, $"search={marker}&invitationPending=false&sort=createdAt")));
        Assert.Equal([academic.Id, suspended.Id], Ids(await ListAsync(admin, $"search={marker}&role=AcademicAdmin&invitationPending=false&sort=createdAt")));
    }

    [Fact]
    public async Task List_Search_IsCaseInsensitive_OnEmailAndName_AndEscapesWildcards()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var marker = Marker();
        var byName = await CreateAsync($"{marker} রহিম Uddin");
        var byEmail = await CreateAsync("Someone", email: $"MiXeD-{marker}@Example.com");
        var underscore = await CreateAsync($"{marker}_x");

        Assert.Equal([byName.Id], Ids(await ListAsync(admin, $"search={Uri.EscapeDataString(marker + " রহিম")}")));
        Assert.Equal([byName.Id], Ids(await ListAsync(admin, $"search={Uri.EscapeDataString(marker.ToUpperInvariant() + " রহিম uddin")}")));
        Assert.Equal([byEmail.Id], Ids(await ListAsync(admin, $"search={Uri.EscapeDataString("mixed-" + marker + "@EXAMPLE")}")));

        // % and _ are literal characters, not wildcards.
        Assert.Equal([underscore.Id], Ids(await ListAsync(admin, $"search={Uri.EscapeDataString(marker + "_")}")));
        Assert.Empty(Ids(await ListAsync(admin, $"search={Uri.EscapeDataString(marker + "%")}")));
        Assert.DoesNotContain(byName.Id, Ids(await ListAsync(admin, $"search={Uri.EscapeDataString("%")}&pageSize=100")));
    }

    [Fact]
    public async Task List_And_Detail_ExcludeDeletedAccounts()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var marker = Marker();
        var deleted = await CreateAsync($"{marker} deleted");
        _db.Execute($"UPDATE identity.users SET is_deleted = true WHERE id = '{deleted.Id}'");

        Assert.Empty(Ids(await ListAsync(admin, $"search={marker}")));
        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(admin, $"/api/v1/users/{deleted.Id}")).StatusCode);
    }

    [Theory]
    [InlineData("page=0", "page")]
    [InlineData("page=100001", "page")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("pageSize=101", "pageSize")]
    [InlineData("sort=unknown", "sort")]
    [InlineData("sort=passwordHash", "sort")]
    [InlineData("sort=email,email", "sort")]
    [InlineData("role=superadmin", "role")]
    [InlineData("status=Locked", "status")]
    public async Task List_InvalidQuery_Is400ValidationFailed(string query, string field)
    {
        var admin = await TestSessions.CreateAsync(factory);

        using var response = await GetAsync(admin, $"/api/v1/users?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("validation.failed", body.RootElement.GetProperty("code").GetString());
        Assert.True(body.RootElement.GetProperty("errors").TryGetProperty(field, out _), $"errors.{field}");
    }

    [Fact]
    public async Task List_SearchLongerThan100Characters_Is400()
    {
        var admin = await TestSessions.CreateAsync(factory);

        using var response = await GetAsync(admin, $"/api/v1/users?search={new string('a', 101)}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.DoesNotContain(new string('a', 101), await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_NonNumericPaging_Is400()
    {
        var admin = await TestSessions.CreateAsync(factory);

        Assert.Equal(HttpStatusCode.BadRequest, (await GetAsync(admin, "/api/v1/users?page=abc")).StatusCode);
    }

    // ---- Detail -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Detail_ReturnsTheDocumentedFields_IncludingStatusInvitationAndLockout()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var admin = await TestSessions.CreateAsync(factory);
        var invited = await CreateAsync($"{Marker()} invited", password: false, language: "bn");
        var invitation = await IssueAsync(invited.Id, AccountTokenPurpose.Invitation);
        _db.Execute($"UPDATE identity.users SET status = 'Suspended', status_reason = 'Under review', status_changed_at = '{start:O}', suspended_until = '{start.AddDays(2):O}', lockout_end = '{start.AddMinutes(10):O}', created_by = '{admin.UserId}' WHERE id = '{invited.Id}'");

        using var response = await GetAsync(admin, $"/api/v1/users/{invited.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        var json = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(json);
        var root = body.RootElement;
        Assert.Equal(DetailFields.Order(StringComparer.Ordinal), root.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(("Suspended", "Under review", "bn", false, true), (root.GetProperty("status").GetString(), root.GetProperty("statusReason").GetString(), root.GetProperty("preferredLanguage").GetString(), root.GetProperty("emailConfirmed").GetBoolean(), root.GetProperty("invitationPending").GetBoolean()));
        Assert.Equal(start.AddDays(2), root.GetProperty("suspendedUntil").GetDateTimeOffset());
        Assert.Equal(start.AddDays(7), root.GetProperty("invitationExpiresAt").GetDateTimeOffset());
        Assert.Equal(start.AddMinutes(10), root.GetProperty("lockedOutUntil").GetDateTimeOffset());
        Assert.Equal(admin.UserId, root.GetProperty("createdBy").GetGuid());
        Assert.DoesNotContain(invitation, json, StringComparison.Ordinal);
        AssertNoSecrets(json, invited.Id);

        // Past the lockout end and the invitation's expiry, both read as null.
        factory.Clock.FreezeAt(start.AddDays(8));
        using var later = JsonDocument.Parse(await (await GetAsync(await TestSessions.CreateAsync(factory), $"/api/v1/users/{invited.Id}")).Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Null, later.RootElement.GetProperty("lockedOutUntil").ValueKind);
        Assert.Equal(JsonValueKind.Null, later.RootElement.GetProperty("invitationExpiresAt").ValueKind);
    }

    [Fact]
    public async Task Detail_UnknownId_Is404_AndANonGuidRouteIsNotMatched()
    {
        var admin = await TestSessions.CreateAsync(factory);

        using var unknown = await GetAsync(admin, $"/api/v1/users/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        using (var body = JsonDocument.Parse(await unknown.Content.ReadAsStringAsync()))
        {
            Assert.Equal("identity.user.not_found", body.RootElement.GetProperty("code").GetString());
        }

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(admin, "/api/v1/users/not-a-guid")).StatusCode);
    }

    // ---- Helpers ----------------------------------------------------------------------------------------------

    private static string Marker() => "m" + Guid.NewGuid().ToString("N")[..12];

    private static IEnumerable<Guid> IdsOf(JsonElement body) => body.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("id").GetGuid());

    private static List<Guid> Ids(JsonElement body) => [.. IdsOf(body)];

    /// <summary>No secret column name or value appears in a response.</summary>
    private void AssertNoSecrets(string json, Guid userId)
    {
        foreach (var name in new[] { "password", "hash", "stamp", "accessFailed", "concurrency", "normalized", "lockoutEnabled", "token", "twoFactor", "phone" })
        {
            Assert.DoesNotContain(name, json, StringComparison.OrdinalIgnoreCase);
        }

        var secrets = _db.Rows($"SELECT coalesce(password_hash, ''), security_stamp, concurrency_stamp FROM identity.users WHERE id = '{userId}'").Single();
        Assert.All(secrets.Where(value => value.Length > 0), secret => Assert.DoesNotContain(secret, json, StringComparison.Ordinal));
    }

    private async Task<HttpResponseMessage> GetAsync(TestSessions.SignedIn? caller, string path)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Accept-Language", "en");
        if (caller is not null)
        {
            request.Headers.Add("Cookie", caller.Cookie);
        }

        return await client.SendAsync(request);
    }

    private async Task<JsonElement> ListAsync(TestSessions.SignedIn caller, string query)
    {
        using var response = await GetAsync(caller, $"/api/v1/users?{query}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return body.RootElement.Clone();
    }

    private async Task<TestAccounts.Account> CreateAsync(string fullName, string role = SystemRoles.AcademicAdmin, string? email = null, bool password = true, string? language = null)
    {
        var account = await TestAccounts.CreateAsync(factory, role, password ? TestAccounts.Password : null, emailConfirmed: password, preferredLanguage: language);
        _db.Execute($"UPDATE identity.users SET full_name = '{fullName.Replace("'", "''", StringComparison.Ordinal)}' WHERE id = '{account.Id}'");
        if (email is not null)
        {
            _db.Execute($"UPDATE identity.users SET email = '{email}', normalized_email = '{email.ToUpperInvariant()}', user_name = '{email}', normalized_user_name = '{email.ToUpperInvariant()}' WHERE id = '{account.Id}'");
            return account with { Email = email };
        }

        return account;
    }

    private async Task<string> IssueAsync(Guid userId, AccountTokenPurpose purpose)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        var issued = await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteWithOutcomeAsync(async ct =>
            TransactionOutcome<IssuedAccountToken>.Commit(await store.IssueAsync(userId, purpose, ct)));
        return issued.Value;
    }
}
