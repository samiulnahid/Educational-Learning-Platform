using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>Own container for the session-validation tests.</summary>
public sealed class SessionValidationApiFactory : AuthApiFactory;

/// <summary>
/// S1.3c (approved decisions D-1, D-13): every authenticated request is checked against PostgreSQL,
/// with nothing cached, so a committed change takes effect on the very next request.
/// </summary>
public sealed class SessionValidationTests(SessionValidationApiFactory factory) : IClassFixture<SessionValidationApiFactory>
{
    private const string MePath = "/api/v1/test-auth/me";
    private const string AnonymousPath = "/api/v1/test-auth/anonymous";

    [Fact]
    public async Task ValidSession_IsAccepted_WithOneDatabaseQuery()
    {
        var session = await TestSessions.CreateAsync(factory, SystemRoles.Marketing);
        factory.Commands.Reset();

        var response = await GetAsync(MePath, session.AccessToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(
            new AuthProbeResponse(true, session.UserId, session.SessionId, SystemRoles.Marketing),
            await response.Content.ReadFromJsonAsync<AuthProbeResponse>());
        var command = Assert.Single(factory.Commands.Commands);
        Assert.Contains("identity.sessions", command, StringComparison.Ordinal);
        Assert.Contains("identity.users", command, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CommittedRevocation_IsEffectiveOnTheNextRequest()
    {
        var session = await TestSessions.CreateAsync(factory);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(MePath, session.AccessToken)).StatusCode);

        Assert.True(await TestSessions.RevokeAsync(factory, session.SessionId));

        await AssertRejectedAsync(session.AccessToken);
        var other = await TestSessions.AddSessionAsync(factory, session.UserId, session.Role);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(MePath, other.AccessToken)).StatusCode); // only that session
    }

    [Fact]
    public async Task Revoke_Twice_KeepsTheFirstReason()
    {
        var session = await TestSessions.CreateAsync(factory);

        Assert.True(await TestSessions.RevokeAsync(factory, session.SessionId, "first_reason"));
        Assert.False(await TestSessions.RevokeAsync(factory, session.SessionId, "second_reason"));
        Assert.False(await TestSessions.RevokeAsync(factory, Guid.NewGuid()));

        Assert.Equal(["first_reason"], await QueryAsync($"SELECT revoked_reason FROM identity.sessions WHERE id = '{session.SessionId}'"));
    }

    [Fact]
    public async Task ExpiredSession_IsRejected()
    {
        var session = await TestSessions.CreateAsync(factory);

        await ExecuteAsync($"UPDATE identity.sessions SET expires_at = now() - interval '1 second' WHERE id = '{session.SessionId}'");

        await AssertRejectedAsync(session.AccessToken);
    }

    [Theory]
    [InlineData("Suspended", null, false)]
    [InlineData("Suspended", "now() + interval '1 hour'", false)]
    [InlineData("Suspended", "now() - interval '1 minute'", true)]
    [InlineData("Blocked", null, false)]
    [InlineData("Disabled", null, false)]
    [InlineData("Active", null, true)]
    public async Task UserStatus_DecidesAccess(string status, string? suspendedUntil, bool allowed)
    {
        var session = await TestSessions.CreateAsync(factory);

        await ExecuteAsync(
            $"UPDATE identity.users SET status = '{status}', suspended_until = {suspendedUntil ?? "NULL"} WHERE id = '{session.UserId}'");

        if (allowed)
        {
            Assert.Equal(HttpStatusCode.OK, (await GetAsync(MePath, session.AccessToken)).StatusCode);
        }
        else
        {
            await AssertRejectedAsync(session.AccessToken);
        }
    }

    [Fact]
    public async Task DeletedUser_IsRejected()
    {
        var session = await TestSessions.CreateAsync(factory);

        await ExecuteAsync($"UPDATE identity.users SET is_deleted = true, deleted_at = now() WHERE id = '{session.UserId}'");

        await AssertRejectedAsync(session.AccessToken);
    }

    [Fact]
    public async Task RoleChangedInTheDatabase_IsRejected()
    {
        var session = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);

        await ExecuteAsync($"UPDATE identity.users SET role_id = '{SystemRoles.StudentId}' WHERE id = '{session.UserId}'");

        await AssertRejectedAsync(session.AccessToken);
    }

    [Theory]
    [InlineData(SystemRoles.Student)]
    [InlineData("Owner")]
    public async Task TokenRoleOtherThanTheUsersRole_IsRejected(string tokenRole)
    {
        var session = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);

        await AssertRejectedAsync(TestSessions.Token(factory, session.UserId, session.SessionId, tokenRole));
    }

    [Fact]
    public async Task SessionOfAnotherUser_IsRejected()
    {
        var victim = await TestSessions.CreateAsync(factory);
        var attacker = await TestSessions.CreateAsync(factory);

        await AssertRejectedAsync(TestSessions.Token(factory, attacker.UserId, victim.SessionId, attacker.Role));
    }

    [Fact]
    public async Task UnknownSession_IsRejected()
    {
        var session = await TestSessions.CreateAsync(factory);

        await AssertRejectedAsync(TestSessions.Token(factory, session.UserId, Guid.NewGuid(), session.Role));
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("")]
    public async Task MalformedSessionClaim_IsRejected(string sessionClaim)
    {
        var session = await TestSessions.CreateAsync(factory);

        await AssertRejectedAsync(TestJwt.Create(userId: session.UserId, rawSessionClaim: sessionClaim));
    }

    [Fact]
    public async Task SecurityStampChange_InvalidatesExistingSessions_NotNewOnes()
    {
        var session = await TestSessions.CreateAsync(factory);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async _ =>
            {
                var user = await userManager.FindByIdAsync(session.UserId.ToString());
                await userManager.UpdateSecurityStampAsync(user!);
            });
        }

        await AssertRejectedAsync(session.AccessToken);
        var fresh = await TestSessions.AddSessionAsync(factory, session.UserId, session.Role);
        Assert.Equal(HttpStatusCode.OK, (await GetAsync(MePath, fresh.AccessToken)).StatusCode);
    }

    /// <summary>A session created in the same unit of work as a stamp change records the new stamp.</summary>
    [Fact]
    public async Task SessionCreatedAfterAStampChangeInTheSameTransaction_UsesTheNewStamp()
    {
        var existing = await TestSessions.CreateAsync(factory);
        Guid sessionId;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var sessions = scope.ServiceProvider.GetRequiredService<ISessionStore>();
            var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
            sessionId = await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async token =>
            {
                var user = await userManager.FindByIdAsync(existing.UserId.ToString());
                await userManager.UpdateSecurityStampAsync(user!); // staged, not saved yet
                // A SuperAdmin's replacement session keeps its verified second factor (S2.5); the stamp is what is tested.
                return await sessions.CreateAsync(new NewSession(existing.UserId, now.AddDays(14), null, null, MfaVerified: true), token);
            });
        }

        Assert.Equal(HttpStatusCode.OK, (await GetAsync(MePath, TestSessions.Token(factory, existing.UserId, sessionId, existing.Role))).StatusCode);
        await AssertRejectedAsync(existing.AccessToken);
    }

    [Fact]
    public async Task StoredStampHash_IsTheSha256OfTheCurrentStamp_AndTheStampIsNotDuplicated()
    {
        var session = await TestSessions.CreateAsync(factory);

        var stamp = (await QueryAsync($"SELECT security_stamp FROM identity.users WHERE id = '{session.UserId}'")).Single();
        var hash = (await QueryAsync($"SELECT encode(security_stamp_hash, 'hex') FROM identity.sessions WHERE id = '{session.SessionId}'")).Single();

        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(stamp))), hash);
        Assert.Empty(await QueryAsync(
            $"SELECT 1 FROM identity.sessions WHERE id = '{session.SessionId}' AND position(convert_to('{stamp}', 'UTF8') in security_stamp_hash) > 0"));
    }

    [Fact]
    public async Task RejectedSession_OnAnAnonymousEndpoint_IsSimplyAnonymous()
    {
        var session = await TestSessions.CreateAsync(factory);
        await TestSessions.RevokeAsync(factory, session.SessionId);

        var response = await GetAsync(AnonymousPath, session.AccessToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new AuthProbeResponse(false, null, null, null), await response.Content.ReadFromJsonAsync<AuthProbeResponse>());
    }

    private async Task AssertRejectedAsync(string accessToken)
    {
        var response = await GetAsync(MePath, accessToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("auth.unauthenticated", body.RootElement.GetProperty("code").GetString());
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string accessToken)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", $"{AuthCookieNames.AccessToken}={accessToken}");
        return await client.SendAsync(request);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<List<string>> QueryAsync(string sql)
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

/// <summary>When PostgreSQL cannot be reached, sessions cannot be checked: fail closed, 503 on protected endpoints.</summary>
public sealed class SessionValidationOutageTests(UnreachableDatabaseAuthFactory factory) : IClassFixture<UnreachableDatabaseAuthFactory>
{
    [Fact]
    public async Task DatabaseUnavailable_ProtectedEndpoint_Returns503_AnonymousEndpointStaysAnonymous()
    {
        var token = TestJwt.Create(); // validly signed; its session cannot be checked
        using var client = factory.CreateClient();

        using var protectedRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/test-auth/me");
        protectedRequest.Headers.Add("Cookie", $"{AuthCookieNames.AccessToken}={token}");
        var protectedResponse = await client.SendAsync(protectedRequest);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, protectedResponse.StatusCode);
        using (var body = JsonDocument.Parse(await protectedResponse.Content.ReadAsStringAsync()))
        {
            Assert.Equal("server.unavailable", body.RootElement.GetProperty("code").GetString());
        }

        using var anonymousRequest = new HttpRequestMessage(HttpMethod.Get, "/api/v1/test-auth/anonymous");
        anonymousRequest.Headers.Add("Cookie", $"{AuthCookieNames.AccessToken}={token}");
        var anonymousResponse = await client.SendAsync(anonymousRequest);

        Assert.Equal(HttpStatusCode.OK, anonymousResponse.StatusCode);
        Assert.Equal(new AuthProbeResponse(false, null, null, null), await anonymousResponse.Content.ReadFromJsonAsync<AuthProbeResponse>());
    }

    [Fact]
    public async Task DatabaseUnavailable_WithoutCookie_StillReturns401()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/test-auth/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
