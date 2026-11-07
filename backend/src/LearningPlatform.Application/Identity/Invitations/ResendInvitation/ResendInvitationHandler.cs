using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Invitations.ResendInvitation;

/// <summary>
/// Sends a pending invitation again (S1.4e). Requires <c>users.invite</c> (endpoint) and that
/// <see cref="InvitationPolicy"/> lets the caller manage the account's role (S1: SuperAdmin, AcademicAdmin
/// accounts). One transaction: the account row is locked, the invitation must still be pending
/// (<see cref="InvitationEligibility"/>), a new token is issued (7 days; earlier unused invitation tokens are
/// superseded) and <c>identity.invitation_resent</c> is audited. Anything else is the same
/// <c>404 identity.invitation.not_found</c>. The email follows the commit; without delivery: <c>503</c>.
/// </summary>
public sealed class ResendInvitationHandler(
    ITransactionRunner transactions,
    IUserAccountService accounts,
    IAccountTokenStore tokens,
    IAccountEmails emails,
    IEmailSender emailSender,
    IAuditLog auditLog,
    ICurrentUser currentUser,
    TimeProvider timeProvider)
{
    public async Task<Result<InvitationOutcome>> HandleAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (!emailSender.CanDeliver)
        {
            return InvitationErrors.EmailUnavailable;
        }

        var resent = await transactions.ExecuteWithOutcomeAsync<Result<Issued>>(async ct =>
        {
            var account = await accounts.LockForInvitationAsync(userId, ct);
            if (account is null
                || InvitationEligibility.CheckPending(account, timeProvider.GetUtcNow()) is not null
                || !InvitationPolicy.CanManage(currentUser.Role, account.RoleId))
            {
                return TransactionOutcome<Result<Issued>>.Rollback(InvitationErrors.NotFound);
            }

            var token = await tokens.IssueAsync(account.Id, AccountTokenPurpose.Invitation, ct);
            auditLog.Record(new AuditEvent(InvitationAuditEvents.Resent, AuditOutcome.Success)
            {
                ActorRole = currentUser.Role,
                EntityType = "user",
                EntityId = account.Id.ToString(),
                Metadata = new Dictionary<string, object?>
                {
                    ["superseded"] = token.SupersededCount,
                    ["expiresAt"] = token.ExpiresAt,
                },
            });
            return TransactionOutcome<Result<Issued>>.Commit(new Issued(account, token));
        }, cancellationToken);

        if (resent.IsFailure)
        {
            return resent.Error!;
        }

        var (invited, token) = (resent.Value.Account, resent.Value.Token);
        var failure = await InvitationDelivery.SendAsync(
            emails, new AccountEmailRecipient(invited.Email, invited.FullName, invited.PreferredLanguageCode), token);
        return new InvitationOutcome(
            new InvitationResponse(
                invited.Id,
                invited.Email,
                invited.FullName,
                InvitationDelivery.RoleName(invited.RoleId),
                invited.PreferredLanguageCode,
                token.ExpiresAt,
                EmailSent: failure is null),
            failure);
    }

    private sealed record Issued(InvitationAccount Account, IssuedAccountToken Token);
}
