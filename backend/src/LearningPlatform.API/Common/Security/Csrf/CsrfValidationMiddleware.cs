using LearningPlatform.Contracts.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Primitives;

namespace LearningPlatform.API.Common.Security.Csrf;

/// <summary>
/// CSRF layer 2 (security-zone §5.2): every state-changing request to an endpoint carries a valid
/// anti-forgery token in <c>X-CSRF-TOKEN</c> (never a form field), matching the antiforgery cookie and the current caller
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
            // The token is accepted only from the header. Without it, antiforgery would fall back to reading a form
            // body, buffering a whole multipart upload before refusing it; that never happens here.
            var valid = !StringValues.IsNullOrEmpty(context.Request.Headers[CsrfSetup.HeaderName]);
            if (valid)
            {
                try
                {
                    await antiforgery.ValidateRequestAsync(context);
                }
                catch (AntiforgeryValidationException)
                {
                    valid = false;
                }
            }

            if (!valid)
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
