using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.RateLimiting;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// Test-only endpoints (S1.4c): one sends a password-reset email during a request, so tests can prove the
/// link ignores the request's <c>Host</c> and forwarded headers; the others carry the rate-limit policies
/// registered for S1.4d/e. The response never contains the token or the link.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/test-email")]
[AllowAnonymous]
public sealed class EmailProbeController(IAccountEmails emails, TimeProvider timeProvider) : ApiControllerBase
{
    public const string Token = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    [HttpGet("password-reset")]
    public async Task<IActionResult> PasswordReset([FromQuery] string email, CancellationToken cancellationToken)
    {
        await emails.SendPasswordResetAsync(new AccountEmailRecipient(email, "Probe", "en"), Token, timeProvider.GetUtcNow().AddMinutes(60), cancellationToken);
        return NoContent();
    }

    [HttpGet("limits/forgot-password")]
    [EnableRateLimiting(RateLimitingSetup.ForgotPasswordPolicy)]
    public IActionResult ForgotPassword() => NoContent();

    [HttpGet("limits/reset-password")]
    [EnableRateLimiting(RateLimitingSetup.ResetPasswordPolicy)]
    public IActionResult ResetPassword() => NoContent();

    [HttpGet("limits/accept-invitation")]
    [EnableRateLimiting(RateLimitingSetup.AcceptInvitationPolicy)]
    public IActionResult AcceptInvitation() => NoContent();

    [HttpGet("limits/invitation-create")]
    [EnableRateLimiting(RateLimitingSetup.InvitationCreatePolicy)]
    public IActionResult InvitationCreate() => NoContent();
}

/// <summary>
/// API host without a database (the email path needs none), with the probe controller, a frozen-capable
/// clock and the <see cref="CapturingEmailSender"/> in place of the configured sender.
/// </summary>
public class EmailApiFactory : ApiFactory
{
    public TestTimeProvider Clock { get; } = new();

    public CapturingEmailSender Emails { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.AddControllers().AddApplicationPart(typeof(EmailProbeController).Assembly);
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IEmailSender>(Emails);
        });
    }
}

/// <summary>The same host with the configured sender (Disabled outside Development).</summary>
public sealed class DisabledEmailApiFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
            services.AddControllers().AddApplicationPart(typeof(EmailProbeController).Assembly));
    }
}

/// <summary>The probe host with the approved production rate limits.</summary>
public sealed class RealLimitsEmailApiFactory : EmailApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        UseRealRateLimits(builder);
    }
}
