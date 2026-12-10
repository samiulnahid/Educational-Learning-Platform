using System.Text.RegularExpressions;
using LearningPlatform.Application.Common.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LearningPlatform.Infrastructure.Storage;

/// <summary>
/// Section <c>FileStorage</c> (OB-61). <c>Provider</c>:
/// <list type="bullet">
/// <item>absent or empty: no storage; every file operation fails closed (503), nothing else is affected;</item>
/// <item><c>Local</c>: a private directory, <c>Local:RootPath</c>, which must be an absolute path outside the application
/// directory and the content root (so nothing stored is ever served as a static file);</item>
/// <item><c>R2</c>: a private Cloudflare R2 bucket (<see cref="R2FileStorageOptions"/>). The credentials come only from
/// environment variables or user-secrets: a value from an <c>appsettings*.json</c> file stops the host.</item>
/// </list>
/// Unknown keys or providers, an unsafe root and invalid R2 settings stop the host at startup. No secrets belong in
/// configuration files.
/// </summary>
public sealed partial class FileStorageOptions
{
    public const string SectionName = "FileStorage";
    public const string LocalProvider = "Local";
    public const string R2Provider = "R2";

    public string? Provider { get; set; }

    public LocalFileStorageOptions Local { get; set; } = new();

    public R2FileStorageOptions R2 { get; set; } = new();

    internal static void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FileStorageOptions>()
            .Bind(configuration.GetSection(SectionName), binder => binder.ErrorOnUnknownConfiguration = true)
            .Validate(
                options => string.IsNullOrEmpty(options.Provider) || options.Provider is LocalProvider or R2Provider,
                $"{SectionName}:Provider must be empty, '{LocalProvider}' or '{R2Provider}'.")
            .Validate(
                options => options.Provider != LocalProvider || IsSafeRoot(options.Local.RootPath),
                $"{SectionName}:Local:RootPath must be an absolute path outside the application and content directories.")
            .Validate(
                options => options.Provider != R2Provider || options.R2.IsValid(),
                $"{SectionName}:R2 needs AccountId (32 lowercase hex digits), Bucket (a valid bucket name), AccessKeyId and " +
                "SecretAccessKey (no whitespace), and TemporaryPath, when set, an absolute path outside the application and content directories.")
            .Validate(
                options => options.Provider != R2Provider || !CredentialsFromAppSettings(configuration),
                $"{SectionName}:R2 credentials must come from environment variables or user-secrets, never from an appsettings file.")
            .ValidateOnStart();

        services.AddSingleton<IFileStore>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<FileStorageOptions>>().Value;
            return options.Provider switch
            {
                LocalProvider => new LocalFileStore(options.Local.RootPath!, provider.GetRequiredService<ILogger<LocalFileStore>>()),
                R2Provider => new R2FileStore(
                    R2FileStore.CreateClient(options.R2),
                    options.R2.Bucket!,
                    options.R2.TemporaryPath ?? R2FileStore.DefaultTemporaryDirectory,
                    provider.GetRequiredService<ILogger<R2FileStore>>()),
                _ => new UnavailableFileStore(),
            };
        });
    }

    /// <summary>Whether the provider that supplies an R2 credential (the last one that has it) is an appsettings file.</summary>
    internal static bool CredentialsFromAppSettings(IConfiguration configuration)
    {
        if (configuration is not IConfigurationRoot root)
        {
            return false;
        }

        foreach (var name in new[] { nameof(R2FileStorageOptions.AccessKeyId), nameof(R2FileStorageOptions.SecretAccessKey) })
        {
            var key = $"{SectionName}:{R2Provider}:{name}";
            var source = root.Providers.Reverse().FirstOrDefault(provider => provider.TryGet(key, out _));
            if (source is FileConfigurationProvider { Source.Path: { } path }
                && Path.GetFileName(path).StartsWith("appsettings", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Absolute, and neither inside nor containing the application directory or the current (content) directory.</summary>
    internal static bool IsSafeRoot(string? rootPath)
    {
        if (string.IsNullOrWhiteSpace(rootPath) || !Path.IsPathFullyQualified(rootPath))
        {
            return false;
        }

        var root = Normalize(rootPath);
        foreach (var protectedPath in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            var other = Normalize(protectedPath);
            if (IsSameOrInside(root, other) || IsSameOrInside(other, root))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The full path with exactly one trailing separator (a root such as <c>D:\</c> or <c>/</c> already has one).</summary>
    private static string Normalize(string path)
    {
        var full = Path.GetFullPath(path);
        return Path.EndsInDirectorySeparator(full) ? full : full + Path.DirectorySeparatorChar;
    }

    private static bool IsSameOrInside(string path, string container) =>
        path.StartsWith(container, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}

public sealed class LocalFileStorageOptions
{
    /// <summary>The private root directory (absolute). Created on first write.</summary>
    public string? RootPath { get; set; }
}

/// <summary>
/// A private Cloudflare R2 bucket (OB-61 part 4). The endpoint is derived from the account id
/// (<c>https://&lt;AccountId&gt;.r2.cloudflarestorage.com</c>) and cannot be configured otherwise. Set the credentials
/// with environment variables (<c>FileStorage__R2__AccessKeyId</c>, <c>FileStorage__R2__SecretAccessKey</c>) or
/// user-secrets; use a token limited to Object Read &amp; Write on this bucket.
/// </summary>
public sealed partial class R2FileStorageOptions
{
    /// <summary>The signing region R2 uses for its S3-compatible API.</summary>
    public const string Region = "auto";

    /// <summary>The Cloudflare account id (32 lowercase hex digits).</summary>
    public string? AccountId { get; set; }

    /// <summary>The private bucket.</summary>
    public string? Bucket { get; set; }

    public string? AccessKeyId { get; set; }

    public string? SecretAccessKey { get; set; }

    /// <summary>Where uploads are staged before they are sent (absolute; optional, default a system temporary subdirectory).</summary>
    public string? TemporaryPath { get; set; }

    internal string Endpoint => $"https://{AccountId}.r2.cloudflarestorage.com";

    internal bool IsValid() =>
        AccountId is not null && AccountIdPattern().IsMatch(AccountId)
        && Bucket is not null && BucketPattern().IsMatch(Bucket)
        && IsCredential(AccessKeyId) && IsCredential(SecretAccessKey)
        && (TemporaryPath is null || FileStorageOptions.IsSafeRoot(TemporaryPath));

    private static bool IsCredential(string? value) =>
        value is { Length: >= 16 and <= 256 } && value.All(character => character is > ' ' and < (char)127);

    [GeneratedRegex("^[0-9a-f]{32}$", RegexOptions.CultureInvariant)]
    private static partial Regex AccountIdPattern();

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,61}[a-z0-9]$", RegexOptions.CultureInvariant)]
    private static partial Regex BucketPattern();
}
