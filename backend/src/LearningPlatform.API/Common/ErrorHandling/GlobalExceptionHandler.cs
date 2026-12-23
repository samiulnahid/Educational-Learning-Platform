using System.Text.Json;
using LearningPlatform.API.Resources;
using LearningPlatform.Contracts.Common;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using ValidationException = FluentValidation.ValidationException;

namespace LearningPlatform.API.Common.ErrorHandling;

/// <summary>
/// Converts unhandled exceptions into RFC 9457 ProblemDetails responses, with <c>title</c>/<c>detail</c>
/// in the request's language (resources in <see cref="ErrorMessages"/>); <c>code</c> never changes.
/// Expected failures should be returned as <c>Result</c> errors rather than thrown.
/// </summary>
public sealed class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IStringLocalizer<ErrorMessages> localizer,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            // Client disconnected; nothing useful to send back.
            logger.LogInformation("Request {Path} was cancelled by the client", httpContext.Request.Path);
            return true;
        }

        var problem = exception switch
        {
            ValidationException validation => CreateValidationProblem(validation),
            BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } => new ProblemDetails
            {
                Status = StatusCodes.Status413PayloadTooLarge,
                Title = localizer["request.too_large.title"],
                Detail = localizer["request.too_large.detail"],
            },
            BadHttpRequestException badRequest => new ProblemDetails
            {
                Status = badRequest.StatusCode,
                Title = localizer["request.invalid.title"],
                Detail = localizer["request.invalid.detail"],
            },
            _ => new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = localizer["server.error.title"],
                Detail = localizer["server.error.detail"],
            },
        };

        if (problem.Status >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Unhandled exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            logger.LogWarning(exception, "Request failed with {StatusCode} for {Method} {Path}", problem.Status, httpContext.Request.Method, httpContext.Request.Path);
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

        return await problemDetailsService.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
            Exception = exception,
        });
    }

    private ValidationProblemDetails CreateValidationProblem(ValidationException exception)
    {
        var errors = exception.Errors
            .GroupBy(e => JsonNamingPolicy.CamelCase.ConvertName(e.PropertyName))
            .ToDictionary(g => g.Key, g => g.Select(LocalizedMessage).Distinct().ToArray());

        var problem = new ValidationProblemDetails(errors)
        {
            Status = StatusCodes.Status400BadRequest,
            Title = localizer["validation.failed.title"],
            Detail = localizer["validation.failed.detail"],
        };
        problem.Extensions[ProblemDetailsEnricher.CodeKey] = ErrorCodes.ValidationFailed;
        return problem;
    }

    /// <summary>
    /// A rule's message: the localized resource <c>validation.&lt;error code&gt;</c> when the rule has a custom code with
    /// such a resource (L9a's note text), else FluentValidation's own message (already in the request's language for its
    /// built-in rules).
    /// </summary>
    private string LocalizedMessage(FluentValidation.Results.ValidationFailure failure)
    {
        if (!string.IsNullOrEmpty(failure.ErrorCode))
        {
            var text = localizer[$"validation.{failure.ErrorCode}"];
            if (!text.ResourceNotFound)
            {
                return text.Value;
            }
        }

        return failure.ErrorMessage;
    }
}
