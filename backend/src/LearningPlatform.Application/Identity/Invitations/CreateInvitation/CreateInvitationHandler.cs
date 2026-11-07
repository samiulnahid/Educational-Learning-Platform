using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Invitations.CreateInvitation;

/// <summary>
/// Invites a new account (S1.4e, security-zone §5.5). The endpoint requires <c>users.invite</c>; this handler
/// additionally applies <see cref="InvitationPolicy"/> (S1: SuperAdmin invites AcademicAdmin only).
/// <list type="number">
/// <item>Without email delivery: <c>503 auth.email_unavailable</c> before anything is created.</item>
/// <item>One transaction: the account is created through Identity (no password, unconfirmed email, the derived
/// role), an invitation token is issued (7 days) and <c>identity.invitation_created</c> is audited. A duplicate
/// address (<c>409 identity.account.email_taken</c>) rolls everything back.</item>
/// <item>After the commit, the invitation email (the invitee's language, else the platform default). A delivery
/// failure keeps the account and token; the answer says <c>emailSent: false</c> (resend later).</item>
/// </list>
/// </summary>
public sealed class CreateInvitationHandler(
    ITransactionRunner transactions,
    IUserAccountService accounts,
    IAccountTokenStore tokens,
    IAccountEmails emails,
    IEmailSender emailSender,
    IAuditLog auditLog,
    ICurrentUser currentUser)
{
    public async Task<Result<InvitationOutcome>> HandleAsync(CreateInvitationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!emailSender.CanDeliver)
        {
            return InvitationErrors.EmailUnavailable;
        }

        if (InvitationPolicy.RoleFor(currentUser.Role, request.Type) is not { } roleId)
        {
            return InvitationErrors.TypeForbidden;
        }

        var account = new NewUserAccount(
            request.Email.Trim(),
            request.FullName.Trim(),
            roleId,
            request.PreferredLanguage,
            EmailConfirmed: false);

        var created = await transactions.ExecuteWithOutcomeAsync<Result<Issued>>(async ct =>
        {
            var userId = await accounts.CreateInvitedAsync(account, ct);
            if (userId.IsFailure)
            {
                return TransactionOutcome<Result<Issued>>.Rollback(userId.Error!);
            }

            var token = await tokens.IssueAsync(userId.Value, AccountTokenPurpose.Invitation, ct);
            auditLog.Record(new AuditEvent(InvitationAuditEvents.Created, AuditOutcome.Success)
            {
                ActorRole = currentUser.Role,
                EntityType = "user",
                EntityId = userId.Value.ToString(),
                Metadata = new Dictionary<string, object?>
                {
                    ["role"] = InvitationDelivery.RoleName(roleId),
                    ["expiresAt"] = token.ExpiresAt,
                },
            });
            return TransactionOutcome<Result<Issued>>.Commit(new Issued(userId.Value, token));
        }, cancellationToken);

        if (created.IsFailure)
        {
            return created.Error!;
        }

        var issued = created.Value;
        var failure = await InvitationDelivery.SendAsync(
            emails, new AccountEmailRecipient(account.Email, account.FullName, account.PreferredLanguageCode), issued.Token);
        return new InvitationOutcome(
            new InvitationResponse(
                issued.UserId,
                account.Email,
                account.FullName,
                InvitationDelivery.RoleName(roleId),
                account.PreferredLanguageCode,
                issued.Token.ExpiresAt,
                EmailSent: failure is null),
            failure);
    }

    private sealed record Issued(Guid UserId, IssuedAccountToken Token);
}
