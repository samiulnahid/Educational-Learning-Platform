using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using LearningPlatform.Application;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Infrastructure;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>Own container: these tests clear and rebuild the key ring.</summary>
public sealed class DataProtectionRotationApiFactory : ContainersApiFactory;

/// <summary>
/// S1.4a: Data Protection certificate rotation with previous certificates, against a disposable PostgreSQL
/// key store and temporary certificates only. New keys are encrypted with the current certificate; keys
/// written under an older certificate stay readable while that certificate is configured as previous.
/// </summary>
public sealed class DataProtectionRotationTests(DataProtectionRotationApiFactory factory) : IClassFixture<DataProtectionRotationApiFactory>
{
    private const string Purpose = "LearningPlatform.Tests.Rotation";

    private static readonly TestCertificate CertificateA = NewCertificate();
    private static readonly TestCertificate CertificateB = NewCertificate();
    private static readonly TestCertificate CertificateC = NewCertificate();

    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    [Fact]
    public void AfterRotation_KeysFromTheOldCertificate_StayReadable_OnlyWhileItIsConfiguredAsPrevious()
    {
        ClearKeyRing();
        string payload;
        using (var beforeRotation = BuildHost(CertificateA))
        {
            payload = Protector(beforeRotation).Protect("written before the rotation");
        }

        using var rotated = BuildHost(CertificateB, CertificateA);
        using var rotatedWithoutPrevious = BuildHost(CertificateB);

        Assert.Equal("written before the rotation", Protector(rotated).Unprotect(payload));
        Assert.ThrowsAny<CryptographicException>(() => Protector(rotatedWithoutPrevious).Unprotect(payload));
    }

    [Fact]
    public void NewKeys_AreEncryptedWithTheCurrentCertificate()
    {
        // An empty key ring: the first key is created and encrypted with the current certificate.
        ClearKeyRing();
        using (var rotated = BuildHost(CertificateB, CertificateA))
        {
            Protector(rotated).Protect("x");
        }

        Assert.Equal([CertificateB.Thumbprint], StoredKeyCertificateThumbprints().Distinct());

        // An existing key is not re-encrypted on rotation; the next key (here created explicitly) uses the current certificate.
        ClearKeyRing();
        using (var before = BuildHost(CertificateA))
        {
            Protector(before).Protect("x");
        }

        using (var after = BuildHost(CertificateB, CertificateA))
        {
            Assert.Equal([CertificateA.Thumbprint], StoredKeyCertificateThumbprints().Distinct());
            after.GetRequiredService<IKeyManager>().CreateNewKey(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(90));
        }

        Assert.Equal(new[] { CertificateA.Thumbprint, CertificateB.Thumbprint }.Order(), StoredKeyCertificateThumbprints().Order());
    }

    [Fact]
    public void SeveralPreviousCertificates_KeepEveryGenerationReadable()
    {
        ClearKeyRing();
        string fromA;
        using (var generationA = BuildHost(CertificateA))
        {
            fromA = Protector(generationA).Protect("generation A");
        }

        using (var rotateToB = BuildHost(CertificateB, CertificateA))
        {
            // Activated now, i.e. after generation A's key, so it becomes the default key for new payloads.
            rotateToB.GetRequiredService<IKeyManager>().CreateNewKey(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(90));
        }

        string fromB;
        using (var generationB = BuildHost(CertificateB, CertificateA))
        {
            fromB = Protector(generationB).Protect("generation B");
        }

        Assert.Equal(new[] { CertificateA.Thumbprint, CertificateB.Thumbprint }.Order(), StoredKeyCertificateThumbprints().Order());

        using var generationC = BuildHost(CertificateC, CertificateB, CertificateA);
        Assert.Equal("generation A", Protector(generationC).Unprotect(fromA));
        Assert.Equal("generation B", Protector(generationC).Unprotect(fromB));

        // Retiring A too early makes only A's keys unreadable.
        using var withoutA = BuildHost(CertificateC, CertificateB);
        Assert.Equal("generation B", Protector(withoutA).Unprotect(fromB));
        Assert.ThrowsAny<CryptographicException>(() => Protector(withoutA).Unprotect(fromA));
    }

    /// <summary>The API host and the Worker's service composition resolve the same Data Protection setup.</summary>
    [Fact]
    public async Task ApiAndWorker_UseTheSameApplicationName_Certificates_AndKeyRing()
    {
        ClearKeyRing();
        string beforeRotation;
        using (var old = BuildHost(CertificateA))
        {
            beforeRotation = Protector(old).Protect("old");
        }

        await using var api = factory.WithWebHostBuilder(builder =>
        {
            foreach (var (key, value) in RotationSettings(CertificateB, CertificateA))
            {
                builder.UseSetting(key, value);
            }
        });
        using var _ = api.CreateClient();
        using var worker = BuildWorkerLikeHost(CertificateB, CertificateA);

        var apiOptions = api.Services.GetRequiredService<IOptions<DataProtectionOptions>>().Value;
        var workerOptions = worker.GetRequiredService<IOptions<DataProtectionOptions>>().Value;
        Assert.Equal("LearningPlatform", apiOptions.ApplicationDiscriminator);
        Assert.Equal(apiOptions.ApplicationDiscriminator, workerOptions.ApplicationDiscriminator);

        var apiProtector = api.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);
        var workerProtector = Protector(worker);
        Assert.Equal("old", apiProtector.Unprotect(beforeRotation));
        Assert.Equal("old", workerProtector.Unprotect(beforeRotation));
        Assert.Equal("from the API", workerProtector.Unprotect(apiProtector.Protect("from the API")));
        Assert.Equal("from the Worker", apiProtector.Unprotect(workerProtector.Protect("from the Worker")));

        worker.GetRequiredService<IKeyManager>().CreateNewKey(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(90));
        api.Services.GetRequiredService<IKeyManager>().CreateNewKey(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(90));
        Assert.Equal(2, StoredKeyCertificateThumbprints().Count(thumbprint => thumbprint == CertificateB.Thumbprint));
    }

    private static TestCertificate NewCertificate() => TestCertificates.Create(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));

    private static IDataProtector Protector(IServiceProvider services) =>
        services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);

    private void ClearKeyRing() => _db.Execute("DELETE FROM platform.data_protection_keys");

    /// <summary>The certificate that encrypted each stored key, read from the key's XML (no secrets involved).</summary>
    private List<string> StoredKeyCertificateThumbprints() =>
        _db.Column("SELECT xml FROM platform.data_protection_keys ORDER BY id")
            .Select(xml => XDocument.Parse(xml).Descendants().Single(e => e.Name.LocalName == "X509Certificate").Value)
            .Select(base64 => X509CertificateLoader.LoadCertificate(Convert.FromBase64String(base64)).Thumbprint)
            .ToList();

    private IEnumerable<KeyValuePair<string, string?>> RotationSettings(TestCertificate current, params TestCertificate[] previous)
    {
        yield return new("DataProtection:Certificate:Path", current.Path);
        yield return new("DataProtection:Certificate:Password", current.Password);
        for (var i = 0; i < previous.Length; i++)
        {
            yield return new($"DataProtection:PreviousCertificates:{i}:Path", previous[i].Path);
            yield return new($"DataProtection:PreviousCertificates:{i}:Password", previous[i].Password);
        }
    }

    private IConfiguration Configuration(TestCertificate current, TestCertificate[] previous) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = factory.PostgresConnectionString,
                ["ConnectionStrings:Redis"] = ApiFactory.UnreachableRedis,
                ["Localization:DefaultLanguage"] = "bn",
                ["Frontend:BaseUrl"] = TestFrontend.Origin,
            })
            .AddInMemoryCollection(RotationSettings(current, previous))
            .Build();

    /// <summary>A minimal host with the shared Infrastructure registration (the Data Protection part of both hosts).</summary>
    private ServiceProvider BuildHost(TestCertificate current, params TestCertificate[] previous) =>
        new ServiceCollection()
            .AddLogging()
            .AddScoped<ICurrentUser, NoUser>()
            .AddInfrastructure(Configuration(current, previous))
            .BuildServiceProvider();

    /// <summary>The Worker's composition (Worker/Program.cs): Application + Infrastructure + its own context services.</summary>
    private ServiceProvider BuildWorkerLikeHost(TestCertificate current, params TestCertificate[] previous) =>
        new ServiceCollection()
            .AddLogging()
            .AddApplication()
            .AddInfrastructure(Configuration(current, previous))
            .AddScoped<ICurrentUser, NoUser>()
            .AddSingleton<IRequestContext, NoRequest>()
            .AddSingleton<ICurrentUserProfile, NoProfile>()
            .AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(new TestHostEnvironment("Production"))
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

    private sealed class NoUser : ICurrentUser
    {
        public Guid? UserId => null;

        public Guid? SessionId => null;

        public string? Role => null;

        public bool IsAuthenticated => false;
    }

    private sealed class NoRequest : IRequestContext
    {
        public string? IpAddress => null;

        public string? UserAgent => null;

        public string? CorrelationId => null;

        public string? TraceId => null;
    }

    private sealed class NoProfile : ICurrentUserProfile
    {
        public CurrentUserProfile? Profile => null;
    }
}
