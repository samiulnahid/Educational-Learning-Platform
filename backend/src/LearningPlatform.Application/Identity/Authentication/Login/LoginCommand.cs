using System.Text;
using LearningPlatform.Application.Common.Privacy;
using LearningPlatform.Application.Identity.TwoFactor;

namespace LearningPlatform.Application.Identity.Authentication.Login;

/// <summary>
/// Sign in with email and password. <paramref name="PresentedSessionId"/> (a valid <c>lp_at</c>) and
/// <paramref name="PresentedRefreshToken"/> (the <c>lp_rt</c> cookie) identify the browser's previous
/// session, which is revoked after a successful sign-in. <see cref="ToString"/> hides the secrets.
/// </summary>
public sealed record LoginCommand(string Email, string Password, Guid? PresentedSessionId, string? PresentedRefreshToken)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("Email = ").Append(EmailMask.Mask(Email))
            .Append(", Password = [redacted], PresentedSessionId = ").Append(PresentedSessionId)
            .Append(", PresentedRefreshToken = ").Append(PresentedRefreshToken is null ? "(none)" : "[redacted]");
        return true;
    }
}

/// <summary>
/// A successful sign-in: the user, the new session and its refresh token (for the <c>lp_rt</c> cookie only).
/// The access token is issued by the API after the transaction has committed.
/// </summary>
public sealed record LoginSucceeded(SignedInUser User, Guid SessionId, string RefreshToken, DateTimeOffset RefreshTokenExpiresAt)
{
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append("UserId = ").Append(User.Id).Append(", SessionId = ").Append(SessionId)
            .Append(", RefreshToken = [redacted]");
        return true;
    }
}

/// <summary>
/// The result of a correct password: a session (every role but SuperAdmin), or, for SuperAdmin, an intermediate
/// two-factor challenge and no session (S2.5-3).
/// </summary>
public sealed record LoginResult(LoginSucceeded? Session, IssuedTwoFactorChallenge? Challenge)
{
    public static LoginResult Signed(LoginSucceeded session) => new(session, null);

    public static LoginResult ChallengeRequired(IssuedTwoFactorChallenge challenge) => new(null, challenge);
}
