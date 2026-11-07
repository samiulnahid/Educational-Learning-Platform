using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Common.Abstractions;

namespace LearningPlatform.API.Common.Security;

/// <summary>
/// Resolves the current user from the authenticated principal of the HTTP request. Claims are
/// not mapped to Microsoft's long claim types, so the JWT names (<c>sub</c>, <c>sid</c>,
/// <c>role</c>) are read directly. An unauthenticated principal yields only nulls.
/// </summary>
public sealed class HttpCurrentUser(IHttpContextAccessor httpContextAccessor) : ICurrentUser
{
    public Guid? UserId => ReadGuid(AccessTokenClaims.Subject);

    public Guid? SessionId => ReadGuid(AccessTokenClaims.SessionId);

    public string? Role => IsAuthenticated ? httpContextAccessor.HttpContext!.User.FindFirst(AccessTokenClaims.Role)?.Value : null;

    public bool IsAuthenticated => httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated ?? false;

    private Guid? ReadGuid(string claimType)
    {
        if (!IsAuthenticated)
        {
            return null;
        }

        var value = httpContextAccessor.HttpContext!.User.FindFirst(claimType)?.Value;
        return Guid.TryParse(value, out var id) ? id : null;
    }
}
