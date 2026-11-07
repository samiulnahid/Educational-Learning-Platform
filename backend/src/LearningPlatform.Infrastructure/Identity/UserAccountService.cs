using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LearningPlatform.Infrastructure.Identity;

/// <summary>
/// <see cref="IUserAccountService"/> with ASP.NET Core Identity's <see cref="UserManager{TUser}"/>.
/// The store does not auto-save (<see cref="NoAutoSaveUserStore"/>), so accounts are only staged
/// here. Identity's error descriptions can repeat user input (e.g. the email), so results carry
/// only stable codes and fixed texts, never the password or the address.
/// </summary>
internal sealed class UserAccountService(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    IPasswordHasher<ApplicationUser> passwordHasher,
    IOptions<IdentityOptions> identityOptions,
    TimeProvider timeProvider) : IUserAccountService
{
    public async Task<bool> LockAndCheckSuperAdminExistsAsync(CancellationToken cancellationToken = default)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException(
                "The SuperAdmin check must run inside ITransactionRunner, so its row lock lasts until the commit.");
        }

        // Row lock on the SuperAdmin role (security-zone §7): a concurrent caller waits here until
        // this transaction ends, then sees the account it committed.
        await db.Database.ExecuteSqlAsync(
            $"SELECT id FROM identity.roles WHERE id = {SystemRoles.SuperAdminId} FOR UPDATE",
            cancellationToken);

        // Any SuperAdmin counts, whatever its status or soft-deletion state (decision D9).
        return await db.Users.IgnoreQueryFilters().AnyAsync(user => user.RoleId == SystemRoles.SuperAdminId, cancellationToken);
    }

    public async Task<Result<Guid>> CreateWithPasswordAsync(
        NewUserAccount account,
        string password,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);

        var user = new ApplicationUser(account.Email, account.FullName, account.RoleId, account.PreferredLanguageCode)
        {
            EmailConfirmed = account.EmailConfirmed,
        };

        var result = await userManager.CreateAsync(user, password);
        return result.Succeeded ? user.Id : ToError(result.Errors);
    }

    public async Task<bool> SetPreferredLanguageAsync(Guid userId, string? languageCode, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.FindAsync([userId], cancellationToken);
        if (user is null || user.IsDeleted)
        {
            return false;
        }

        // A plain entity change (saved by the caller's unit of work; the audit columns are filled by the
        // interceptor). The security stamp is untouched, so the user's sessions stay valid.
        user.SetPreferredLanguage(languageCode);
        return true;
    }

    public async Task<PasswordResetAccount?> LockForPasswordResetAsync(string email, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var normalizedEmail = userManager.NormalizeEmail(email);
        if (string.IsNullOrEmpty(normalizedEmail))
        {
            return null;
        }

        var userIds = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM identity.users WHERE normalized_email = {normalizedEmail} AND is_deleted = false FOR UPDATE")
            .ToListAsync(cancellationToken);
        return userIds.Count == 1 ? await LoadAsync(userIds[0], cancellationToken) : null;
    }

    public async Task<PasswordResetAccount?> LockForPasswordResetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var userIds = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM identity.users WHERE id = {userId} AND is_deleted = false FOR UPDATE")
            .ToListAsync(cancellationToken);
        return userIds.Count == 1 ? await LoadAsync(userIds[0], cancellationToken) : null;
    }

    public async Task<Result> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var user = await db.Users.FindAsync([userId], cancellationToken);
        if (user is null || user.IsDeleted)
        {
            throw new InvalidOperationException("The password can only be reset for an existing account.");
        }

        // The policy first, so a rejected password changes nothing (RemovePassword would already have).
        if (await ValidatePasswordAsync(user, newPassword) is { } rejected)
        {
            return rejected;
        }

        // Remove + Add re-hash with the current algorithm and renew the security stamp (no token providers).
        Ensure(await userManager.RemovePasswordAsync(user));
        Ensure(await userManager.AddPasswordAsync(user, newPassword));
        Ensure(await userManager.ResetAccessFailedCountAsync(user));
        Ensure(await userManager.SetLockoutEndDateAsync(user, null));
        return Result.Success();
    }

    public async Task<Result<Guid>> CreateInvitedAsync(NewUserAccount account, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(account);
        RequireTransaction();

        // Concurrent invitations for one address wait here until the first transaction ends; Identity's duplicate
        // check then sees the committed account (409) instead of the unique index failing at commit (500).
        var normalizedEmail = userManager.NormalizeEmail(account.Email) ?? string.Empty;
        await db.Database.ExecuteSqlAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({"identity.users.email:" + normalizedEmail}, 0))",
            cancellationToken);

        // No password and an unconfirmed email: the account can sign in only after accepting the invitation.
        var user = new ApplicationUser(account.Email, account.FullName, account.RoleId, account.PreferredLanguageCode)
        {
            EmailConfirmed = account.EmailConfirmed,
        };

        var result = await userManager.CreateAsync(user);
        return result.Succeeded ? user.Id : ToError(result.Errors);
    }

    public async Task<InvitationAccount?> LockForInvitationAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var userIds = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM identity.users WHERE id = {userId} AND is_deleted = false FOR UPDATE")
            .ToListAsync(cancellationToken);
        if (userIds.Count != 1)
        {
            return null;
        }

        var user = await db.Users.SingleAsync(u => u.Id == userIds[0], cancellationToken);
        return new InvitationAccount(
            user.Id,
            user.Email!,
            user.FullName,
            user.PreferredLanguageCode,
            user.RoleId,
            user.Status,
            user.SuspendedUntil,
            user.EmailConfirmed,
            !string.IsNullOrEmpty(user.PasswordHash));
    }

    public async Task<Result> AcceptInvitationAsync(Guid userId, string password, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var user = await db.Users.FindAsync([userId], cancellationToken);
        if (user is null || user.IsDeleted || !string.IsNullOrEmpty(user.PasswordHash))
        {
            throw new InvalidOperationException("An invitation can only be accepted by an existing account without a password.");
        }

        if (await ValidatePasswordAsync(user, password) is { } rejected)
        {
            return rejected;
        }

        // Confirmed by owning the invitation link (sent to this address). AddPassword hashes the password, renews
        // the security stamp and saves both changes through the (non-saving) store. The role is not touched.
        user.EmailConfirmed = true;
        Ensure(await userManager.AddPasswordAsync(user, password));
        return Result.Success();
    }

    public async Task<StatusChangeAccount?> LockForStatusChangeAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var userIds = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM identity.users WHERE id = {userId} AND is_deleted = false FOR UPDATE")
            .ToListAsync(cancellationToken);
        if (userIds.Count != 1)
        {
            return null;
        }

        // Tracked: ChangeStatusAsync changes this instance.
        var user = await db.Users.SingleAsync(u => u.Id == userIds[0], cancellationToken);
        return new StatusChangeAccount(user.Id, user.RoleId, user.Status, user.StatusReason, user.SuspendedUntil);
    }

    public async Task<int> LockAndCountOtherActiveSuperAdminsAsync(Guid exceptUserId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();

        // The same row lock as the bootstrap (lock order: the target user's row first, then the role row).
        await db.Database.ExecuteSqlAsync(
            $"SELECT id FROM identity.roles WHERE id = {SystemRoles.SuperAdminId} FOR UPDATE",
            cancellationToken);
        return await db.Users.CountAsync(
            user => user.RoleId == SystemRoles.SuperAdminId
                && user.Id != exceptUserId
                && !user.IsDeleted
                && user.Status == AccountStatus.Active,
            cancellationToken);
    }

    public async Task ChangeStatusAsync(
        Guid userId,
        AccountStatus status,
        string? reason,
        DateTimeOffset? suspendedUntil,
        CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var user = await db.Users.FindAsync([userId], cancellationToken);
        if (user is null || user.IsDeleted)
        {
            throw new InvalidOperationException("The status can only be changed for an existing account.");
        }

        // A plain entity change saved by the caller's unit of work (audit columns filled by the interceptor);
        // the security stamp stays as it is, the sessions are revoked by the caller.
        user.ChangeStatus(status, reason, suspendedUntil, timeProvider.GetUtcNow());
    }

    public async Task<PasswordChangeResult> ChangePasswordAsync(
        Guid userId,
        string currentPassword,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var user = await db.Users.FindAsync([userId], cancellationToken);
        if (user is null || user.IsDeleted || string.IsNullOrEmpty(user.PasswordHash))
        {
            throw new InvalidOperationException("The password can only be changed for an existing account with a password.");
        }

        var now = timeProvider.GetUtcNow();
        if (user.LockoutEnabled && user.LockoutEnd > now)
        {
            // While locked out, the same work as a real check, but never accepted (as at sign-in).
            _ = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, currentPassword);
            return new PasswordChangeResult(PasswordChangeOutcome.IncorrectPassword);
        }

        if (!await userManager.CheckPasswordAsync(user, currentPassword))
        {
            var lockoutBefore = user.LockoutEnd;
            Ensure(await userManager.AccessFailedAsync(user));
            var lockedOutNow = user.LockoutEnd != lockoutBefore;
            if (lockedOutNow)
            {
                // Identity computed the end from the system clock; use the injected clock instead (as at sign-in).
                Ensure(await userManager.SetLockoutEndDateAsync(user, now.Add(identityOptions.Value.Lockout.DefaultLockoutTimeSpan)));
            }

            return new PasswordChangeResult(PasswordChangeOutcome.IncorrectPassword, lockedOutNow);
        }

        if (await ValidatePasswordAsync(user, newPassword) is not null)
        {
            return new PasswordChangeResult(PasswordChangeOutcome.PasswordRejected);
        }

        // Remove + Add re-hash with the current algorithm and renew the security stamp (no token providers).
        Ensure(await userManager.RemovePasswordAsync(user));
        Ensure(await userManager.AddPasswordAsync(user, newPassword));
        if (user.AccessFailedCount > 0)
        {
            Ensure(await userManager.ResetAccessFailedCountAsync(user));
        }

        return new PasswordChangeResult(PasswordChangeOutcome.Changed);
    }

    /// <summary>Identity's password validators; <c>null</c> when the password is acceptable.</summary>
    private async Task<Error?> ValidatePasswordAsync(ApplicationUser user, string password)
    {
        var policyErrors = new List<IdentityError>();
        foreach (var validator in userManager.PasswordValidators)
        {
            var validation = await validator.ValidateAsync(userManager, user, password);
            policyErrors.AddRange(validation.Errors);
        }

        return policyErrors.Count == 0
            ? null
            : Error.Validation(
                IdentityErrorCodes.PasswordRejected,
                string.Join(" ", policyErrors.Select(error => error.Code).Distinct().Select(Describe)));
    }

    private async Task<PasswordResetAccount> LoadAsync(Guid userId, CancellationToken cancellationToken)
    {
        // Tracked, so a later change in the same unit of work uses this instance.
        var user = await db.Users.SingleAsync(u => u.Id == userId, cancellationToken);
        return new PasswordResetAccount(
            user.Id,
            user.Email!,
            user.FullName,
            user.PreferredLanguageCode,
            user.Status,
            user.SuspendedUntil,
            user.EmailConfirmed,
            !string.IsNullOrEmpty(user.PasswordHash));
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Account changes must run inside ITransactionRunner, so the row lock lasts until the commit.");
        }
    }

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Identity rejected an account update: " + string.Join(", ", result.Errors.Select(e => e.Code)));
        }
    }

    private static Error ToError(IEnumerable<IdentityError> errors)
    {
        var codes = errors.Select(error => error.Code).Distinct().ToList();
        if (codes.Any(code => code is nameof(IdentityErrorDescriber.DuplicateEmail) or nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return Error.Conflict(IdentityErrorCodes.EmailTaken, "The email address is already used by another account.");
        }

        return Error.Validation(IdentityErrorCodes.AccountInvalid, string.Join(" ", codes.Select(Describe)));
    }

    private static string Describe(string code) => code switch
    {
        nameof(IdentityErrorDescriber.PasswordTooShort) =>
            $"The password must be at least {IdentitySetup.PasswordMinimumLength} characters long.",
        nameof(IdentityErrorDescriber.InvalidEmail) => "The email address is not valid.",
        nameof(IdentityErrorDescriber.InvalidUserName) => "The email address cannot be used as a user name.",
        _ => $"Identity rejected the account ({code}).",
    };
}
