using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Common;

namespace LearningPlatform.Application.Identity.Me.GetCurrentUser;

/// <summary>
/// <c>GET /api/v1/me</c> (S1.3f): the signed-in user from the request's validated session (no client
/// input), with the permissions of the current rules and the effective language (preference, else the
/// platform default). Reads no further data: the profile comes from the session check's query.
/// </summary>
public sealed class GetCurrentUserHandler(ICurrentUserProfile currentUser, ILocalizationSettingsReader localization)
{
    public async Task<Result<CurrentUserView>> HandleAsync(CancellationToken cancellationToken = default)
    {
        if (currentUser.Profile is not { } profile)
        {
            return Error.Unauthorized(ErrorCodes.Unauthenticated, "Sign in to continue.");
        }

        var settings = await localization.GetAsync(cancellationToken);
        return new CurrentUserView(
            profile.UserId,
            profile.Email,
            profile.FullName,
            profile.Role,
            RolePermissions.For(profile.Role),
            profile.PreferredLanguageCode,
            profile.PreferredLanguageCode ?? settings.DefaultLanguage,
            profile.SessionId);
    }
}

/// <summary>The signed-in user's safe view (the access-token expiry is added by the API).</summary>
public sealed record CurrentUserView(
    Guid Id,
    string Email,
    string FullName,
    string Role,
    IReadOnlyList<string> Permissions,
    string? PreferredLanguage,
    string EffectiveLanguage,
    Guid SessionId);
