using FluentValidation;
using Microsoft.AspNetCore.Mvc.Filters;

namespace LearningPlatform.API.Common.Validation;

/// <summary>
/// Validates every action argument that has a registered <see cref="IValidator{T}"/> before the action
/// runs. Arguments without a validator are skipped. Failures throw <see cref="ValidationException"/>,
/// which <c>GlobalExceptionHandler</c> turns into the standard 400 <c>validation.failed</c> response, so
/// there is one validation error format. Use cases therefore do not re-validate request DTOs themselves.
/// </summary>
public sealed class FluentValidationActionFilter : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var services = context.HttpContext.RequestServices;
        var cancellationToken = context.HttpContext.RequestAborted;

        foreach (var argument in context.ActionArguments.Values)
        {
            if (argument is null)
            {
                continue;
            }

            var validatorType = typeof(IValidator<>).MakeGenericType(argument.GetType());
            if (services.GetService(validatorType) is not IValidator validator)
            {
                continue;
            }

            var result = await validator.ValidateAsync(new ValidationContext<object>(argument), cancellationToken);
            if (!result.IsValid)
            {
                throw new ValidationException(result.Errors);
            }
        }

        await next();
    }
}
