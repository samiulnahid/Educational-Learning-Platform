using LearningPlatform.Application.Notification.Dispatch;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LearningPlatform.Infrastructure.Notification;

/// <summary>
/// Section <c>Notification:Dispatch</c> (G1 S3, D-S3-3): the only configurable dispatcher values, the retry backoff's
/// base and maximum delay, and only within the approved G1-4 limits (1 minute to 1 hour). A missing section means the
/// approved defaults. The attempt limit (8, D-S3-3a) and every other dispatcher value are fixed in
/// <see cref="OutboxDispatchSettings"/>. Unknown keys, values that are not whole numbers and values outside the limits
/// stop the host at startup (API and Worker). No secrets belong here.
/// </summary>
public sealed class NotificationDispatchOptions
{
    public const string SectionName = "Notification:Dispatch";

    /// <summary>The backoff base after a provider failure or timeout, in seconds (60–3600; default 60).</summary>
    public int RetryBaseDelaySeconds { get; set; } = (int)OutboxDispatchSettings.MinimumRetryDelay.TotalSeconds;

    /// <summary>The backoff cap, in seconds (from <see cref="RetryBaseDelaySeconds"/> to 3600; default 3600).</summary>
    public int RetryMaxDelaySeconds { get; set; } = (int)OutboxDispatchSettings.MaximumRetryDelay.TotalSeconds;

    internal static void Register(IServiceCollection services, IConfiguration configuration)
    {
        var minimum = (int)OutboxDispatchSettings.MinimumRetryDelay.TotalSeconds;
        var maximum = (int)OutboxDispatchSettings.MaximumRetryDelay.TotalSeconds;
        services.AddOptions<NotificationDispatchOptions>()
            .Bind(configuration.GetSection(SectionName), binder => binder.ErrorOnUnknownConfiguration = true)
            .Validate(
                options => options.RetryBaseDelaySeconds >= minimum && options.RetryBaseDelaySeconds <= maximum,
                $"{SectionName}:RetryBaseDelaySeconds must be between {minimum} and {maximum} (G1-4).")
            .Validate(
                options => options.RetryMaxDelaySeconds >= options.RetryBaseDelaySeconds && options.RetryMaxDelaySeconds <= maximum,
                $"{SectionName}:RetryMaxDelaySeconds must be between RetryBaseDelaySeconds and {maximum} (G1-4).")
            .ValidateOnStart();

        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<NotificationDispatchOptions>>().Value;
            var settings = OutboxDispatchSettings.Default with
            {
                RetryBaseDelay = TimeSpan.FromSeconds(options.RetryBaseDelaySeconds),
                RetryMaxDelay = TimeSpan.FromSeconds(options.RetryMaxDelaySeconds),
            };
            settings.Validate();
            return settings;
        });
    }
}
