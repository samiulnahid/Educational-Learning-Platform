using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;

namespace LearningPlatform.API.Common.Middleware;

/// <summary>
/// Keeps secrets that travel in a request address out of the request path (L3.1 review L1: the fake video provider's
/// one-time upload token). For an endpoint marked with <see cref="SensitiveRouteValueAttribute"/>, each marked route
/// value's path segment becomes <c>redacted-{name}</c> (a placeholder that needs no escaping) in <c>Request.Path</c>
/// and the raw request target, so everything that reads the path from here on (the request log's <c>RequestPath</c>,
/// the exception and CSRF/Origin logs, the ProblemDetails <c>instance</c>) sees the redacted path. Values captured
/// before this middleware ran (the hosting log scope's <c>RequestPath</c> on every event of the request) are redacted
/// by <see cref="SensitiveRouteValueLogEnricher"/>. Every other request is left unchanged.
/// <para>
/// It runs after routing: <see cref="WebApplication"/> adds <c>UseRouting</c> at the start of the pipeline when the app
/// does not call it, so the endpoint is already selected and its route values captured, and the endpoint still receives
/// the real value. If routing ever moved after this middleware, a marked endpoint would no longer match (its requests
/// would fail visibly in tests), rather than leak.
/// </para>
/// </summary>
public sealed class SensitiveRouteValueMiddleware(RequestDelegate next)
{
    public Task InvokeAsync(HttpContext context)
    {
        var secrets = SensitiveRouteValues.Of(context);
        if (secrets.Count > 0 && context.Request.Path.Value is { Length: > 0 } path)
        {
            var segments = path.Split('/');
            for (var index = 0; index < segments.Length; index++)
            {
                foreach (var (secret, placeholder) in secrets)
                {
                    if (string.Equals(segments[index], secret, StringComparison.Ordinal))
                    {
                        segments[index] = placeholder;
                    }
                }
            }

            var redacted = string.Join('/', segments);
            context.Request.Path = new PathString(redacted);
            if (context.Features.Get<IHttpRequestFeature>() is { } request)
            {
                request.RawTarget = redacted + context.Request.QueryString.Value;
            }
        }

        return next(context);
    }
}

/// <summary>
/// The secret route values of the request's endpoint (<see cref="SensitiveRouteValueAttribute"/>), with their placeholders.
/// While an unhandled exception is handled, the exception handler has cleared the request's endpoint and route values
/// (before <c>GlobalExceptionHandler</c> and the request log write their events); the original ones are then read from
/// <see cref="IExceptionHandlerFeature"/>.
/// </summary>
public static class SensitiveRouteValues
{
    public static IReadOnlyList<(string Secret, string Placeholder)> Of(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var endpoint = context.GetEndpoint();
        var routeValues = context.Request.RouteValues;
        if (endpoint is null && context.Features.Get<IExceptionHandlerFeature>() is { Endpoint: { } failed } handled)
        {
            endpoint = failed;
            routeValues = handled.RouteValues ?? routeValues;
        }

        var marked = endpoint?.Metadata.GetOrderedMetadata<SensitiveRouteValueAttribute>();
        if (marked is not { Count: > 0 })
        {
            return [];
        }

        var secrets = new List<(string, string)>(marked.Count);
        foreach (var attribute in marked)
        {
            if (routeValues.TryGetValue(attribute.Name, out var value) && value is string { Length: > 0 } secret)
            {
                secrets.Add((secret, "redacted-" + attribute.Name));
            }
        }

        return secrets;
    }
}
