namespace LearningPlatform.Application.Identity.Authentication;

/// <summary>
/// Refresh-token rotation (security-zone §5.3, approved S1.3e rules). Must run inside
/// <c>ITransactionRunner</c>. Order of work, so concurrent requests serialize on the session row and
/// never deadlock: find the token's session, lock the session row, then consume the token with one
/// conditional statement (only one request can win).
/// <list type="bullet">
/// <item><b>Won:</b> the session must be active, the user allowed and not deleted, and the security
/// stamp unchanged; then a new token is issued, linked from the consumed one, and the session's expiry
/// slides forward. Otherwise the session is revoked (stamp or account change) or left alone (expired).</item>
/// <item><b>Lost, token just consumed:</b> if it was consumed at most the grace period ago and is the
/// immediate predecessor of the current unconsumed token, the answer is "in progress" and nothing changes.</item>
/// <item><b>Lost, otherwise:</b> replay (outside the grace period, or an older token): the session is
/// revoked and every remaining token of the family is consumed.</item>
/// </list>
/// </summary>
public interface ISessionRefreshService
{
    Task<SessionRefreshResult> RefreshAsync(string? refreshToken, CancellationToken cancellationToken = default);
}

public enum SessionRefreshOutcome
{
    Rotated,

    /// <summary>The immediate predecessor of the current token, consumed within the grace period.</summary>
    InProgress,

    /// <summary>Missing, malformed, unknown, expired, or its session is expired, revoked or no longer valid.</summary>
    Invalid,

    /// <summary>Replay detected; the session was revoked by this request.</summary>
    ReuseDetected,
}

/// <param name="UserId">Known for every outcome except an unknown token.</param>
/// <param name="ReuseKind"><c>outside_grace</c> or <c>older_token</c>, for <see cref="SessionRefreshOutcome.ReuseDetected"/>.</param>
/// <param name="RefreshToken">The new token value (cookie only), for <see cref="SessionRefreshOutcome.Rotated"/>.</param>
public sealed record SessionRefreshResult(
    SessionRefreshOutcome Outcome,
    Guid? UserId = null,
    Guid? SessionId = null,
    string? Role = null,
    string? ReuseKind = null,
    string? RefreshToken = null,
    DateTimeOffset? ExpiresAt = null,
    bool MfaVerified = false)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Outcome = ").Append(Outcome).Append(", SessionId = ").Append(SessionId)
            .Append(", RefreshToken = ").Append(RefreshToken is null ? "(none)" : "[redacted]");
        return true;
    }
}
