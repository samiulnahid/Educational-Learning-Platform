using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.RateLimiting;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.ClassAccess;
using LearningPlatform.Application.Identity.TwoFactor;
using LearningPlatform.Application.Identity.TwoFactor.Enrollment;
using LearningPlatform.Application.Identity.TwoFactor.RecoveryCodes;
using LearningPlatform.Application.Identity.TwoFactor.Verify;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LearningPlatform.API.Controllers.V1.Identity;

/// <summary>
/// SuperAdmin two-factor authentication (SZ-08, S2.5; security-zone §2d). Verification and enrollment are reached only
/// through the intermediate <c>lp_2fa</c> challenge of a correct password, never through a session (S2.5-3): they are
/// anonymous at the session level, and the handlers accept nothing but a valid challenge of the matching purpose.
/// Recovery-code regeneration needs a signed-in SuperAdmin (secure by default) plus the password and a TOTP code.
/// Every endpoint is a POST with the frontend Origin and a CSRF token, is rate limited, answers <c>no-store</c>, and
/// never returns or logs a challenge value; secrets appear only in the one answer that must show them.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}")]
public sealed class TwoFactorController : ApiControllerBase
{
    /// <summary>
    /// Completes a SuperAdmin sign-in with the 6-digit code (<c>code</c>) or one recovery code (<c>recoveryCode</c>),
    /// exactly one of them. <c>200</c>: the <c>/me</c> answer, the <c>lp_at</c> and <c>lp_rt</c> cookies, and the challenge
    /// cookie cleared; after a recovery code every other session of the user has ended. <c>400 auth.two_factor_invalid</c>:
    /// the code was not accepted (counted toward lockout); a fresh challenge cookie (same expiry) lets the user try again.
    /// <c>400 auth.two_factor_challenge_invalid</c>: sign in again (no usable challenge, expired, used, locked out, or the
    /// account changed). 10 requests per IP per minute.
    /// </summary>
    [HttpPost("auth/2fa/verify")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingSetup.TwoFactorPolicy)]
    [ProducesResponseType<MeResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Verify(
        TwoFactorVerifyRequest request,
        [FromServices] VerifyTwoFactorHandler handler,
        [FromServices] ICurrentUser currentUser,
        [FromServices] IAccessTokenIssuer tokenIssuer,
        [FromServices] AuthCookieWriter cookies,
        [FromServices] ILocalizationSettingsReader localization,
        [FromServices] StudentClassAccessReader studentClassAccess,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var step = await handler.HandleAsync(
            new VerifyTwoFactorCommand(
                Request.Cookies[AuthCookieNames.TwoFactorChallenge],
                request.Code,
                request.RecoveryCode,
                currentUser.SessionId,
                Request.Cookies[AuthCookieNames.RefreshToken]),
            cancellationToken);
        WriteChallenge(cookies, step.NextChallenge);
        if (!step.IsSuccess)
        {
            return LocalizedProblem(step.Error!);
        }

        // Issued after the transaction committed, so the session it names exists.
        var signedIn = step.Value!;
        var accessToken = tokenIssuer.Issue(
            new AccessTokenSubject(signedIn.User.Id, signedIn.SessionId, signedIn.User.Role, AuthenticationMethods.MultiFactor));
        cookies.WriteSession(Response, accessToken, signedIn.RefreshToken, signedIn.RefreshTokenExpiresAt);

        var settings = await localization.GetAsync(cancellationToken);
        var user = signedIn.User;
        return Ok(MeResponses.Create(
            user.Id, user.Email, user.FullName, user.Role, user.Permissions, user.PreferredLanguageCode, settings.DefaultLanguage, signedIn.SessionId, accessToken.ExpiresAt,
            await studentClassAccess.GetAsync(user.Id, user.Role, cancellationToken)));
    }

    /// <summary>
    /// The mandatory enrollment's first step (S2.5-2), with the <c>setup</c> challenge of a SuperAdmin without 2FA:
    /// a new secret for the authenticator app (<c>secret</c>, <c>otpAuthUri</c>), shown only in this answer, and a fresh
    /// challenge cookie (same expiry). Calling it again replaces the secret. <c>400 auth.two_factor_challenge_invalid</c>
    /// otherwise. 10 requests per IP per minute.
    /// </summary>
    [HttpPost("me/2fa/setup")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingSetup.TwoFactorPolicy)]
    [ProducesResponseType<TwoFactorSetupResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Setup(
        [FromServices] SetupTwoFactorHandler handler,
        [FromServices] AuthCookieWriter cookies,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var step = await handler.HandleAsync(Request.Cookies[AuthCookieNames.TwoFactorChallenge], cancellationToken);
        WriteChallenge(cookies, step.NextChallenge);
        return step.IsSuccess ? Ok(step.Value) : LocalizedProblem(step.Error!);
    }

    /// <summary>
    /// Finishes the enrollment with the first code of the new secret. <c>200</c>: 2FA is enabled, every session of the
    /// account has ended (S2.5-9), and the 10 one-time recovery codes are in this answer only; then sign in again with the
    /// password and a new code. <c>400 auth.two_factor_invalid</c>: wrong code (counted toward lockout), try again with
    /// the fresh challenge cookie. <c>400 auth.two_factor_challenge_invalid</c>: sign in again. 10 requests per IP per minute.
    /// </summary>
    [HttpPost("me/2fa/enable")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitingSetup.TwoFactorPolicy)]
    [ProducesResponseType<RecoveryCodesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Enable(
        TwoFactorEnableRequest request,
        [FromServices] EnableTwoFactorHandler handler,
        [FromServices] AuthCookieWriter cookies,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var step = await handler.HandleAsync(Request.Cookies[AuthCookieNames.TwoFactorChallenge], request.Code, cancellationToken);
        WriteChallenge(cookies, step.NextChallenge);
        return step.IsSuccess ? Ok(step.Value) : LocalizedProblem(step.Error!);
    }

    /// <summary>
    /// Replaces all recovery codes of the signed-in SuperAdmin (S2.5-8): requires the password and a current code.
    /// <c>200</c>: the 10 new codes (this answer only); every earlier code stops working. <c>400 auth.password_incorrect</c>
    /// or <c>400 auth.two_factor_invalid</c> (both counted toward lockout); <c>401</c> without a valid session.
    /// 10 requests per IP per minute.
    /// </summary>
    [HttpPost("me/2fa/recovery-codes")]
    [EnableRateLimiting(RateLimitingSetup.TwoFactorPolicy)]
    [ProducesResponseType<RecoveryCodesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RegenerateRecoveryCodes(
        RegenerateRecoveryCodesRequest request,
        [FromServices] RegenerateRecoveryCodesHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        Result<RecoveryCodesResponse> result = await handler.HandleAsync(request, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>Continue with the replacement challenge, or end the flow (the cookie is removed).</summary>
    private void WriteChallenge(AuthCookieWriter cookies, IssuedTwoFactorChallenge? next)
    {
        if (next is null)
        {
            cookies.ClearTwoFactorChallenge(Response);
        }
        else
        {
            cookies.WriteTwoFactorChallenge(Response, next.Value, next.ExpiresAt);
        }
    }
}
