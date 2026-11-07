using System.Security.Cryptography;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Infrastructure;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// Decision D7 against a migrated container: keys are stored in <c>platform.data_protection_keys</c>,
/// encrypted with the certificate; a second host with the same certificate and application name
/// (the Worker) reads them; a host with another certificate cannot.
/// </summary>
public sealed class DataProtectionTests(ContainersApiFactory factory) : IClassFixture<ContainersApiFactory>
{
    private const string Purpose = "LearningPlatform.Tests.DataProtection";

    [Fact]
    public async Task Protect_RoundTrips_AndTheStoredKeyIsEncryptedWithTheCertificate()
    {
        var protector = factory.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose);

        var payload = protector.Protect("secret value");

        Assert.Equal("secret value", protector.Unprotect(payload));
        await using var scope = factory.Services.CreateAsyncScope();
        var keys = await scope.ServiceProvider.GetRequiredService<AppDbContext>().DataProtectionKeys.AsNoTracking().ToListAsync();
        Assert.NotEmpty(keys);
        Assert.All(keys, key =>
        {
            Assert.Contains("<encryptedSecret", key.Xml, StringComparison.Ordinal);
            Assert.DoesNotContain("<value>", key.Xml, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void SecondHostWithSameCertificate_ReadsDataProtectedByTheApi()
    {
        var payload = factory.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose).Protect("shared");

        using var workerLikeHost = BuildHost(TestCertificates.Shared);

        Assert.Equal("shared", workerLikeHost.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose).Unprotect(payload));
    }

    [Fact]
    public void HostWithAnotherCertificate_CannotReadTheKeys()
    {
        var payload = factory.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose).Protect("private");
        var otherCertificate = TestCertificates.Create(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));

        using var otherHost = BuildHost(otherCertificate);

        Assert.ThrowsAny<CryptographicException>(() =>
            otherHost.GetRequiredService<IDataProtectionProvider>().CreateProtector(Purpose).Unprotect(payload));
    }

    /// <summary>A separate service provider configured like the Worker: same infrastructure registration.</summary>
    private ServiceProvider BuildHost(TestCertificate certificate)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = factory.PostgresConnectionString,
                ["ConnectionStrings:Redis"] = ApiFactory.UnreachableRedis,
                ["Localization:DefaultLanguage"] = "bn",
                ["DataProtection:Certificate:Path"] = certificate.Path,
                ["DataProtection:Certificate:Password"] = certificate.Password,
            })
            .Build();

        return new ServiceCollection()
            .AddLogging()
            .AddScoped<ICurrentUser, SystemUser>()
            .AddInfrastructure(configuration)
            .BuildServiceProvider();
    }

    private sealed class SystemUser : ICurrentUser
    {
        public Guid? UserId => null;

        public Guid? SessionId => null;

        public string? Role => null;

        public bool IsAuthenticated => false;
    }
}
