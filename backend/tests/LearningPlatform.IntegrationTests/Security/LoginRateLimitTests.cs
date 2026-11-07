using System.Net;
using System.Text.Json;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>The approved production limits (D-4), on a disposable database.</summary>
public sealed class LoginRateLimitApiFactory : LoginApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        ApiFactory.UseRealRateLimits(builder);
    }
}

/// <summary>The approved CSRF-endpoint limit, without a database.</summary>
public sealed class CsrfRateLimitApiFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        UseRealRateLimits(builder);
    }
}

/// <summary>
/// S1.3d rate limits (built-in, per instance): sign-in 10 per IP per minute and 5 per normalized email
/// per 5 minutes. Every request in a test host comes from the same client address.
/// </summary>
public sealed class LoginRateLimitTests(LoginRateLimitApiFactory factory) : IClassFixture<LoginRateLimitApiFactory>
{
    [Fact]
    public async Task EmailLimit_ThenIpLimit_Return429WithRetryAfter()
    {
        using var client = factory.CreateBrowserClient();
        var email = $"rate-{Guid.NewGuid():N}@example.com";

        // Per email: 5 attempts, then 429, also with a differently written form of the same address.
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await TestAccounts.LoginAsync(client, email, "wrong-password-x")).StatusCode);
        }

        await AssertRateLimitedAsync(await TestAccounts.LoginAsync(client, "  " + email.ToUpperInvariant() + " ", "wrong-password-x"));

        // Per IP: 6 requests so far; 4 more for other addresses are allowed, the 11th is not.
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await TestAccounts.LoginAsync(client, $"other-{i}-{Guid.NewGuid():N}@example.com", "wrong-password-x")).StatusCode);
        }

        await AssertRateLimitedAsync(await TestAccounts.LoginAsync(client, $"fresh-{Guid.NewGuid():N}@example.com", "wrong-password-x"));
    }

    internal static async Task AssertRateLimitedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.True(response.Headers.RetryAfter?.Delta > TimeSpan.Zero, "Retry-After is set");
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("rate_limit.exceeded", body.RootElement.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(body.RootElement.GetProperty("title").GetString()));
        Assert.False(body.RootElement.TryGetProperty("detail", out _)); // nothing about the account or the limit's key
    }
}

/// <summary>The CSRF endpoint: 60 requests per IP per minute.</summary>
public sealed class CsrfRateLimitTests(CsrfRateLimitApiFactory factory) : IClassFixture<CsrfRateLimitApiFactory>
{
    [Fact]
    public async Task CsrfEndpoint_AllowsSixtyPerMinute()
    {
        using var client = factory.CreateDefaultClient(TestFrontend.BaseAddress);

        for (var i = 0; i < 60; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(TestFrontend.CsrfPath)).StatusCode);
        }

        await LoginRateLimitTests.AssertRateLimitedAsync(await client.GetAsync(TestFrontend.CsrfPath));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/v1/system/info")).StatusCode); // other endpoints unaffected
    }
}
