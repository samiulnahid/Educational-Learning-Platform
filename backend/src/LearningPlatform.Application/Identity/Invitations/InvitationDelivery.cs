using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Invitations;

/// <summary>
/// Sends an invitation email after the transaction that issued its token committed. A delivery failure never
/// undoes the committed account or token: it is returned (exception type only, since a provider's message could
/// contain the address or the link) so the caller can report <c>emailSent = false</c> and log it. The send is not
/// cancelled with the request, because the token is already committed.
/// </summary>
internal static class InvitationDelivery
{
    public static async Task<string?> SendAsync(IAccountEmails emails, AccountEmailRecipient recipient, IssuedAccountToken token)
    {
        try
        {
            await emails.SendInvitationAsync(recipient, token.Value, token.ExpiresAt, CancellationToken.None);
            return null;
        }
        catch (Exception exception)
        {
            return exception.GetType().Name;
        }
    }

    public static string RoleName(Guid roleId) => SystemRoles.All.Single(role => role.Id == roleId).Name;
}

/// <summary>
/// Server-side outcome of a create or resend: the client-safe <see cref="InvitationResponse"/> and, for the server
/// log only, the delivery failure type.
/// </summary>
public sealed record InvitationOutcome(InvitationResponse Invitation, string? DeliveryFailure);

/// <summary>Errors of the invitation use cases.</summary>
public static class InvitationErrors
{
    public static readonly Error EmailUnavailable =
        Error.Unavailable(AuthErrorCodes.EmailUnavailable, "Email delivery is not available, so an invitation cannot be sent.");

    public static readonly Error TypeForbidden =
        Error.Forbidden(IdentityErrorCodes.InvitationTypeForbidden, "You are not allowed to invite this type of account.");

    public static readonly Error NotFound =
        Error.NotFound(IdentityErrorCodes.InvitationNotFound, "No pending invitation was found for this account.");

    public static readonly Error TokenInvalid =
        Error.Validation(AuthErrorCodes.TokenInvalid, "The invitation link is invalid or has expired. Ask for a new invitation.");
}
