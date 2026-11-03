using LearningPlatform.API.Common.ErrorHandling;
using LearningPlatform.Application.Common.Results;
using Microsoft.AspNetCore.Mvc;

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
            _ => StatusCodes.Status500InternalServerError,
        };

        var result = Problem(statusCode: status, title: error.Message);
        if (result.Value is ProblemDetails problem)
        {
            problem.Extensions[ProblemDetailsEnricher.CodeKey] = error.Code;
        }

        return result;
    }
}
