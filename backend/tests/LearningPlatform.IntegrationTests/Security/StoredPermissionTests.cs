using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container: these tests grant and revoke role permissions for the whole database.</summary>
public sealed class StoredPermissionApiFactory : AuthApiFactory;

/// <summary>
/// S2.1b: permissions are read from PostgreSQL on every request (decision 5), inside the session check's single query,
/// never cached and never taken from the token. SuperAdmin holds every permission without stored rows (decision 2);
/// AcademicAdmin and Marketing hold exactly their stored delegable mappings; empty mappings grant nothing (decision 4).
/// Mappings are written with direct SQL (the management endpoints are S2.1c) and removed before every test.
/// </summary>
public sealed class StoredPermissionTests(StoredPermissionApiFactory factory) : IClassFixture<StoredPermissionApiFactory>
{
    private const string MePath = "/api/v1/me";
    private const string UsersPath = "/api/v1/users"; // requires users.read

    [Fact]
    public async Task SuperAdmin_HoldsEveryPermission_WithoutStoredMappings()
    {
        await ClearMappingsAsync();
        var session = await TestSessions.CreateAsync(factory, SystemRoles.SuperAdmin);

        Assert.Equal(Permissions.All, await PermissionsFromMeAsync(session));
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(UsersPath, session)).StatusCode);
        Assert.Equal(["0"], await ListAsync("SELECT count(*)::text FROM identity.role_permissions"));
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    public async Task EmptyMappings_GrantNothing(string role)
    {
        await ClearMappingsAsync();
        var session = await TestSessions.CreateAsync(factory, role);

        Assert.Empty(await PermissionsFromMeAsync(session));
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(UsersPath, session)).StatusCode);
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin, Permissions.UsersRead, true)]
    [InlineData(SystemRoles.Marketing, Permissions.MarketingManage, false)]
    public async Task Grant_TakesEffectOnTheNextRequest_AndRevocationIsDeniedOnTheNextRequest(string role, string code, bool gatesUsers)
    {
        // OB-59: each role is tested with a permission the per-role policy lets it hold (users.read for AcademicAdmin,
        // which gates GET /users; marketing.manage for Marketing, whose effect is visible through /me until S3 adds
        // its endpoints).
        await ClearMappingsAsync();
        var session = await TestSessions.CreateAsync(factory, role);
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(UsersPath, session)).StatusCode);

        // Several cycles on the same session and token: no cached permission can survive a change.
        for (var cycle = 0; cycle < 3; cycle++)
        {
            await GrantAsync(role, code);
            Assert.Equal(gatesUsers ? HttpStatusCode.OK : HttpStatusCode.Forbidden, (await GetAsync(UsersPath, session)).StatusCode);
            Assert.Equal([code], await PermissionsFromMeAsync(session));

            await RevokeAsync(role, code);
            Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(UsersPath, session)).StatusCode);
            Assert.Empty(await PermissionsFromMeAsync(session));
        }
    }

    [Fact]
    public async Task Grants_ApplyOnlyToTheirOwnRole_InCatalogOrder()
    {
        await ClearMappingsAsync();
        var marketing = await TestSessions.CreateAsync(factory, SystemRoles.Marketing);
        var academic = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);

        await GrantAsync(SystemRoles.Marketing, Permissions.MarketingManage);
        await GrantAsync(SystemRoles.AcademicAdmin, Permissions.UsersManageStatus);
        await GrantAsync(SystemRoles.AcademicAdmin, Permissions.AcademicPublish);

        Assert.Equal([Permissions.MarketingManage], await PermissionsFromMeAsync(marketing));
        Assert.Equal([Permissions.UsersManageStatus, Permissions.AcademicPublish], await PermissionsFromMeAsync(academic));
        Assert.Equal(HttpStatusCode.Forbidden, (await GetAsync(UsersPath, marketing)).StatusCode); // users.read not granted
    }

    [Theory]
    [InlineData(SystemRoles.SuperAdmin)]
    [InlineData(SystemRoles.AcademicAdmin)]
    public async Task SignIn_ReturnsTheStoredPermissions_LikeMe(string role)
    {
        await ClearMappingsAsync();
        if (role == SystemRoles.AcademicAdmin)
        {
            await GrantAsync(role, Permissions.UsersRead);
        }

        var account = await TestAccounts.CreateAsync(factory, role);
        using var client = factory.CreateBrowserClient();

        // S2.5: a SuperAdmin completes the sign-in with a second factor; its answer carries the same permissions.
        var response = role == SystemRoles.SuperAdmin
            ? await TestTwoFactor.SignInAsync(client, factory, account.Email, (await TestTwoFactor.EnrollAsync(factory, account.Id)).Secret)
            : await TestAccounts.LoginAsync(client, account.Email, TestAccounts.Password);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await response.Content.ReadFromJsonAsync<MeResponse>();
        Assert.Equal(role == SystemRoles.SuperAdmin ? Permissions.All : [Permissions.UsersRead], me!.Permissions);
        await ClearMappingsAsync();
    }

    [Fact]
    public async Task PermissionCheck_AddsNoDatabaseQuery_AndTheTokenCarriesNoPermissions()
    {
        await ClearMappingsAsync();
        await GrantAsync(SystemRoles.AcademicAdmin, Permissions.UsersRead);
        var session = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);

        factory.Commands.Reset();
        Assert.Equal([Permissions.UsersRead], await PermissionsFromMeAsync(session));
        var meCommand = Assert.Single(factory.Commands.Commands);
        Assert.Contains("identity.sessions", meCommand, StringComparison.Ordinal);
        Assert.Contains("identity.role_permissions", meCommand, StringComparison.Ordinal);

        // A permission-protected endpoint: the permission comes from the session check's statement, not a second one.
        factory.Commands.Reset();
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(UsersPath, session)).StatusCode);
        Assert.Single(factory.Commands.Commands, command => command.Contains("identity.role_permissions", StringComparison.Ordinal));

        var payload = Encoding.UTF8.GetString(Base64UrlDecode(session.AccessToken.Split('.')[1]));
        using var claims = JsonDocument.Parse(payload);
        Assert.Equal(["sub", "sid", "role", "amr"], new[] { "sub", "sid", "role", "amr" }.Where(name => claims.RootElement.TryGetProperty(name, out _)));
        Assert.DoesNotContain(Permissions.UsersRead, payload, StringComparison.Ordinal);
        Assert.DoesNotContain("permission", payload, StringComparison.OrdinalIgnoreCase);
        await ClearMappingsAsync();
    }

    private async Task<IReadOnlyList<string>> PermissionsFromMeAsync(TestSessions.SignedIn session)
    {
        using var response = await GetAsync(MePath, session);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MeResponse>())!.Permissions;
    }

    private async Task<HttpResponseMessage> GetAsync(string path, TestSessions.SignedIn session)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", $"{AuthCookieNames.AccessToken}={session.AccessToken}");
        return await client.SendAsync(request);
    }

    private static Guid RoleId(string role) => SystemRoles.All.Single(r => r.Name == role).Id;

    private static Guid PermissionId(string code) => Permissions.Catalog.Single(entry => entry.Code == code).Id;

    private Task GrantAsync(string role, string code) => ExecuteAsync(
        $"INSERT INTO identity.role_permissions (role_id, permission_id) VALUES ('{RoleId(role)}', '{PermissionId(code)}')");

    private Task RevokeAsync(string role, string code) => ExecuteAsync(
        $"DELETE FROM identity.role_permissions WHERE role_id = '{RoleId(role)}' AND permission_id = '{PermissionId(code)}'");

    private Task ClearMappingsAsync() => ExecuteAsync("DELETE FROM identity.role_permissions");

    private static byte[] Base64UrlDecode(string value)
    {
        var base64 = value.Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(base64.PadRight(base64.Length + ((4 - (base64.Length % 4)) % 4), '='));
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<List<string>> ListAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync();
        var values = new List<string>();
        while (await reader.ReadAsync())
        {
            values.Add(reader.GetValue(0).ToString()!);
        }

        return values;
    }
}
