using System.Buffers.Text;
using System.Security.Cryptography;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Notification;
using LearningPlatform.Domain.Notification;
using LearningPlatform.Infrastructure;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Notification;

/// <summary>Own container: these tests clear, edit and take the key ring offline.</summary>
public sealed class PayloadClassificationApiFactory : ContainersApiFactory;

/// <summary>
/// G1 L1 (backend-architecture.md §8.1.2): how a payload that does not decrypt is classified, against a disposable
/// PostgreSQL key store (Testcontainers) and temporary certificates only. A configuration or key-ring problem must never
/// be reported as Invalid; Invalid needs a positively identified, usable key, a failed retry and a working key ring. The
/// protector never changes a payload, whatever the outcome (D1: nothing is purged on a decryption failure).
/// </summary>
public sealed class AccountTokenPayloadClassificationTests(PayloadClassificationApiFactory factory) : IClassFixture<PayloadClassificationApiFactory>
{
    private const OutboxMessageKind Kind = OutboxMessageKind.PasswordReset;
    private const string KeysTable = "platform.data_protection_keys";

    private static readonly TestCertificate CertificateA = NewCertificate();
    private static readonly TestCertificate CertificateB = NewCertificate();
    private static readonly TestCertificate CertificateC = NewCertificate();

    private readonly TestDatabase _db = new(factory.PostgresConnectionString);
    private readonly Guid _recipient = Guid.NewGuid();
    private readonly string _token = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    // ------------------------------------------------------------ version pinning (the tested compatibility assumption)

    [Fact]
    public void KeyIdMapping_OnARealPayloadOfThisRuntime_IsTheDocumentedHeaderWithTheKeyIdInGuidLayout()
    {
        // Pinned to the runtime and framework it was verified on: an upgrade must re-run and re-confirm this test.
        Assert.Equal(10, Environment.Version.Major);
        Assert.Equal(10, typeof(IKeyManager).Assembly.GetName().Version!.Major);

        ClearKeyRing();
        using var first = BuildHost(CertificateA);
        var payloadA = Protect(first);
        var keyA = Assert.Single(Keys(first));
        first.GetRequiredService<IKeyManager>().CreateNewKey(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(90));
        using var second = BuildHost(CertificateA);
        var payloadB = Protect(second);
        var keyB = Assert.Single(Keys(second), key => key.KeyId != keyA.KeyId);

        foreach (var (payload, key) in new[] { (payloadA, keyA), (payloadB, keyB) })
        {
            Assert.Equal(new byte[] { 0x09, 0xF0, 0xC9, 0xF0 }, payload[..4]); // the documented version magic
            Assert.Equal(key.KeyId, new Guid(payload.AsSpan(4, 16)));       // the tested byte layout
            Assert.NotEqual(key.KeyId, new Guid(payload.AsSpan(4, 16), bigEndian: true));
        }

        // The protector's own reading of the header agrees: Invalid is only reachable through a positively identified
        // key, and revoking exactly that key turns the same failure into KeyUnavailable.
        Assert.Same(TokenPayloadResult.Invalid, Open(second, Tampered(payloadB)));
        second.GetRequiredService<IKeyManager>().RevokeKey(keyB.KeyId, "L1 test");
        using var afterRevocation = BuildHost(CertificateA);
        Assert.Same(TokenPayloadResult.KeyUnavailable, Open(afterRevocation, payloadB));
        Assert.IsType<TokenPayloadResult.Valid>(Open(afterRevocation, payloadA));
    }

    // ------------------------------------------------------------ historical keys and certificates

    [Fact]
    public void KeyAKeyB_MissingOrWrongHistoricalCertificate_IsKeyUnavailable_AndRecoversWhenTheCertificateReturns()
    {
        var (payloadA, payloadB) = RotateFromAToB();

        using (var withoutPrevious = BuildHost(CertificateB))
        {
            Assert.Same(TokenPayloadResult.KeyUnavailable, Open(withoutPrevious, payloadA));
            Assert.IsType<TokenPayloadResult.Valid>(Open(withoutPrevious, payloadB)); // mixed old-key and new-key messages
        }

        using (var wrongPrevious = BuildHost(CertificateB, CertificateC))
        {
            Assert.Same(TokenPayloadResult.KeyUnavailable, Open(wrongPrevious, payloadA));
            Assert.IsType<TokenPayloadResult.Valid>(Open(wrongPrevious, payloadB));
        }

        using (var workerWithoutPrevious = BuildHost(CertificateB, generateKeys: false))
        {
            Assert.Same(TokenPayloadResult.KeyUnavailable, Open(workerWithoutPrevious, payloadA));
        }

        // The payload was kept, so it opens once the previous certificate is configured again (re-drive).
        using var corrected = BuildHost(CertificateB, CertificateA);
        Assert.Equal(_token, Assert.IsType<TokenPayloadResult.Valid>(Open(corrected, payloadA)).Token);
        Assert.IsType<TokenPayloadResult.Valid>(Open(corrected, payloadB));
    }

    [Fact]
    public void DeletedHistoricalKey_IsKeyUnavailable()
    {
        var (payloadA, payloadB) = RotateFromAToB();
        var keyA = new Guid(payloadA.AsSpan(4, 16));
        _db.Execute($"DELETE FROM {KeysTable} WHERE xml LIKE '%{keyA:D}%'");

        using var host = BuildHost(CertificateB, CertificateA);

        Assert.DoesNotContain(Keys(host), key => key.KeyId == keyA);
        Assert.Same(TokenPayloadResult.KeyUnavailable, Open(host, payloadA));
        Assert.IsType<TokenPayloadResult.Valid>(Open(host, payloadB));
    }

    [Fact]
    public void RevokedKey_IsKeyUnavailable()
    {
        ClearKeyRing();
        using var host = BuildHost(CertificateA);
        var payload = Protect(host);
        host.GetRequiredService<IKeyManager>().RevokeAllKeys(DateTimeOffset.UtcNow, "L1 test");

        using var api = BuildHost(CertificateA);
        using var worker = BuildHost(CertificateA, generateKeys: false);

        Assert.Same(TokenPayloadResult.KeyUnavailable, Open(api, payload));
        Assert.Same(TokenPayloadResult.KeyUnavailable, Open(worker, payload));
    }

    [Fact]
    public void PayloadFromAnotherKeyRing_IsKeyUnavailable()
    {
        ClearKeyRing();
        byte[] payload;
        using (var other = BuildHost(CertificateA))
        {
            payload = Protect(other);
        }

        ClearKeyRing(); // another ring: same certificate, none of its keys
        using var host = BuildHost(CertificateA);
        Protect(host);

        Assert.Same(TokenPayloadResult.KeyUnavailable, Open(host, payload));
    }

    [Fact]
    public void LongRunningHost_OpensAPayloadUnderAKeyCreatedAfterItLoadedItsKeyRing()
    {
        ClearKeyRing();
        byte[] existing;
        using (var api = BuildHost(CertificateA))
        {
            existing = Protect(api);
        }

        // A long-lived Worker-like host loads (and caches) the key ring as it is now: only the existing key.
        using var worker = BuildHost(CertificateA, generateKeys: false);
        Assert.IsType<TokenPayloadResult.Valid>(Open(worker, existing));
        var loadedKey = Assert.Single(Keys(worker)).KeyId;

        // Another host creates a new key, activated now, and protects a payload with it.
        using (var other = BuildHost(CertificateA))
        {
            other.GetRequiredService<IKeyManager>().CreateNewKey(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(90));
        }

        using var api2 = BuildHost(CertificateA);
        var fresh = Protect(api2);
        var newKey = new Guid(fresh.AsSpan(4, 16));
        Assert.NotEqual(loadedKey, newKey);
        Assert.Contains(Keys(api2), key => key.KeyId == newKey);

        // The original host, never rebuilt, opens it: a key newer than its cached ring is not called Invalid.
        Assert.Equal(_token, Assert.IsType<TokenPayloadResult.Valid>(Open(worker, fresh)).Token);
        Assert.IsType<TokenPayloadResult.Valid>(Open(worker, existing));
    }

    // ------------------------------------------------------------ the retry and unexpected failures (test-only fault injection)

    [Fact]
    public void FirstDecryptionFailsOnce_TheSingleRetryRecovers_Valid()
    {
        ClearKeyRing();
        using var host = BuildHost(CertificateA);
        var payload = Protect(host);
        var failures = 1;
        using var faulty = BuildHost(CertificateA, true, () => failures-- > 0 ? new CryptographicException("injected") : null);

        Assert.Equal(_token, Assert.IsType<TokenPayloadResult.Valid>(Open(faulty, payload)).Token);
        Assert.Equal(-1, failures); // exactly two decryption calls: the failed attempt and the single retry
    }

    [Fact]
    public void UnexpectedNonCryptographicException_NeverEscapes_AndIsNeverInvalid()
    {
        ClearKeyRing();
        using var host = BuildHost(CertificateA);
        var payload = Protect(host);

        var calls = 0;
        using (var alwaysFailing = BuildHost(CertificateA, true, () => { calls++; return new InvalidOperationException("injected"); }))
        {
            Assert.Same(TokenPayloadResult.KeyRingUnavailable, Open(alwaysFailing, payload));
            Assert.Same(TokenPayloadResult.KeyRingUnavailable, Open(alwaysFailing, Tampered(payload)));
        }

        Assert.Equal(4, calls); // two calls per payload: the attempt and the single retry; never a third

        var once = 1;
        using var failingOnce = BuildHost(CertificateA, true, () => once-- > 0 ? new InvalidOperationException("injected") : null);
        Assert.IsType<TokenPayloadResult.Valid>(Open(failingOnce, payload));
    }

    // ------------------------------------------------------------ the key ring itself

    [Fact]
    public void EmptyKeyRing_WithoutKeyGeneration_IsKeyRingUnavailable()
    {
        ClearKeyRing();
        byte[] payload;
        using (var before = BuildHost(CertificateA))
        {
            payload = Protect(before);
        }

        ClearKeyRing();
        using var worker = BuildHost(CertificateA, generateKeys: false);

        Assert.Same(TokenPayloadResult.KeyRingUnavailable, Open(worker, payload));
    }

    [Fact]
    public void ExpiredOnlyKey_WithoutKeyGeneration_IsKeyRingUnavailable_ButOpensWhereKeysCanBeGenerated()
    {
        ClearKeyRing();
        byte[] payload;
        using (var before = BuildHost(CertificateA))
        {
            payload = Protect(before);
        }

        _db.Execute($"""
            UPDATE {KeysTable} SET xml = regexp_replace(regexp_replace(regexp_replace(xml,
                '<creationDate>[^<]*</creationDate>', '<creationDate>2000-01-01T00:00:00Z</creationDate>'),
                '<activationDate>[^<]*</activationDate>', '<activationDate>2000-01-01T00:00:00Z</activationDate>'),
                '<expirationDate>[^<]*</expirationDate>', '<expirationDate>2000-02-01T00:00:00Z</expirationDate>')
            """);

        using (var worker = BuildHost(CertificateA, generateKeys: false))
        {
            // The payload's key is present and usable, but this host has no default key: a host condition, not Invalid.
            Assert.Same(TokenPayloadResult.KeyRingUnavailable, Open(worker, payload));
        }

        using var api = BuildHost(CertificateA);
        Assert.IsType<TokenPayloadResult.Valid>(Open(api, payload));
    }

    [Fact]
    public void KeyRingStoreOutage_IsKeyRingUnavailable_AndTheSameHostRecovers()
    {
        ClearKeyRing();
        byte[] payload;
        using (var before = BuildHost(CertificateA))
        {
            payload = Protect(before);
        }

        using var host = BuildHost(CertificateA); // a cold key-ring cache
        _db.Execute($"ALTER TABLE {KeysTable} RENAME TO data_protection_keys_offline");
        try
        {
            Assert.Same(TokenPayloadResult.KeyRingUnavailable, Open(host, payload));
        }
        finally
        {
            _db.Execute("ALTER TABLE platform.data_protection_keys_offline RENAME TO data_protection_keys");
        }

        Assert.IsType<TokenPayloadResult.Valid>(Open(host, payload));
    }

    // ------------------------------------------------------------ the payload itself

    [Fact]
    public void TamperedCiphertext_AnotherPurposeKindOrRecipient_WithAHealthyRing_IsInvalid()
    {
        ClearKeyRing();
        using var host = BuildHost(CertificateA);
        var payload = Protect(host);
        var otherPurpose = host.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("LearningPlatform.Identity.TwoFactor.TotpSecret.v1").Protect(new byte[68]);

        Assert.Same(TokenPayloadResult.Invalid, Open(host, Tampered(payload)));
        Assert.Same(TokenPayloadResult.Invalid, Open(host, otherPurpose));
        Assert.Same(TokenPayloadResult.Invalid, Open(host, payload, OutboxMessageKind.Invitation));
        Assert.Same(TokenPayloadResult.Invalid, Open(host, payload, recipient: Guid.NewGuid()));
        Assert.IsType<TokenPayloadResult.Valid>(Open(host, payload));
    }

    [Fact]
    public void MalformedOrUnsupportedHeader_OrUnknownKeyId_IsKeyUnavailable_NeverInvalid()
    {
        ClearKeyRing();
        using var host = BuildHost(CertificateA);
        var payload = Protect(host);

        var otherMagic = (byte[])payload.Clone();
        otherMagic[3] ^= 0x01; // an unsupported header version
        var unknownKey = (byte[])payload.Clone();
        Guid.NewGuid().ToByteArray().CopyTo(unknownKey, 4);
        var emptyKeyId = (byte[])payload.Clone();
        Array.Clear(emptyKeyId, 4, 16);

        Assert.Same(TokenPayloadResult.KeyUnavailable, Open(host, otherMagic));
        Assert.Same(TokenPayloadResult.KeyUnavailable, Open(host, unknownKey));
        Assert.Same(TokenPayloadResult.KeyUnavailable, Open(host, emptyKeyId));
        Assert.Same(TokenPayloadResult.KeyUnavailable, Open(host, payload[..20])); // the header alone
        Assert.Same(TokenPayloadResult.KeyUnavailable, Open(host, payload[..10])); // shorter than the header
        Assert.Same(TokenPayloadResult.KeyUnavailable, Open(host, RandomNumberGenerator.GetBytes(160)));
    }

    [Fact]
    public void Outcomes_CarryNoKeyIdTokenOrOtherDetail()
    {
        var (payloadA, _) = RotateFromAToB();
        var keyA = new Guid(payloadA.AsSpan(4, 16));
        using var host = BuildHost(CertificateB);

        var outcomes = new[]
        {
            Open(host, payloadA),
            Open(host, Tampered(Protect(host))),
            TokenPayloadResult.KeyRingUnavailable,
        };

        Assert.Equal([TokenPayloadResult.KeyUnavailable, TokenPayloadResult.Invalid, TokenPayloadResult.KeyRingUnavailable], outcomes);
        foreach (var text in outcomes.Select(outcome => outcome.ToString()))
        {
            Assert.DoesNotContain(keyA.ToString("D"), text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(keyA.ToString("N"), text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(_token, text, StringComparison.Ordinal);
            Assert.DoesNotContain(CertificateA.Thumbprint, text, StringComparison.OrdinalIgnoreCase);
            Assert.Matches(@"^\w+ \{ \}$", text); // a record without members: nothing else to show
        }
    }

    // ------------------------------------------------------------ helpers

    /// <summary>Key-A protects one payload under certificate A; after rotating to certificate B, Key-B protects another.</summary>
    private (byte[] PayloadA, byte[] PayloadB) RotateFromAToB()
    {
        ClearKeyRing();
        byte[] payloadA;
        using (var beforeRotation = BuildHost(CertificateA))
        {
            payloadA = Protect(beforeRotation);
        }

        using (var rotated = BuildHost(CertificateB, CertificateA))
        {
            rotated.GetRequiredService<IKeyManager>().CreateNewKey(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(90));
        }

        using var afterRotation = BuildHost(CertificateB, CertificateA);
        var payloadB = Protect(afterRotation);
        Assert.NotEqual(payloadA.AsSpan(4, 16).ToArray(), payloadB.AsSpan(4, 16).ToArray());
        return (payloadA, payloadB);
    }

    private byte[] Protect(ServiceProvider host)
    {
        using var scope = host.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IAccountTokenPayloadProtector>()
            .Protect(Kind, _recipient, _token, DateTimeOffset.UtcNow.AddHours(1));
    }

    /// <summary>Opens through the real protector and checks it left the payload untouched (nothing is purged or changed).</summary>
    private TokenPayloadResult Open(ServiceProvider host, byte[] payload, OutboxMessageKind kind = Kind, Guid? recipient = null)
    {
        var before = (byte[])payload.Clone();
        using var scope = host.CreateScope();
        var result = scope.ServiceProvider.GetRequiredService<IAccountTokenPayloadProtector>()
            .Unprotect(kind, recipient ?? _recipient, payload);
        Assert.Equal(before, payload);
        return result;
    }

    private static byte[] Tampered(byte[] payload)
    {
        var tampered = (byte[])payload.Clone();
        tampered[^1] ^= 0x01;
        return tampered;
    }

    private static IReadOnlyCollection<IKey> Keys(ServiceProvider host) => host.GetRequiredService<IKeyManager>().GetAllKeys();

    private static TestCertificate NewCertificate() => TestCertificates.Create(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));

    private void ClearKeyRing() => _db.Execute($"DELETE FROM {KeysTable}");

    /// <summary>
    /// The shared Infrastructure registration (the Data Protection part of the API and the Worker). Without key generation
    /// it behaves like a host that may only use existing keys (the planned Worker configuration).
    /// </summary>
    private ServiceProvider BuildHost(TestCertificate current, params TestCertificate[] previous) => BuildHost(current, true, previous);

    private ServiceProvider BuildHost(TestCertificate current, bool generateKeys, params TestCertificate[] previous) =>
        BuildHost(current, generateKeys, injectUnprotectFault: null, previous);

    /// <summary>
    /// With <paramref name="injectUnprotectFault"/>, the host's <see cref="IDataProtectionProvider"/> is the real one
    /// wrapped by a test-only decorator: before each real <c>Unprotect</c>, the function may return an exception to throw
    /// instead. Protect, the key ring and <see cref="IKeyManager"/> stay real.
    /// </summary>
    private ServiceProvider BuildHost(TestCertificate current, bool generateKeys, Func<Exception?>? injectUnprotectFault, params TestCertificate[] previous)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = factory.PostgresConnectionString,
            ["ConnectionStrings:Redis"] = ApiFactory.UnreachableRedis,
            ["Localization:DefaultLanguage"] = "bn",
            ["Frontend:BaseUrl"] = TestFrontend.Origin,
            ["DataProtection:Certificate:Path"] = current.Path,
            ["DataProtection:Certificate:Password"] = current.Password,
        };
        for (var i = 0; i < previous.Length; i++)
        {
            settings[$"DataProtection:PreviousCertificates:{i}:Path"] = previous[i].Path;
            settings[$"DataProtection:PreviousCertificates:{i}:Password"] = previous[i].Password;
        }

        var services = new ServiceCollection()
            .AddLogging()
            .AddScoped<ICurrentUser, NoUser>()
            .AddInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(settings).Build())
            .Configure<KeyManagementOptions>(options => options.AutoGenerateKeys = generateKeys);
        if (injectUnprotectFault is not null)
        {
            var real = services.Last(descriptor => descriptor.ServiceType == typeof(IDataProtectionProvider));
            services.Remove(real);
            services.AddSingleton<IDataProtectionProvider>(provider => new FaultInjectingProvider(
                real.ImplementationInstance as IDataProtectionProvider
                    ?? (IDataProtectionProvider?)real.ImplementationFactory?.Invoke(provider)
                    ?? (IDataProtectionProvider)ActivatorUtilities.CreateInstance(provider, real.ImplementationType!),
                injectUnprotectFault));
        }

        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    /// <summary>Test-only decorator of the real provider: every protector it creates is a <see cref="FaultInjectingProtector"/>.</summary>
    private sealed class FaultInjectingProvider(IDataProtectionProvider inner, Func<Exception?> fault) : IDataProtectionProvider
    {
        public IDataProtector CreateProtector(string purpose) => new FaultInjectingProtector(inner.CreateProtector(purpose), fault);
    }

    /// <summary>The real protector, with an injectable failure before each Unprotect.</summary>
    private sealed class FaultInjectingProtector(IDataProtector inner, Func<Exception?> fault) : IDataProtector
    {
        public IDataProtector CreateProtector(string purpose) => new FaultInjectingProtector(inner.CreateProtector(purpose), fault);

        public byte[] Protect(byte[] plaintext) => inner.Protect(plaintext);

        public byte[] Unprotect(byte[] protectedData) => fault() is { } exception ? throw exception : inner.Unprotect(protectedData);
    }

    private sealed class NoUser : ICurrentUser
    {
        public Guid? UserId => null;

        public Guid? SessionId => null;

        public string? Role => null;

        public bool IsAuthenticated => false;
    }
}
