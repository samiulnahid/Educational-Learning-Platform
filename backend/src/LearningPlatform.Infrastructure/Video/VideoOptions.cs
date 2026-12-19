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
/// </list>
/// Cloudflare Stream arrives with L3.2. <c>MaxUploadBytes</c> and <c>MaxDurationSeconds</c> are owner decision D3's
/// limits (defaults 2 GB and 60 minutes; ranges in <see cref="VideoUploadLimits"/>). No secrets belong in configuration
/// files.
/// </summary>
public sealed class VideoOptions
{
    public const string SectionName = "Video";
    public const string FakeProvider = "Fake";

    public string? Provider { get; set; }

    public long MaxUploadBytes { get; set; } = VideoUploadLimits.DefaultMaxBytes;

    public int MaxDurationSeconds { get; set; } = VideoUploadLimits.DefaultMaxDurationSeconds;

    public FakeVideoProviderOptions Fake { get; set; } = new();

    internal static void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<VideoOptions>()
            .Bind(configuration.GetSection(SectionName), binder => binder.ErrorOnUnknownConfiguration = true)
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
            return options.Provider == FakeProvider
                ? new FakeVideoProvider(options.Fake, provider.GetRequiredService<TimeProvider>())
                : new UnavailableVideoProvider();
        });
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

internal sealed class VideoOptionsValidator(IHostEnvironment environment) : IValidateOptions<VideoOptions>
{
    public ValidateOptionsResult Validate(string? name, VideoOptions options)
    {
        if (!string.IsNullOrEmpty(options.Provider) && options.Provider != VideoOptions.FakeProvider)
        {
            return ValidateOptionsResult.Fail($"{VideoOptions.SectionName}:Provider must be empty or '{VideoOptions.FakeProvider}'. Cloudflare Stream comes with L3.2.");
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
    public Task<VideoUploadTicket> CreateUploadAsync(Guid videoId, VideoUploadLimits limits, CancellationToken cancellationToken = default) =>
        throw new VideoProviderUnavailableException();

    public Task<VideoProviderStatus> GetStatusAsync(string providerVideoId, CancellationToken cancellationToken = default) =>
        throw new VideoProviderUnavailableException();

    public Task<VideoPreviewTicket> CreatePreviewAsync(string providerVideoId, TimeSpan lifetime, CancellationToken cancellationToken = default) =>
        throw new VideoProviderUnavailableException();
}
