using System.Buffers.Binary;
using System.Security.Cryptography;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Notification;
using LearningPlatform.Domain.Notification;
using Microsoft.AspNetCore.DataProtection;

namespace LearningPlatform.Infrastructure.Notification;

/// <summary>
/// <see cref="IAccountTokenPayloadProtector"/> over ASP.NET Core Data Protection (G1-1, G1-9; backend-architecture.md
/// §8.1). The protected plaintext is a fixed 68-byte envelope, version 1:
/// <list type="table">
/// <item><term>[0]</term><description>version, <c>0x01</c></description></item>
/// <item><term>[1..8]</term><description>the expiry (<c>notAfter</c>) as UTC ticks, big-endian <c>int64</c></description></item>
/// <item><term>[9..24]</term><description>the recipient's user id, 16 bytes in RFC 9562 network (big-endian) order</description></item>
/// <item><term>[25..67]</term><description>the account token: exactly 43 ASCII base64url characters</description></item>
/// </list>
/// The purpose is <see cref="Purpose"/> with the message kind as a sub-purpose, so a payload of one kind can never be
/// opened as another. Opening fails closed: anything that does not decrypt or parse exactly is Invalid, a payload past
/// its expiry is Expired, and no detail (no exception text, no bytes, no token) is ever exposed. Plaintext buffers are
/// cleared after use (best effort: the token string itself cannot be cleared). The token format is Identity's, checked
/// through <see cref="IAccountTokenFormat"/> (module boundary: Notification never uses Identity's internals).
/// </summary>
internal sealed class DataProtectionAccountTokenPayloadProtector(
    IDataProtectionProvider dataProtection,
    IAccountTokenFormat tokenFormat,
    TimeProvider timeProvider) : IAccountTokenPayloadProtector
{
    /// <summary>The Data Protection purpose of outbox account-token payloads; the kind is added as a sub-purpose.</summary>
    public const string Purpose = "LearningPlatform.Notification.AccountTokenPayload.v1";

    public const byte EnvelopeVersion = 1;
    public const int EnvelopeLength = 68;
    private const int TokenLength = 43;
    private const int ExpiryOffset = 1;
    private const int RecipientOffset = 9;
    private const int TokenOffset = 25;

    public byte[] Protect(OutboxMessageKind kind, Guid recipientUserId, string token, DateTimeOffset notAfter)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), "Unknown outbox message kind.");
        }

        if (recipientUserId == Guid.Empty)
        {
            throw new ArgumentException("A recipient is required.", nameof(recipientUserId));
        }

        // The account-token format (43 base64url characters for 32 random bytes); the message never contains the token.
        if (token is not { Length: TokenLength } || !tokenFormat.IsWellFormed(token))
        {
            throw new ArgumentException("The token is not an account token.", nameof(token));
        }

        if (notAfter <= timeProvider.GetUtcNow())
        {
            throw new ArgumentException("The token has already expired.", nameof(notAfter));
        }

        var envelope = new byte[EnvelopeLength];
        try
        {
            envelope[0] = EnvelopeVersion;
            BinaryPrimitives.WriteInt64BigEndian(envelope.AsSpan(ExpiryOffset, 8), notAfter.UtcTicks);
            if (!recipientUserId.TryWriteBytes(envelope.AsSpan(RecipientOffset, 16), bigEndian: true, out var written) || written != 16)
            {
                throw new InvalidOperationException("The recipient could not be encoded.");
            }

            for (var i = 0; i < TokenLength; i++)
            {
                envelope[TokenOffset + i] = (byte)token[i];
            }

            return ProtectorFor(kind).Protect(envelope);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(envelope);
        }
    }

    public TokenPayloadResult Unprotect(OutboxMessageKind kind, Guid expectedRecipientUserId, byte[] payload)
    {
        if (!Enum.IsDefined(kind) || expectedRecipientUserId == Guid.Empty || payload is not { Length: > 0 })
        {
            return TokenPayloadResult.Invalid;
        }

        byte[] envelope;
        try
        {
            envelope = ProtectorFor(kind).Unprotect(payload);
        }
        catch (CryptographicException)
        {
            // Tampered, another purpose or kind, an unknown or revoked key: never more than "invalid".
            return TokenPayloadResult.Invalid;
        }

        try
        {
            return Open(envelope, expectedRecipientUserId);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(envelope);
        }
    }

    private TokenPayloadResult Open(byte[] envelope, Guid expectedRecipientUserId)
    {
        if (envelope.Length != EnvelopeLength || envelope[0] != EnvelopeVersion)
        {
            return TokenPayloadResult.Invalid;
        }

        var ticks = BinaryPrimitives.ReadInt64BigEndian(envelope.AsSpan(ExpiryOffset, 8));
        if (ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks)
        {
            return TokenPayloadResult.Invalid;
        }

        var recipient = new Guid(envelope.AsSpan(RecipientOffset, 16), bigEndian: true);
        if (recipient != expectedRecipientUserId)
        {
            return TokenPayloadResult.Invalid;
        }

        var tokenBytes = envelope.AsSpan(TokenOffset, TokenLength);
        foreach (var b in tokenBytes)
        {
            if (!(char.IsAsciiLetterOrDigit((char)b) || b is (byte)'-' or (byte)'_'))
            {
                return TokenPayloadResult.Invalid;
            }
        }

        var token = string.Create(TokenLength, envelope, static (chars, source) =>
        {
            for (var i = 0; i < TokenLength; i++)
            {
                chars[i] = (char)source[TokenOffset + i];
            }
        });
        if (!tokenFormat.IsWellFormed(token))
        {
            return TokenPayloadResult.Invalid;
        }

        var notAfter = new DateTimeOffset(ticks, TimeSpan.Zero);
        return timeProvider.GetUtcNow() >= notAfter ? TokenPayloadResult.Expired : new TokenPayloadResult.Valid(token);
    }

    private IDataProtector ProtectorFor(OutboxMessageKind kind) => dataProtection.CreateProtector(Purpose, kind.ToString());
}
