using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Common.Privacy;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.PasswordReset.RequestPasswordReset;

/// <summary>
/// Forgot password (S1.4d, security-zone §5.4). The caller always answers the same <c>202</c>:
/// <list type="number">
/// <item>Without email delivery (<c>Email:Delivery = Disabled</c>) every request fails with
/// <c>503 auth.email_unavailable</c>, before any account is looked at.</item>
/// <item>One transaction: the account row is locked (found by normalized email); only an eligible account
/// (<see cref="PasswordResetEligibility"/>) gets a token (60 minutes; earlier unused reset tokens superseded);
/// <c>auth.password_reset_requested</c> is audited either way.</item>
/// <item>After the commit, and only for an issued token, the email is sent (recipient's language, else the
/// platform default). A delivery failure does not undo the committed token and does not change the answer;
/// it is reported in the outcome for the server log. The send is not cancelled with the request: the token
/// is already committed.</item>
/// </list>
/// </summary>
public sealed class RequestPasswordResetHandler(
    ITransactionRunner transactions,
    IUserAccountService accounts,
    IAccountTokenStore tokens,
    IAccountEmails emails,
    IEmailSender emailSender,
    IAuditLog auditLog,
    TimeProvider timeProvider)
{
    private static readonly Error EmailUnavailable =
        Error.Unavailable(AuthErrorCodes.EmailUnavailable, "Email delivery is not available, so a password reset cannot be sent.");

    public async Task<Result<PasswordResetRequestOutcome>> HandleAsync(string email, CancellationToken cancellationToken = default)
    {
        if (!emailSender.CanDeliver)
        {
            return EmailUnavailable;
        }

        var address = (email ?? string.Empty).Trim();
        var issued = await transactions.ExecuteAsync(async token =>
        {
            var account = await accounts.LockForPasswordResetAsync(address, token);
            var reason = PasswordResetEligibility.Check(account, timeProvider.GetUtcNow());
            if (reason is not null)
            {
                RecordNotIssued(address, account, reason);
                return null;
            }

            var resetToken = await tokens.IssueAsync(account!.Id, AccountTokenPurpose.PasswordReset, token);
            auditLog.Record(new AuditEvent(AuthAuditEvents.PasswordResetRequested, AuditOutcome.Success)
            {
                EntityType = "user",
                EntityId = account.Id.ToString(),
                Metadata = new Dictionary<string, object?>
                {
                    ["superseded"] = resetToken.SupersededCount,
                    ["expiresAt"] = resetToken.ExpiresAt,
                },
            });
            return new IssuedReset(account, resetToken);
        }, cancellationToken);

        if (issued is null)
        {
            return new PasswordResetRequestOutcome(UserId: null, DeliveryFailure: null);
        }

        try
        {
            await emails.SendPasswordResetAsync(
                new AccountEmailRecipient(issued.Account.Email, issued.Account.FullName, issued.Account.PreferredLanguageCode),
                issued.Token.Value,
                issued.Token.ExpiresAt,
                CancellationToken.None);
            return new PasswordResetRequestOutcome(issued.Account.Id, DeliveryFailure: null);
        }
        catch (Exception exception)
        {
            // Only the type: a provider's message could contain the address or the link.
            return new PasswordResetRequestOutcome(issued.Account.Id, exception.GetType().Name);
        }
    }

    private void RecordNotIssued(string address, PasswordResetAccount? account, string reason)
    {
        var metadata = new Dictionary<string, object?> { ["reason"] = reason };
        if (account is null)
        {
            // As for sign-in (D-7): an unknown address is kept only masked.
            metadata["email"] = EmailMask.Mask(address);
        }

        auditLog.Record(new AuditEvent(AuthAuditEvents.PasswordResetRequested, AuditOutcome.Failure)
        {
            EntityType = account is null ? null : "user",
            EntityId = account?.Id.ToString(),
            Metadata = metadata,
        });
    }

    private sealed record IssuedReset(PasswordResetAccount Account, IssuedAccountToken Token);
}

/// <summary>
/// Server-side outcome of a forgot-password request, for the server log only: it is never sent to the
/// client, whose answer is always the same.
/// </summary>
/// <param name="UserId">The account a token was issued for, or <c>null</c> (unknown or not eligible).</param>
/// <param name="DeliveryFailure">The exception type when the email could not be sent after the commit.</param>
public sealed record PasswordResetRequestOutcome(Guid? UserId, string? DeliveryFailure);
