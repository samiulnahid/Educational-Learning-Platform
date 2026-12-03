using LearningPlatform.Application.Common.Email;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.AccountTokens;

/// <summary>
/// Identity's answer, for the email outbox dispatcher (G1 S2), to "may this account-token email still be sent, and to
/// whom?". Modules talk only through Application interfaces: Notification never reads Identity's tables itself.
/// Read-only: nothing is locked, consumed or changed, and it needs no transaction.
/// </summary>
public interface IAccountTokenDispatchCheck
{
    /// <summary>
    /// The recipient's current address, name and preferred language (read now, never stored in the outbox, G1-10) when
    /// <paramref name="token"/> is still current for <paramref name="userId"/> and <paramref name="purpose"/> (it exists
    /// with exactly this owner and purpose, is unconsumed, not superseded and unexpired) and the account is still eligible
    /// under the same rules that issued it (<c>PasswordResetEligibility</c>, <c>InvitationEligibility</c>). Otherwise
    /// <c>null</c>, with no reason (the dispatcher only cancels). A malformed token or an unsupported purpose is
    /// <c>null</c>. The token is never logged or returned.
    /// </summary>
    Task<AccountEmailRecipient?> FindRecipientAsync(
        Guid userId, AccountTokenPurpose purpose, string token, CancellationToken cancellationToken = default);
}
