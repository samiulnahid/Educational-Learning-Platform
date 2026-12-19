using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Infrastructure.Video;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace LearningPlatform.IntegrationTests.Content;

/// <summary>
/// L3.1 video configuration without a host or database: no provider is allowed anywhere (it fails closed); the fake
/// provider only in Development and Testing; only known providers; the limits only in their ranges (D3).
/// </summary>
public sealed class VideoOptionsTests
{
    [Theory]
    [InlineData(null, "Production", true)]
    [InlineData("", "Staging", true)]
    [InlineData("Fake", "Development", true)]
    [InlineData("Fake", "Testing", true)]
    [InlineData("Fake", "Production", false)]
    [InlineData("Fake", "Staging", false)]
    [InlineData("fake", "Development", false)]
    [InlineData("Cloudflare", "Development", false)]
    public void Provider_FakeOnlyInDevelopmentAndTesting(string? provider, string environment, bool valid) =>
        Assert.Equal(valid, Validate(new VideoOptions { Provider = provider }, environment).Succeeded);

    [Theory]
    [InlineData(VideoUploadLimits.DefaultMaxBytes, VideoUploadLimits.DefaultMaxDurationSeconds, true)]
    [InlineData(VideoUploadLimits.MinBytes - 1, VideoUploadLimits.DefaultMaxDurationSeconds, false)]
    [InlineData(VideoUploadLimits.DefaultMaxBytes, VideoUploadLimits.UpperDurationSeconds + 1, false)]
    public void Limits_OnlyInTheirRanges(long maxBytes, int maxDurationSeconds, bool valid) =>
        Assert.Equal(valid, Validate(new VideoOptions { MaxUploadBytes = maxBytes, MaxDurationSeconds = maxDurationSeconds }, "Production").Succeeded);

    [Fact]
    public void Defaults_AreTwoGigabytesAndSixtyMinutes_WithNoProvider()
    {
        var options = new VideoOptions();
        Assert.Equal((null, 2L * 1024 * 1024 * 1024, 3600), (options.Provider, options.MaxUploadBytes, options.MaxDurationSeconds));
        Assert.True(Validate(options, "Production").Succeeded);
    }

    [Fact]
    public async Task UnavailableProvider_FailsEveryOperationClosed()
    {
        var provider = new UnavailableVideoProvider();
        await Assert.ThrowsAsync<VideoProviderUnavailableException>(() => provider.CreateUploadAsync(Guid.NewGuid(), VideoUploadLimits.Default));
        await Assert.ThrowsAsync<VideoProviderUnavailableException>(() => provider.GetStatusAsync("id"));
        await Assert.ThrowsAsync<VideoProviderUnavailableException>(() => provider.CreatePreviewAsync("id", TimeSpan.FromMinutes(1)));
    }

    private static Microsoft.Extensions.Options.ValidateOptionsResult Validate(VideoOptions options, string environment) =>
        new VideoOptionsValidator(new Environment(environment)).Validate(null, options);

    private sealed class Environment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "LearningPlatform.API";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
