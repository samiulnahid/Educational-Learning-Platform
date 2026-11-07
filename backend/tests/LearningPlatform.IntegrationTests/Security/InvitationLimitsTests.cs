using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>The invitation host with the approved per-IP create limit (10 per hour).</summary>
public sealed class InvitationCreateLimitApiFactory : PasswordResetApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("RateLimiting:InvitationCreate:PermitLimit", "10");
    }
}

/// <summary>The invitation host with the approved resend (3 per invitation per hour) and accept (10 per IP per 15 minutes) limits.</summary>
public sealed class InvitationResendAcceptLimitApiFactory : PasswordResetApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("RateLimiting:InvitationResend:PermitLimit", "3");
        builder.UseSetting("RateLimiting:AcceptInvitation:PermitLimit", "10");
    }
}

/// <summary>The auth host with the configured (Disabled) email delivery.</summary>
public sealed class InvitationDisabledEmailApiFactory : AuthApiFactory;

/// <summary>S1.4e: invitation creation is limited per client IP (every test request shares one IP).</summary>
public sealed class InvitationCreateLimitTests(InvitationCreateLimitApiFactory factory) : IClassFixture<InvitationCreateLimitApiFactory>
{
    [Fact]
    public async Task Create_TenPerIp_ThenAnswers429()
    {
        var admin = await TestSessions.CreateAsync(factory);
        for (var i = 0; i < 10; i++)
        {
            using var created = await Post(admin, $"limit-{i}-{Guid.NewGuid():N}@example.com");
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }

        var blocked = $"limit-blocked-{Guid.NewGuid():N}@example.com";
        using var rejected = await Post(admin, blocked);

        await PasswordResetIpLimitTests.AssertRateLimitedAsync(rejected);
        Assert.Empty(factory.Emails.To(blocked));
    }

    private async Task<HttpResponseMessage> Post(TestSessions.SignedIn admin, string email)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/users/invitations")
        {
            Content = JsonContent.Create(new CreateInvitationRequest(email, "Limit", null, InvitationTypes.AcademicAdmin)),
        };
        request.Headers.Add("Cookie", admin.Cookie);
        return await client.SendAsync(request);
    }
}

/// <summary>S1.4e: three resends per invitation per hour; ten acceptance attempts per IP per 15 minutes.</summary>
public sealed class InvitationResendAcceptLimitTests(InvitationResendAcceptLimitApiFactory factory) : IClassFixture<InvitationResendAcceptLimitApiFactory>
{
    [Fact]
    public async Task Resend_ThreePerInvitation_ThenAnswers429_OtherInvitationsUnaffected()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var first = await InviteAsync(admin);
        var second = await InviteAsync(admin);

        for (var i = 0; i < 3; i++)
        {
            using var resent = await ResendAsync(admin, first);
            Assert.Equal(HttpStatusCode.Accepted, resent.StatusCode);
        }

        using var rejected = await ResendAsync(admin, first);

        await PasswordResetIpLimitTests.AssertRateLimitedAsync(rejected);
        Assert.Equal(HttpStatusCode.Accepted, (await ResendAsync(admin, second)).StatusCode);
    }

    [Fact]
    public async Task Accept_TenPerIp_ThenAnswers429()
    {
        using var client = factory.CreateBrowserClient();
        for (var i = 0; i < 10; i++)
        {
            using var attempt = await client.PostAsJsonAsync("/api/v1/auth/accept-invitation", new AcceptInvitationRequest("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "a-good-password-1"));
            Assert.Equal(HttpStatusCode.BadRequest, attempt.StatusCode);
        }

        using var rejected = await client.PostAsJsonAsync("/api/v1/auth/accept-invitation", new AcceptInvitationRequest("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "a-good-password-1"));

        await PasswordResetIpLimitTests.AssertRateLimitedAsync(rejected);
    }

    private async Task<Guid> InviteAsync(TestSessions.SignedIn admin)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/users/invitations")
        {
            Content = JsonContent.Create(new CreateInvitationRequest($"resend-{Guid.NewGuid():N}@example.com", "Resend", null, InvitationTypes.AcademicAdmin)),
        };
        request.Headers.Add("Cookie", admin.Cookie);
        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<InvitationResponse>(InvitationTests.JsonOptions))!.UserId;
    }

    private async Task<HttpResponseMessage> ResendAsync(TestSessions.SignedIn admin, Guid userId)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/users/{userId}/invitations/resend");
        request.Headers.Add("Cookie", admin.Cookie);
        return await client.SendAsync(request);
    }
}

/// <summary>S1.4e: without email delivery, no invitation is created or resent (nothing would reach the invitee).</summary>
public sealed class InvitationDisabledEmailTests(InvitationDisabledEmailApiFactory factory) : IClassFixture<InvitationDisabledEmailApiFactory>
{
    [Fact]
    public async Task CreateAndResend_WithoutDelivery_Are503EmailUnavailable_AndCreateNothing()
    {
        var admin = await TestSessions.CreateAsync(factory);
        var email = $"disabled-{Guid.NewGuid():N}@example.com";
        var db = new TestDatabase(factory.PostgresConnectionString);
        var pending = await TestSessions.CreateAsync(factory, Domain.Identity.SystemRoles.AcademicAdmin); // no password, unconfirmed

        using var client = factory.CreateBrowserClient();
        using (var create = new HttpRequestMessage(HttpMethod.Post, "/api/v1/users/invitations")
        {
            Content = JsonContent.Create(new CreateInvitationRequest(email, "Disabled", null, InvitationTypes.AcademicAdmin)),
        })
        {
            create.Headers.Add("Cookie", admin.Cookie);
            await AssertEmailUnavailableAsync(await client.SendAsync(create));
        }

        using (var resend = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/users/{pending.UserId}/invitations/resend"))
        {
            resend.Headers.Add("Cookie", admin.Cookie);
            await AssertEmailUnavailableAsync(await client.SendAsync(resend));
        }

        Assert.Equal("0", db.Single($"SELECT count(*) FROM identity.users WHERE email = '{email}'"));
        Assert.Equal("0", db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{pending.UserId}'"));
    }

    private static async Task AssertEmailUnavailableAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("auth.email_unavailable", body.RootElement.GetProperty("code").GetString());
    }
}
