using LearningPlatform.API.Common.Cors;
using LearningPlatform.Contracts.Identity;
using Microsoft.Net.Http.Headers;

namespace LearningPlatform.API.Common.Security.Csrf;

/// <summary>
/// CSRF layer 3 (security-zone §5.2): every state-changing request to an endpoint must come from a
/// configured frontend origin. The <c>Origin</c> header decides when present; otherwise the origin of
/// the <c>Referer</c>. A request with neither, with <c>Origin: null</c>, or from any other origin is
/// rejected with <c>403 auth.origin_invalid</c> before authentication runs. Requests that match no
/// endpoint are left alone so they keep their 404 (D-12). There is no bypass.
/// </summary>
public sealed partial class OriginValidationMiddleware(RequestDelegate next, FrontendOrigins origins, ILogger<OriginValidationMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.GetEndpoint() is null || !SecurityProblem.IsStateChanging(context.Request.Method) || IsFromAllowedOrigin(context.Request))
        {
            await next(context);
            return;
        }

        // The header values are not logged: they are attacker-controlled.
        LogOriginRejected(logger, context.Request.Method, context.Request.Path);
        await SecurityProblem.WriteForbiddenAsync(context, AuthErrorCodes.OriginInvalid);
    }

    private bool IsFromAllowedOrigin(HttpRequest request)
    {
        if (request.Headers.TryGetValue(HeaderNames.Origin, out var origin))
        {
            return origin.Count == 1 && origins.IsAllowed(origin[0]);
        }

        return request.Headers.TryGetValue(HeaderNames.Referer, out var referer)
            && referer.Count == 1
            && origins.IsAllowed(FrontendOrigins.OriginOf(referer[0]));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected {Method} {Path}: Origin/Referer is not an allowed frontend origin")]
    private static partial void LogOriginRejected(ILogger logger, string method, PathString path);
}
