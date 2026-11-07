using LearningPlatform.Domain.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;

namespace LearningPlatform.API.Common.Security.Authorization;

/// <summary>Names of the role policies (security-zone §7).</summary>
public static class AuthorizationPolicies
{
    public const string SuperAdminOnly = "SuperAdminOnly";

    /// <summary>SuperAdmin or AcademicAdmin.</summary>
    public const string Staff = "Staff";

    public const string MarketingOnly = "MarketingOnly";

    public const string StudentOnly = "StudentOnly";
}

/// <summary>
/// Secure by default (security-zone §7):
/// <list type="bullet">
/// <item>The <b>fallback policy</b> requires an authenticated user for every endpoint without its own
/// authorization metadata. Only endpoints marked <c>[AllowAnonymous]</c> / <c>AllowAnonymous()</c> are
/// public; the explicit list is enforced by a test (<c>AnonymousEndpointAllowlistTests</c>).</item>
/// <item>A request that matches <b>no endpoint</b> passes authorization, so it keeps its normal 404
/// (approved decision D-12). It cannot reach any handler.</item>
/// <item>Role policies use the token's <c>role</c> claim. Permission policies
/// (<see cref="RequirePermissionAttribute"/>) use the code-defined catalog (S1.3f).</item>
/// </list>
/// </summary>
public static class AuthorizationSetup
{
    public static IServiceCollection AddApiAuthorization(this IServiceCollection services)
    {
        services.AddSingleton<IAuthorizationHandler, AuthenticatedUserOrUnmatchedRouteHandler>();
        services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();
        services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
                .AddRequirements(new AuthenticatedUserOrUnmatchedRouteRequirement())
                .Build())
            .AddPolicy(AuthorizationPolicies.SuperAdminOnly, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(SystemRoles.SuperAdmin))
            .AddPolicy(AuthorizationPolicies.Staff, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(SystemRoles.SuperAdmin, SystemRoles.AcademicAdmin))
            .AddPolicy(AuthorizationPolicies.MarketingOnly, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(SystemRoles.Marketing))
            .AddPolicy(AuthorizationPolicies.StudentOnly, policy => policy
                .RequireAuthenticatedUser()
                .RequireRole(SystemRoles.Student));

        return services;
    }
}

/// <summary>The fallback requirement: an authenticated user, or a request no endpoint matched.</summary>
public sealed class AuthenticatedUserOrUnmatchedRouteRequirement : IAuthorizationRequirement;

public sealed class AuthenticatedUserOrUnmatchedRouteHandler : AuthorizationHandler<AuthenticatedUserOrUnmatchedRouteRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        AuthenticatedUserOrUnmatchedRouteRequirement requirement)
    {
        var authenticated = context.User.Identity?.IsAuthenticated == true;
        var unmatchedRoute = context.Resource is HttpContext httpContext && httpContext.GetEndpoint() is null;

        if (authenticated || unmatchedRoute)
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
