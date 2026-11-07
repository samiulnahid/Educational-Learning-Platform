using System.Security.Cryptography;
using LearningPlatform.API.Common.Security.Authentication;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// JWT settings for test hosts: a random signing key per test run (never a developer's key), and a
/// helper that crafts tokens with arbitrary headers and claims for negative tests.
/// </summary>
public static class TestJwt
{
    public const string Issuer = "LearningPlatform.API";
    public const string Audience = "LearningPlatform";

    public static readonly byte[] SigningKeyBytes = RandomNumberGenerator.GetBytes(64);
    public static readonly string SigningKey = Convert.ToBase64String(SigningKeyBytes);

    public static readonly byte[] PreviousKeyBytes = RandomNumberGenerator.GetBytes(64);
    public static readonly string PreviousKey = Convert.ToBase64String(PreviousKeyBytes);

    public static SymmetricSecurityKey Key(byte[] bytes, string? keyId = null) =>
        new(bytes) { KeyId = keyId ?? JwtSigningKeys.KeyIdFor(bytes) };

    /// <summary>A signed token; every part can be overridden to build invalid tokens.</summary>
    public static string Create(
        Guid? userId = null,
        Guid? sessionId = null,
        string role = "SuperAdmin",
        SecurityKey? key = null,
        string algorithm = SecurityAlgorithms.HmacSha256,
        string issuer = Issuer,
        string audience = Audience,
        DateTimeOffset? notBefore = null,
        DateTimeOffset? expires = null,
        string? tokenType = null,
        string? rawSessionClaim = null)
    {
        var now = DateTimeOffset.UtcNow;
        var handler = new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false };
        return handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = (notBefore ?? now).UtcDateTime,
            NotBefore = (notBefore ?? now).UtcDateTime,
            Expires = (expires ?? now.AddMinutes(15)).UtcDateTime,
            TokenType = tokenType,
            SigningCredentials = new SigningCredentials(key ?? Key(SigningKeyBytes), algorithm),
            Claims = new Dictionary<string, object>
            {
                [AccessTokenClaims.Subject] = (userId ?? Guid.NewGuid()).ToString(),
                [AccessTokenClaims.SessionId] = rawSessionClaim ?? (sessionId ?? Guid.NewGuid()).ToString(),
                [AccessTokenClaims.Role] = role,
                [AccessTokenClaims.AuthenticationMethods] = new[] { AuthenticationMethods.Password },
            },
        });
    }
}
