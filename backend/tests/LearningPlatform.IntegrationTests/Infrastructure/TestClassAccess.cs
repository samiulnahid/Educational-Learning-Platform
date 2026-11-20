using System.Security.Claims;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// Test data and probes for the real class scope (S4.2), against DISPOSABLE databases only. Until S4.3 provides the
/// management API, class access is test data written by SQL.
/// </summary>
public static class TestClassAccess
{
    /// <summary>Assigns <paramref name="classIds"/> to an AcademicAdmin or Marketing account (<c>user_class_access</c>).</summary>
    public static void Assign(TestDatabase db, TestSessions.SignedIn account, Guid grantedBy, params Guid[] classIds)
    {
        var roleId = SystemRoles.All.Single(role => role.Name == account.Role).Id;
        foreach (var classId in classIds)
        {
            db.Execute(
                "INSERT INTO identity.user_class_access (user_id, role_id, class_id, granted_by, granted_at) " +
                $"VALUES ('{account.UserId}', '{roleId}', '{classId}', '{grantedBy}', now())");
        }
    }

    /// <summary>Approves <paramref name="classIds"/> for a Student account (<c>student_class_access</c>).</summary>
    public static void Approve(TestDatabase db, Guid studentUserId, Guid approvedBy, params Guid[] classIds)
    {
        foreach (var classId in classIds)
        {
            db.Execute(
                "INSERT INTO identity.student_class_access (student_user_id, class_id, status, approved_by, approved_at) " +
                $"VALUES ('{studentUserId}', '{classId}', 'Approved', '{approvedBy}', now() - interval '1 minute')");
        }
    }

    /// <summary>Revokes approved access (the row stays, as in production).</summary>
    public static void Revoke(TestDatabase db, Guid studentUserId, Guid revokedBy, Guid classId) => db.Execute(
        $"UPDATE identity.student_class_access SET status = 'Revoked', revoked_by = '{revokedBy}', revoked_at = now() " +
        $"WHERE student_user_id = '{studentUserId}' AND class_id = '{classId}'");

    /// <summary>Confirms the account's email, as invitation acceptance does.</summary>
    public static void ConfirmEmail(TestDatabase db, Guid userId) =>
        db.Execute($"UPDATE identity.users SET email_confirmed = true WHERE id = '{userId}'");

    /// <summary>
    /// The class scope the real service computes for a REAL session, exactly as in a request: the production session
    /// validator checks the session against the database and builds the profile, and the registered
    /// <see cref="IClassAccessService"/> reads it through the production <see cref="ICurrentUserProfile"/>. Fails the
    /// test if the session is not valid.
    /// </summary>
    public static async Task<ClassScope> ScopeOfAsync(WebApplicationFactory<Program> factory, TestSessions.SignedIn session)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var validation = await scope.ServiceProvider.GetRequiredService<ISessionValidator>()
            .ValidateAsync(session.UserId, session.SessionId, session.Role);
        Assert.Equal(SessionValidationResult.Valid, validation.Result);

        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var claims = new[]
        {
            new Claim(AccessTokenClaims.Subject, session.UserId.ToString()),
            new Claim(AccessTokenClaims.SessionId, session.SessionId.ToString()),
            new Claim(AccessTokenClaims.Role, session.Role),
        };
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "s4.2-session")),
            RequestServices = scope.ServiceProvider,
        };
        context.Items[SessionCheck.ProfileItemKey] = validation.Profile;
        accessor.HttpContext = context;
        try
        {
            Assert.Equal(session.UserId, scope.ServiceProvider.GetRequiredService<ICurrentUserProfile>().Profile?.UserId);
            return await scope.ServiceProvider.GetRequiredService<IClassAccessService>().GetScopeAsync();
        }
        finally
        {
            accessor.HttpContext = null;
        }
    }
}
