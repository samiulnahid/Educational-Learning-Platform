using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.AccountTokens;

/// <summary>
/// One-time account tokens (password reset, invitation; email verification reserved) — security-zone
/// §5.4. Values are 256-bit random, base64url; only their SHA-256 is stored. Must run inside a transaction
/// (<c>ITransactionRunner</c>); audit events are recorded by the use case in the same transaction, and the
/// email is sent only after that transaction has committed.
/// </summary>
public interface IAccountTokenStore
{
    /// <summary>
    /// Issues a token for the user and purpose. The user's row is locked first, so concurrent issues for one
    /// user serialize; every still-valid unconsumed token of the same user and purpose is superseded (its
    /// <c>consumed_at</c> set, approved Option A), so only the newest token works.
    /// </summary>
    Task<IssuedAccountToken> IssueAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken = default);

    /// <summary>
    /// Consumes a token atomically: it must exist, have exactly this purpose, be unconsumed and unexpired
    /// (<c>TimeProvider</c>). Exactly one concurrent caller can succeed. Returns its user, or <c>null</c>
    /// (unknown, malformed, wrong purpose, expired, used or superseded: never distinguished). Roll the
    /// transaction back to make the token usable again.
    /// </summary>
    Task<Guid?> ConsumeAsync(string? token, AccountTokenPurpose purpose, CancellationToken cancellationToken = default);

    /// <summary>
    /// Supersedes every unconsumed, unexpired token of the user, for every purpose (<c>consumed_at</c> set, approved
    /// Option A), so no outstanding reset or invitation link works afterwards (S1.5b). The caller holds the user's
    /// row lock. Returns how many tokens were superseded. Must run inside <c>ITransactionRunner</c>.
    /// </summary>
    Task<int> SupersedeAllAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Supersedes the user's unconsumed, unexpired tokens of one purpose (S1.6c: password-reset links after a password
    /// change). The caller holds the user's row lock. Returns how many were superseded.
    /// </summary>
    Task<int> SupersedeAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken = default);
}

/// <summary>A newly issued token. The value goes only into the email link; <see cref="ToString"/> hides it.</summary>
/// <param name="SupersededCount">How many earlier tokens of the same purpose this one replaced (for the audit event).</param>
public sealed record IssuedAccountToken(string Value, DateTimeOffset ExpiresAt, int SupersededCount)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Value = [redacted], ExpiresAt = ").Append(ExpiresAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture))
            .Append(", SupersededCount = ").Append(SupersededCount);
        return true;
    }
}

/// <summary>Token lifetimes (approved: password reset 60 minutes, invitation 7 days, email verification 24 hours, reserved).</summary>
public sealed record AccountTokenSettings(TimeSpan PasswordReset, TimeSpan Invitation, TimeSpan EmailVerification)
{
    public TimeSpan LifetimeOf(AccountTokenPurpose purpose) => purpose switch
    {
        AccountTokenPurpose.PasswordReset => PasswordReset,
        AccountTokenPurpose.Invitation => Invitation,
        AccountTokenPurpose.EmailVerification => EmailVerification,
        _ => throw new ArgumentOutOfRangeException(nameof(purpose), purpose, "Unknown token purpose."),
    };
}
