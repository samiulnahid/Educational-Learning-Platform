using System.Collections.Concurrent;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Infrastructure;
using LearningPlatform.Infrastructure.Email;
using LearningPlatform.Infrastructure.Identity.AccountTokens;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// S1.4c configuration: <c>Frontend:BaseUrl</c>, <c>Email:Delivery</c> and <c>AccountTokens</c> are validated
/// when a host starts (HTTPS outside Development; the log-only Development sender only in Development), and
/// the Development sender is the only component that logs an actionable link. No database is contacted.
/// </summary>
public sealed class EmailConfigurationTests
{
    private const string Token = EmailProbeController.Token;

    [Theory]
    [InlineData("Production", "https://www.example.com")]
    [InlineData("Staging", "https://staging.example.com/app/")]
    [InlineData("Development", "http://localhost:15300")]
    [InlineData("Development", "https://localhost:15300")]
    public void FrontendBaseUrl_Valid_IsAccepted(string environment, string baseUrl)
    {
        using var services = Build(environment, new() { ["Frontend:BaseUrl"] = baseUrl });

        Assert.Equal(baseUrl, services.GetRequiredService<IOptions<FrontendOptions>>().Value.BaseUrl);
    }

    [Theory]
    [InlineData("Production", null, "Frontend:BaseUrl is required")]
    [InlineData("Production", "", "Frontend:BaseUrl is required")]
    [InlineData("Production", "www.example.com", "must be an absolute http(s) URL")]
    [InlineData("Production", "/relative", "must be an absolute http(s) URL")]
    [InlineData("Production", "ftp://www.example.com", "must be an absolute http(s) URL")]
    [InlineData("Production", "javascript:alert(1)", "must be an absolute http(s) URL")]
    [InlineData("Production", "https://www.example.com/?next=x", "must be an absolute http(s) URL")]
    [InlineData("Production", "https://www.example.com/#x", "must be an absolute http(s) URL")]
    [InlineData("Production", "https://user:secret-marker@www.example.com", "must be an absolute http(s) URL")]
    [InlineData("Production", "http://www.example.com", "must use https outside Development")]
    [InlineData("Staging", "http://www.example.com", "must use https outside Development")]
    [InlineData("Testing", "http://localhost:15300", "must use https outside Development")]
    public void FrontendBaseUrl_Invalid_FailsValidation(string environment, string? baseUrl, string expected)
    {
        using var services = Build(environment, new() { ["Frontend:BaseUrl"] = baseUrl });

        var exception = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<FrontendOptions>>().Value);
        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-marker", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Production", null, "DisabledEmailSender")]
    [InlineData("Production", "Disabled", "DisabledEmailSender")]
    [InlineData("Development", null, "DisabledEmailSender")]
    [InlineData("Development", "Development", "DevelopmentEmailSender")]
    public void EmailDelivery_Valid_SelectsTheSender(string environment, string? delivery, string expectedSender)
    {
        using var services = Build(environment, new() { ["Email:Delivery"] = delivery });

        Assert.Equal(expectedSender, services.GetRequiredService<IEmailSender>().GetType().Name);
    }

    [Theory]
    [InlineData("Production", "Development", "allowed only in the Development environment")]
    [InlineData("Staging", "Development", "allowed only in the Development environment")]
    [InlineData("Testing", "Development", "allowed only in the Development environment")]
    [InlineData("Production", "Smtp", "must be 'Disabled' or 'Development'")]
    [InlineData("Development", "development", "must be 'Disabled' or 'Development'")]
    [InlineData("Production", "", "must be 'Disabled' or 'Development'")]
    public void EmailDelivery_Invalid_FailsValidation(string environment, string delivery, string expected)
    {
        using var services = Build(environment, new() { ["Email:Delivery"] = delivery });

        var exception = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IEmailSender>());
        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("AccountTokens:PasswordResetMinutes")]
    [InlineData("AccountTokens:InvitationDays")]
    [InlineData("AccountTokens:EmailVerificationHours")]
    public void AccountTokenLifetimes_NotPositive_FailValidation(string key)
    {
        using var services = Build("Production", new() { [key] = "0" });

        var exception = Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<AccountTokenOptions>>().Value);
        Assert.Contains("must be greater than 0", exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Frontend:BaseUrl", "", "Frontend:BaseUrl is required")]
    [InlineData("Frontend:BaseUrl", "http://frontend.test", "must use https outside Development")]
    [InlineData("Email:Delivery", "Development", "allowed only in the Development environment")]
    [InlineData("Email:Delivery", "Smtp", "must be 'Disabled' or 'Development'")]
    [InlineData("AccountTokens:PasswordResetMinutes", "0", "must be greater than 0")]
    public void ApiStart_InvalidSettings_Fails(string key, string value, string expected)
    {
        using var factory = new ApiFactory().WithWebHostBuilder(builder => builder.UseSetting(key, value));

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(expected, string.Join(" | ", Flatten(exception).Select(e => e.Message)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task DevelopmentSender_LogsTheMaskedRecipientAndTheLink_AndNothingElseSees()
    {
        var logs = new CapturingLoggerProvider();
        using var services = Build("Development", new() { ["Email:Delivery"] = "Development" }, logs);
        var sender = services.GetRequiredService<IEmailSender>();

        Assert.True(sender.CanDeliver);
        await sender.SendAsync(new EmailMessage("ada.lovelace@example.com", "Ada", "Reset", "Open https://frontend.test/en/reset-password#token=" + Token, "<p>html</p>"));

        var entry = Assert.Single(logs.Entries, e => e.Category.EndsWith("DevelopmentEmailSender", StringComparison.Ordinal));
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("a***@example.com", entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("ada.lovelace@", entry.Message, StringComparison.Ordinal);
        Assert.Contains("#token=" + Token, entry.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("<p>html</p>", entry.Message, StringComparison.Ordinal);
    }

    /// <summary>The Infrastructure registration on its own, as both hosts use it (no database is contacted).</summary>
    private static ServiceProvider Build(string environment, Dictionary<string, string?> settings, ILoggerProvider? logs = null)
    {
        var values = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = ApiFactory.UnreachablePostgres,
            ["ConnectionStrings:Redis"] = ApiFactory.UnreachableRedis,
            ["Localization:DefaultLanguage"] = "bn",
            ["DataProtection:Certificate:Path"] = TestCertificates.Shared.Path,
            ["DataProtection:Certificate:Password"] = TestCertificates.Shared.Password,
            ["Frontend:BaseUrl"] = "https://frontend.test",
        };
        // null means "not configured": the key is left out.
        foreach (var (key, value) in settings)
        {
            if (value is null)
            {
                values.Remove(key);
            }
            else
            {
                values[key] = value;
            }
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return new ServiceCollection()
            .AddLogging(builder =>
            {
                if (logs is not null)
                {
                    builder.AddProvider(logs);
                }
            })
            .AddSingleton<IHostEnvironment>(new TestHostEnvironment(environment))
            .AddInfrastructure(configuration)
            .BuildServiceProvider();
    }

    private static IEnumerable<Exception> Flatten(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            yield return current;
            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions.SelectMany(Flatten))
                {
                    yield return inner;
                }
            }
        }
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<(string Category, LogLevel Level, string Message)> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(categoryName, Entries);

        public void Dispose()
        {
        }

        private sealed class Logger(string category, ConcurrentQueue<(string, LogLevel, string)> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                entries.Enqueue((category, logLevel, formatter(state, exception)));
        }
    }
}
