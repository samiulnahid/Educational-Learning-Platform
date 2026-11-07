using LearningPlatform.Application.Identity.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace LearningPlatform.API.Common.Security.Authentication;

/// <summary>
/// Runs after the token's signature and lifetime are valid: the token's session must still be valid
/// in PostgreSQL (<see cref="ISessionValidator"/>, approved decisions D-1 and D-13). Otherwise the
/// request is anonymous; protected endpoints then answer 401.
/// <para>
/// When the database cannot be reached the request is not authenticated either (fail closed), and a
/// protected endpoint answers <c>503 server.unavailable</c> instead of 401, so clients do not treat an
/// outage as a signed-out session.
/// </para>
/// </summary>
public static partial class SessionCheck
{
    private const string UnavailableItemKey = "LearningPlatform.SessionCheckUnavailable";

    /// <summary>Where the validated user's safe profile is kept for the rest of the request.</summary>
    public const string ProfileItemKey = "LearningPlatform.CurrentUserProfile";

    public static async Task ValidateAsync(TokenValidatedContext context)
    {
        var principal = context.Principal;
        if (!Guid.TryParse(principal?.FindFirst(AccessTokenClaims.Subject)?.Value, out var userId)
            || !Guid.TryParse(principal.FindFirst(AccessTokenClaims.SessionId)?.Value, out var sessionId)
            || principal.FindFirst(AccessTokenClaims.Role)?.Value is not { Length: > 0 } role)
        {
            context.Fail("The access token lacks a valid subject, session or role.");
            return;
        }

        var logger = context.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SessionCheck));
        SessionValidation result;
        try
        {
            result = await context.HttpContext.RequestServices.GetRequiredService<ISessionValidator>()
                .ValidateAsync(userId, sessionId, role, context.HttpContext.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogUnavailable(logger, ex);
            context.HttpContext.Items[UnavailableItemKey] = true;
            context.Fail("The session could not be checked.");
            return;
        }

        if (!result.IsValid)
        {
            LogRejected(logger, sessionId, result.Result);
            context.Fail("The session is not valid.");
            return;
        }

        context.HttpContext.Items[ProfileItemKey] = result.Profile;
    }

    public static Task ChallengeAsync(JwtBearerChallengeContext context)
    {
        if (context.HttpContext.Items.ContainsKey(UnavailableItemKey))
        {
            // The status-code pages write the ProblemDetails body (server.unavailable).
            context.HandleResponse();
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }

        return Task.CompletedTask;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Access token rejected: session {SessionId} is {Result}")]
    private static partial void LogRejected(ILogger logger, Guid sessionId, SessionValidationResult result);

    [LoggerMessage(Level = LogLevel.Error, Message = "Session check failed; the request is treated as unauthenticated")]
    private static partial void LogUnavailable(ILogger logger, Exception exception);
}
