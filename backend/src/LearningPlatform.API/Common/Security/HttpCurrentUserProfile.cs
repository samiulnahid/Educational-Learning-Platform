using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Identity.Authentication;

namespace LearningPlatform.API.Common.Security;

/// <summary>
/// The profile captured by <see cref="SessionCheck"/> for this request, only while the request is
/// authenticated. It belongs to the token's own session; no client input selects it.
/// </summary>
public sealed class HttpCurrentUserProfile(IHttpContextAccessor httpContextAccessor) : ICurrentUserProfile
{
    public CurrentUserProfile? Profile
    {
        get
        {
            var context = httpContextAccessor.HttpContext;
            return context?.User.Identity?.IsAuthenticated == true
                ? context.Items[SessionCheck.ProfileItemKey] as CurrentUserProfile
                : null;
        }
    }
}
