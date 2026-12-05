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
/// directory and the content root (so nothing stored is ever served as a static file).</item>
/// </list>
/// Unknown keys or providers and an unsafe root stop the host at startup. No secrets belong here.
/// </summary>
public sealed class FileStorageOptions
{
    public const string SectionName = "FileStorage";
    public const string LocalProvider = "Local";

    public string? Provider { get; set; }

    public LocalFileStorageOptions Local { get; set; } = new();

    internal static void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<FileStorageOptions>()
            .Bind(configuration.GetSection(SectionName), binder => binder.ErrorOnUnknownConfiguration = true)
            .Validate(
                options => string.IsNullOrEmpty(options.Provider) || options.Provider == LocalProvider,
                $"{SectionName}:Provider must be empty or '{LocalProvider}'.")
            .Validate(
                options => options.Provider != LocalProvider || IsSafeRoot(options.Local.RootPath),
                $"{SectionName}:Local:RootPath must be an absolute path outside the application and content directories.")
            .ValidateOnStart();

        services.AddSingleton<IFileStore>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<FileStorageOptions>>().Value;
            return options.Provider == LocalProvider
                ? new LocalFileStore(options.Local.RootPath!, provider.GetRequiredService<ILogger<LocalFileStore>>())
                : new UnavailableFileStore();
        });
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
