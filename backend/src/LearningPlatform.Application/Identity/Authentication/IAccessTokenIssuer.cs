namespace LearningPlatform.Application.Identity.Authentication;

/// <summary>
/// Issues the short-lived access token of a session (security-zone §5.1). The token is written only
/// into the <c>HttpOnly</c> <c>lp_at</c> cookie, never into a response body or a log.
/// </summary>
public interface IAccessTokenIssuer
{
    AccessToken Issue(AccessTokenSubject subject);
}

/// <summary>Who the token is for: claims <c>sub</c>, <c>sid</c>, <c>role</c> and <c>amr</c>.</summary>
/// <param name="AuthenticationMethod">How the session was authenticated (<c>pwd</c> for a password).</param>
public sealed record AccessTokenSubject(Guid UserId, Guid SessionId, string Role, string AuthenticationMethod);

/// <summary>An issued access token. <see cref="ToString"/> never shows its value.</summary>
public sealed record AccessToken(string Value, DateTimeOffset ExpiresAt)
{
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Value = [redacted], ExpiresAt = ").Append(ExpiresAt.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        return true;
    }
}
