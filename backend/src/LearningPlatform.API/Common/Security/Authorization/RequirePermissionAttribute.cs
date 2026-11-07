using LearningPlatform.Application.Identity.Authorization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace LearningPlatform.API.Common.Security.Authorization;

/// <summary>
/// Requires a permission from the code-defined catalog (approved decision D-2), e.g.
/// <c>[RequirePermission(Permissions.UsersRead)]</c>. Checked on the server for every request from the
/// session's role (which is itself checked against PostgreSQL, S1.3c): SuperAdmin holds every permission,
/// other roles only what they have been granted (none before S2). A missing permission is
/// <c>403 auth.forbidden</c>; no session is <c>401</c>. An unknown permission code fails at startup.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
public sealed class RequirePermissionAttribute : AuthorizeAttribute
{
    public const string PolicyPrefix = "permission:";

    public RequirePermissionAttribute(string permission)
    {
        if (!Permissions.All.Contains(permission, StringComparer.Ordinal))
        {
            throw new ArgumentException($"'{permission}' is not in the permission catalog.", nameof(permission));
        }

        Permission = permission;
        Policy = PolicyPrefix + permission;
    }

    public string Permission { get; }
}

/// <summary>The permission a request must hold.</summary>
public sealed record PermissionRequirement(string Permission) : IAuthorizationRequirement;

/// <summary>Grants the requirement when the session's role holds the permission (<see cref="RolePermissions"/>).</summary>
public sealed class PermissionAuthorizationHandler : AuthorizationHandler<PermissionRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        var role = context.User.Identity?.IsAuthenticated == true
            ? context.User.FindFirst(Authentication.AccessTokenClaims.Role)?.Value
            : null;

        if (role is not null && RolePermissions.For(role).Contains(requirement.Permission, StringComparer.Ordinal))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Builds <c>permission:&lt;code&gt;</c> policies on demand (authenticated session + the permission); every
/// other policy, including the fallback and the role policies, comes from the configured options.
/// </summary>
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
{
    public override async Task<AuthorizationPolicy?> GetPolicyAsync(string policyName)
    {
        if (policyName.StartsWith(RequirePermissionAttribute.PolicyPrefix, StringComparison.Ordinal))
        {
            var permission = policyName[RequirePermissionAttribute.PolicyPrefix.Length..];
            return Permissions.All.Contains(permission, StringComparer.Ordinal)
                ? new AuthorizationPolicyBuilder(JwtBearerDefaults.AuthenticationScheme)
                    .RequireAuthenticatedUser()
                    .AddRequirements(new PermissionRequirement(permission))
                    .Build()
                : null;
        }

        return await base.GetPolicyAsync(policyName);
    }
}
