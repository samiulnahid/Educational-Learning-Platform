using System.Buffers.Binary;
using System.Security.Cryptography;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Notification;
using LearningPlatform.Domain.Notification;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;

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
/// opened as another. Opening fails closed: an envelope that does not parse exactly is Invalid, a payload past its
/// expiry is Expired, a payload that does not decrypt is classified as below (never Valid), and no detail (no
/// exception text, no bytes, no key id, no token) is ever exposed. Plaintext buffers are cleared after use (best
/// effort: the token string itself cannot be cleared). The token format is Identity's, checked through
/// <see cref="IAccountTokenFormat"/> (module boundary: Notification never uses Identity's internals).
/// <para>
/// <b>Classifying a decryption failure (L1; backend-architecture.md §8.1.9).</b> Only when <c>Unprotect</c> fails, the
/// failure is classified through the public key-management API (<see cref="IKeyManager"/>, <see cref="IKey"/>) and the
/// payload's documented 20-byte header: a 32-bit version magic <c>09 F0 C9 F0</c> followed by the 16-byte key id.
/// Reading those 16 bytes as a .NET <see cref="Guid"/> (<c>new Guid(ReadOnlySpan&lt;byte&gt;)</c>) is a <b>tested
/// framework compatibility assumption</b> (verified against real payloads on .NET 10.0.14 by the version-pinning test),
/// not a contract Microsoft guarantees; the mapping is also re-checked at run time on a fresh probe payload before any
/// failure is called Invalid. Rules, in order:
/// <list type="number">
/// <item>The key ring cannot be read, or is empty: <see cref="TokenPayloadResult.KeyRingUnavailable"/>.</item>
/// <item>The header is too short, has another magic, or its key id matches no key or more than one:
/// <see cref="TokenPayloadResult.KeyUnavailable"/>. An unmatched key id is never taken as proof of tampering.</item>
/// <item>The matched key is revoked, or its descriptor or encryptor cannot be created (for example its certificate is
/// not configured): <see cref="TokenPayloadResult.KeyUnavailable"/>.</item>
/// <item>The key is usable: one retry. If it also fails, a probe protects and unprotects a fixed non-secret value under
/// <see cref="ProbePurpose"/>: a failing probe is <see cref="TokenPayloadResult.KeyRingUnavailable"/>; a probe whose key id
/// cannot be read and matched in the ring (the mapping no longer holds) is <see cref="TokenPayloadResult.KeyUnavailable"/>;
/// only a working probe makes the failure <see cref="TokenPayloadResult.Invalid"/>.</item>
/// </list>
/// No exception message is parsed, no private framework type is used, and no key id is logged or returned. This class
/// never deletes or changes a payload; whatever the outcome, the caller keeps it until its own expiry (D1).
/// </para>
/// </summary>
internal sealed class DataProtectionAccountTokenPayloadProtector(
    IDataProtectionProvider dataProtection,
    IKeyManager keyManager,
    IAccountTokenFormat tokenFormat,
    TimeProvider timeProvider) : IAccountTokenPayloadProtector
{
    /// <summary>The Data Protection purpose of outbox account-token payloads; the kind is added as a sub-purpose.</summary>
    public const string Purpose = "LearningPlatform.Notification.AccountTokenPayload.v1";

    /// <summary>The purpose of the key-ring probe used only while classifying a failure; it never protects a secret.</summary>
    public const string ProbePurpose = "LearningPlatform.Notification.AccountTokenPayload.KeyRingProbe.v1";

    /// <summary>The documented Data Protection payload header: a 32-bit version magic, then the 16-byte key id.</summary>
    public const uint DataProtectionMagicHeader = 0x09F0C9F0;
    public const int DataProtectionHeaderLength = 20;

    public const byte EnvelopeVersion = 1;
    public const int EnvelopeLength = 68;
    private const int TokenLength = 43;
    private const int ExpiryOffset = 1;
    private const int RecipientOffset = 9;
    private const int TokenOffset = 25;

    private static readonly byte[] ProbeValue = "LearningPlatform key-ring probe"u8.ToArray();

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

        var protector = ProtectorFor(kind);
        var (envelope, _) = TryUnprotect(protector, payload);
        if (envelope is null)
        {
            var keyFailure = ClassifyKey(payload);
            if (keyFailure is not null)
            {
                return keyFailure;
            }

            // The payload's key is present and usable: one retry (a transient failure, a key ring refreshed meanwhile).
            (envelope, var failure) = TryUnprotect(protector, payload);
            if (envelope is null)
            {
                return failure == UnprotectFailure.Cryptographic ? ClassifyPersistentFailure() : TokenPayloadResult.KeyRingUnavailable;
            }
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

    private static (byte[]? Envelope, UnprotectFailure Failure) TryUnprotect(IDataProtector protector, byte[] payload)
    {
        try
        {
            return (protector.Unprotect(payload), UnprotectFailure.None);
        }
        catch (CryptographicException)
        {
            return (null, UnprotectFailure.Cryptographic);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Not expected (Data Protection wraps its failures), but never let it escape or call the payload invalid.
            return (null, UnprotectFailure.Other);
        }
    }

    /// <summary>Null when the payload's key is present, unique and usable; otherwise the detail-free unavailable outcome.</summary>
    private TokenPayloadResult? ClassifyKey(byte[] payload)
    {
        IReadOnlyCollection<IKey> keys;
        try
        {
            keys = keyManager.GetAllKeys();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return TokenPayloadResult.KeyRingUnavailable;
        }

        if (keys.Count == 0)
        {
            return TokenPayloadResult.KeyRingUnavailable;
        }

        if (!TryReadKeyId(payload, out var keyId))
        {
            return TokenPayloadResult.KeyUnavailable;
        }

        var matches = keys.Where(key => key.KeyId == keyId).Take(2).ToList();
        if (matches.Count != 1 || matches[0].IsRevoked || !IsUsable(matches[0]))
        {
            return TokenPayloadResult.KeyUnavailable;
        }

        return null;
    }

    /// <summary>
    /// After a usable key failed twice: Invalid only if the key ring works now and the key-id mapping still holds on a
    /// fresh payload of this runtime; otherwise one of the unavailable outcomes.
    /// </summary>
    private TokenPayloadResult ClassifyPersistentFailure()
    {
        byte[] probe;
        try
        {
            var probeProtector = dataProtection.CreateProtector(ProbePurpose);
            probe = probeProtector.Protect(ProbeValue);
            if (!probeProtector.Unprotect(probe).AsSpan().SequenceEqual(ProbeValue))
            {
                return TokenPayloadResult.KeyRingUnavailable;
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return TokenPayloadResult.KeyRingUnavailable;
        }

        if (!TryReadKeyId(probe, out var probeKeyId))
        {
            return TokenPayloadResult.KeyUnavailable;
        }

        try
        {
            return keyManager.GetAllKeys().Count(key => key.KeyId == probeKeyId) == 1
                ? TokenPayloadResult.Invalid
                : TokenPayloadResult.KeyUnavailable;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return TokenPayloadResult.KeyRingUnavailable;
        }
    }

    /// <summary>
    /// Reads the key id from the documented header. The 16 bytes are read in .NET's <see cref="Guid"/> byte layout: a
    /// tested compatibility assumption for .NET 10.0.14 (see the class remarks), not a documented framework contract.
    /// </summary>
    private static bool TryReadKeyId(byte[] payload, out Guid keyId)
    {
        keyId = Guid.Empty;
        if (payload.Length <= DataProtectionHeaderLength
            || BinaryPrimitives.ReadUInt32BigEndian(payload.AsSpan(0, 4)) != DataProtectionMagicHeader)
        {
            return false;
        }

        keyId = new Guid(payload.AsSpan(4, 16));
        return keyId != Guid.Empty;
    }

    /// <summary>
    /// A key can decrypt here only if its descriptor (decrypted with a configured certificate) and an encryptor can be
    /// created. The encryptor is owned and cached by the key (repeated calls return the same instance), so it is never
    /// disposed here.
    /// </summary>
    private static bool IsUsable(IKey key)
    {
        try
        {
            _ = key.Descriptor;
            return key.CreateEncryptor() is not null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return false;
        }
    }

    private enum UnprotectFailure
    {
        None,
        Cryptographic,
        Other,
    }
}
