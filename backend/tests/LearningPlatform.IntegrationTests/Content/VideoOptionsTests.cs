using System.Net;
using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Infrastructure.Video;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace LearningPlatform.IntegrationTests.Content;

/// <summary>
/// L3.1 video configuration without a host or database: no provider is allowed anywhere (it fails closed); the fake
/// provider only in Development and Testing; only known providers; the limits only in their ranges (D3). L3.2a: Cloudflare
/// Stream in any environment, only with a well-formed account id, customer code, token and upload lifetime, and a
/// refusal message that never repeats a value.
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
    [InlineData("cloudflarestream", "Production", false)]
    public void Provider_FakeOnlyInDevelopmentAndTesting(string? provider, string environment, bool valid) =>
        Assert.Equal(valid, Validate(new VideoOptions { Provider = provider }, environment).Succeeded);

    private const string Account = "0123456789abcdef0123456789abcdef";
    private const string Token = "TOKEN_value-1234567890abcdefghij";

    [Theory]
    [InlineData(Account, "abc123", Token, 3600, true)]
    [InlineData(Account, "abc123", Token, 300, true)]
    [InlineData(Account, "abc123", Token, 21600, true)]
    [InlineData(Account, "abc123", Token, 299, false)]
    [InlineData(Account, "abc123", Token, 21601, false)]
    [InlineData(null, "abc123", Token, 3600, false)]
    [InlineData("0123456789ABCDEF0123456789ABCDEF", "abc123", Token, 3600, false)]
    [InlineData("0123456789abcdef", "abc123", Token, 3600, false)]
    [InlineData(Account, null, Token, 3600, false)]
    [InlineData(Account, "customer-abc", Token, 3600, false)]
    [InlineData(Account, "ABC", Token, 3600, false)]
    [InlineData(Account, "abc123", null, 3600, false)]
    [InlineData(Account, "abc123", "short", 3600, false)]
    [InlineData(Account, "abc123", "with space inside the token value", 3600, false)]
    public void CloudflareStream_NeedsEverySettingWellFormed_InAnyEnvironment(string? accountId, string? customerCode, string? apiToken, int lifetime, bool valid)
    {
        foreach (var environment in new[] { "Production", "Staging", "Development" })
        {
            var options = new VideoOptions
            {
                Provider = VideoOptions.CloudflareStreamProvider,
                CloudflareStream = new CloudflareStreamOptions { AccountId = accountId, CustomerCode = customerCode, ApiToken = apiToken, UploadLifetimeSeconds = lifetime },
            };
            Assert.Equal(valid, Validate(options, environment).Succeeded);
        }
    }

    [Fact]
    public async Task CloudflareStream_IsBoundFromConfiguration_AndUsesTheRegisteredTransport()
    {
        var calls = new List<string>();
        var services = new ServiceCollection();
        services.AddSingleton<IHostEnvironment>(new Environment("Production"));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new CloudflareStreamTransport(new StubHandler(request =>
        {
            calls.Add($"{request.Method} {request.RequestUri!.AbsoluteUri} {request.Headers.Authorization}");
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        })));
        VideoOptions.Register(services, new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Video:Provider"] = "CloudflareStream",
            ["Video:CloudflareStream:AccountId"] = Account,
            ["Video:CloudflareStream:CustomerCode"] = "abc123",
            ["Video:CloudflareStream:ApiToken"] = Token,
        }).Build());
        await using var provider = services.BuildServiceProvider();

        var video = Assert.IsType<CloudflareStreamVideoProvider>(provider.GetRequiredService<IVideoProvider>());
        Assert.Equal(VideoProviderState.Missing, (await video.GetStatusAsync("abc")).State);
        Assert.Equal($"GET https://api.cloudflare.com/client/v4/accounts/{Account}/stream/abc Bearer {Token}", Assert.Single(calls));
    }

    [Fact]
    public void CloudflareStream_Refusal_NeverRepeatsTheToken()
    {
        var options = new VideoOptions
        {
            Provider = VideoOptions.CloudflareStreamProvider,
            CloudflareStream = new CloudflareStreamOptions { AccountId = "not-an-account", CustomerCode = "abc", ApiToken = Token },
        };
        var result = Validate(options, "Production");
        Assert.True(result.Failed);
        Assert.DoesNotContain(Token, result.FailureMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("not-an-account", result.FailureMessage, StringComparison.Ordinal);
    }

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
        await Assert.ThrowsAsync<VideoProviderUnavailableException>(() => provider.CreateUploadAsync(Guid.NewGuid(), VideoUploadLimits.Default, 1_000));
        await Assert.ThrowsAsync<VideoProviderUnavailableException>(() => provider.GetStatusAsync("id"));
        await Assert.ThrowsAsync<VideoProviderUnavailableException>(() => provider.CreatePreviewAsync("id", TimeSpan.FromMinutes(1)));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(answer(request));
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
