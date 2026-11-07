using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// Real users and sessions in a test database, created through the production services (Identity's
/// <c>UserManager</c>, <see cref="ISessionStore"/>, <see cref="ITransactionRunner"/>), plus an access
/// token for them. Sign-in itself arrives in S1.3d.
/// </summary>
public static class TestSessions
{
    public sealed record SignedIn(Guid UserId, Guid SessionId, string Role, string AccessToken)
    {
        public string Cookie => $"{AuthCookieNames.AccessToken}={AccessToken}";
    }

    /// <summary>A new user with <paramref name="role"/> and one session.</summary>
    public static async Task<SignedIn> CreateAsync(WebApplicationFactory<Program> factory, string role = SystemRoles.SuperAdmin)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var roleId = SystemRoles.All.Single(r => r.Name == role).Id;
        var user = new ApplicationUser($"session-{Guid.NewGuid():N}@example.com", "Session Test", roleId, null);

        await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async _ =>
        {
            var created = await userManager.CreateAsync(user);
            if (!created.Succeeded)
            {
                throw new InvalidOperationException("Test user could not be created: " + string.Join(", ", created.Errors.Select(e => e.Code)));
            }
        });

        return await AddSessionAsync(factory, user.Id, role);
    }

    /// <summary>Another session for an existing user.</summary>
    public static async Task<SignedIn> AddSessionAsync(WebApplicationFactory<Program> factory, Guid userId, string role)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var now = scope.ServiceProvider.GetRequiredService<TimeProvider>().GetUtcNow();
        var sessions = scope.ServiceProvider.GetRequiredService<ISessionStore>();
        var sessionId = await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(token =>
            sessions.CreateAsync(new NewSession(userId, now.AddDays(14), "203.0.113.10", "IntegrationTests/1.0"), token));

        return new SignedIn(userId, sessionId, role, Token(factory, userId, sessionId, role));
    }

    /// <summary>An access token from the production issuer for any user, session and role.</summary>
    public static string Token(WebApplicationFactory<Program> factory, Guid userId, Guid sessionId, string role) =>
        factory.Services.GetRequiredService<IAccessTokenIssuer>()
            .Issue(new AccessTokenSubject(userId, sessionId, role, AuthenticationMethods.Password))
            .Value;

    /// <summary>Revokes a session in its own committed transaction.</summary>
    public static async Task<bool> RevokeAsync(WebApplicationFactory<Program> factory, Guid sessionId, string reason = "test_revocation")
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var sessions = scope.ServiceProvider.GetRequiredService<ISessionStore>();
        return await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(token =>
            sessions.RevokeAsync(sessionId, reason, token));
    }
}
