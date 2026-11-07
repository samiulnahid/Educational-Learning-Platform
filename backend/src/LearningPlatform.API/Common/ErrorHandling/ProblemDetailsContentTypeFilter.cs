using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace LearningPlatform.API.Common.ErrorHandling;

/// <summary>
/// Labels every ProblemDetails a controller returns as <c>application/problem+json</c> (RFC 9457, S1.8): the
/// model-binding <c>400</c> for an unreadable body (from <c>[ApiController]</c>) and the <c>Result</c> errors of
/// <see cref="ApiControllerBase"/>. Without it, <c>[Produces("application/json")]</c> on the base class (kept: it
/// describes the success bodies in the OpenAPI document) would label error bodies <c>application/json</c>.
/// Middleware errors (exception handler, status-code pages, Origin/CSRF checks, rate limiter, authentication) are
/// written as <c>application/problem+json</c> already.
/// </summary>
internal sealed class ProblemDetailsContentTypeFilter : IAlwaysRunResultFilter, IOrderedFilter
{
    public const string ProblemJson = "application/problem+json";

    /// <summary>Last of the result filters, so it overrides the content type <c>[Produces]</c> sets.</summary>
    public int Order => int.MaxValue;

    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is ObjectResult { Value: ProblemDetails } result)
        {
            result.ContentTypes.Clear();
            result.ContentTypes.Add(ProblemJson);
        }
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
