using LearningPlatform.Infrastructure;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// Decision D7 / S1-C: without a valid Data Protection certificate the API and the Worker refuse to
/// start (the check runs while services are registered). Error messages never contain the
/// certificate path or password. No container needed.
/// </summary>
public sealed class DataProtectionCertificateTests
{
    [Fact]
    public void NoCertificateConfigured_Fails()
    {
        var exception = Assert.Throws<InvalidOperationException>(() => Register(path: null, password: null));

        Assert.Contains("No Data Protection certificate is configured", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void MissingFile_Fails_WithoutRevealingThePath()
    {
        var path = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.pfx");

        var exception = Assert.Throws<InvalidOperationException>(() => Register(path, "irrelevant"));

        Assert.Contains("does not exist", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(path, exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WrongPassword_Fails_WithoutRevealingThePassword()
    {
        const string wrongPassword = "not-the-password-0123456789";

        var exception = Assert.Throws<InvalidOperationException>(() => Register(TestCertificates.Shared.Path, wrongPassword));

        Assert.Contains("could not be opened", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(wrongPassword, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(TestCertificates.Shared.Path, exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExpiredCertificate_Fails()
    {
        var expired = TestCertificates.Create(DateTimeOffset.UtcNow.AddYears(-2), DateTimeOffset.UtcNow.AddDays(-1));

        var exception = Assert.Throws<InvalidOperationException>(() => Register(expired.Path, expired.Password));

        Assert.Contains("outside its validity period", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NotYetValidCertificate_Fails()
    {
        var future = TestCertificates.Create(DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddYears(1));

        var exception = Assert.Throws<InvalidOperationException>(() => Register(future.Path, future.Password));

        Assert.Contains("outside its validity period", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void CertificateWithoutPrivateKey_Fails()
    {
        var publicOnly = TestCertificates.Create(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1), includePrivateKey: false);

        var exception = Assert.Throws<InvalidOperationException>(() => Register(publicOnly.Path, publicOnly.Password));

        Assert.Contains("no private key", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ValidCertificate_Registers()
    {
        var services = Register(TestCertificates.Shared.Path, TestCertificates.Shared.Password);

        Assert.NotEmpty(services);
    }

    // ---- Previous certificates (S1.4a) ----

    private static readonly TestCertificate Previous = TestCertificates.Create(DateTimeOffset.UtcNow.AddYears(-1), DateTimeOffset.UtcNow.AddDays(10));

    [Fact]
    public void NoPreviousCertificates_IsTheUnchangedDefault()
    {
        Assert.NotEmpty(Register(TestCertificates.Shared.Path, TestCertificates.Shared.Password, new Dictionary<string, string?>()));
    }

    [Fact]
    public void PreviousCertificates_ByPath_Register()
    {
        var second = TestCertificates.Create(DateTimeOffset.UtcNow.AddYears(-2), DateTimeOffset.UtcNow.AddDays(5));

        var services = Register(TestCertificates.Shared.Path, TestCertificates.Shared.Password, new Dictionary<string, string?>
        {
            ["DataProtection:PreviousCertificates:0:Path"] = Previous.Path,
            ["DataProtection:PreviousCertificates:0:Password"] = Previous.Password,
            ["DataProtection:PreviousCertificates:1:Path"] = second.Path,
            ["DataProtection:PreviousCertificates:1:Password"] = second.Password,
        });

        Assert.NotEmpty(services);
    }

    /// <summary>An expired previous certificate still decrypts the keys it protected, so it is accepted (and logged).</summary>
    [Fact]
    public void ExpiredPreviousCertificate_IsAccepted()
    {
        var expired = TestCertificates.Create(DateTimeOffset.UtcNow.AddYears(-2), DateTimeOffset.UtcNow.AddDays(-1));

        var services = Register(TestCertificates.Shared.Path, TestCertificates.Shared.Password, new Dictionary<string, string?>
        {
            ["DataProtection:PreviousCertificates:0:Path"] = expired.Path,
            ["DataProtection:PreviousCertificates:0:Password"] = expired.Password,
        });

        Assert.NotEmpty(services);
    }

    public static TheoryData<string, Func<Dictionary<string, string?>>, string> InvalidPrevious => new()
    {
        { "missing file", () => Entry(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.pfx"), "x"), "does not exist" },
        { "wrong password", () => Entry(Previous.Path, "not-the-password"), "could not be opened" },
        { "no private key", () => FromCertificate(TestCertificates.Create(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30), includePrivateKey: false)), "has no private key" },
        { "not yet valid", () => FromCertificate(TestCertificates.Create(DateTimeOffset.UtcNow.AddDays(10), DateTimeOffset.UtcNow.AddDays(400))), "is not valid yet" },
        { "same as current", () => FromCertificate(TestCertificates.Shared), "is the current certificate or is configured more than once" },
        { "listed twice", () => Twice(Previous), "is the current certificate or is configured more than once" },
        { "neither path nor thumbprint", () => new() { ["DataProtection:PreviousCertificates:0:Password"] = "orphan" }, "has neither Path" },
        { "unknown thumbprint", () => new() { ["DataProtection:PreviousCertificates:0:Thumbprint"] = new string('0', 40) }, "No certificate with a private key matches" },
    };

    [Theory]
    [MemberData(nameof(InvalidPrevious))]
    public void InvalidPreviousCertificate_StopsStartup_WithoutRevealingPathOrPassword(string description, Func<Dictionary<string, string?>> configure, string expected)
    {
        var previous = configure();

        var exception = Assert.Throws<InvalidOperationException>(() => Register(TestCertificates.Shared.Path, TestCertificates.Shared.Password, previous));

        Assert.True(exception.Message.Contains(expected, StringComparison.Ordinal), $"{description}: {exception.Message}");
        Assert.Contains("DataProtection:PreviousCertificates:", exception.Message, StringComparison.Ordinal);
        foreach (var value in previous.Values.Where(v => !string.IsNullOrEmpty(v)))
        {
            if (value!.Length > 8 && !value.All(char.IsAsciiHexDigit))
            {
                Assert.DoesNotContain(value, exception.Message, StringComparison.OrdinalIgnoreCase); // paths and passwords
            }
        }

        Assert.DoesNotContain(Previous.Password, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(TestCertificates.Shared.Password, exception.Message, StringComparison.Ordinal);
    }

    private static Dictionary<string, string?> Entry(string path, string password) => new()
    {
        ["DataProtection:PreviousCertificates:0:Path"] = path,
        ["DataProtection:PreviousCertificates:0:Password"] = password,
    };

    private static Dictionary<string, string?> FromCertificate(TestCertificate certificate) => Entry(certificate.Path, certificate.Password);

    private static Dictionary<string, string?> Twice(TestCertificate certificate) => new()
    {
        ["DataProtection:PreviousCertificates:0:Path"] = certificate.Path,
        ["DataProtection:PreviousCertificates:0:Password"] = certificate.Password,
        ["DataProtection:PreviousCertificates:1:Path"] = certificate.Path,
        ["DataProtection:PreviousCertificates:1:Password"] = certificate.Password,
    };

    private static IServiceCollection Register(string? path, string? password, IDictionary<string, string?>? previous = null)
    {
        var settings = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = ApiFactory.UnreachablePostgres,
            ["ConnectionStrings:Redis"] = ApiFactory.UnreachableRedis,
            ["Localization:DefaultLanguage"] = "bn",
            ["DataProtection:Certificate:Path"] = path,
            ["DataProtection:Certificate:Password"] = password,
        };
        foreach (var (key, value) in previous ?? new Dictionary<string, string?>())
        {
            settings[key] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddLogging().AddInfrastructure(configuration);
    }
}
