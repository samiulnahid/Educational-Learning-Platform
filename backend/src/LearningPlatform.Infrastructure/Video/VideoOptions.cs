using LearningPlatform.Application.Content.Videos;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace LearningPlatform.Infrastructure.Video;

/// <summary>
/// Section <c>Video</c> (L3.1). <c>Provider</c>:
/// <list type="bullet">
/// <item>absent or empty: no provider; every provider operation fails closed (<c>503 content.video.provider_unavailable</c>)
/// and nothing else is affected (creating and editing video Drafts still works);</item>
/// <item><c>Fake</c>: the in-memory development and test provider (<see cref="FakeVideoProvider"/>), allowed only in the
/// Development and Testing environments: the host refuses to start with it anywhere else.</item>
/// <item><c>CloudflareStream</c> (L3.2a): <see cref="CloudflareStreamVideoProvider"/>, configured by the
/// <c>CloudflareStream</c> subsection (<see cref="CloudflareStreamOptions"/>), checked at startup.</item>
/// </list>
/// <c>MaxUploadBytes</c> and <c>MaxDurationSeconds</c> are owner decision D3's limits (defaults 2 GB and 60 minutes;
/// ranges in <see cref="VideoUploadLimits"/>). No secrets belong in configuration files: the API token comes from an
/// environment variable (<c>Video__CloudflareStream__ApiToken</c>) or user-secrets. A token supplied by an
/// <c>appsettings*.json</c> file stops the host, whatever the provider and even when a later source (an environment
/// variable, empty or not, or user-secrets) overrides it, so switching to Cloudflare Stream can never leave the API's or
/// the Worker's token in a committed file.
/// </summary>
public sealed class VideoOptions
{
    public const string SectionName = "Video";
    public const string FakeProvider = "Fake";
    public const string CloudflareStreamProvider = CloudflareStreamVideoProvider.Name;

    public string? Provider { get; set; }

    public long MaxUploadBytes { get; set; } = VideoUploadLimits.DefaultMaxBytes;

    public int MaxDurationSeconds { get; set; } = VideoUploadLimits.DefaultMaxDurationSeconds;

    public FakeVideoProviderOptions Fake { get; set; } = new();

    public CloudflareStreamOptions CloudflareStream { get; set; } = new();

    internal static void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<VideoOptions>()
            .Bind(configuration.GetSection(SectionName), binder => binder.ErrorOnUnknownConfiguration = true)
            .Validate(
                _ => !TokenFromAppSettings(configuration),
                $"{SectionName}:CloudflareStream:ApiToken must come from an environment variable or user-secrets, never from an appsettings file.")
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<VideoOptions>, VideoOptionsValidator>();
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<VideoOptions>>().Value;
            return new VideoUploadLimits(options.MaxUploadBytes, options.MaxDurationSeconds);
        });
        services.AddSingleton<IVideoProvider>(provider =>
        {
            var options = provider.GetRequiredService<IOptions<VideoOptions>>().Value;
            return options.Provider switch
            {
                FakeProvider => new FakeVideoProvider(options.Fake, provider.GetRequiredService<TimeProvider>()),
                CloudflareStreamProvider => new CloudflareStreamVideoProvider(
                    options.CloudflareStream,
                    provider.GetService<CloudflareStreamTransport>() ?? CloudflareStreamTransport.Default,
                    provider.GetRequiredService<TimeProvider>()),
                _ => new UnavailableVideoProvider(),
            };
        });
    }

    /// <summary>
    /// Whether any loaded appsettings file holds a non-empty Cloudflare Stream API token, whichever source wins: a token
    /// written in such a file is refused even when an environment variable (empty or not) or user-secrets overrides it.
    /// An empty value in a file (a placeholder) is not a token. Other sources are not inspected.
    /// </summary>
    internal static bool TokenFromAppSettings(IConfiguration configuration)
    {
        if (configuration is not IConfigurationRoot root)
        {
            return false;
        }

        var key = $"{SectionName}:{nameof(CloudflareStream)}:{nameof(CloudflareStreamOptions.ApiToken)}";
        return root.Providers.Any(source =>
            source is FileConfigurationProvider { Source.Path: { } path }
            && Path.GetFileName(path).StartsWith("appsettings", StringComparison.OrdinalIgnoreCase)
            && source.TryGet(key, out var value)
            && !string.IsNullOrEmpty(value));
    }
}

/// <summary>The development and test provider's behaviour (<see cref="FakeVideoProvider"/>).</summary>
public sealed class FakeVideoProviderOptions
{
    /// <summary>How long an upload address stays valid (default 30 minutes).</summary>
    public int UploadLifetimeSeconds { get; set; } = 30 * 60;

    /// <summary>How long "processing" takes after an upload (default 5 seconds).</summary>
    public int ProcessingSeconds { get; set; } = 5;

    /// <summary>The duration every uploaded video reports (the fake cannot read real files; default 10 minutes).</summary>
    public int DurationSeconds { get; set; } = 10 * 60;
}

/// <summary>
/// L3.2a: the Cloudflare Stream provider's settings (subsection <c>Video:CloudflareStream</c>). The account id and the
/// customer code (of <c>customer-{code}.cloudflarestream.com</c>) are not secret; the API token (Stream Write on this
/// account only, decision A9) is, and is never read from a configuration file, logged or returned.
/// </summary>
public sealed class CloudflareStreamOptions
{
    public string? AccountId { get; set; }

    public string? CustomerCode { get; set; }

    public string? ApiToken { get; set; }

    /// <summary>How long a resumable upload address stays valid (default 1 hour; 5 minutes to 6 hours).</summary>
    public int UploadLifetimeSeconds { get; set; } = 60 * 60;

    internal bool IsValid =>
        AccountId is { Length: 32 } account && account.All(character => char.IsAsciiHexDigitLower(character) || char.IsAsciiDigit(character))
        && CustomerCode is { Length: >= 1 and <= 64 } code && code.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character))
        && ApiToken is { Length: >= 20 and <= 200 } token && token.All(character => character is > ' ' and < '\u007f')
        && UploadLifetimeSeconds is >= 5 * 60 and <= 6 * 60 * 60;
}

internal sealed class VideoOptionsValidator(IHostEnvironment environment) : IValidateOptions<VideoOptions>
{
    public ValidateOptionsResult Validate(string? name, VideoOptions options)
    {
        if (!string.IsNullOrEmpty(options.Provider) && options.Provider is not (VideoOptions.FakeProvider or VideoOptions.CloudflareStreamProvider))
        {
            return ValidateOptionsResult.Fail(
                $"{VideoOptions.SectionName}:Provider must be empty, '{VideoOptions.FakeProvider}' or '{VideoOptions.CloudflareStreamProvider}'.");
        }

        // The message names the rules, never a value: the token must not reach a log.
        if (options.Provider == VideoOptions.CloudflareStreamProvider && !options.CloudflareStream.IsValid)
        {
            return ValidateOptionsResult.Fail(
                $"{VideoOptions.SectionName}:CloudflareStream needs AccountId (32 lowercase hex digits), CustomerCode (lowercase letters and " +
                "digits), ApiToken (20–200 visible characters, from an environment variable or user-secrets) and " +
                "UploadLifetimeSeconds 300–21600.");
        }

        if (options.Provider == VideoOptions.FakeProvider && !(environment.IsDevelopment() || environment.IsEnvironment("Testing")))
        {
            return ValidateOptionsResult.Fail(
                $"{VideoOptions.SectionName}:Provider = {VideoOptions.FakeProvider} is allowed only in the Development and Testing environments.");
        }

        if (!new VideoUploadLimits(options.MaxUploadBytes, options.MaxDurationSeconds).IsValid)
        {
            return ValidateOptionsResult.Fail(
                $"{VideoOptions.SectionName}:MaxUploadBytes must be {VideoUploadLimits.MinBytes}–{VideoUploadLimits.UpperBytes} and " +
                $"MaxDurationSeconds {VideoUploadLimits.MinDurationSeconds}–{VideoUploadLimits.UpperDurationSeconds}.");
        }

        var fake = options.Fake;
        return fake.UploadLifetimeSeconds is < 60 or > 24 * 60 * 60 || fake.ProcessingSeconds is < 0 or > 3600 || fake.DurationSeconds is < 1 or > 24 * 60 * 60
            ? ValidateOptionsResult.Fail(
                $"{VideoOptions.SectionName}:Fake needs UploadLifetimeSeconds 60–86400, ProcessingSeconds 0–3600 and DurationSeconds 1–86400.")
            : ValidateOptionsResult.Success;
    }
}

/// <summary>No provider is configured: every operation fails closed.</summary>
internal sealed class UnavailableVideoProvider : IVideoProvider
{
    public Task<VideoUploadTicket> CreateUploadAsync(Guid videoId, VideoUploadLimits limits, long sizeBytes, CancellationToken cancellationToken = default) =>
        throw new VideoProviderUnavailableException(VideoProviderFailure.NotConfigured);

    public Task<VideoProviderStatus> GetStatusAsync(string providerVideoId, CancellationToken cancellationToken = default) =>
        throw new VideoProviderUnavailableException(VideoProviderFailure.NotConfigured);

    public Task<VideoPreviewTicket> CreatePreviewAsync(string providerVideoId, TimeSpan lifetime, CancellationToken cancellationToken = default) =>
        throw new VideoProviderUnavailableException(VideoProviderFailure.NotConfigured);
}
