using Asp.Versioning;
using FluentValidation;
using FluentValidation.Results;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.RateLimiting;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.API.Resources;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authentication.Login;
using LearningPlatform.Application.Identity.Authentication.Logout;
using LearningPlatform.Application.Identity.Authentication.Refresh;
using LearningPlatform.Application.Identity.ClassAccess;
using LearningPlatform.Application.Identity.Invitations.AcceptInvitation;
using LearningPlatform.Application.Identity.PasswordReset.RequestPasswordReset;
using LearningPlatform.Application.Identity.PasswordReset.ResetPassword;
using LearningPlatform.Application.Identity.TwoFactor;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;

namespace LearningPlatform.API.Controllers.V1.Identity;

/// <summary>
/// Authentication endpoints (security-zone §5): CSRF token, sign-in, refresh, sign-out, password reset
/// (forgot / reset, S1.4d) and invitation acceptance (S1.4e).
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/auth")]
public sealed class AuthController(IAntiforgery antiforgery) : ApiControllerBase
{
    /// <summary>
    /// Issues an anti-forgery token for the <c>X-CSRF-TOKEN</c> header and sets the antiforgery cookie.
    /// The token is bound to the caller (anonymous or signed in); fetch a new one after signing in or
    /// out. Anonymous (security-zone §7). 60 requests per IP per minute.
    /// </summary>
    [HttpGet("csrf")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingSetup.CsrfPolicy)]
    [ProducesResponseType<CsrfTokenResponse>(StatusCodes.Status200OK)]
    public ActionResult<CsrfTokenResponse> Csrf()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        Response.Headers.CacheControl = "no-store";
        return Ok(new CsrfTokenResponse(tokens.RequestToken!));
    }

    /// <summary>
    /// Signs in with email and password and sets the <c>lp_at</c> and <c>lp_rt</c> cookies. Every
    /// failure is the same <c>401 auth.invalid_credentials</c>. Requires a frontend Origin and a CSRF
    /// token; fetch a new CSRF token afterwards (it is bound to the signed-in user). Rate limited per
    /// IP (10/minute) and per email (5/5 minutes). Tokens are never in the response body.
    /// <para>
    /// SuperAdmin (S2.5): a correct password creates no session. The answer is <c>202</c> with
    /// <see cref="TwoFactorChallengeResponse"/> (<c>step</c> <c>verify</c> or <c>setup</c>) and only the HttpOnly
    /// <c>lp_2fa</c> cookie (5 minutes, single use); no <c>lp_at</c>/<c>lp_rt</c> are set.
    /// </para>
    /// </summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingSetup.LoginPolicy)]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<TwoFactorChallengeResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Login(
        LoginRequest request,
        [FromServices] LoginEmailRateLimiter emailLimiter,
        [FromServices] LoginHandler handler,
        [FromServices] ICurrentUser currentUser,
        [FromServices] IAccessTokenIssuer tokenIssuer,
        [FromServices] AuthCookieWriter cookies,
        [FromServices] ILocalizationSettingsReader localization,
        [FromServices] StudentClassAccessReader studentClassAccess,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";

        // The limiter normalizes the address itself (trim, NFC, Identity normalizer).
        if (!emailLimiter.TryAcquire(request.Email, out var retryAfter))
        {
            await RateLimitingSetup.WriteRejectionAsync(HttpContext, retryAfter);
            return new EmptyResult();
        }

        var result = await handler.HandleAsync(
            new LoginCommand(request.Email, request.Password, currentUser.SessionId, Request.Cookies[AuthCookieNames.RefreshToken]),
            cancellationToken);
        if (result.IsFailure)
        {
            return LocalizedProblem(result.Error!);
        }

        if (result.Value.Challenge is { } challenge)
        {
            cookies.WriteTwoFactorChallenge(Response, challenge.Value, challenge.ExpiresAt);
            return Accepted(new TwoFactorChallengeResponse(TwoFactorStepName(challenge.Purpose), challenge.ExpiresAt));
        }

        // Issued after the transaction committed, so the session it names exists.
        var signedIn = result.Value.Session!;
        var accessToken = tokenIssuer.Issue(
            new AccessTokenSubject(signedIn.User.Id, signedIn.SessionId, signedIn.User.Role, LoginHandler.AuthenticationMethod));
        cookies.WriteSession(Response, accessToken, signedIn.RefreshToken, signedIn.RefreshTokenExpiresAt);

        var settings = await localization.GetAsync(cancellationToken);
        var user = signedIn.User;
        return Ok(MeResponses.Create(
            user.Id, user.Email, user.FullName, user.Role, user.Permissions, user.PreferredLanguageCode, settings.DefaultLanguage, signedIn.SessionId, accessToken.ExpiresAt,
            await studentClassAccess.GetAsync(user.Id, user.Role, cancellationToken)));
    }

    /// <summary>
    /// Rotates the refresh token from the <c>lp_rt</c> cookie (the only accepted source) and sets new
    /// <c>lp_at</c> and <c>lp_rt</c> cookies; <c>204</c>, no body. Requires a frontend Origin and a CSRF
    /// token. <c>401 auth.session_invalid</c> clears both cookies; <c>409 auth.refresh_in_progress</c>
    /// (another tab just refreshed) changes nothing. 30 requests per IP per minute. Anonymous: the
    /// access token may already have expired.
    /// </summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingSetup.RefreshPolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Refresh(
        [FromServices] RefreshSessionHandler handler,
        [FromServices] IAccessTokenIssuer tokenIssuer,
        [FromServices] AuthCookieWriter cookies,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";

        var result = await handler.HandleAsync(Request.Cookies[AuthCookieNames.RefreshToken], cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error!.Code == AuthErrorCodes.SessionInvalid)
            {
                cookies.ClearSession(Response);
            }

            return LocalizedProblem(result.Error);
        }

        var rotated = result.Value;
        var accessToken = tokenIssuer.Issue(
            new AccessTokenSubject(rotated.UserId!.Value, rotated.SessionId!.Value, rotated.Role!, AuthenticationMethods.For(rotated.MfaVerified)));
        cookies.WriteSession(Response, accessToken, rotated.RefreshToken!, rotated.ExpiresAt!.Value);
        return NoContent();
    }

    /// <summary>
    /// Signs out: revokes the caller's own session (from a valid access token and/or the <c>lp_rt</c>
    /// cookie, so it works after the access token expired) and clears both cookies. Always <c>204</c>,
    /// also when there was nothing to revoke. Requires a frontend Origin and a CSRF token; fetch a new
    /// CSRF token afterwards. 20 requests per IP per minute.
    /// </summary>
    [HttpPost("logout")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingSetup.LogoutPolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Logout(
        [FromServices] LogoutHandler handler,
        [FromServices] AuthCookieWriter cookies,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        await handler.HandleAsync(Request.Cookies[AuthCookieNames.RefreshToken], cancellationToken);
        cookies.ClearSession(Response);
        return NoContent();
    }

    /// <summary>
    /// Requests a password-reset email. Always <c>202 Accepted</c> with no body, whether or not the address
    /// belongs to an account that may reset its password; only an eligible account gets an email (with a
    /// one-time link, valid 60 minutes, that supersedes earlier ones). Requires a frontend Origin and a CSRF
    /// token. Rate limited per IP (5 per 15 minutes) and per normalized address (3 per hour).
    /// <c>503 auth.email_unavailable</c> for every request while email delivery is not configured.
    /// </summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingSetup.ForgotPasswordPolicy)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> ForgotPassword(
        ForgotPasswordRequest request,
        [FromServices] ForgotPasswordEmailRateLimiter emailLimiter,
        [FromServices] RequestPasswordResetHandler handler,
        [FromServices] ILogger<AuthController> logger,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";

        if (!emailLimiter.TryAcquire(request.Email, out var retryAfter))
        {
            await RateLimitingSetup.WriteRejectionAsync(HttpContext, retryAfter);
            return new EmptyResult();
        }

        var result = await handler.HandleAsync(request.Email, cancellationToken);
        if (result.IsFailure)
        {
            return LocalizedProblem(result.Error!);
        }

        if (result.Value.DeliveryFailure is { } failure)
        {
            // Server log only: the user id and the exception type, never the address, token or link.
            logger.LogWarning(
                "The password-reset email for user {UserId} could not be sent ({ExceptionType}); the issued token stays valid until it expires",
                result.Value.UserId,
                failure);
        }

        return Accepted();
    }

    /// <summary>
    /// Sets a new password with the token from a reset link. <c>204</c>: the password is replaced, every
    /// session of the account is revoked, and the caller's authentication cookies are cleared (sign in again).
    /// <c>400 auth.token_invalid</c> for every unusable token (unknown, expired, used, superseded) or account;
    /// <c>400 validation.failed</c> on <c>newPassword</c> when the password policy rejects it, in which case
    /// the token stays usable. Requires a frontend Origin and a CSRF token. 5 requests per IP per 15 minutes.
    /// </summary>
    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingSetup.ResetPasswordPolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ResetPassword(
        ResetPasswordRequest request,
        [FromServices] ResetPasswordHandler handler,
        [FromServices] AuthCookieWriter cookies,
        [FromServices] IOptions<IdentityOptions> identityOptions,
        [FromServices] IStringLocalizer<ErrorMessages> localizer,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";

        var result = await handler.HandleAsync(request.Token, request.NewPassword, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error!.Code == ErrorCodes.ValidationFailed)
            {
                throw PasswordPolicyFailure(nameof(ResetPasswordRequest.NewPassword), identityOptions.Value, localizer);
            }

            return LocalizedProblem(result.Error);
        }

        cookies.ClearSession(Response);
        return NoContent();
    }

    /// <summary>
    /// Accepts an invitation with the token from its link and sets the account's password; the email address is
    /// confirmed and the role fixed at invitation time is kept. <c>204</c>; the user then signs in (no session is
    /// created). <c>400 auth.token_invalid</c> for every unusable token or account that cannot accept;
    /// <c>400 validation.failed</c> on <c>password</c> when the policy rejects it, in which case the link stays
    /// usable. Requires a frontend Origin and a CSRF token. 10 requests per IP per 15 minutes.
    /// </summary>
    [HttpPost("accept-invitation")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingSetup.AcceptInvitationPolicy)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> AcceptInvitation(
        AcceptInvitationRequest request,
        [FromServices] AcceptInvitationHandler handler,
        [FromServices] IOptions<IdentityOptions> identityOptions,
        [FromServices] IStringLocalizer<ErrorMessages> localizer,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";

        var result = await handler.HandleAsync(request.Token, request.Password, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error!.Code == ErrorCodes.ValidationFailed)
            {
                throw PasswordPolicyFailure(nameof(AcceptInvitationRequest.Password), identityOptions.Value, localizer);
            }

            return LocalizedProblem(result.Error);
        }

        return NoContent();
    }

    /// <summary>The <c>step</c> of a challenge, as the client sees it.</summary>
    internal static string TwoFactorStepName(TwoFactorChallengePurpose purpose) =>
        purpose == TwoFactorChallengePurpose.Verify ? TwoFactorAuditEvents.Steps.Verify : TwoFactorAuditEvents.Steps.Setup;

    /// <summary>The standard <c>validation.failed</c> answer (GlobalExceptionHandler) on the password field.</summary>
    internal static ValidationException PasswordPolicyFailure(string field, IdentityOptions options, IStringLocalizer<ErrorMessages> localizer) =>
        new([new ValidationFailure(field, localizer["auth.password_policy", options.Password.RequiredLength])]);
}
