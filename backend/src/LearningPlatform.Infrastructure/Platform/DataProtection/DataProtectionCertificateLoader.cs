using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.Configuration;

namespace LearningPlatform.Infrastructure.Platform.DataProtection;

/// <summary>
/// Loads and validates the X.509 certificates that encrypt the Data Protection keys at rest
/// (decision D7, security-zone §5.6). Configuration holds only references, never the certificates:
/// <list type="bullet">
/// <item><b>Current</b> (protects new keys): <c>DataProtection:Certificate:Path</c> +
/// <c>DataProtection:Certificate:Password</c> (a .pfx file), or <c>DataProtection:Certificate:Thumbprint</c>
/// (a certificate in the CurrentUser or LocalMachine "My" store). It must load, have an RSA private key and be
/// within its validity period.</item>
/// <item><b>Previous</b> (S1.4a, only decrypt keys written while they were current), zero or more:
/// <c>DataProtection:PreviousCertificates:N:Path</c> + <c>:Password</c>, or
/// <c>DataProtection:PreviousCertificates:N:Thumbprint</c>. Each must load and have an RSA private key, must
/// not be not-yet-valid, and must differ from the current certificate and the other previous ones. An
/// <b>expired</b> previous certificate is accepted: keys it encrypted stay readable after it expires, which a
/// rotation needs (the old certificate is kept until the keys it protected have expired).</item>
/// </list>
/// Any problem stops the host at startup. Error messages name the setting, never the path or the password.
/// </summary>
internal static class DataProtectionCertificateLoader
{
    public const string PathKey = "DataProtection:Certificate:Path";
    public const string PasswordKey = "DataProtection:Certificate:Password";
    public const string ThumbprintKey = "DataProtection:Certificate:Thumbprint";
    public const string PreviousSection = "DataProtection:PreviousCertificates";

    private const string SetupHint =
        "In Development, create a local certificate and store its path and password with 'dotnet user-secrets' " +
        "(backend/README.md, \"Data Protection certificate\"). Other environments supply the certificate from the " +
        "host's secret store or a mounted file.";

    /// <summary>The current certificate, which protects newly created keys.</summary>
    public static X509Certificate2 Load(IConfiguration configuration, TimeProvider timeProvider)
    {
        var reference = new Reference(
            configuration[PathKey], configuration[PasswordKey], configuration[ThumbprintKey], PathKey, PasswordKey, ThumbprintKey, "The Data Protection certificate");

        if (!reference.IsConfigured)
        {
            throw Fail($"No Data Protection certificate is configured. Set {PathKey} and {PasswordKey}, or {ThumbprintKey}.");
        }

        var certificate = Open(reference);
        RequireRsaPrivateKey(certificate, reference.Label);

        var now = timeProvider.GetUtcNow().UtcDateTime;
        if (now < certificate.NotBefore.ToUniversalTime() || now > certificate.NotAfter.ToUniversalTime())
        {
            throw Fail(
                $"The Data Protection certificate (thumbprint {certificate.Thumbprint}) is outside its validity period " +
                $"({certificate.NotBefore.ToUniversalTime():yyyy-MM-dd} to {certificate.NotAfter.ToUniversalTime():yyyy-MM-dd} UTC).");
        }

        return certificate;
    }

    /// <summary>
    /// The previous certificates (<c>DataProtection:PreviousCertificates:N</c>), kept only to decrypt older keys.
    /// Empty when none are configured.
    /// </summary>
    public static IReadOnlyList<X509Certificate2> LoadPrevious(IConfiguration configuration, X509Certificate2 current, TimeProvider timeProvider)
    {
        var previous = new List<X509Certificate2>();
        var thumbprints = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { current.Thumbprint };

        foreach (var entry in configuration.GetSection(PreviousSection).GetChildren())
        {
            var prefix = $"{PreviousSection}:{entry.Key}";
            var reference = new Reference(
                entry["Path"], entry["Password"], entry["Thumbprint"], $"{prefix}:Path", $"{prefix}:Password", $"{prefix}:Thumbprint", $"The certificate in {prefix}");

            if (!reference.IsConfigured)
            {
                throw Fail($"{prefix} is configured but has neither Path (with Password) nor Thumbprint.");
            }

            var certificate = Open(reference);
            RequireRsaPrivateKey(certificate, reference.Label);

            if (timeProvider.GetUtcNow().UtcDateTime < certificate.NotBefore.ToUniversalTime())
            {
                throw Fail(
                    $"{reference.Label} (thumbprint {certificate.Thumbprint}) is not valid yet (from " +
                    $"{certificate.NotBefore.ToUniversalTime():yyyy-MM-dd} UTC). Previous certificates are older certificates that " +
                    "protected existing keys; check that the current and previous certificates are not swapped.");
            }

            if (!thumbprints.Add(certificate.Thumbprint))
            {
                throw Fail(
                    $"{reference.Label} (thumbprint {certificate.Thumbprint}) is the current certificate or is configured " +
                    "more than once. List each previous certificate once, and never the current one.");
            }

            previous.Add(certificate);
        }

        return previous;
    }

    private static X509Certificate2 Open(Reference reference) =>
        !string.IsNullOrWhiteSpace(reference.Path)
            ? LoadFromFile(reference)
            : LoadFromStore(reference);

    private static X509Certificate2 LoadFromFile(Reference reference)
    {
        if (!File.Exists(reference.Path))
        {
            throw Fail($"The certificate file configured in {reference.PathKey} does not exist.");
        }

        try
        {
            // Ephemeral keys are never written to the machine's key store (not supported on macOS).
            var flags = OperatingSystem.IsMacOS() ? X509KeyStorageFlags.DefaultKeySet : X509KeyStorageFlags.EphemeralKeySet;
            return X509CertificateLoader.LoadPkcs12FromFile(reference.Path!, reference.Password, flags);
        }
        catch (CryptographicException)
        {
            // The inner exception is not included: it adds nothing safe to show.
            throw Fail($"The certificate configured in {reference.PathKey} could not be opened. Check the file and {reference.PasswordKey}.");
        }
    }

    private static X509Certificate2 LoadFromStore(Reference reference)
    {
        var normalized = new string(reference.Thumbprint!.Where(char.IsAsciiHexDigit).ToArray());

        foreach (var location in new[] { StoreLocation.CurrentUser, StoreLocation.LocalMachine })
        {
            using var store = new X509Store(StoreName.My, location);
            store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
            var match = store.Certificates
                .Find(X509FindType.FindByThumbprint, normalized, validOnly: false)
                .FirstOrDefault(candidate => candidate.HasPrivateKey);
            if (match is not null)
            {
                return match;
            }
        }

        throw Fail($"No certificate with a private key matches {reference.ThumbprintKey} in the CurrentUser or LocalMachine store.");
    }

    private static void RequireRsaPrivateKey(X509Certificate2 certificate, string label)
    {
        if (!certificate.HasPrivateKey)
        {
            throw Fail($"{label} has no private key.");
        }

        using var rsa = certificate.GetRSAPrivateKey();
        if (rsa is null)
        {
            throw Fail($"{label} must use an RSA key.");
        }
    }

    private static InvalidOperationException Fail(string problem) => new($"{problem} {SetupHint}");

    /// <summary>A configured certificate reference and the names of its settings (for messages).</summary>
    private sealed record Reference(
        string? Path,
        string? Password,
        string? Thumbprint,
        string PathKey,
        string PasswordKey,
        string ThumbprintKey,
        string Label)
    {
        public bool IsConfigured => !string.IsNullOrWhiteSpace(Path) || !string.IsNullOrWhiteSpace(Thumbprint);
    }
}
