using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LearningPlatform.API.Common.Security.Authentication;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>
/// S1.3a: the access token is accepted only from the <c>lp_at</c> cookie, only when it is a valid
/// HS256 token of ours for a valid session (S1.3c), and the role policies and the fallback policy apply.
/// </summary>
public sealed class JwtAuthenticationTests(AuthApiFactory factory) : IClassFixture<AuthApiFactory>
{
    private const string MePath = "/api/v1/test-auth/me";

    [Fact]
    public async Task ProtectedEndpoint_WithoutCookie_Returns401ProblemDetails()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(MePath);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Fact]
    public async Task IssuedToken_InCookie_AuthenticatesAndExposesOnlyTheTokenClaims()
    {
        var session = await TestSessions.CreateAsync(factory, SystemRoles.AcademicAdmin);

        var response = await SendAsync(MePath, cookieToken: session.AccessToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<AuthProbeResponse>();
        Assert.Equal(new AuthProbeResponse(true, session.UserId, session.SessionId, SystemRoles.AcademicAdmin), body);
    }

    [Fact]
    public void IssuedToken_HasTheApprovedHeaderAndClaimsOnly()
    {
        var subject = new AccessTokenSubject(Guid.NewGuid(), Guid.NewGuid(), SystemRoles.Student, AuthenticationMethods.Password);
        var token = Issue(subject);
        var jwt = new JsonWebToken(token.Value);

        Assert.Equal(SecurityAlgorithms.HmacSha256, jwt.Alg);
        Assert.Equal("JWT", jwt.Typ);
        Assert.Equal(JwtSigningKeys.KeyIdFor(TestJwt.SigningKeyBytes), jwt.Kid);
        Assert.Equal(TestJwt.Issuer, jwt.Issuer);
        Assert.Equal([TestJwt.Audience], jwt.Audiences);
        Assert.Equal(TimeSpan.FromMinutes(15), jwt.ValidTo - jwt.IssuedAt);
        Assert.Equal(token.ExpiresAt.UtcDateTime, jwt.ValidTo);
        Assert.Equal(
            ["amr", "aud", "exp", "iat", "iss", "jti", "nbf", "role", "sid", "sub"],
            jwt.Claims.Select(claim => claim.Type).Distinct().Order());
        Assert.Equal(subject.UserId.ToString(), jwt.Subject);
        Assert.Equal(subject.SessionId.ToString(), jwt.GetClaim("sid").Value);
        Assert.Equal("pwd", jwt.GetClaim("amr").Value);
        Assert.DoesNotContain(token.Value, token.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ValidToken_InAuthorizationHeaderOnly_IsIgnored()
    {
        var session = await TestSessions.CreateAsync(factory);
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, MePath);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);

        var response = await client.SendAsync(request);

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    public static TheoryData<string, Func<string>> InvalidTokens => new()
    {
        { "wrong key", () => TestJwt.Create(key: TestJwt.Key(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64))) },
        { "wrong key with our kid", () => TestJwt.Create(key: TestJwt.Key(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64), JwtSigningKeys.KeyIdFor(TestJwt.SigningKeyBytes))) },
        { "unknown kid", () => TestJwt.Create(key: TestJwt.Key(TestJwt.SigningKeyBytes, "0123456789abcdef")) },
        { "no kid", () => TestJwt.Create(key: new SymmetricSecurityKey(TestJwt.SigningKeyBytes)) },
        { "HS512 with our key", () => TestJwt.Create(algorithm: SecurityAlgorithms.HmacSha512) },
        { "alg none", UnsignedToken },
        { "wrong issuer", () => TestJwt.Create(issuer: "someone-else") },
        { "wrong audience", () => TestJwt.Create(audience: "another-app") },
        { "expired beyond clock skew", () => TestJwt.Create(notBefore: DateTimeOffset.UtcNow.AddMinutes(-20), expires: DateTimeOffset.UtcNow.AddMinutes(-2)) },
        { "not yet valid", () => TestJwt.Create(notBefore: DateTimeOffset.UtcNow.AddMinutes(5), expires: DateTimeOffset.UtcNow.AddMinutes(20)) },
        { "other token type", () => TestJwt.Create(tokenType: "at+jwt") },
        { "tampered payload", TamperedToken },
        { "garbage", () => "not-a-jwt" },
    };

    [Theory]
    [MemberData(nameof(InvalidTokens))]
    public async Task InvalidToken_InCookie_Returns401(string description, Func<string> createToken)
    {
        var response = await SendAsync(MePath, cookieToken: createToken());

        Assert.True(response.StatusCode == HttpStatusCode.Unauthorized, $"{description}: {response.StatusCode}");
        Assert.Null(response.Headers.WwwAuthenticate.FirstOrDefault()?.Parameter); // no error details for clients
    }

    [Fact]
    public async Task InvalidToken_OnAnAnonymousEndpoint_IsTreatedAsAnonymous()
    {
        var response = await SendAsync("/api/v1/test-auth/anonymous", cookieToken: TamperedToken());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new AuthProbeResponse(false, null, null, null), await response.Content.ReadFromJsonAsync<AuthProbeResponse>());
    }

    [Fact]
    public async Task TokenSignedWithAPreviousKey_IsAcceptedDuringRotation()
    {
        var session = await TestSessions.CreateAsync(factory);

        var response = await SendAsync(MePath, cookieToken: TestJwt.Create(
            userId: session.UserId,
            sessionId: session.SessionId,
            key: TestJwt.Key(TestJwt.PreviousKeyBytes)));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Lifetime_IsCheckedAgainstTheInjectedTimeProvider()
    {
        var token = (await TestSessions.CreateAsync(factory, SystemRoles.Student)).AccessToken;
        try
        {
            factory.Clock.Advance(TimeSpan.FromMinutes(15) + JwtAuthenticationSetup.ClockSkew - TimeSpan.FromSeconds(5));
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(MePath, cookieToken: token)).StatusCode);

            factory.Clock.Advance(TimeSpan.FromSeconds(10));
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(MePath, cookieToken: token)).StatusCode);
        }
        finally
        {
            factory.Clock.Reset();
        }
    }

    [Theory]
    [InlineData("super-admin", SystemRoles.SuperAdmin, HttpStatusCode.NoContent)]
    [InlineData("super-admin", SystemRoles.AcademicAdmin, HttpStatusCode.Forbidden)]
    [InlineData("super-admin", SystemRoles.Marketing, HttpStatusCode.Forbidden)]
    [InlineData("super-admin", SystemRoles.Student, HttpStatusCode.Forbidden)]
    [InlineData("staff", SystemRoles.SuperAdmin, HttpStatusCode.NoContent)]
    [InlineData("staff", SystemRoles.AcademicAdmin, HttpStatusCode.NoContent)]
    [InlineData("staff", SystemRoles.Marketing, HttpStatusCode.Forbidden)]
    [InlineData("staff", SystemRoles.Student, HttpStatusCode.Forbidden)]
    [InlineData("marketing", SystemRoles.Marketing, HttpStatusCode.NoContent)]
    [InlineData("marketing", SystemRoles.SuperAdmin, HttpStatusCode.Forbidden)]
    [InlineData("marketing", SystemRoles.Student, HttpStatusCode.Forbidden)]
    [InlineData("student", SystemRoles.Student, HttpStatusCode.NoContent)]
    [InlineData("student", SystemRoles.SuperAdmin, HttpStatusCode.Forbidden)]
    [InlineData("student", SystemRoles.AcademicAdmin, HttpStatusCode.Forbidden)]
    public async Task RolePolicies_AllowOnlyTheirRoles(string endpoint, string role, HttpStatusCode expected)
    {
        var session = await TestSessions.CreateAsync(factory, role);

        var response = await SendAsync($"/api/v1/test-auth/{endpoint}", cookieToken: session.AccessToken);

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.Forbidden)
        {
            await AssertProblemAsync(response, HttpStatusCode.Forbidden, "auth.forbidden");
        }
    }

    [Theory]
    [InlineData("staff")]
    [InlineData("student")]
    public async Task RolePolicies_WithoutCookie_Return401(string endpoint)
    {
        var response = await SendAsync($"/api/v1/test-auth/{endpoint}");

        await AssertProblemAsync(response, HttpStatusCode.Unauthorized, "auth.unauthenticated");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnknownRoute_Returns404_WithOrWithoutSession(bool signedIn)
    {
        var token = signedIn ? (await TestSessions.CreateAsync(factory, SystemRoles.Student)).AccessToken : null;

        foreach (var path in new[] { "/api/v1/does-not-exist", "/api/v1/test-auth/does-not-exist", "/no-such-page" })
        {
            var response = await SendAsync(path, cookieToken: token);
            await AssertProblemAsync(response, HttpStatusCode.NotFound, "resource.not_found");
        }
    }

    private AccessToken Issue(AccessTokenSubject subject) =>
        factory.Services.GetRequiredService<IAccessTokenIssuer>().Issue(subject);

    private async Task<HttpResponseMessage> SendAsync(string path, string? cookieToken = null)
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (cookieToken is not null)
        {
            request.Headers.Add("Cookie", $"{AuthCookieNames.AccessToken}={cookieToken}");
        }

        return await client.SendAsync(request);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(body.RootElement.GetProperty("traceId").GetString()));
    }

    private static string UnsignedToken()
    {
        var signed = TestJwt.Create();
        var header = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(
            $$"""{"alg":"none","typ":"JWT","kid":"{{JwtSigningKeys.KeyIdFor(TestJwt.SigningKeyBytes)}}"}"""));
        return $"{header}.{signed.Split('.')[1]}.";
    }

    private static string TamperedToken()
    {
        var parts = TestJwt.Create(role: SystemRoles.Student).Split('.');
        var payload = Encoding.UTF8.GetString(Base64UrlEncoder.DecodeBytes(parts[1]))
            .Replace(SystemRoles.Student, SystemRoles.SuperAdmin, StringComparison.Ordinal);
        return $"{parts[0]}.{Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(payload))}.{parts[2]}";
    }
}
