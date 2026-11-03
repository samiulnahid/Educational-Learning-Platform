namespace LearningPlatform.Application.Common.Abstractions;

/// <summary>
/// The user on whose behalf the current operation runs. <see cref="UserId"/> is null for
/// anonymous requests and background jobs.
/// </summary>
public interface ICurrentUser
{
    Guid? UserId { get; }

    bool IsAuthenticated { get; }
}
