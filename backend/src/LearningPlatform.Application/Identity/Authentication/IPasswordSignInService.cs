namespace LearningPlatform.Application.Identity.Authentication;

/// <summary>
/// Checks an email and password with ASP.NET Core Identity (hashing, re-hashing, lockout counter).
/// Must run inside <c>ITransactionRunner</c>: the user's row is locked until the commit, so concurrent
/// attempts on one account are serialized and cannot bypass the lockout. Changes (failure counter,
/// lockout, re-hash, last sign-in) are staged and committed by the caller.
/// </summary>
public interface IPasswordSignInService
{
    Task<PasswordSignInResult> CheckPasswordAsync(string email, string password, CancellationToken cancellationToken = default);
}

/// <summary>Why a sign-in failed. Clients never see this; it is recorded in the audit log only.</summary>
public enum PasswordSignInFailure
{
    None,
    UnknownAccount,
    InvalidPassword,
    LockedOut,
    AccountInactive,
    EmailNotConfirmed,
    NoPassword,
}

/// <param name="UserId">The account, when the email matched one (never for <see cref="PasswordSignInFailure.UnknownAccount"/>).</param>
/// <param name="LockedOutNow">This failed attempt locked the account.</param>
/// <param name="User">The signed-in user, on success.</param>
public sealed record PasswordSignInResult(PasswordSignInFailure Failure, Guid? UserId, bool LockedOutNow, SignedInUser? User)
{
    public bool Succeeded => Failure == PasswordSignInFailure.None;
}

/// <summary>
/// Safe facts about the user who signed in. <paramref name="Permissions"/> are resolved from the stored mappings at
/// sign-in (S2.1b), so the sign-in response matches <c>GET /me</c>.
/// </summary>
public sealed record SignedInUser(
    Guid Id,
    string Email,
    string FullName,
    string Role,
    string? PreferredLanguageCode,
    IReadOnlyList<string> Permissions);
