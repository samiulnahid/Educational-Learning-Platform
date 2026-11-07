using System.Net;
using LearningPlatform.API.Common.RateLimiting;
using LearningPlatform.IntegrationTests.Infrastructure;
using LearningPlatform.IntegrationTests.Platform;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>
/// S1.4c rate-limit foundation (approved limits; per API instance): the per-IP policies the S1.4d/e
/// endpoints will use, and the keyed per-email and per-invitation limiters. Exercised through test-only
/// probe endpoints; no account endpoint exists yet.
/// </summary>
public sealed class AccountRateLimitTests(RealLimitsEmailApiFactory factory) : IClassFixture<RealLimitsEmailApiFactory>
{
    [Theory]
    [InlineData("forgot-password", 5)]
    [InlineData("reset-password", 5)]
    [InlineData("accept-invitation", 10)]
    [InlineData("invitation-create", 10)]
    public async Task PerIpPolicy_AllowsTheApprovedLimit_ThenAnswers429(string probe, int limit)
    {
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        for (var i = 0; i < limit; i++)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync($"/api/v1/test-email/limits/{probe}")).StatusCode);
        }

        var rejected = await client.GetAsync($"/api/v1/test-email/limits/{probe}");

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.Contains("rate_limit.exceeded", await rejected.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.True(rejected.Headers.RetryAfter?.Delta > TimeSpan.Zero);
    }

    [Fact]
    public void ForgotPasswordEmail_AllowsThreePerAddress_IndependentlyPerAddress()
    {
        var limiter = factory.Services.GetRequiredService<ForgotPasswordEmailRateLimiter>();
        var address = $"LIMIT-{Guid.NewGuid():N}@EXAMPLE.COM";

        for (var i = 0; i < 3; i++)
        {
            Assert.True(limiter.TryAcquire(address, out _));
        }

        Assert.False(limiter.TryAcquire(address, out var retryAfter));
        Assert.True(retryAfter > TimeSpan.FromMinutes(59));
        Assert.True(limiter.TryAcquire($"OTHER-{Guid.NewGuid():N}@EXAMPLE.COM", out _));
    }

    [Fact]
    public void InvitationResend_AllowsThreePerInvitation()
    {
        var limiter = factory.Services.GetRequiredService<InvitationResendRateLimiter>();
        var invitation = Guid.NewGuid();

        for (var i = 0; i < 3; i++)
        {
            Assert.True(limiter.TryAcquire(invitation, out _));
        }

        Assert.False(limiter.TryAcquire(invitation, out _));
        Assert.True(limiter.TryAcquire(Guid.NewGuid(), out _));
    }

    [Fact]
    public void ForgotPasswordEmail_WhitespaceAndCaseVariants_ShareOneBucket()
    {
        var limiter = factory.Services.GetRequiredService<ForgotPasswordEmailRateLimiter>();
        var local = $"ada.{Guid.NewGuid():N}";

        Assert.True(limiter.TryAcquire($"{local}@example.com", out _));
        Assert.True(limiter.TryAcquire($"  {local.ToUpperInvariant()}@EXAMPLE.COM  ", out _));
        Assert.True(limiter.TryAcquire($"\t{local}@Example.Com\n", out _));

        // The fourth request for the same address, in any spelling, is refused.
        Assert.False(limiter.TryAcquire($"{local.ToUpperInvariant()}@example.COM", out var retryAfter));
        Assert.False(limiter.TryAcquire($" {local}@example.com", out _));
        Assert.True(retryAfter > TimeSpan.FromMinutes(59));
    }

    [Theory]
    [InlineData("Ada@Example.com", "  ada@example.COM\t")]
    [InlineData("ADA@EXAMPLE.COM", "ada@example.com")]
    [InlineData("  ada@example.com", "ADA@EXAMPLE.COM")] // an already normalized key maps to the same bucket
    public void EmailLimiters_CanonicalKey_IsTheSameForVariants(string first, string second)
    {
        var forgot = factory.Services.GetRequiredService<ForgotPasswordEmailRateLimiter>();
        var login = factory.Services.GetRequiredService<LoginEmailRateLimiter>();

        Assert.Equal(forgot.CanonicalKey(first), forgot.CanonicalKey(second));
        Assert.Equal(login.CanonicalKey(first), login.CanonicalKey(second));
        Assert.Equal("ADA@EXAMPLE.COM", login.CanonicalKey(first));
    }

    [Theory]
    [InlineData("Ada@Example.com")]
    [InlineData("  ADA.lovelace+tag@EXAMPLE.org\t")]
    [InlineData("jos\u00E9@example.com")]
    [InlineData("jose\u0301@Example.com")]
    public void EmailLimiters_CanonicalKey_MatchesTheNormalizerIdentityRegisters(string address)
    {
        using var scope = factory.Services.CreateScope();
        var identity = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Identity.ILookupNormalizer>();
        var limiter = factory.Services.GetRequiredService<LoginEmailRateLimiter>();

        // Accounts are looked up with Identity's registered normalizer; the limiter must agree with it.
        var expected = identity.NormalizeEmail(address.Trim().Normalize(System.Text.NormalizationForm.FormC))!.Normalize(System.Text.NormalizationForm.FormC);
        Assert.Equal(expected, limiter.CanonicalKey(address));
        Assert.Equal(expected, factory.Services.GetRequiredService<ForgotPasswordEmailRateLimiter>().CanonicalKey(address));
    }

    [Fact]
    public void EmailLimiters_CanonicalKey_IsUnicodeNfc()
    {
        var limiter = factory.Services.GetRequiredService<LoginEmailRateLimiter>();
        const string composed = "jos\u00E9@example.com";    // é as one code point
        const string decomposed = "jose\u0301@example.com"; // e + combining acute accent
        Assert.NotEqual(composed, decomposed);

        Assert.Equal(limiter.CanonicalKey(composed), limiter.CanonicalKey(decomposed));
    }

    [Fact]
    public void LoginEmail_WhitespaceAndCaseVariants_ShareOneBucketOfFive()
    {
        var limiter = factory.Services.GetRequiredService<LoginEmailRateLimiter>();
        var local = $"bob.{Guid.NewGuid():N}";
        string[] variants = [$"{local}@example.com", $" {local}@example.com", $"{local.ToUpperInvariant()}@EXAMPLE.COM", $"{local}@Example.Com ", $"\t{local}@example.com"];

        Assert.All(variants, variant => Assert.True(limiter.TryAcquire(variant, out _)));
        Assert.False(limiter.TryAcquire($"{local}@example.com", out _));
    }

    [Fact]
    public void InvitationResend_IsKeyedByTheInvitationId_NotByEmailRules()
    {
        var limiter = factory.Services.GetRequiredService<InvitationResendRateLimiter>();
        var invitation = Guid.NewGuid();
        var other = Guid.NewGuid();

        for (var i = 0; i < 3; i++)
        {
            Assert.True(limiter.TryAcquire(invitation, out _));
        }

        Assert.False(limiter.TryAcquire(Guid.Parse(invitation.ToString("D").ToUpperInvariant()), out _)); // same id, any textual form
        Assert.True(limiter.TryAcquire(other, out _));
    }

    [Fact]
    public void KeyedLimiters_CountSeparately()
    {
        var key = $"SHARED-{Guid.NewGuid():N}@EXAMPLE.COM";
        var forgot = factory.Services.GetRequiredService<ForgotPasswordEmailRateLimiter>();
        for (var i = 0; i < 3; i++)
        {
            forgot.TryAcquire(key, out _);
        }

        // The sign-in limit for the same address is untouched (5 per 5 minutes).
        Assert.True(factory.Services.GetRequiredService<LoginEmailRateLimiter>().TryAcquire(key, out _));
    }

    [Theory]
    [InlineData("RateLimiting:ForgotPassword:PermitLimit")]
    [InlineData("RateLimiting:ForgotPasswordEmail:WindowSeconds")]
    [InlineData("RateLimiting:ResetPassword:PermitLimit")]
    [InlineData("RateLimiting:AcceptInvitation:PermitLimit")]
    [InlineData("RateLimiting:InvitationCreate:WindowSeconds")]
    [InlineData("RateLimiting:InvitationResend:PermitLimit")]
    public void Start_NonPositiveLimit_Fails(string key)
    {
        using var host = new ApiFactory().WithWebHostBuilder(builder => builder.UseSetting(key, "0"));

        var exception = Assert.ThrowsAny<Exception>(() => host.CreateClient());

        Assert.Contains("RateLimiting limits need a PermitLimit and WindowSeconds greater than 0", Messages(exception), StringComparison.Ordinal);
    }

    private static string Messages(Exception exception)
    {
        var messages = new List<string>();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            messages.Add(current.Message);
        }

        return string.Join(" | ", messages);
    }
}
