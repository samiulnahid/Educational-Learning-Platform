namespace LearningPlatform.Application.Common.Abstractions;

/// <summary>
/// The user on whose behalf the current operation runs. Every value is null for anonymous
/// requests and background jobs. The values come from a validated access token, never from
/// client-supplied data.
/// </summary>
public interface ICurrentUser
{
    Guid? UserId { get; }

    /// <summary>The signed-in session (<c>sid</c> claim).</summary>
    Guid? SessionId { get; }

    /// <summary>The user's role name (<c>role</c> claim), one of <c>SystemRoles</c>.</summary>
    string? Role { get; }

    bool IsAuthenticated { get; }
}
