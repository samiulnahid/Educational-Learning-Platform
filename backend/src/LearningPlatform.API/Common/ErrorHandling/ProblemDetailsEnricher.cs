using System.Diagnostics;
using LearningPlatform.API.Common.Middleware;
using LearningPlatform.Contracts.Common;
using Microsoft.AspNetCore.Http.Features;

namespace LearningPlatform.API.Common.ErrorHandling;

/// <summary>
/// Adds the platform's standard fields (<c>code</c>, <c>traceId</c>, <c>instance</c>) to every ProblemDetails response.
/// </summary>
public static class ProblemDetailsEnricher
{
    public const string CodeKey = "code";
    public const string TraceIdKey = "traceId";
    public const string CorrelationIdKey = "correlationId";

    public static void Enrich(ProblemDetailsContext context)
    {
        var problem = context.ProblemDetails;
        var httpContext = context.HttpContext;

        problem.Instance ??= httpContext.Request.Path;

        var traceId = Activity.Current?.Id
            ?? httpContext.Features.Get<IHttpActivityFeature>()?.Activity.Id
            ?? httpContext.TraceIdentifier;
        problem.Extensions[TraceIdKey] = traceId;

        if (httpContext.Items[CorrelationIdMiddleware.ItemKey] is string correlationId)
        {
            problem.Extensions[CorrelationIdKey] = correlationId;
        }

        if (!problem.Extensions.ContainsKey(CodeKey))
        {
            problem.Extensions[CodeKey] = DefaultCodeFor(problem);
        }
    }

    private static string DefaultCodeFor(Microsoft.AspNetCore.Mvc.ProblemDetails problem) => problem switch
    {
        Microsoft.AspNetCore.Mvc.ValidationProblemDetails => ErrorCodes.ValidationFailed,
        _ => problem.Status switch
        {
            StatusCodes.Status400BadRequest => ErrorCodes.BadRequest,
            StatusCodes.Status401Unauthorized => ErrorCodes.Unauthenticated,
            StatusCodes.Status403Forbidden => ErrorCodes.Forbidden,
            StatusCodes.Status404NotFound => ErrorCodes.NotFound,
            StatusCodes.Status405MethodNotAllowed => ErrorCodes.MethodNotAllowed,
            StatusCodes.Status409Conflict => ErrorCodes.Conflict,
            StatusCodes.Status422UnprocessableEntity => ErrorCodes.BusinessRuleViolation,
            StatusCodes.Status429TooManyRequests => ErrorCodes.RateLimitExceeded,
            StatusCodes.Status503ServiceUnavailable => ErrorCodes.ServiceUnavailable,
            _ => ErrorCodes.ServerError,
        },
    };
}
