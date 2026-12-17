using System.Diagnostics;
using System.Globalization;
using System.Resources;
using LearningPlatform.API.Common.Middleware;
using LearningPlatform.API.Resources;
using LearningPlatform.Contracts.Common;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Localization;

namespace LearningPlatform.API.Common.ErrorHandling;

/// <summary>
/// Adds the platform's standard fields (<c>code</c>, <c>traceId</c>, <c>instance</c>) to every ProblemDetails response,
/// and translates ASP.NET Core's built-in English titles into the request's language.
/// </summary>
public static class ProblemDetailsEnricher
{
    // Neutral (English) resources: used to recognize ASP.NET Core's default titles.
    private static readonly ResourceManager NeutralMessages = new(typeof(ErrorMessages));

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

        LocalizeFrameworkTitle(problem, httpContext);
    }

    /// <summary>
    /// Replaces a title only when it is ASP.NET Core's built-in English title for that code (or missing).
    /// Titles set explicitly (exception handler, module <c>Error</c> messages) are left unchanged.
    /// </summary>
    private static void LocalizeFrameworkTitle(Microsoft.AspNetCore.Mvc.ProblemDetails problem, HttpContext httpContext)
    {
        if (problem.Extensions[CodeKey] is not string code)
        {
            return;
        }

        var key = $"{code}.framework_title";
        var defaultTitle = NeutralMessages.GetString(key, CultureInfo.InvariantCulture);
        if (defaultTitle is null || (problem.Title is not null && problem.Title != defaultTitle))
        {
            return;
        }

        var localizer = httpContext.RequestServices.GetService<IStringLocalizer<ErrorMessages>>();
        var localized = localizer?[key];
        if (localized is { ResourceNotFound: false })
        {
            problem.Title = localized.Value;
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
            StatusCodes.Status413PayloadTooLarge => ErrorCodes.PayloadTooLarge,
            StatusCodes.Status422UnprocessableEntity => ErrorCodes.BusinessRuleViolation,
            StatusCodes.Status429TooManyRequests => ErrorCodes.RateLimitExceeded,
            StatusCodes.Status503ServiceUnavailable => ErrorCodes.ServiceUnavailable,
            _ => ErrorCodes.ServerError,
        },
    };
}
