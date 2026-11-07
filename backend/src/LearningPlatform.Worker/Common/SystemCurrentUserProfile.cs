using LearningPlatform.Application.Identity.Authentication;

namespace LearningPlatform.Worker.Common;

/// <summary>Background jobs run without a signed-in user, so there is no profile.</summary>
public sealed class SystemCurrentUserProfile : ICurrentUserProfile
{
    public CurrentUserProfile? Profile => null;
}
