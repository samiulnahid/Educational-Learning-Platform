using LearningPlatform.API.Common.ErrorHandling;
using LearningPlatform.API.Resources;
using LearningPlatform.Application.Common.Results;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace LearningPlatform.API.Common;

/// <summary>
/// Base class for API controllers. Provides mapping from Application <see cref="Error"/>s to ProblemDetails.
/// </summary>
[ApiController]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
    protected ObjectResult Problem(Error error)
    {
        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.BusinessRule => StatusCodes.Status422UnprocessableEntity,
            ErrorType.Unavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError,
        };

        var result = Problem(statusCode: status, title: error.Message);
        if (result.Value is ProblemDetails problem)
        {
            problem.Extensions[ProblemDetailsEnricher.CodeKey] = error.Code;
        }

        return result;
    }

    /// <summary>
    /// Like <see cref="Problem(Error)"/>, with <c>title</c>/<c>detail</c> taken from the
    /// <c>ErrorMessages</c> resources in the request's language (<c>&lt;code&gt;.title</c>,
    /// <c>&lt;code&gt;.detail</c>) when they exist. The code never changes with the language.
    /// </summary>
    protected ObjectResult LocalizedProblem(Error error)
    {
        var result = Problem(error);
        if (result.Value is ProblemDetails problem)
        {
            var localizer = HttpContext.RequestServices.GetRequiredService<IStringLocalizer<ErrorMessages>>();
            var title = localizer[$"{error.Code}.title"];
            var detail = localizer[$"{error.Code}.detail"];
            problem.Title = title.ResourceNotFound ? problem.Title : title.Value;
            problem.Detail = detail.ResourceNotFound ? problem.Detail : detail.Value;
        }

        return result;
    }
}
