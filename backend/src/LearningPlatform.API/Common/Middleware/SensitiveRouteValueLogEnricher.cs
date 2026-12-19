using Serilog.Core;
using Serilog.Events;

namespace LearningPlatform.API.Common.Middleware;

/// <summary>
/// Redacts the secret route values of the current request (<see cref="SensitiveRouteValues"/>) from every string
/// property of a log event written while that request runs. It covers what <see cref="SensitiveRouteValueMiddleware"/>
/// cannot: the ASP.NET Core hosting log scope captures the original <c>RequestPath</c> when the request starts and adds it
/// to every event of the request, and routing can log before the middleware runs. It also covers the events written while
/// an unhandled exception is handled (<see cref="SensitiveRouteValues"/> then reads the failed endpoint). Registered as an
/// <see cref="ILogEventEnricher"/> service (the host reads enrichers from the services), so it applies to the whole
/// pipeline; for a request without marked route values, and outside requests, it does nothing.
/// </summary>
public sealed class SensitiveRouteValueLogEnricher(IHttpContextAccessor httpContextAccessor) : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        ArgumentNullException.ThrowIfNull(propertyFactory);
        if (httpContextAccessor.HttpContext is not { } context)
        {
            return;
        }

        var secrets = SensitiveRouteValues.Of(context);
        if (secrets.Count == 0)
        {
            return;
        }

        foreach (var (name, value) in logEvent.Properties.ToArray())
        {
            if (value is ScalarValue { Value: string text } && Redact(text, secrets) is { } redacted)
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(name, new ScalarValue(redacted)));
            }
        }
    }

    private static string? Redact(string text, IReadOnlyList<(string Secret, string Placeholder)> secrets)
    {
        var result = text;
        foreach (var (secret, placeholder) in secrets)
        {
            result = result.Replace(secret, placeholder, StringComparison.Ordinal);
        }

        return string.Equals(result, text, StringComparison.Ordinal) ? null : result;
    }
}
