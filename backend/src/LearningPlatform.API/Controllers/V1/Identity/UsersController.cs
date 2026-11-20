using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.RateLimiting;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Identity.ClassAccess;
using LearningPlatform.Application.Identity.Invitations;
using LearningPlatform.Application.Identity.Invitations.CreateInvitation;
using LearningPlatform.Application.Identity.Invitations.ResendInvitation;
using LearningPlatform.Application.Identity.Users;
using LearningPlatform.Application.Identity.Users.ChangeStatus;
using LearningPlatform.Application.Identity.Users.RevokeSessions;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LearningPlatform.API.Controllers.V1.Identity;

/// <summary>
/// User administration (security-zone §5.5, §7). S1.4e: invitations; S1.5a: the user list and details.
/// Accounts are created only by invitation; there is no self-registration. Invitations require a session with
/// <c>users.invite</c>, a frontend Origin and a CSRF token; who may invite whom is decided by the server (S1:
/// SuperAdmin invites AcademicAdmin). Reads require <c>users.read</c>, status changes <c>users.manage-status</c>;
/// in S1 only SuperAdmin holds them and sees accounts.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/users")]
public sealed class UsersController(ILogger<UsersController> logger) : ApiControllerBase
{
    /// <summary>
    /// The paged user list (deleted accounts excluded): filter by <c>role</c>, <c>status</c> and
    /// <c>invitationPending</c>, search the email and name (<c>search</c>, at most 100 characters), sort by
    /// <c>createdAt</c>, <c>fullName</c>, <c>email</c> or <c>lastLoginAt</c> (default <c>-createdAt</c>). <c>page</c>
    /// from 1, <c>pageSize</c> 1–100 (default 20). Requires <c>users.read</c>; <c>400 validation.failed</c> for an
    /// invalid query. Never contains passwords, tokens, hashes, security stamps or lockout counters.
    /// </summary>
    [HttpGet]
    [RequirePermission(Permissions.UsersRead)]
    [ProducesResponseType<PagedResponse<UserSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<PagedResponse<UserSummaryResponse>>> ListUsers(
        [FromQuery] UserListRequest request,
        [FromServices] ListUsersHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        return Ok(await handler.HandleAsync(request, cancellationToken));
    }

    /// <summary>
    /// One account's details, including its status, the pending invitation's expiry and a read-only lockout end.
    /// Requires <c>users.read</c>. <c>404 identity.user.not_found</c> for an unknown or deleted account, or one the
    /// caller may not see.
    /// </summary>
    [HttpGet("{id:guid}")]
    [RequirePermission(Permissions.UsersRead)]
    [ProducesResponseType<UserDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserDetailResponse>> GetUser(
        Guid id,
        [FromServices] GetUserHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(id, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>
    /// Changes an account's status (S1.5b): <c>Active</c>, <c>Suspended</c> (optional future <c>suspendedUntil</c>),
    /// <c>Blocked</c> or <c>Disabled</c>, with a reason of 1–500 characters for every non-active status. A non-active
    /// status ends every session of the account and invalidates its outstanding reset and invitation links at once.
    /// <c>200</c> with the updated details. <c>400 validation.failed</c>; <c>403</c> without
    /// <c>users.manage-status</c>, or <c>identity.user.unblock_forbidden</c> when a non-SuperAdmin blocks or unblocks;
    /// <c>404 identity.user.not_found</c>; <c>422 identity.user.self_change_forbidden</c>,
    /// <c>identity.user.last_superadmin</c> or <c>identity.user.superadmin_protected</c>. Requires a frontend Origin
    /// and a CSRF token.
    /// </summary>
    [HttpPost("{id:guid}/status")]
    [RequirePermission(Permissions.UsersManageStatus)]
    [ProducesResponseType<UserDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<UserDetailResponse>> ChangeStatus(
        Guid id,
        ChangeUserStatusRequest request,
        [FromServices] ChangeUserStatusHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(id, request, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>
    /// Ends every active session of an account and its refresh tokens (S1.6b): they stop working on their next
    /// request. The account's status, security stamp and reset/invitation links are not touched. <c>200</c> with
    /// <c>{revokedSessions}</c> (possibly 0). <c>403</c> without <c>sessions.manage</c>; <c>404
    /// identity.user.not_found</c>; <c>422 identity.user.self_change_forbidden</c> (use <c>/me/sessions</c>),
    /// <c>identity.user.last_superadmin</c> or <c>identity.user.superadmin_protected</c>. Requires a frontend Origin
    /// and a CSRF token.
    /// </summary>
    [HttpPost("{id:guid}/sessions/revoke")]
    [RequirePermission(Permissions.SessionsManage)]
    [ProducesResponseType<RevokedSessionsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<RevokedSessionsResponse>> RevokeSessions(
        Guid id,
        [FromServices] RevokeUserSessionsHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(id, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>
    /// An account's stored class access (S4.3, SZ-04): the class assignments of an AcademicAdmin or Marketing account, or
    /// the approved classes of a Student, in grade order. Stored access gives class scope only while the account is usable
    /// (active, not deleted; a Student also needs a confirmed email). Requires <c>users.manage-class-access</c>
    /// (SuperAdmin only). <c>404 identity.user.not_found</c> for an unknown or deleted account;
    /// <c>422 identity.class_access.superadmin_implicit</c> for a SuperAdmin account (every class, without rows).
    /// </summary>
    [HttpGet("{id:guid}/class-access")]
    [RequirePermission(Permissions.UsersManageClassAccess)]
    [ProducesResponseType<UserClassAccessResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<UserClassAccessResponse>> GetClassAccess(
        Guid id,
        [FromServices] GetUserClassAccessHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(id, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>
    /// Replaces an account's complete class set (S4.3, S4-D10): AcademicAdmin and Marketing assignments, or a Student's
    /// approved class access (added classes are approved, removed ones revoked; revoking the primary class clears it). An
    /// empty list removes every class. The change applies from the account's next request and is audited
    /// (<c>identity.class_access_changed</c> or <c>identity.student_class_access_changed</c>) in the same transaction; a
    /// request that changes nothing writes nothing. <c>200</c> with the new set. <c>400 validation.failed</c> (missing list,
    /// unknown or duplicate class, too many); <c>403</c> without <c>users.manage-class-access</c> (SuperAdmin only, never
    /// delegable); <c>404 identity.user.not_found</c>; <c>422 identity.class_access.superadmin_implicit</c> (including the
    /// caller's own account) or <c>identity.class_access.role_not_eligible</c>. Requires a frontend Origin and a CSRF token.
    /// </summary>
    [HttpPut("{id:guid}/class-access")]
    [RequirePermission(Permissions.UsersManageClassAccess)]
    [ProducesResponseType<UserClassAccessResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<UserClassAccessResponse>> ReplaceClassAccess(
        Guid id,
        ReplaceClassAccessRequest request,
        [FromServices] ReplaceUserClassAccessHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(id, request, cancellationToken);
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    /// <summary>
    /// Invites a new account: <c>201</c> with the account (role fixed now), the link's expiry and whether the
    /// email was sent. The token is never returned. <c>400 validation.failed</c>; <c>403</c> without
    /// <c>users.invite</c> or for a type the caller may not create; <c>409 identity.account.email_taken</c>;
    /// <c>503 auth.email_unavailable</c> while email delivery is disabled. 10 per IP per hour.
    /// </summary>
    [HttpPost("invitations")]
    [RequirePermission(Permissions.UsersInvite)]
    [EnableRateLimiting(RateLimitingSetup.InvitationCreatePolicy)]
    [ProducesResponseType<InvitationResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<InvitationResponse>> CreateInvitation(
        CreateInvitationRequest request,
        [FromServices] CreateInvitationHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        var result = await handler.HandleAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            return LocalizedProblem(result.Error!);
        }

        LogDeliveryFailure(result.Value);
        return StatusCode(StatusCodes.Status201Created, result.Value.Invitation);
    }

    /// <summary>
    /// Sends a pending invitation again with a new link (the previous links stop working). <c>202</c> with the
    /// new expiry and whether the email was sent; never the token. <c>404 identity.invitation.not_found</c> when
    /// the account does not exist, has accepted, is not active, or is not one the caller may manage.
    /// <c>503 auth.email_unavailable</c> while email delivery is disabled. 3 per invitation per hour.
    /// </summary>
    [HttpPost("{id:guid}/invitations/resend")]
    [RequirePermission(Permissions.UsersInvite)]
    [ProducesResponseType<InvitationResponse>(StatusCodes.Status202Accepted)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<InvitationResponse>> ResendInvitation(
        Guid id,
        [FromServices] InvitationResendRateLimiter limiter,
        [FromServices] ResendInvitationHandler handler,
        CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (!limiter.TryAcquire(id, out var retryAfter))
        {
            await RateLimitingSetup.WriteRejectionAsync(HttpContext, retryAfter);
            return new EmptyResult();
        }

        var result = await handler.HandleAsync(id, cancellationToken);
        if (result.IsFailure)
        {
            return LocalizedProblem(result.Error!);
        }

        LogDeliveryFailure(result.Value);
        return Accepted(result.Value.Invitation);
    }

    private void LogDeliveryFailure(InvitationOutcome outcome)
    {
        if (outcome.DeliveryFailure is { } failure)
        {
            // Server log only: the user id and the exception type, never the address, token or link.
            logger.LogWarning(
                "The invitation email for user {UserId} could not be sent ({ExceptionType}); the invitation stays valid and can be resent",
                outcome.Invitation.UserId,
                failure);
        }
    }
}
