using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.RateLimiting;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.API.Resources;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authentication.Login;
using LearningPlatform.Application.Identity.Me.ChangePassword;
using LearningPlatform.Application.Identity.Me.GetCurrentUser;
using LearningPlatform.Application.Identity.Me.Sessions;
using LearningPlatform.Application.Identity.Me.UpdateLanguage;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace LearningPlatform.API.Controllers.V1.Identity;

/// <summary>
/// The signed-in user's own resources (<c>/api/v1/me/…</c>, S1.3f; sessions S1.6a; password S1.6c). Every action requires a valid
/// session (the secure-by-default policy); the user is always the session's user, never an id from the
/// client.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/me")]
public sealed class MeController : ApiControllerBase
{
    /// <summary>
    /// The signed-in user: id, email, name, role, effective permissions, preferred and effective language,
    /// and the current session with its access-token expiry. Only safe values; never tokens, hashes,
    /// stamps or lockout data.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<MeResponse>> Get([FromServices] GetCurrentUserHandler handler, CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";

        var result = await handler.HandleAsync(cancellationToken);
        if (result.IsFailure)
        {
            return LocalizedProblem(result.Error!);
        }

        var user = result.Value;
        return Ok(new MeResponse(
            user.Id,
            user.Email,
            user.FullName,
            user.Role,
            user.Permissions,
            user.PreferredLanguage,
            user.EffectiveLanguage,
            new MeSessionResponse(user.SessionId, AccessTokenExpiresAt()),
            user.StudentClassAccess));
    }

    /// <summary>
    /// Sets the signed-in user's interface language: <c>bn</c>, <c>en</c> (enabled languages only) or
    /// <c>null</c> to follow the platform default. Requires a frontend Origin and a CSRF token. 20 requests
    /// per IP per minute. The language never affects authorization.
    /// </summary>
    [HttpPut("language")]
    [EnableRateLimiting(RateLimitingSetup.LanguagePolicy)]
    [ProducesResponseType<LanguagePreferenceResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LanguagePreferenceResponse>> UpdateLanguage(
        UpdateLanguageRequest request,
        [FromServices] UpdateMyLanguageHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";

        var result = await handler.HandleAsync(request.Language, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>
    /// The signed-in user's active sessions (S1.6a), most recently seen first; <c>isCurrent</c> marks this
    /// request's session. A plain array (bounded: only active sessions). Fields: <c>id</c>, <c>createdAt</c>,
    /// <c>lastSeenAt</c> (last sign-in or refresh), <c>expiresAt</c>, <c>ipAddress</c>, <c>userAgent</c>,
    /// <c>isCurrent</c>; never stamps, tokens or their hashes.
    /// </summary>
    [HttpGet("sessions")]
    [ProducesResponseType<IReadOnlyList<SessionResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<SessionResponse>>> ListSessions(
        [FromServices] ListMySessionsHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>
    /// Ends one of the signed-in user's own active sessions and its refresh tokens (S1.6a); it stops working on
    /// its next request. Ending the current session signs out: the authentication cookies are cleared. <c>204</c>.
    /// <c>404 auth.session_not_found</c> for an unknown, inactive or another user's session. Requires a frontend
    /// Origin and a CSRF token.
    /// </summary>
    [HttpDelete("sessions/{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeSession(
        Guid id,
        [FromServices] RevokeMySessionHandler handler,
        [FromServices] AuthCookieWriter cookies,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(id, cancellationToken);
        if (result.IsFailure)
        {
            return LocalizedProblem(result.Error!);
        }

        if (result.Value)
        {
            cookies.ClearSession(Response);
        }

        return NoContent();
    }

    /// <summary>
    /// Ends every other active session of the signed-in user and their refresh tokens (S1.6a); this session stays.
    /// <c>200 {revokedSessions}</c>. Requires a frontend Origin and a CSRF token.
    /// </summary>
    [HttpPost("sessions/revoke-others")]
    [ProducesResponseType<RevokedSessionsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<RevokedSessionsResponse>> RevokeOtherSessions(
        [FromServices] RevokeOtherSessionsHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>
    /// Changes the signed-in user's password (S1.6c). <c>204</c>: the password is replaced, every session of the
    /// account ends (this one included), and a new session is issued here with new <c>lp_at</c> and <c>lp_rt</c>
    /// cookies; fetch a new CSRF token afterwards. <c>400 auth.password_incorrect</c> for a current password that is not
    /// accepted (wrong, or the account is locked out; failures count toward the lockout); <c>400 validation.failed</c>
    /// on <c>newPassword</c> when the policy rejects it; <c>401 auth.session_invalid</c> (cookies cleared) when the
    /// session ended meanwhile; <c>429</c> after 5 attempts per user in 15 minutes. Requires a frontend Origin and a
    /// CSRF token.
    /// </summary>
    [HttpPut("password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ChangePassword(
        ChangePasswordRequest request,
        [FromServices] PasswordChangeRateLimiter limiter,
        [FromServices] ChangeMyPasswordHandler handler,
        [FromServices] ICurrentUser currentUser,
        [FromServices] IAccessTokenIssuer tokenIssuer,
        [FromServices] AuthCookieWriter cookies,
        [FromServices] IOptions<IdentityOptions> identityOptions,
        [FromServices] IStringLocalizer<ErrorMessages> localizer,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";

        // Every attempt counts, per user (the session's id, never personal data).
        if (currentUser.UserId is { } userId && !limiter.TryAcquire(userId, out var retryAfter))
        {
            await RateLimitingSetup.WriteRejectionAsync(HttpContext, retryAfter);
            return new EmptyResult();
        }

        var result = await handler.HandleAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error!.Code == ErrorCodes.ValidationFailed)
            {
                throw AuthController.PasswordPolicyFailure(nameof(ChangePasswordRequest.NewPassword), identityOptions.Value, localizer);
            }

            if (result.Error.Code == AuthErrorCodes.SessionInvalid)
            {
                cookies.ClearSession(Response);
            }

            return LocalizedProblem(result.Error);
        }

        // Issued after the transaction committed, so the new session it names exists.
        var changed = result.Value;
        var accessToken = tokenIssuer.Issue(new AccessTokenSubject(
            changed.UserId, changed.SessionId, changed.Role, AuthenticationMethods.For(TwoFactorPolicy.IsRequiredFor(changed.Role))));
        cookies.WriteSession(Response, accessToken, changed.RefreshToken, changed.RefreshTokenExpiresAt);
        return NoContent();
    }

    /// <summary>The <c>exp</c> of the validated access token of this request.</summary>
    private DateTimeOffset AccessTokenExpiresAt() =>
        long.TryParse(User.FindFirst("exp")?.Value, out var seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds) : default;
}
