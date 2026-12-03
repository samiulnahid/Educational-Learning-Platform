using System.Runtime.CompilerServices;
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
    /// Opens a payload for <paramref name="expectedRecipientUserId"/>. Never throws for a bad payload, and no detail of a
    /// failure is exposed (G1-9, L1):
    /// <list type="bullet">
    /// <item><see cref="TokenPayloadResult.Invalid"/>: the payload decrypted but its envelope is of another recipient,
    /// version or layout, or it did not decrypt although its key was positively identified, confirmed usable, a single
    /// retry failed and the key ring itself works (tampered, another purpose or kind). Also an unknown kind, an empty
    /// recipient or an empty payload.</item>
    /// <item><see cref="TokenPayloadResult.Expired"/>: a valid envelope past its expiry.</item>
    /// <item><see cref="TokenPayloadResult.KeyRingUnavailable"/>: the key ring could not be read or cannot protect and
    /// unprotect at all (store outage, empty ring, no usable default key). A condition of this host, not of the
    /// payload.</item>
    /// <item><see cref="TokenPayloadResult.KeyUnavailable"/>: the payload's key is absent, revoked or unusable here (for
    /// example its certificate is not configured), or the payload's key cannot be identified safely.</item>
    /// </list>
    /// Only <see cref="TokenPayloadResult.Valid"/> and <see cref="TokenPayloadResult.Expired"/> are final for the payload;
    /// none of the failures justifies discarding it before its own expiry (D1).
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

    /// <summary>The key ring could not be used at all; a condition of the host, not of the payload. Carries no detail.</summary>
    public static TokenPayloadResult KeyRingUnavailable { get; } = new KeyRingUnavailableResult();

    /// <summary>The payload's key is absent, revoked, unusable or unidentifiable here. Carries no key id or other detail.</summary>
    public static TokenPayloadResult KeyUnavailable { get; } = new KeyUnavailableResult();

    /// <summary>
    /// The payload opened: <see cref="Token"/> is the raw token, which <see cref="ToString"/> never shows. Equality is
    /// intentionally by reference and the hash code is identity-based (G1 finding L2): the secret token is never read,
    /// compared or hashed by equality, so two results are never interchangeable by value. Compare <see cref="Token"/>
    /// explicitly where a test needs to.
    /// </summary>
    public sealed record Valid(string Token) : TokenPayloadResult
    {
        // The compiler-generated Equals(object), Equals(TokenPayloadResult?), == and != all route to this method.
        public bool Equals(Valid? other) => ReferenceEquals(this, other);

        public override int GetHashCode() => RuntimeHelpers.GetHashCode(this);

        protected override bool PrintMembers(StringBuilder builder)
        {
            builder.Append("Token = [redacted]");
            return true;
        }
    }

    private sealed record ExpiredResult : TokenPayloadResult;

    private sealed record InvalidResult : TokenPayloadResult;

    private sealed record KeyRingUnavailableResult : TokenPayloadResult;

    private sealed record KeyUnavailableResult : TokenPayloadResult;
}
