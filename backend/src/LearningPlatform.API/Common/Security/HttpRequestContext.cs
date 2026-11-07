using System.Diagnostics;
using LearningPlatform.API.Common.Middleware;
using LearningPlatform.Application.Common.Abstractions;

namespace LearningPlatform.API.Common.Security;

/// <summary>
/// <see cref="IRequestContext"/> for HTTP requests: client IP, user agent, the
/// <c>X-Correlation-Id</c> set by <see cref="CorrelationIdMiddleware"/> and the W3C trace id.
/// Behind a reverse proxy the IP becomes the forwarded client address once forwarded headers are
/// configured (deployment step). Outside a request every value is <c>null</c>.
/// </summary>
public sealed class HttpRequestContext(IHttpContextAccessor httpContextAccessor) : IRequestContext
{
    public string? IpAddress
    {
        get
        {
            var address = httpContextAccessor.HttpContext?.Connection.RemoteIpAddress;
            return address is null ? null : (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
        }
    }

    public string? UserAgent =>
        httpContextAccessor.HttpContext?.Request.Headers.UserAgent.ToString() is { Length: > 0 } userAgent ? userAgent : null;

    public string? CorrelationId =>
        httpContextAccessor.HttpContext?.Items[CorrelationIdMiddleware.ItemKey] as string;

    public string? TraceId =>
        Activity.Current?.TraceId.ToString() ?? httpContextAccessor.HttpContext?.TraceIdentifier;
}
