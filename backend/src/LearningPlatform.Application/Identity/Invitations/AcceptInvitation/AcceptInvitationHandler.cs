using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Identity.PasswordReset.ResetPassword;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Invitations.AcceptInvitation;

/// <summary>
/// Accepts an invitation (S1.4e, security-zone §5.5). One transaction with an explicit outcome, as for a reset:
/// <list type="number">
/// <item>Consume the token atomically (invitation purpose only; the user's row is locked first).</item>
/// <item>The invitation must still be pending (<see cref="InvitationEligibility"/>). If not, the consumption is
/// committed with <c>identity.invitation_accept_failed</c> (the token is used up for good) and nothing else
/// changes.</item>
/// <item>Set the password through Identity (policy, hash, new security stamp) and confirm the email. The role fixed
/// at invitation time is never read from the request and never changed.</item>
/// <item>Audit <c>identity.invitation_accepted</c>, then commit.</item>
/// </list>
/// A password rejected by the policy rolls everything back, so the link stays usable. Unusable tokens and accounts
/// that cannot accept are the same <c>400 auth.token_invalid</c>. No session is created: the user signs in.
/// </summary>
public sealed class AcceptInvitationHandler(
    ITransactionRunner transactions,
    IAccountTokenStore tokens,
    IUserAccountService accounts,
    IAuditLog auditLog,
    TimeProvider timeProvider)
{
    public async Task<Result> HandleAsync(string token, string password, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(token) || string.IsNullOrEmpty(password))
        {
            return InvitationErrors.TokenInvalid;
        }

        return await transactions.ExecuteWithOutcomeAsync<Result>(async ct =>
        {
            if (await tokens.ConsumeAsync(token, AccountTokenPurpose.Invitation, ct) is not { } id)
            {
                return TransactionOutcome<Result>.Rollback(InvitationErrors.TokenInvalid);
            }

            var account = await accounts.LockForInvitationAsync(id, ct);
            if (InvitationEligibility.CheckPending(account, timeProvider.GetUtcNow()) is { } reason)
            {
                // As for resets (S1.4d review): the token is used up for good; nothing else has been staged.
                auditLog.Record(new AuditEvent(InvitationAuditEvents.AcceptFailed, AuditOutcome.Failure)
                {
                    EntityType = "user",
                    EntityId = id.ToString(),
                    Metadata = new Dictionary<string, object?> { ["reason"] = reason },
                });
                return TransactionOutcome<Result>.Commit(InvitationErrors.TokenInvalid);
            }

            var accepted = await accounts.AcceptInvitationAsync(id, password, ct);
            if (accepted.IsFailure)
            {
                // Rolls back the token consumption too: the invitee can retry with the same link.
                return TransactionOutcome<Result>.Rollback(
                    accepted.Error!.Code == IdentityErrorCodes.PasswordRejected ? ResetPasswordHandler.PasswordRejected : accepted.Error);
            }

            auditLog.Record(new AuditEvent(InvitationAuditEvents.Accepted, AuditOutcome.Success)
            {
                ActorUserId = id,
                ActorRole = InvitationDelivery.RoleName(account!.RoleId),
                EntityType = "user",
                EntityId = id.ToString(),
            });
            return TransactionOutcome<Result>.Commit(Result.Success());
        }, cancellationToken);
    }
}
