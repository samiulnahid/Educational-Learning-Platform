using LearningPlatform.Contracts.Identity;
using Microsoft.AspNetCore.Antiforgery;

namespace LearningPlatform.API.Common.Security.Csrf;

/// <summary>
/// CSRF layer 2 (security-zone §5.2): every state-changing request to an endpoint carries a valid
/// anti-forgery token in <c>X-CSRF-TOKEN</c>, matching the antiforgery cookie and the current caller
/// (approved decision D-8: tokens are user-bound). It runs after authorization, so an anonymous call
/// to a protected endpoint still gets 401 first. It applies to every endpoint type (controllers and
/// minimal APIs) and has no opt-out. A failure is <c>403 auth.csrf_invalid</c>.
/// </summary>
public sealed partial class CsrfValidationMiddleware(RequestDelegate next, IAntiforgery antiforgery, ILogger<CsrfValidationMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.GetEndpoint() is not null && SecurityProblem.IsStateChanging(context.Request.Method))
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                // The exception text and the token values are never logged or returned.
                LogTokenRejected(logger, context.Request.Method, context.Request.Path);
                await SecurityProblem.WriteForbiddenAsync(context, AuthErrorCodes.CsrfInvalid);
                return;
            }
        }

        await next(context);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected {Method} {Path}: missing or invalid anti-forgery token")]
    private static partial void LogTokenRejected(ILogger logger, string method, PathString path);
}
