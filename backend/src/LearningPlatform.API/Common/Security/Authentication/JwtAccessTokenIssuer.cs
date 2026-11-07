using LearningPlatform.Application.Identity.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace LearningPlatform.API.Common.Security.Authentication;

/// <summary>
/// Creates access tokens: HS256 with the current key and its <c>kid</c>, issuer and audience from
/// <see cref="JwtOptions"/>, claims <c>sub</c>, <c>sid</c>, <c>role</c>, <c>amr</c> and a unique <c>jti</c>.
/// Times come from <see cref="TimeProvider"/>, in whole seconds as JWT requires.
/// </summary>
public sealed class JwtAccessTokenIssuer(JwtSigningKeys keys, IOptions<JwtOptions> options, TimeProvider timeProvider)
    : IAccessTokenIssuer
{
    private static readonly JsonWebTokenHandler Handler = new() { SetDefaultTimesOnTokenCreation = false };

    public AccessToken Issue(AccessTokenSubject subject)
    {
        ArgumentNullException.ThrowIfNull(subject);

        var settings = options.Value;
        var issuedAt = DateTimeOffset.FromUnixTimeSeconds(timeProvider.GetUtcNow().ToUnixTimeSeconds());
        var expiresAt = issuedAt.AddMinutes(settings.AccessTokenMinutes);

        var token = Handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = issuedAt.UtcDateTime,
            NotBefore = issuedAt.UtcDateTime,
            Expires = expiresAt.UtcDateTime,
            SigningCredentials = new SigningCredentials(keys.Current, SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [AccessTokenClaims.Subject] = subject.UserId.ToString(),
                [AccessTokenClaims.SessionId] = subject.SessionId.ToString(),
                [AccessTokenClaims.Role] = subject.Role,
                [AccessTokenClaims.AuthenticationMethods] = new[] { subject.AuthenticationMethod },
                [AccessTokenClaims.TokenId] = Guid.NewGuid().ToString("N"),
            },
        });

        return new AccessToken(token, expiresAt);
    }
}
