using System.Text;
using LearningPlatform.Domain.Notification;

namespace LearningPlatform.Application.Notification;

/// <summary>
/// Protects the account token of an outbox message (G1-1, G1-9): a versioned envelope bound to the message kind, the
/// recipient and an expiry, encrypted with a purpose-bound Data Protection protector. Implemented in Infrastructure.
/// </summary>
public interface IAccountTokenPayloadProtector
{
    /// <summary>
    /// Protects <paramref name="token"/> for <paramref name="recipientUserId"/> until <paramref name="notAfter"/>.
    /// Throws <see cref="ArgumentException"/> (never containing the token) for a malformed token, an empty recipient or
    /// an expiry that is not in the future.
    /// </summary>
    byte[] Protect(OutboxMessageKind kind, Guid recipientUserId, string token, DateTimeOffset notAfter);

    /// <summary>
    /// Opens a payload for <paramref name="expectedRecipientUserId"/>. Never throws for a bad payload: anything tampered,
    /// malformed, of another purpose, kind, recipient or envelope version is <see cref="TokenPayloadResult.Invalid"/>,
    /// and a payload past its expiry is <see cref="TokenPayloadResult.Expired"/>. No detail of the failure is exposed.
    /// </summary>
    TokenPayloadResult Unprotect(OutboxMessageKind kind, Guid expectedRecipientUserId, byte[] payload);
}

/// <summary>The outcome of opening a protected payload; only <see cref="Valid"/> carries the token.</summary>
public abstract record TokenPayloadResult
{
    private TokenPayloadResult()
    {
    }

    public static TokenPayloadResult Expired { get; } = new ExpiredResult();

    public static TokenPayloadResult Invalid { get; } = new InvalidResult();

    /// <summary>The payload opened: <see cref="Token"/> is the raw token, which <see cref="ToString"/> never shows.</summary>
    public sealed record Valid(string Token) : TokenPayloadResult
    {
        protected override bool PrintMembers(StringBuilder builder)
        {
            builder.Append("Token = [redacted]");
            return true;
        }
    }

    private sealed record ExpiredResult : TokenPayloadResult;

    private sealed record InvalidResult : TokenPayloadResult;
}
