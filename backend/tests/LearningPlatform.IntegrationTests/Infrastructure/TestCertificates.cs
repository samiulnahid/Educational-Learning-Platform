using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// Temporary Data Protection certificates for tests (S1-C): generated in memory and exported as a
/// password-protected .pfx in the temp folder, because the API loads the certificate from a path.
/// Files are deleted when the test process ends. No developer certificate or secret is needed.
/// </summary>
public static class TestCertificates
{
    private static readonly Lazy<TestCertificate> SharedCertificate = new(() =>
        Create(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1)));

    /// <summary>One valid certificate shared by all API hosts in the test run.</summary>
    public static TestCertificate Shared => SharedCertificate.Value;

    /// <summary>A new certificate with the given validity period (RSA 2048, with a private key).</summary>
    public static TestCertificate Create(DateTimeOffset notBefore, DateTimeOffset notAfter, bool includePrivateKey = true)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(
            "CN=LearningPlatform Data Protection (Tests)",
            rsa,
            HashAlgorithmName.SHA256,
            RSASignaturePadding.Pkcs1);
        using var certificate = request.CreateSelfSigned(notBefore, notAfter);

        var password = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var bytes = includePrivateKey
            ? certificate.Export(X509ContentType.Pkcs12, password)
            : new X509Certificate2Collection(X509CertificateLoader.LoadCertificate(certificate.Export(X509ContentType.Cert)))
                .Export(X509ContentType.Pkcs12, password)!;

        var path = Path.Combine(Path.GetTempPath(), $"lp-test-dp-{Guid.NewGuid():N}.pfx");
        File.WriteAllBytes(path, bytes);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => File.Delete(path);

        return new TestCertificate(path, password, certificate.Thumbprint);
    }
}

public sealed record TestCertificate(string Path, string Password, string Thumbprint);
