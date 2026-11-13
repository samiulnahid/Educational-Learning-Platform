namespace LearningPlatform.Application.Identity.Authentication;

/// <summary>
/// Writes sessions (security-zone §5.3). Changes are staged in the current unit of work and saved by
/// the caller's <c>ITransactionRunner</c>, together with the audit event that describes them.
/// </summary>
public interface ISessionStore
{
    /// <summary>
    /// Stages a new session for the user. The session records the SHA-256 of the user's current
    /// security stamp (including a change made earlier in the same unit of work), so a later stamp
    /// change invalidates it. Returns the session id (the <c>sid</c> claim).
    /// </summary>
    Task<Guid> CreateAsync(NewSession session, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes an active session (row locked) and consumes its remaining refresh tokens, so the whole token
    /// family is dead. Returns <c>false</c> when it does not exist, has expired, or was already revoked (the
    /// first revocation's time and reason are kept). Must run inside <c>ITransactionRunner</c>.
    /// </summary>
    Task<bool> RevokeAsync(Guid sessionId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes those of the given sessions that are still active and consumes their refresh tokens (S1.8). The rows
    /// are locked in the database's id order (PostgreSQL <c>uuid</c> order, as every bulk revocation; never .NET's
    /// <see cref="Guid"/> order, which differs), so two requests that each end several sessions cannot deadlock with
    /// each other or with revoke-others, password changes, status changes or administrator revocations. Unknown,
    /// expired and already revoked sessions are skipped. Returns the sessions actually revoked, with their owners.
    /// Must run inside <c>ITransactionRunner</c>.
    /// </summary>
    Task<IReadOnlyList<SessionOwner>> RevokeManyAsync(
        IReadOnlyCollection<Guid> sessionIds,
        string reason,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes every active session of the user (rows locked in id order) and consumes every remaining
    /// refresh token of all the user's sessions, so no token family survives. Returns the number of sessions
    /// revoked. Lock the user's row first (lock order: user, then sessions). Must run inside <c>ITransactionRunner</c>.
    /// </summary>
    Task<int> RevokeAllForUserAsync(Guid userId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes the session (row locked) and consumes its refresh tokens only if it belongs to
    /// <paramref name="userId"/> and is still active; otherwise changes nothing and returns <c>false</c>, so a
    /// caller can never end another user's session (S1.6a). Must run inside <c>ITransactionRunner</c>.
    /// </summary>
    Task<bool> RevokeOwnedAsync(Guid userId, Guid sessionId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Revokes every active session of the user except <paramref name="keepSessionId"/> (rows locked in id
    /// order, as <see cref="RevokeAllForUserAsync"/> does) and consumes their refresh tokens. Returns the number
    /// of sessions revoked. Must run inside <c>ITransactionRunner</c>.
    /// </summary>
    Task<int> RevokeOthersAsync(Guid userId, Guid keepSessionId, string reason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks the user's active session rows (in id order, like every bulk revocation) until the current transaction
    /// ends and reports whether <paramref name="sessionId"/> is one of them and still active (S1.6c). Taken after the
    /// user's row (lock order: user, then sessions). Must run inside <c>ITransactionRunner</c>.
    /// </summary>
    Task<bool> LockActiveAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stages a new refresh token for the session (256 random bits; only its SHA-256 is stored) and
    /// returns the token value for the <c>lp_rt</c> cookie. The value is never logged or returned in a body.
    /// </summary>
    Task<string> AddRefreshTokenAsync(Guid sessionId, DateTimeOffset expiresAt, CancellationToken cancellationToken = default);

    /// <summary>The session (and its user) a presented refresh token belongs to, in any state, or <c>null</c>.</summary>
    Task<SessionOwner?> FindSessionByRefreshTokenAsync(string? refreshToken, CancellationToken cancellationToken = default);
}

public sealed record SessionOwner(Guid SessionId, Guid UserId);

/// <param name="ExpiresAt">Sliding expiry of the session (14 days from sign-in, D15).</param>
/// <param name="MfaVerified">
/// The second factor was verified (S2.5): set by a completed two-factor sign-in, or carried over to a replacement
/// session of a user who already proved it. Every SuperAdmin session needs it.
/// </param>
public sealed record NewSession(Guid UserId, DateTimeOffset ExpiresAt, string? IpAddress, string? UserAgent, bool MfaVerified = false);
