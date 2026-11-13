using LearningPlatform.Domain.Common;
using LearningPlatform.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace LearningPlatform.Infrastructure.Identity;

/// <summary>
/// The ASP.NET Core Identity user (security-zone §4). It stays in Infrastructure: Domain and
/// Application never reference Identity types and work through purpose-built interfaces instead.
/// Identity provides password hashing, lockout and the security stamp; the platform's own columns
/// (role, status, language preference, audit and soft-delete fields) are added here. The email is
/// the login identifier (decision D5) and is also stored as the Identity user name.
/// </summary>
public sealed class ApplicationUser : IdentityUser<Guid>, IAuditable
{
    public const int EmailMaxLength = AccountLimits.EmailMaxLength;
    public const int FullNameMaxLength = AccountLimits.FullNameMaxLength;
    public const int StatusReasonMaxLength = AccountLimits.StatusReasonMaxLength;

    private ApplicationUser()
    {
    }

    public ApplicationUser(string email, string fullName, Guid roleId, string? preferredLanguageCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(email);
        ArgumentException.ThrowIfNullOrWhiteSpace(fullName);
        if (roleId == Guid.Empty)
        {
            throw new ArgumentException("Every user has exactly one role.", nameof(roleId));
        }

        Id = SequentialGuid.NewGuid();
        Email = email;
        UserName = email;
        FullName = fullName;
        RoleId = roleId;
        Status = AccountStatus.Active;
        PreferredLanguageCode = preferredLanguageCode;
    }

    public string FullName { get; private set; } = null!;

    /// <summary>The user's single role (decision D3).</summary>
    public Guid RoleId { get; private set; }

    public AccountStatus Status { get; private set; }

    public string? StatusReason { get; private set; }

    public DateTimeOffset? StatusChangedAt { get; private set; }

    /// <summary>End of a suspension; <c>null</c> for an indefinite one.</summary>
    public DateTimeOffset? SuspendedUntil { get; private set; }

    /// <summary>Interface language; <c>null</c> follows the platform default.</summary>
    public string? PreferredLanguageCode { get; private set; }

    public DateTimeOffset? LastLoginAt { get; private set; }

    /// <summary>
    /// The newest TOTP time step accepted for this user (S2.5-5): a code of this step or an older one is never accepted
    /// again. Written only by the atomic conditional updates in <c>TwoFactorAccountService</c>; <c>null</c> before the
    /// first code. Identity's own <see cref="IdentityUser{TKey}.TwoFactorEnabled"/> marks an enabled second factor.
    /// </summary>
    public long? TwoFactorLastTimeStep { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }

    public DateTimeOffset? UpdatedAt { get; private set; }

    public Guid? UpdatedBy { get; private set; }

    public bool IsDeleted { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public Guid? DeletedBy { get; private set; }

    /// <summary>The interface language; <c>null</c> follows the platform default.</summary>
    public void SetPreferredLanguage(string? languageCode) => PreferredLanguageCode = languageCode;

    /// <summary>
    /// Sets the account status (S1.5b; rules in <see cref="AccountStatusRules"/>): the reason is kept only for a
    /// non-active status (trimmed) and cleared for <c>Active</c>; the end only for <c>Suspended</c>. Records when it
    /// changed. The security stamp is not touched (sessions are revoked by the caller instead).
    /// </summary>
    public void ChangeStatus(AccountStatus status, string? reason, DateTimeOffset? suspendedUntil, DateTimeOffset at)
    {
        if (!AccountStatusRules.IsValidReason(status, reason))
        {
            throw new ArgumentException("A non-active status needs a reason of 1 to 500 characters.", nameof(reason));
        }

        if (suspendedUntil is not null && !AccountStatusRules.AllowsEnd(status))
        {
            throw new ArgumentException("Only a suspension can have an end.", nameof(suspendedUntil));
        }

        Status = status;
        StatusReason = AccountStatusRules.RequiresReason(status) ? reason!.Trim() : null;
        SuspendedUntil = AccountStatusRules.AllowsEnd(status) ? suspendedUntil : null;
        StatusChangedAt = at;
    }

    /// <summary>Records a successful sign-in.</summary>
    public void RecordSignIn(DateTimeOffset at) => LastLoginAt = at;

    /// <summary>The time step of the code that enabled 2FA (S2.5-5); later codes are accepted only for newer steps.</summary>
    internal void StartTwoFactorSteps(long acceptedTimeStep) => TwoFactorLastTimeStep = acceptedTimeStep;

    /// <summary>
    /// Mirrors a step the conditional update in <c>TwoFactorAccountService</c> just accepted (that update decides; this
    /// only keeps the tracked entity consistent, since Identity's updates write every column).
    /// </summary>
    internal void RecordTwoFactorStep(long acceptedTimeStep) => TwoFactorLastTimeStep = acceptedTimeStep;

    /// <summary>Forgets the replay marker when 2FA is reset (break-glass, S2.5-11).</summary>
    internal void ClearTwoFactorSteps() => TwoFactorLastTimeStep = null;

    public void MarkCreated(DateTimeOffset at, Guid? by)
    {
        CreatedAt = at;
        CreatedBy = by;
    }

    public void MarkUpdated(DateTimeOffset at, Guid? by)
    {
        UpdatedAt = at;
        UpdatedBy = by;
    }
}
