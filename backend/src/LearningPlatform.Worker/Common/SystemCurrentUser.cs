using LearningPlatform.Application.Common.Abstractions;

namespace LearningPlatform.Worker.Common;

/// <summary>
/// Background jobs run without a user; audit columns record <c>null</c> as the actor.
/// </summary>
public sealed class SystemCurrentUser : ICurrentUser
{
    public Guid? UserId => null;

    public Guid? SessionId => null;

    public string? Role => null;

    public bool IsAuthenticated => false;
}
