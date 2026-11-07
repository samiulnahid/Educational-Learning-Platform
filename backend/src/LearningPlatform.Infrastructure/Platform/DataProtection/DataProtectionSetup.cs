using System.Security.Cryptography.X509Certificates;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LearningPlatform.Infrastructure.Platform.DataProtection;

/// <summary>
/// ASP.NET Core Data Protection for the API and the Worker (decision D7): keys persisted in
/// <c>platform.data_protection_keys</c>, encrypted at rest with the configured X.509 certificate,
/// under one fixed application name so both hosts share the key ring. Key rotation is automatic
/// (default 90-day key lifetime).
/// <para>
/// Certificate rotation (S1.4a): new keys are encrypted with the <b>current</b> certificate
/// (<c>ProtectKeysWithCertificate</c>); existing keys are decrypted with the current certificate or any
/// configured <b>previous</b> certificate (<c>UnprotectKeysWithAnyCertificate</c>). Existing keys are never
/// re-encrypted, so a previous certificate stays configured until every key it encrypted has expired.
/// </para>
/// </summary>
internal static class DataProtectionSetup
{
    /// <summary>Identical in the API and the Worker, so either can read data protected by the other.</summary>
    public const string ApplicationName = "LearningPlatform";

    public static void AddPlatformDataProtection(this IServiceCollection services, IConfiguration configuration)
    {
        // Loaded during registration, so a missing or invalid certificate stops the host at startup.
        var current = DataProtectionCertificateLoader.Load(configuration, TimeProvider.System);
        var previous = DataProtectionCertificateLoader.LoadPrevious(configuration, current, TimeProvider.System);

        services.AddDataProtection()
            .SetApplicationName(ApplicationName)
            .PersistKeysToDbContext<AppDbContext>()
            .ProtectKeysWithCertificate(current)
            .UnprotectKeysWithAnyCertificate([current, .. previous]);

        services.AddSingleton(new DataProtectionCertificateInfo(
            Describe(current),
            previous.Select(Describe).ToList()));
        services.AddHostedService<DataProtectionCertificateLogger>();
    }

    private static CertificateFacts Describe(X509Certificate2 certificate) =>
        new(certificate.Thumbprint, new DateTimeOffset(certificate.NotAfter.ToUniversalTime(), TimeSpan.Zero));
}

/// <summary>Non-secret facts about a certificate (thumbprint and expiry).</summary>
internal sealed record CertificateFacts(string Thumbprint, DateTimeOffset NotAfter);

/// <summary>Non-secret facts about the loaded certificates, for logging and verification.</summary>
internal sealed record DataProtectionCertificateInfo(CertificateFacts Current, IReadOnlyList<CertificateFacts> Previous);

/// <summary>
/// Logs which certificate protects new keys and which previous certificates are kept for decryption
/// (thumbprints and expiry dates only; never paths, passwords or key material). Warns when the current
/// certificate expires within 30 days.
/// </summary>
internal sealed partial class DataProtectionCertificateLogger(
    DataProtectionCertificateInfo certificates,
    TimeProvider timeProvider,
    ILogger<DataProtectionCertificateLogger> logger) : IHostedService
{
    private static readonly TimeSpan ExpiryWarning = TimeSpan.FromDays(30);

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var current = certificates.Current;
        if (current.NotAfter - now < ExpiryWarning)
        {
            LogExpiresSoon(current.Thumbprint, current.NotAfter);
        }
        else
        {
            LogLoaded(current.Thumbprint, current.NotAfter);
        }

        foreach (var previous in certificates.Previous)
        {
            if (previous.NotAfter < now)
            {
                LogPreviousExpired(previous.Thumbprint, previous.NotAfter);
            }
            else
            {
                LogPrevious(previous.Thumbprint, previous.NotAfter);
            }
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Data Protection keys are encrypted with certificate {Thumbprint}, valid until {NotAfter:yyyy-MM-dd}")]
    private partial void LogLoaded(string thumbprint, DateTimeOffset notAfter);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "The Data Protection certificate {Thumbprint} expires on {NotAfter:yyyy-MM-dd}; rotate it before then")]
    private partial void LogExpiresSoon(string thumbprint, DateTimeOffset notAfter);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Previous Data Protection certificate {Thumbprint} (valid until {NotAfter:yyyy-MM-dd}) is kept to decrypt older keys")]
    private partial void LogPrevious(string thumbprint, DateTimeOffset notAfter);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Previous Data Protection certificate {Thumbprint} expired on {NotAfter:yyyy-MM-dd}; it is used only to decrypt older keys. Retire it once those keys have expired")]
    private partial void LogPreviousExpired(string thumbprint, DateTimeOffset notAfter);
}
