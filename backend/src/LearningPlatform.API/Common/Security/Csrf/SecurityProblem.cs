using LearningPlatform.API.Common.ErrorHandling;
using LearningPlatform.API.Resources;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace LearningPlatform.API.Common.Security.Csrf;

/// <summary>
/// Writes a localized <c>403</c> ProblemDetails for a rejected request (title and detail from
/// <c>ErrorMessages</c> by code; <c>traceId</c> and <c>correlationId</c> added by the enricher).
/// Nothing from the request is echoed back.
/// </summary>
internal static class SecurityProblem
{
    public static async Task WriteForbiddenAsync(HttpContext context, string code)
    {
        var localizer = context.RequestServices.GetRequiredService<IStringLocalizer<ErrorMessages>>();
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status403Forbidden,
            Title = localizer[$"{code}.title"],
            Detail = localizer[$"{code}.detail"],
        };
        problem.Extensions[ProblemDetailsEnricher.CodeKey] = code;

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.RequestServices.GetRequiredService<IProblemDetailsService>().WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problem,
        });
    }

    /// <summary>GET, HEAD, OPTIONS and TRACE never change state; every other method does.</summary>
    public static bool IsStateChanging(string method) =>
        !(HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method));
}
