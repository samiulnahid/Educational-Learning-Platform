using System.Net;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>The approved production limits, on a disposable database.</summary>
public sealed class TwoFactorRateLimitApiFactory : AuthApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        ApiFactory.UseRealRateLimits(builder);
    }
}

/// <summary>
/// S2.5-6: the two-factor endpoints have an explicit rate limit (10 per IP per minute, one shared policy), in addition
/// to the account lockout. Every request in a test host comes from the same client address.
/// </summary>
public sealed class TwoFactorRateLimitTests(TwoFactorRateLimitApiFactory factory) : IClassFixture<TwoFactorRateLimitApiFactory>
{
    [Fact]
    public async Task TwoFactorRequests_AreLimitedPerIp_With429AndRetryAfter()
    {
        using var client = factory.CreateBrowserClient();

        // Without a challenge every request is refused by the handler, so only the limiter is exercised.
        for (var i = 0; i < 10; i++)
        {
            var path = (i % 3) switch { 0 => TestTwoFactor.VerifyPath, 1 => TestTwoFactor.SetupPath, _ => TestTwoFactor.EnablePath };
            object? body = (i % 3) switch { 0 => new TwoFactorVerifyRequest("123456", null), 1 => null, _ => new TwoFactorEnableRequest("123456") };
            Assert.Equal(HttpStatusCode.BadRequest, (await TestTwoFactor.PostAsync(client, path, body, null)).StatusCode);
        }

        var limited = await TestTwoFactor.PostAsync(client, TestTwoFactor.VerifyPath, new TwoFactorVerifyRequest("123456", null), null);
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.True(limited.Headers.RetryAfter is not null);
        Assert.Contains("rate_limit.exceeded", await limited.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }
}
