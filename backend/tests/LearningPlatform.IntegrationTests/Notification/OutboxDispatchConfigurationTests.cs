using System.Diagnostics.Metrics;
using LearningPlatform.Application;
using LearningPlatform.Application.Notification.Dispatch;
using LearningPlatform.Domain.Notification;
using LearningPlatform.Infrastructure;
using LearningPlatform.Infrastructure.Notification;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace LearningPlatform.IntegrationTests.Notification;

/// <summary>
/// G1 S3 configuration and metrics (D-S3-3, D-S3-3a, D-S3-4). The section <c>Notification:Dispatch</c> holds only the
/// retry base and maximum delay, within the G1-4 limits (1 minute to 1 hour); a missing section means the approved
/// defaults, and invalid values or unknown keys stop the host at startup. API and Worker share
/// <c>AddInfrastructure</c>, so the startup validator is checked on that composition and once more through the real
/// API host. The meter's tags carry only fixed values. No database is contacted.
/// </summary>
public sealed class OutboxDispatchConfigurationTests
{
    private const string Section = NotificationDispatchOptions.SectionName;

    [Fact]
    public void MissingSection_UsesTheApprovedDefaults()
    {
        using var services = Build([]);

        services.GetRequiredService<IStartupValidator>().Validate();
        var settings = services.GetRequiredService<OutboxDispatchSettings>();

        Assert.Equal(OutboxDispatchSettings.Default, settings);
        Assert.Equal(TimeSpan.FromMinutes(1), settings.RetryBaseDelay);
        Assert.Equal(TimeSpan.FromHours(1), settings.RetryMaxDelay);
        Assert.Equal(8, OutboxDispatchSettings.MaxAttempts);
    }

    [Theory]
    [InlineData("60", "60")]
    [InlineData("60", "3600")]
    [InlineData("120", "1800")]
    [InlineData("3600", "3600")]
    public void ValuesWithinG1Four_AreApplied(string baseSeconds, string maxSeconds)
    {
        using var services = Build(new()
        {
            [$"{Section}:RetryBaseDelaySeconds"] = baseSeconds,
            [$"{Section}:RetryMaxDelaySeconds"] = maxSeconds,
        });

        services.GetRequiredService<IStartupValidator>().Validate();
        var settings = services.GetRequiredService<OutboxDispatchSettings>();

        Assert.Equal(TimeSpan.FromSeconds(int.Parse(baseSeconds, System.Globalization.CultureInfo.InvariantCulture)), settings.RetryBaseDelay);
        Assert.Equal(TimeSpan.FromSeconds(int.Parse(maxSeconds, System.Globalization.CultureInfo.InvariantCulture)), settings.RetryMaxDelay);
        Assert.Equal(OutboxDispatchSettings.Default with { RetryBaseDelay = settings.RetryBaseDelay, RetryMaxDelay = settings.RetryMaxDelay }, settings);
    }

    [Theory]
    [InlineData("RetryBaseDelaySeconds", "59", "RetryBaseDelaySeconds must be between 60 and 3600")]
    [InlineData("RetryBaseDelaySeconds", "0", "RetryBaseDelaySeconds must be between 60 and 3600")]
    [InlineData("RetryBaseDelaySeconds", "-1", "RetryBaseDelaySeconds must be between 60 and 3600")]
    [InlineData("RetryBaseDelaySeconds", "3601", "RetryBaseDelaySeconds must be between 60 and 3600")]
    [InlineData("RetryMaxDelaySeconds", "3601", "RetryMaxDelaySeconds must be between RetryBaseDelaySeconds and 3600")]
    [InlineData("RetryMaxDelaySeconds", "59", "RetryMaxDelaySeconds must be between RetryBaseDelaySeconds and 3600")]
    [InlineData("RetryBaseDelaySeconds", "abc", "RetryBaseDelaySeconds")]
    [InlineData("RetryBaseDelaySeconds", "60.5", "RetryBaseDelaySeconds")]
    [InlineData("RetryMaxDelaySeconds", "1h", "RetryMaxDelaySeconds")]
    [InlineData("MaxAttempts", "20", "MaxAttempts")]
    [InlineData("Foo", "1", "Foo")]
    public void InvalidValuesOrUnknownKeys_StopTheStartup(string key, string value, string expected)
    {
        using var services = Build(new() { [$"{Section}:{key}"] = value });

        var exception = Assert.ThrowsAny<Exception>(() => services.GetRequiredService<IStartupValidator>().Validate());

        Assert.Contains(expected, Messages(exception), StringComparison.Ordinal);
    }

    [Fact]
    public void AMaximumBelowTheBase_StopsTheStartup()
    {
        using var services = Build(new()
        {
            [$"{Section}:RetryBaseDelaySeconds"] = "600",
            [$"{Section}:RetryMaxDelaySeconds"] = "300",
        });

        var exception = Assert.ThrowsAny<Exception>(() => services.GetRequiredService<IStartupValidator>().Validate());

        Assert.Contains("RetryMaxDelaySeconds must be between RetryBaseDelaySeconds and 3600", Messages(exception), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("RetryMaxDelaySeconds", "3601", "RetryMaxDelaySeconds must be between RetryBaseDelaySeconds and 3600")]
    [InlineData("RetryBaseDelaySeconds", "59", "RetryBaseDelaySeconds must be between 60 and 3600")]
    [InlineData("MaxAttempts", "20", "MaxAttempts")]
    public void ApiStart_InvalidDispatchSettings_Fails(string key, string value, string expected)
    {
        using var factory = new ApiFactory().WithWebHostBuilder(builder => builder.UseSetting($"{Section}:{key}", value));

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains(expected, Messages(exception), StringComparison.Ordinal);
    }

    [Fact]
    public void TheMeter_TagsOnlyFixedValues_ForEveryCall()
    {
        using var services = Build([]);
        var meterFactory = services.GetRequiredService<IMeterFactory>();
        var metrics = services.GetRequiredService<IOutboxDispatchMetrics>();
        var measurements = new List<(string Instrument, double Value, KeyValuePair<string, object?>[] Tags)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == "LearningPlatform.Notification.Outbox" && ReferenceEquals(instrument.Meter.Scope, meterFactory))
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((i, v, tags, _) => measurements.Add((i.Name, v, tags.ToArray())));
        listener.SetMeasurementEventCallback<double>((i, v, tags, _) => measurements.Add((i.Name, v, tags.ToArray())));
        listener.Start();

        foreach (var stop in Enum.GetValues<OutboxDispatchStop>())
        {
            metrics.CycleCompleted(stop);
        }

        metrics.BatchesCompleted(expired: 3, deadLetteredAtLimit: 2);
        foreach (var kind in Enum.GetValues<OutboxMessageKind>())
        {
            metrics.MessageClaimed(kind, takeover: false);
            metrics.MessageClaimed(kind, takeover: true);
            metrics.RetryScheduled(kind, TimeSpan.FromSeconds(42));
            foreach (var result in Enum.GetValues<OutboxProviderResult>())
            {
                metrics.ProviderCalled(kind, result, TimeSpan.FromMilliseconds(250));
            }

            foreach (var outcome in Enum.GetValues<OutboxDispatchOutcome>())
            {
                metrics.OutcomeRecorded(kind, outcome);
            }
        }

        foreach (var failure in Enum.GetValues<OutboxPayloadFailure>())
        {
            metrics.PayloadUnprotectFailed(failure);
        }

        var allowed = new Dictionary<string, HashSet<string>>
        {
            ["stop"] = ["none", "delivery_disabled", "key_ring_unavailable", "cancelled", "insufficient_lease", "failure"],
            ["kind"] = ["password_reset", "invitation"],
            ["claim"] = ["due", "takeover"],
            ["failure"] = ["key_ring_unavailable", "key_unavailable", "invalid", "unknown"],
            ["result"] = ["accepted", "failed", "timed_out", "not_submitted"],
            ["outcome"] =
            [
                "sent", "retry_scheduled", "retry_parked", "held", "released", "cancelled", "expired",
                "dead_lettered_invalid", "dead_lettered_attempts", "fenced", "write_failed",
            ],
        };
        Assert.NotEmpty(measurements);
        foreach (var (_, _, tags) in measurements)
        {
            foreach (var (key, value) in tags)
            {
                Assert.True(allowed.TryGetValue(key, out var values), $"unexpected tag key '{key}'");
                Assert.Contains(Assert.IsType<string>(value), values);
            }
        }

        // Every enum value has its own fixed tag (none falls through to "other").
        Assert.Equal(Enum.GetValues<OutboxDispatchStop>().Length, Distinct(measurements, "learning_platform.outbox.dispatch.cycles", "stop"));
        Assert.Equal(Enum.GetValues<OutboxDispatchOutcome>().Length, Distinct(measurements, "learning_platform.outbox.messages.outcomes", "outcome"));
        Assert.Equal(Enum.GetValues<OutboxProviderResult>().Length, Distinct(measurements, "learning_platform.outbox.provider.attempts", "result"));
        Assert.Equal(Enum.GetValues<OutboxPayloadFailure>().Length, Distinct(measurements, "learning_platform.outbox.payload.unprotect_failures", "failure"));
        Assert.Equal(3, Assert.Single(measurements, m => m.Instrument == "learning_platform.outbox.sweep.expired").Value);
        Assert.Equal(2, Assert.Single(measurements, m => m.Instrument == "learning_platform.outbox.attempt_limit.dead_lettered").Value);
        Assert.All(
            measurements.Where(m => m.Instrument == "learning_platform.outbox.retry.delay"),
            m => Assert.Equal(42, m.Value));
        Assert.All(
            measurements.Where(m => m.Instrument == "learning_platform.outbox.provider.duration"),
            m => Assert.Equal(0.25, m.Value, precision: 6));
    }

    private static int Distinct(
        List<(string Instrument, double Value, KeyValuePair<string, object?>[] Tags)> measurements, string instrument, string key) =>
        measurements.Where(m => m.Instrument == instrument)
            .Select(m => (string)m.Tags.Single(t => t.Key == key).Value!)
            .Distinct(StringComparer.Ordinal)
            .Count();

    private static ServiceProvider Build(Dictionary<string, string?> settings)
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
        foreach (var (key, value) in settings)
        {
            values[key] = value;
        }

        var configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return new ServiceCollection()
            .AddLogging()
            .AddSingleton<IHostEnvironment>(new TestHostEnvironment("Production"))
            .AddApplication()
            .AddInfrastructure(configuration)
            .BuildServiceProvider();
    }

    private static string Messages(Exception exception) => string.Join(" | ", Flatten(exception).Select(e => e.Message));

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
}
