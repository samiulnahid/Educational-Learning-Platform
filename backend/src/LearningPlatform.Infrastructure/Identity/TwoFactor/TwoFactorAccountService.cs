using System.Security.Cryptography;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Identity.TwoFactor;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Identity.Authorization;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LearningPlatform.Infrastructure.Identity.TwoFactor;

/// <summary>
/// <see cref="ITwoFactorAccountService"/> with ASP.NET Core Identity and Data Protection (security-zone §2d, §5.6, §6):
/// <list type="bullet">
/// <item><b>Secret:</b> 160 random bits, base32, stored in <c>identity.user_tokens</c> (provider
/// <see cref="TokenProvider"/>, name <see cref="SecretTokenName"/>) only as a Data Protection payload under its own
/// purpose, with the platform key ring (encrypted at rest with the certificate, D7). Never logged.</item>
/// <item><b>Codes:</b> RFC 6238 (<see cref="Totp"/>), ±1 step. The accepted step is recorded with one conditional
/// update on the locked user row, so a code is never accepted twice (S2.5-5).</item>
/// <item><b>Recovery codes:</b> only SHA-256 hashes in <c>identity.recovery_codes</c>; consumption is one conditional
/// update (S2.5-10).</item>
/// <item><b>Lockout:</b> Identity's counter, the end set with the injected clock (as at sign-in, D15).</item>
/// </list>
/// Every method expects <see cref="LockAsync"/> first in the caller's transaction. Nothing is saved here.
/// </summary>
internal sealed partial class TwoFactorAccountService(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    IPasswordHasher<ApplicationUser> passwordHasher,
    IOptions<IdentityOptions> identityOptions,
    IDataProtectionProvider dataProtection,
    TimeProvider timeProvider,
    ILogger<TwoFactorAccountService> logger) : ITwoFactorAccountService
{
    /// <summary>The Data Protection purpose of TOTP secrets; no other payload is ever accepted as a secret.</summary>
    public const string SecretPurpose = "LearningPlatform.Identity.TwoFactor.TotpSecret.v1";

    public const string TokenProvider = "LearningPlatform";
    public const string SecretTokenName = "TotpSecret";

    /// <summary>The issuer shown in authenticator apps.</summary>
    public const string Issuer = "Learning Platform";

    private readonly IDataProtector _protector = dataProtection.CreateProtector(SecretPurpose);

    public async Task<TwoFactorAccount?> LockAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM identity.users WHERE id = {userId} AND is_deleted = false FOR UPDATE")
            .ToListAsync(cancellationToken);
        if (locked.Count != 1)
        {
            return null;
        }

        var user = await LoadAsync(userId, cancellationToken);
        var role = SystemRoles.All.Single(r => r.Id == user.RoleId).Name;
        var storedCodes = await StoredPermissions.CodesFor(db, user.RoleId).ToListAsync(cancellationToken);
        return new TwoFactorAccount(
            user.Id,
            role,
            user.Email!,
            user.FullName,
            user.PreferredLanguageCode,
            user.Status,
            user.SuspendedUntil,
            IsLockedOut: user.LockoutEnabled && user.LockoutEnd > timeProvider.GetUtcNow(),
            user.TwoFactorEnabled,
            RolePermissions.Resolve(role, storedCodes));
    }

    public async Task<Guid?> FindByEmailAsync(string email, CancellationToken cancellationToken = default)
    {
        var normalized = userManager.NormalizeEmail(email);
        var ids = await db.Users.AsNoTracking()
            .Where(u => u.NormalizedEmail == normalized && !u.IsDeleted)
            .Select(u => u.Id)
            .ToListAsync(cancellationToken);
        return ids.Count == 1 ? ids[0] : null;
    }

    public async Task<bool> RecordFailedAttemptAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await LoadAsync(userId, cancellationToken);
        var lockoutBefore = user.LockoutEnd;
        Ensure(await userManager.AccessFailedAsync(user));
        var lockedOutNow = user.LockoutEnd != lockoutBefore;
        if (lockedOutNow)
        {
            // Identity computed the end from the system clock; use the injected clock instead (as at sign-in).
            Ensure(await userManager.SetLockoutEndDateAsync(user, timeProvider.GetUtcNow().Add(identityOptions.Value.Lockout.DefaultLockoutTimeSpan)));
        }

        return lockedOutNow;
    }

    public async Task ResetFailedAttemptsAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await LoadAsync(userId, cancellationToken);
        if (user.AccessFailedCount > 0)
        {
            Ensure(await userManager.ResetAccessFailedCountAsync(user));
        }
    }

    public async Task RecordSignInAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await LoadAsync(userId, cancellationToken);
        user.RecordSignIn(timeProvider.GetUtcNow());
    }

    public async Task<bool> CheckPasswordAsync(Guid userId, string password, CancellationToken cancellationToken = default)
    {
        var user = await LoadAsync(userId, cancellationToken);
        if (string.IsNullOrEmpty(user.PasswordHash))
        {
            return false;
        }

        // The hasher directly, not UserManager.CheckPasswordAsync: re-hashing would renew the security stamp and end
        // the caller's own session in the middle of a re-authentication.
        return passwordHasher.VerifyHashedPassword(user, user.PasswordHash, password) != PasswordVerificationResult.Failed;
    }

    public PendingTotpSecret CreatePendingSecret(string accountName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountName);
        var bytes = RandomNumberGenerator.GetBytes(TwoFactorPolicy.SecretBytes);
        try
        {
            var secret = Base32.Encode(bytes);
            var issuer = Uri.EscapeDataString(Issuer);
            var uri = $"otpauth://totp/{issuer}:{Uri.EscapeDataString(accountName)}?secret={secret}&issuer={issuer}"
                + $"&algorithm=SHA1&digits={TwoFactorPolicy.CodeDigits}&period={TwoFactorPolicy.PeriodSeconds}";
            return new PendingTotpSecret(secret, uri, _protector.Protect(secret));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }

    public long? MatchPendingCode(string protectedPendingSecret, string code)
    {
        var secret = Unprotect(protectedPendingSecret);
        if (secret is null)
        {
            return null;
        }

        try
        {
            return Totp.Match(secret, code, timeProvider.GetUtcNow());
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    public async Task<TotpVerification> VerifyCodeAsync(Guid userId, string code, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var user = await LoadAsync(userId, cancellationToken);
        var stored = await SecretTokenAsync(userId, cancellationToken);
        if (!user.TwoFactorEnabled || stored?.Value is not { } value)
        {
            return TotpVerification.Invalid;
        }

        var secret = Unprotect(value);
        if (secret is null)
        {
            // Review L3: an infrastructure fault (key lost or revoked, payload damaged), never a wrong code. Logged with
            // the user id only: never the payload, a code or the secret.
            LogSecretUnreadable(logger, userId);
            return TotpVerification.SecretUnavailable;
        }

        long? step;
        try
        {
            step = Totp.Match(secret, code, timeProvider.GetUtcNow());
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }

        if (step is null)
        {
            return TotpVerification.Invalid;
        }

        // S2.5-5: one conditional statement on the (already locked) user row; a step that is not newer than the last
        // accepted one changes nothing and is a replay.
        var accepted = await db.Database.ExecuteSqlAsync(
            $"UPDATE identity.users SET two_factor_last_time_step = {step.Value} WHERE id = {userId} AND (two_factor_last_time_step IS NULL OR two_factor_last_time_step < {step.Value})",
            cancellationToken);
        if (accepted != 1)
        {
            return TotpVerification.Replayed;
        }

        // The tracked user must carry the same value: Identity's UserManager.UpdateAsync (e.g. clearing the failure count
        // later in this transaction) writes every column of the tracked entity, and would otherwise put the stale step
        // back (found by the S2.5 replay tests).
        user.RecordTwoFactorStep(step.Value);
        return TotpVerification.Accepted;
    }

    public async Task EnableAsync(Guid userId, string protectedPendingSecret, long acceptedTimeStep, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var secret = Unprotect(protectedPendingSecret)
            ?? throw new InvalidOperationException("The pending secret cannot be read.");
        CryptographicOperations.ZeroMemory(secret);

        var user = await LoadAsync(userId, cancellationToken);
        var stored = await SecretTokenAsync(userId, cancellationToken);
        if (stored is null)
        {
            db.Set<IdentityUserToken<Guid>>().Add(new IdentityUserToken<Guid>
            {
                UserId = userId,
                LoginProvider = TokenProvider,
                Name = SecretTokenName,
                Value = protectedPendingSecret,
            });
        }
        else
        {
            stored.Value = protectedPendingSecret;
        }

        user.StartTwoFactorSteps(acceptedTimeStep);
        Ensure(await userManager.SetTwoFactorEnabledAsync(user, true));
        Ensure(await userManager.UpdateSecurityStampAsync(user));
    }

    public async Task<NewRecoveryCodes> ReplaceRecoveryCodesAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var removed = await db.Database.ExecuteSqlAsync($"DELETE FROM identity.recovery_codes WHERE user_id = {userId}", cancellationToken);

        var now = timeProvider.GetUtcNow();
        var codes = new List<string>(TwoFactorPolicy.RecoveryCodeCount);
        while (codes.Count < TwoFactorPolicy.RecoveryCodeCount)
        {
            var code = RecoveryCodeFormat.Create();
            if (codes.Contains(code, StringComparer.Ordinal))
            {
                continue;
            }

            codes.Add(code);
            db.Set<RecoveryCode>().Add(new RecoveryCode(userId, RecoveryCodeFormat.HashOf(RecoveryCodeFormat.Normalize(code)!), now));
        }

        return new NewRecoveryCodes(codes, removed);
    }

    public async Task<int?> ConsumeRecoveryCodeAsync(Guid userId, string code, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var normalized = RecoveryCodeFormat.Normalize(code);
        if (normalized is null)
        {
            return null;
        }

        var hash = RecoveryCodeFormat.HashOf(normalized);
        var now = timeProvider.GetUtcNow();
        var consumed = await db.Database.ExecuteSqlAsync(
            $"UPDATE identity.recovery_codes SET consumed_at = {now} WHERE user_id = {userId} AND code_hash = {hash} AND consumed_at IS NULL",
            cancellationToken);
        if (consumed != 1)
        {
            return null;
        }

        return await db.Set<RecoveryCode>().CountAsync(c => c.UserId == userId && c.ConsumedAt == null, cancellationToken);
    }

    public async Task<int> ResetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var user = await LoadAsync(userId, cancellationToken);
        await db.Database.ExecuteSqlAsync(
            $"DELETE FROM identity.user_tokens WHERE user_id = {userId} AND login_provider = {TokenProvider} AND name = {SecretTokenName}",
            cancellationToken);
        var removed = await db.Database.ExecuteSqlAsync($"DELETE FROM identity.recovery_codes WHERE user_id = {userId}", cancellationToken);

        user.ClearTwoFactorSteps();
        Ensure(await userManager.SetTwoFactorEnabledAsync(user, false));
        Ensure(await userManager.UpdateSecurityStampAsync(user));
        return removed;
    }

    /// <summary>The tracked user (identity-resolved within the unit of work).</summary>
    private Task<ApplicationUser> LoadAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Users.IgnoreQueryFilters().SingleAsync(u => u.Id == userId, cancellationToken);

    private Task<IdentityUserToken<Guid>?> SecretTokenAsync(Guid userId, CancellationToken cancellationToken) =>
        db.Set<IdentityUserToken<Guid>>()
            .SingleOrDefaultAsync(t => t.UserId == userId && t.LoginProvider == TokenProvider && t.Name == SecretTokenName, cancellationToken);

    /// <summary>The secret bytes of a payload of this purpose, or <c>null</c> (wrong purpose, tampered, unknown key).</summary>
    private byte[]? Unprotect(string protectedSecret)
    {
        try
        {
            return Base32.Decode(_protector.Unprotect(protectedSecret)) is { Length: TwoFactorPolicy.SecretBytes } bytes ? bytes : null;
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            // A damaged payload can also fail the base64url decoding before decryption.
            return null;
        }
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Two-factor operations must run inside ITransactionRunner.");
        }
    }

    [LoggerMessage(Level = LogLevel.Error,
        Message = "The two-factor secret of user {UserId} cannot be decrypted (Data Protection key ring or payload); sign-in by code fails closed until a recovery code or the break-glass reset is used")]
    private static partial void LogSecretUnreadable(ILogger logger, Guid userId);

    private static void Ensure(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException("Identity rejected a two-factor update: " + string.Join(", ", result.Errors.Select(e => e.Code)));
        }
    }
}
