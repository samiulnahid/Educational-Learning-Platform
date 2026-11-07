using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using LearningPlatform.IntegrationTests.Platform;
using Microsoft.AspNetCore.Hosting;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>The password-reset host with the approved per-IP limits (forgot 5 / reset 5 per 15 minutes).</summary>
public sealed class PasswordResetIpLimitApiFactory : PasswordResetApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("RateLimiting:ForgotPassword:PermitLimit", "5");
        builder.UseSetting("RateLimiting:ResetPassword:PermitLimit", "5");
    }
}

/// <summary>The password-reset host with the approved per-email limit (3 per hour) and relaxed per-IP limits.</summary>
public sealed class PasswordResetEmailLimitApiFactory : PasswordResetApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("RateLimiting:ForgotPasswordEmail:PermitLimit", "3");
    }
}

/// <summary>S1.4d: the endpoints carry the approved per-IP limits (every test request shares one client IP).</summary>
public sealed class PasswordResetIpLimitTests(PasswordResetIpLimitApiFactory factory) : IClassFixture<PasswordResetIpLimitApiFactory>
{
    [Theory]
    [InlineData("/api/v1/auth/forgot-password")]
    [InlineData("/api/v1/auth/reset-password")]
    public async Task Endpoint_AllowsFivePerIp_ThenAnswers429(string path)
    {
        using var client = factory.CreateBrowserClient();
        for (var i = 0; i < 5; i++)
        {
            using var allowed = await client.PostAsJsonAsync(path, Body(path, i));
            Assert.NotEqual(HttpStatusCode.TooManyRequests, allowed.StatusCode);
        }

        using var rejected = await client.PostAsJsonAsync(path, Body(path, 99));

        await AssertRateLimitedAsync(rejected);
    }

    private static object Body(string path, int i) => path.EndsWith("forgot-password", StringComparison.Ordinal)
        ? new ForgotPasswordRequest($"ip-limit-{i}-{Guid.NewGuid():N}@example.com")
        : new ResetPasswordRequest("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "a-good-password-1");

    internal static async Task AssertRateLimitedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.True(response.Headers.RetryAfter?.Delta > TimeSpan.Zero);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("rate_limit.exceeded", body.RootElement.GetProperty("code").GetString());
    }
}

/// <summary>S1.4d: three forgot-password requests per normalized address per hour, whether or not it has an account.</summary>
public sealed class PasswordResetEmailLimitTests(PasswordResetEmailLimitApiFactory factory) : IClassFixture<PasswordResetEmailLimitApiFactory>
{
    [Fact]
    public async Task Forgot_ThreePerAddress_InAnySpelling_ThenAnswers429_AndSendsNoMoreEmail()
    {
        var account = await TestAccounts.CreateAsync(factory);
        using var client = factory.CreateBrowserClient();
        string[] spellings = [account.Email, "  " + account.Email.ToUpperInvariant(), account.Email + " "];

        foreach (var spelling in spellings)
        {
            using var accepted = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest(spelling));
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }

        using var rejected = await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest(account.Email));

        await PasswordResetIpLimitTests.AssertRateLimitedAsync(rejected);
        Assert.Equal(3, factory.Emails.To(account.Email).Count);

        // Unknown addresses are limited the same way (nothing reveals which addresses exist).
        var unknown = $"limit-{Guid.NewGuid():N}@example.com";
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest(unknown))).StatusCode);
        }

        await PasswordResetIpLimitTests.AssertRateLimitedAsync(await client.PostAsJsonAsync("/api/v1/auth/forgot-password", new ForgotPasswordRequest(unknown)));
    }
}

/// <summary>S1.4d: without email delivery every forgot-password request is the same 503, before any account is read.</summary>
public sealed class PasswordResetDisabledEmailTests(DisabledEmailApiFactory factory) : IClassFixture<DisabledEmailApiFactory>
{
    [Theory]
    [InlineData("en", "Email is not available")]
    [InlineData("bn", "ইমেইল পাঠানো যাচ্ছে না")]
    public async Task Forgot_WithoutDelivery_Is503EmailUnavailable_ForAnyAddress(string language, string title)
    {
        using var client = factory.CreateBrowserClient();
        foreach (var address in new[] { "someone@example.com", $"other-{Guid.NewGuid():N}@example.com" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/forgot-password") { Content = JsonContent.Create(new ForgotPasswordRequest(address)) };
            request.Headers.Add("Accept-Language", language);

            // The database of this host is unreachable: the answer comes before any account lookup.
            using var response = await client.SendAsync(request);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            Assert.Equal("auth.email_unavailable", body.RootElement.GetProperty("code").GetString());
            Assert.Equal(title, body.RootElement.GetProperty("title").GetString());
        }
    }
}
