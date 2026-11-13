using System.Security.Cryptography;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity.Authorization;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace LearningPlatform.Infrastructure.Identity;

/// <summary>
/// <see cref="IPasswordSignInService"/> with ASP.NET Core Identity (security-zone §4, §8, D15):
/// <list type="bullet">
/// <item><b>Serialized per account:</b> the user's row is locked (<c>SELECT … FOR UPDATE</c>) for the
/// rest of the caller's transaction, so concurrent attempts cannot lose failure counts.</item>
/// <item><b>Same work for every failure:</b> exactly one password-hash verification runs whatever the
/// outcome (unknown email, lockout, status, unconfirmed email, no password), so response times do not
/// reveal which accounts exist.</item>
/// <item><b>Lockout:</b> Identity's counter (5 failures); the lockout end is set and checked with
/// <see cref="TimeProvider"/> (Identity itself uses the system clock), 15 minutes.</item>
/// <item><b>Second factor (S2.5):</b> for SuperAdmin a correct password neither clears the failure count nor records
/// the sign-in; the two-factor step does both when it completes.</item>
/// <item><b>Re-hashing:</b> <c>CheckPasswordAsync</c> upgrades outdated hashes, which also renews the
/// security stamp; the new session records the new stamp (<c>ISessionStore</c> reads the tracked user).</item>
/// </list>
/// Deleted accounts are treated as unknown. Nothing is saved here.
/// </summary>
internal sealed class PasswordSignInService(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    IPasswordHasher<ApplicationUser> passwordHasher,
    IOptions<IdentityOptions> identityOptions,
    TimeProvider timeProvider) : IPasswordSignInService
{
    public async Task<PasswordSignInResult> CheckPasswordAsync(string email, string password, CancellationToken cancellationToken = default)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Sign-in must run inside ITransactionRunner, so the user's row lock lasts until the commit.");
        }

        var normalizedEmail = userManager.NormalizeEmail(email);
        var userIds = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM identity.users WHERE normalized_email = {normalizedEmail} AND is_deleted = false FOR UPDATE")
            .ToListAsync(cancellationToken);
        if (userIds.Count != 1)
        {
            VerifyDummy(password);
            return Failed(PasswordSignInFailure.UnknownAccount, userId: null);
        }

        var user = await db.Users.SingleAsync(u => u.Id == userIds[0], cancellationToken);
        var now = timeProvider.GetUtcNow();

        if (user.LockoutEnabled && user.LockoutEnd > now)
        {
            VerifyAndIgnore(user, password);
            return Failed(PasswordSignInFailure.LockedOut, user.Id);
        }

        if (!AccountAccess.IsAllowed(user.Status, user.SuspendedUntil, now))
        {
            VerifyAndIgnore(user, password);
            return Failed(PasswordSignInFailure.AccountInactive, user.Id);
        }

        if (!user.EmailConfirmed)
        {
            VerifyAndIgnore(user, password);
            return Failed(PasswordSignInFailure.EmailNotConfirmed, user.Id);
        }

        if (string.IsNullOrEmpty(user.PasswordHash))
        {
            VerifyDummy(password);
            return Failed(PasswordSignInFailure.NoPassword, user.Id);
        }

        if (!await userManager.CheckPasswordAsync(user, password))
        {
            var lockoutBefore = user.LockoutEnd;
            Ensure(await userManager.AccessFailedAsync(user));
            var lockedOutNow = user.LockoutEnd != lockoutBefore;
            if (lockedOutNow)
            {
                // Identity computed the end from the system clock; use the injected clock instead.
                Ensure(await userManager.SetLockoutEndDateAsync(user, now.Add(identityOptions.Value.Lockout.DefaultLockoutTimeSpan)));
            }

            return new PasswordSignInResult(PasswordSignInFailure.InvalidPassword, user.Id, lockedOutNow, null);
        }

        var role = SystemRoles.All.Single(r => r.Id == user.RoleId).Name;

        // S2.5 review H1, M1: for a role that requires a second factor (SuperAdmin) a correct password is not a completed
        // sign-in. The failure count is kept (so alternating sign-ins and wrong codes cannot dodge the lockout) and
        // last_login_at is not written; both happen only after the second factor (VerifyTwoFactorHandler).
        if (!TwoFactorPolicy.IsRequiredFor(role))
        {
            if (user.AccessFailedCount > 0)
            {
                Ensure(await userManager.ResetAccessFailedCountAsync(user));
            }

            user.RecordSignIn(now);
        }

        // S2.1b: the role's stored permissions, read now (never cached), so the sign-in response matches GET /me.
        var storedCodes = await StoredPermissions.CodesFor(db, user.RoleId).ToListAsync(cancellationToken);
        return new PasswordSignInResult(
            PasswordSignInFailure.None,
            user.Id,
            LockedOutNow: false,
            new SignedInUser(
                user.Id,
                user.Email!,
                user.FullName,
                role,
                user.PreferredLanguageCode,
                RolePermissions.Resolve(role, storedCodes)));
    }

    private static PasswordSignInResult Failed(PasswordSignInFailure failure, Guid? userId) => new(failure, userId, false, null);

    private void VerifyAndIgnore(ApplicationUser user, string password)
    {
        if (string.IsNullOrEmpty(user.PasswordHash))
        {
            VerifyDummy(password);
        }
        else
        {
            _ = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password);
        }
    }

    private void VerifyDummy(string password) =>
        _ = passwordHasher.VerifyHashedPassword(DummyAccount.User, DummyAccount.PasswordHash.Value, password);

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Identity rejected a sign-in update: " + string.Join(", ", result.Errors.Select(e => e.Code)));
        }
    }

    /// <summary>A hash of a random password, verified when there is no real hash to check.</summary>
    private static class DummyAccount
    {
        public static readonly ApplicationUser User = new("dummy@invalid.invalid", "Dummy", SystemRoles.StudentId, null);

        public static readonly Lazy<string> PasswordHash = new(() =>
            new PasswordHasher<ApplicationUser>().HashPassword(User, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));
    }
}
