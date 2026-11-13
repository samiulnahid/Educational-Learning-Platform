namespace LearningPlatform.Application.Identity.Authentication;

/// <summary>
/// Checks, for every authenticated request, that the access token's session may still be used
/// (security-zone §5.3, approved decision D-13): PostgreSQL is authoritative and nothing is cached,
/// so a committed revocation takes effect on the next request.
/// </summary>
public interface ISessionValidator
{
    /// <param name="userId">The token's <c>sub</c>.</param>
    /// <param name="sessionId">The token's <c>sid</c>.</param>
    /// <param name="role">The token's <c>role</c>.</param>
    Task<SessionValidation> ValidateAsync(Guid userId, Guid sessionId, string role, CancellationToken cancellationToken = default);
}

/// <param name="Profile">The signed-in user's safe profile, read by the same query; only when valid.</param>
public sealed record SessionValidation(SessionValidationResult Result, CurrentUserProfile? Profile = null)
{
    public bool IsValid => Result == SessionValidationResult.Valid;
}

/// <summary>The outcome of a session check. Only <see cref="SessionValidationResult.Valid"/> allows the request.</summary>
public enum SessionValidationResult
{
    Valid,

    /// <summary>No such session, or it belongs to another user.</summary>
    NotFound,
    Revoked,
    Expired,

    /// <summary>The user's status no longer allows access, or the user was deleted.</summary>
    AccountInactive,

    /// <summary>The user's role differs from the token's role.</summary>
    RoleChanged,

    /// <summary>The user's security stamp differs from the one recorded at sign-in.</summary>
    SecurityStampChanged,

    /// <summary>
    /// A SuperAdmin session without a verified second factor, or the user's 2FA is no longer enabled (S2.5): sessions
    /// from before 2FA, or from a password alone, never work for SuperAdmin.
    /// </summary>
    TwoFactorRequired,
}
