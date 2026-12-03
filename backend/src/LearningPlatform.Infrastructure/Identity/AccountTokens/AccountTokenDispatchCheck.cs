using System.Security.Cryptography;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Identity.Invitations;
using LearningPlatform.Application.Identity.PasswordReset;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity.Sessions;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.AccountTokens;

/// <summary>
/// <see cref="IAccountTokenDispatchCheck"/> over <c>identity.account_tokens</c> and the account (G1 S2). Two read-only
/// queries, no lock, nothing consumed:
/// <list type="number">
/// <item>The token is current: <c>token_hash = SHA-256(token) AND purpose AND user_id AND consumed_at IS NULL AND
/// expires_at &gt; now</c> (a superseded token has <c>consumed_at</c> set, approved Option A).</item>
/// <item>The account still qualifies under the rules that issued the token: <see cref="PasswordResetEligibility"/> for a
/// reset, <see cref="InvitationEligibility"/> for an invitation.</item>
/// </list>
/// The hash is cleared before returning, on every path.
/// </summary>
internal sealed class AccountTokenDispatchCheck(AppDbContext db, TimeProvider timeProvider) : IAccountTokenDispatchCheck
{
    public async Task<AccountEmailRecipient?> FindRecipientAsync(
        Guid userId, AccountTokenPurpose purpose, string token, CancellationToken cancellationToken = default)
    {
        if (purpose is not (AccountTokenPurpose.PasswordReset or AccountTokenPurpose.Invitation))
        {
            return null;
        }

        var hash = OpaqueToken.HashOf(token);
        if (hash is null)
        {
            return null;
        }

        try
        {
            var now = timeProvider.GetUtcNow();
            var purposeName = purpose.ToString();
            var current = await db.Database
                .SqlQuery<int>(
                    $"""
                    SELECT count(*)::int AS "Value" FROM identity.account_tokens
                    WHERE token_hash = {hash} AND purpose = {purposeName} AND user_id = {userId}
                      AND consumed_at IS NULL AND expires_at > {now}
                    """)
                .ToListAsync(cancellationToken);
            if (current is not [1])
            {
                return null;
            }

            var account = await db.Users.AsNoTracking()
                .Where(user => user.Id == userId && !user.IsDeleted)
                .Select(user => new
                {
                    user.Email,
                    user.FullName,
                    user.PreferredLanguageCode,
                    user.RoleId,
                    user.Status,
                    user.SuspendedUntil,
                    user.EmailConfirmed,
                    HasPassword = user.PasswordHash != null && user.PasswordHash != string.Empty,
                })
                .SingleOrDefaultAsync(cancellationToken);
            if (account?.Email is null)
            {
                return null;
            }

            var eligible = purpose == AccountTokenPurpose.PasswordReset
                ? PasswordResetEligibility.Check(
                    new PasswordResetAccount(
                        userId, account.Email, account.FullName, account.PreferredLanguageCode, account.Status,
                        account.SuspendedUntil, account.EmailConfirmed, account.HasPassword),
                    now) is null
                : InvitationEligibility.CheckPending(
                    new InvitationAccount(
                        userId, account.Email, account.FullName, account.PreferredLanguageCode, account.RoleId,
                        account.Status, account.SuspendedUntil, account.EmailConfirmed, account.HasPassword),
                    now) is null;

            return eligible ? new AccountEmailRecipient(account.Email, account.FullName, account.PreferredLanguageCode) : null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(hash);
        }
    }
}
