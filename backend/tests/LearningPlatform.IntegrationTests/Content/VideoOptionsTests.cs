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

    // ---------------------------------------------------------------- the token never comes from an appsettings file

    [Theory]
    [InlineData("CloudflareStream", "Production")]
    [InlineData("Fake", "Development")]
    [InlineData("", "Production")]
    public void ApiToken_FromAnAppSettingsFile_StopsTheHost_WhateverTheProvider(string provider, string environment)
    {
        var directory = Directory.CreateTempSubdirectory("lp-video-options-");
        try
        {
            var file = Path.Combine(directory.FullName, "appsettings.Development.json");
            File.WriteAllText(file, $$"""{ "Video": { "CloudflareStream": { "ApiToken": "{{Token}}" } } }""");
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(CloudflareSettings(provider, token: null))
                .AddJsonFile(file)
                .Build();

            using var services = Build(configuration, environment);
            var failure = Assert.Throws<Microsoft.Extensions.Options.OptionsValidationException>(
                () => services.GetRequiredService<Microsoft.Extensions.Options.IOptions<VideoOptions>>().Value);
            Assert.Contains("never from an appsettings file", failure.Message, StringComparison.Ordinal);
            Assert.DoesNotContain(Token, failure.Message, StringComparison.Ordinal);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// A token written in an appsettings file is refused even when a later source overrides it: an empty environment
    /// variable (<c>Video__CloudflareStream__ApiToken=</c>, as a container's environment can hold it; Windows cannot
    /// hold an empty environment variable, so an in-memory source stands in for it) or a real token from the
    /// environment. The refusal names neither value.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ApiToken_InAnAppSettingsFile_OverriddenByAnEnvironmentVariable_StillStopsTheHost(bool emptyOverride)
    {
        const string fileToken = "FILE_token-0123456789abcdefghijklmn";
        WithTemporaryDirectory(directory =>
        {
            var builder = new ConfigurationBuilder()
                .AddInMemoryCollection(CloudflareSettings("CloudflareStream", token: null))
                .AddJsonFile(AppSettingsFile(directory, "appsettings.Production.json", fileToken));
            var prefix = $"LP_TEST_{Guid.NewGuid():N}_";
            if (emptyOverride)
            {
                builder.AddInMemoryCollection(new Dictionary<string, string?> { ["Video:CloudflareStream:ApiToken"] = "" });
            }
            else
            {
                System.Environment.SetEnvironmentVariable($"{prefix}Video__CloudflareStream__ApiToken", Token);
                builder.AddEnvironmentVariables(prefix);
            }

            try
            {
                var configuration = builder.Build();
                Assert.Equal(emptyOverride ? "" : Token, configuration["Video:CloudflareStream:ApiToken"]);

                using var services = Build(configuration, "Production");
                var failure = Assert.Throws<Microsoft.Extensions.Options.OptionsValidationException>(
                    () => services.GetRequiredService<Microsoft.Extensions.Options.IOptions<VideoOptions>>().Value);
                Assert.Contains("never from an appsettings file", failure.Message, StringComparison.Ordinal);
                Assert.DoesNotContain(fileToken, failure.Message, StringComparison.Ordinal);
                Assert.DoesNotContain(Token, failure.Message, StringComparison.Ordinal);
            }
            finally
            {
                System.Environment.SetEnvironmentVariable($"{prefix}Video__CloudflareStream__ApiToken", null);
            }
        });
    }

    /// <summary>A token from the environment is accepted, also over an empty placeholder in an appsettings file.</summary>
    [Fact]
    public void ApiToken_FromEnvironmentVariables_IsAccepted()
    {
        WithTemporaryDirectory(directory =>
        {
            var prefix = $"LP_TEST_{Guid.NewGuid():N}_";
            System.Environment.SetEnvironmentVariable($"{prefix}Video__CloudflareStream__ApiToken", Token);
            try
            {
                var configuration = new ConfigurationBuilder()
                    .AddInMemoryCollection(CloudflareSettings("CloudflareStream", token: null))
                    .AddJsonFile(AppSettingsFile(directory, "appsettings.json", ""))
                    .AddEnvironmentVariables(prefix)
                    .Build();

                using var services = Build(configuration, "Production");
                Assert.IsType<CloudflareStreamVideoProvider>(services.GetRequiredService<IVideoProvider>());
                Assert.Equal(Token, services.GetRequiredService<Microsoft.Extensions.Options.IOptions<VideoOptions>>().Value.CloudflareStream.ApiToken);
            }
            finally
            {
                System.Environment.SetEnvironmentVariable($"{prefix}Video__CloudflareStream__ApiToken", null);
            }
        });
    }

    /// <summary>
    /// A token from user-secrets is accepted, also over an empty placeholder in an appsettings file. User-secrets is a
    /// <c>secrets.json</c> file loaded as JSON (what <c>AddUserSecrets</c> adds); a temporary one stands in for the
    /// developer's profile, which the test never reads.
    /// </summary>
    [Fact]
    public void ApiToken_FromUserSecrets_IsAccepted()
    {
        WithTemporaryDirectory(directory =>
        {
            var secrets = Directory.CreateDirectory(Path.Combine(directory, "secrets")).FullName;
            File.WriteAllText(Path.Combine(secrets, "secrets.json"), $$"""{ "Video:CloudflareStream:ApiToken": "{{Token}}" }""");
            using var files = new PhysicalFileProvider(secrets);
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(CloudflareSettings("CloudflareStream", token: null))
                .AddJsonFile(AppSettingsFile(directory, "appsettings.Development.json", ""))
                .AddJsonFile(files, "secrets.json", optional: false, reloadOnChange: false)
                .Build();

            using var services = Build(configuration, "Development");
            Assert.IsType<CloudflareStreamVideoProvider>(services.GetRequiredService<IVideoProvider>());
            Assert.Equal(Token, services.GetRequiredService<Microsoft.Extensions.Options.IOptions<VideoOptions>>().Value.CloudflareStream.ApiToken);
        });
    }

    private static string AppSettingsFile(string directory, string name, string token)
    {
        var file = Path.Combine(directory, name);
        File.WriteAllText(file, $$"""{ "Video": { "CloudflareStream": { "ApiToken": "{{token}}" } } }""");
        return file;
    }

    private static void WithTemporaryDirectory(Action<string> test)
    {
        var directory = Directory.CreateTempSubdirectory("lp-video-options-");
        try
        {
            test(directory.FullName);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    // ---------------------------------------------------------------- the shipped configuration files

    /// <summary>
    /// The API's and the Worker's own appsettings files: Development runs the fake provider with no Cloudflare setting
    /// or secret; every other environment has no provider (it fails closed); the Worker sets no provider anywhere, so it
    /// never polls (D1); and no file holds a Cloudflare Stream token.
    /// </summary>
    [Fact]
    public void ShippedAppSettings_DevelopmentUsesTheFakeProvider_WithoutCloudflare_AndNoFileHoldsAToken()
    {
        var api = ProjectDirectory("LearningPlatform.API");
        var worker = ProjectDirectory("LearningPlatform.Worker");

        using (var development = Build(Shipped(api, "Development"), "Development"))
        {
            Assert.IsType<FakeVideoProvider>(development.GetRequiredService<IVideoProvider>());
            Assert.Null(development.GetRequiredService<Microsoft.Extensions.Options.IOptions<VideoOptions>>().Value.CloudflareStream.ApiToken);
        }

        using (var production = Build(Shipped(api, "Production"), "Production"))
        {
            Assert.IsType<UnavailableVideoProvider>(production.GetRequiredService<IVideoProvider>());
        }

        foreach (var environment in new[] { "Development", "Production" })
        {
            var options = new VideoOptions();
            Shipped(worker, environment).GetSection(VideoOptions.SectionName).Bind(options);
            Assert.False(LearningPlatform.Infrastructure.Hosting.VideoStatusSyncJob.IsEnabled(options), $"The Worker polls in {environment}.");
        }

        foreach (var file in Directory.GetFiles(api, "appsettings*.json").Concat(Directory.GetFiles(worker, "appsettings*.json")))
        {
            var single = new ConfigurationBuilder().AddJsonFile(file).Build();
            Assert.True(string.IsNullOrEmpty(single["Video:CloudflareStream:ApiToken"]), $"{Path.GetFileName(file)} holds a Cloudflare Stream token.");
        }
    }

    private static Dictionary<string, string?> CloudflareSettings(string provider, string? token)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Video:Provider"] = provider,
            ["Video:CloudflareStream:AccountId"] = Account,
            ["Video:CloudflareStream:CustomerCode"] = "abc123",
        };
        if (token is not null)
        {
            settings["Video:CloudflareStream:ApiToken"] = token;
        }

        return settings;
    }

    private static ServiceProvider Build(IConfiguration configuration, string environment)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IHostEnvironment>(new Environment(environment));
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(new CloudflareStreamTransport(new StubHandler(_ => throw new InvalidOperationException("No request may leave the test."))));
        VideoOptions.Register(services, configuration);
        return services.BuildServiceProvider();
    }

    /// <summary>A project's appsettings.json and appsettings.{environment}.json, as its host loads them (no secrets).</summary>
    private static IConfigurationRoot Shipped(string projectDirectory, string environment) =>
        new ConfigurationBuilder()
            .AddJsonFile(Path.Combine(projectDirectory, "appsettings.json"), optional: false)
            .AddJsonFile(Path.Combine(projectDirectory, $"appsettings.{environment}.json"), optional: true)
            .Build();

    private static string ProjectDirectory(string project)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "src", project);
            if (File.Exists(Path.Combine(candidate, "appsettings.json")))
            {
                return candidate;
            }
        }

        throw new InvalidOperationException($"The {project} project directory was not found above the test output.");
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
