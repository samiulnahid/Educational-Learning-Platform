using System.Net;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// S1.4c: the bilingual account emails (English and Bangla, text and HTML), their links (fragment token,
/// <c>Frontend:BaseUrl</c> only, never the request's host) and the encoding of user-supplied values.
/// Messages are captured, never sent.
/// </summary>
public sealed class AccountEmailTests(EmailApiFactory factory) : IClassFixture<EmailApiFactory>, IDisposable
{
    private const string Token = EmailProbeController.Token;

    public void Dispose()
    {
        factory.Clock.Reset();
        factory.Emails.Clear();
    }

    [Fact]
    public async Task PasswordReset_English_RendersSubjectTextAndHtml()
    {
        var email = NewAddress();
        await SendPasswordResetAsync(new AccountEmailRecipient(email, "Ada Lovelace", "en"), TimeSpan.FromMinutes(60));

        var message = factory.Emails.SingleTo(email);
        const string link = "https://frontend.test/en/reset-password#token=" + Token;
        Assert.Equal("Ada Lovelace", message.ToName);
        Assert.Equal("Reset your Educational Learning Platform password", message.Subject);
        Assert.StartsWith("Hello Ada Lovelace,\n", message.TextBody, StringComparison.Ordinal);
        Assert.Contains("\n" + link + "\n", message.TextBody, StringComparison.Ordinal);
        Assert.Contains("The link works once and expires in 60 minutes.", message.TextBody, StringComparison.Ordinal);
        Assert.Contains("<html lang=\"en\">", message.HtmlBody, StringComparison.Ordinal);
        Assert.Contains($"<a href=\"{link}\">Choose a new password</a>", message.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("expires in 60 minutes.", message.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("{{", message.TextBody + message.HtmlBody + message.Subject, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PasswordReset_Bangla_RendersBanglaTextWithWesternDigits()
    {
        var email = NewAddress();
        await SendPasswordResetAsync(new AccountEmailRecipient(email, "রহিম", "bn"), TimeSpan.FromMinutes(60));

        var message = factory.Emails.SingleTo(email);
        Assert.Equal("আপনার Educational Learning Platform পাসওয়ার্ড রিসেট করুন", message.Subject);
        Assert.StartsWith("প্রিয় রহিম,\n", message.TextBody, StringComparison.Ordinal);
        Assert.Contains("https://frontend.test/bn/reset-password#token=" + Token, message.TextBody, StringComparison.Ordinal);
        Assert.Contains("60 মিনিট পরে মেয়াদ শেষ হবে", message.TextBody, StringComparison.Ordinal);
        Assert.Contains("<html lang=\"bn\">", message.HtmlBody, StringComparison.Ordinal);
        Assert.Contains("রহিম", message.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("৬০", message.TextBody, StringComparison.Ordinal); // Western digits only
    }

    [Theory]
    [InlineData("en", "You are invited to Educational Learning Platform", "expires in 7 days.", "https://frontend.test/en/accept-invitation#token=")]
    [InlineData("bn", "Educational Learning Platform-এ আপনাকে আমন্ত্রণ জানানো হয়েছে", "7 দিন পরে মেয়াদ শেষ হবে", "https://frontend.test/bn/accept-invitation#token=")]
    public async Task Invitation_RendersInTheRecipientsLanguage(string language, string subject, string expiry, string linkPrefix)
    {
        var email = NewAddress();
        await SendInvitationAsync(new AccountEmailRecipient(email, "New Teacher", language), TimeSpan.FromDays(7));

        var message = factory.Emails.SingleTo(email);
        Assert.Equal(subject, message.Subject);
        Assert.Contains(expiry, message.TextBody, StringComparison.Ordinal);
        Assert.Contains(linkPrefix + Token, message.TextBody, StringComparison.Ordinal);
        Assert.Contains($"href=\"{linkPrefix}{Token}\"", message.HtmlBody, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("fr")]
    [InlineData("")]
    public async Task NoOrUnsupportedPreference_UsesThePlatformDefaultLanguage(string? language)
    {
        var email = NewAddress();
        await SendPasswordResetAsync(new AccountEmailRecipient(email, "Ada", language), TimeSpan.FromMinutes(60));

        // Platform default: bn (appsettings.json; the database is unreachable in this host, so the configured fallback).
        var message = factory.Emails.SingleTo(email);
        Assert.Contains("/bn/reset-password#token=", message.TextBody, StringComparison.Ordinal);
        Assert.StartsWith("প্রিয় Ada,", message.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UserSuppliedName_IsHtmlEncoded_StrippedOfControlCharacters_AndNeverExpanded()
    {
        var email = NewAddress();
        const string name = "<script>alert(\"x\")</script> & 'Ada'\r\nBcc: victim@example.com {{link}}";
        await SendPasswordResetAsync(new AccountEmailRecipient(email, name, "en"), TimeSpan.FromMinutes(60));

        var message = factory.Emails.SingleTo(email);
        const string cleaned = "<script>alert(\"x\")</script> & 'Ada'Bcc: victim@example.com {{link}}";
        Assert.Equal(cleaned, message.ToName);
        Assert.StartsWith($"Hello {cleaned},\n", message.TextBody, StringComparison.Ordinal);
        Assert.Contains("<p>Hello &lt;script&gt;alert(&quot;x&quot;)&lt;/script&gt; &amp; &#39;Ada&#39;Bcc: victim@example.com {{link}},</p>", message.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", message.HtmlBody, StringComparison.Ordinal);
        Assert.DoesNotContain("\r", message.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LongName_IsShortenedTo100Characters()
    {
        var email = NewAddress();
        await SendPasswordResetAsync(new AccountEmailRecipient(email, new string('x', 500), "en"), TimeSpan.FromMinutes(60));

        Assert.Equal(new string('x', 100), factory.Emails.SingleTo(email).ToName);
    }

    [Theory]
    [InlineData(60 * 60, "en", "60 minutes")]
    [InlineData(60, "en", "1 minute")]
    [InlineData(24 * 60 * 60, "en", "1 day")]
    [InlineData(60 * 60, "bn", "60 মিনিট")]
    [InlineData(7 * 24 * 60 * 60, "bn", "7 দিন")]
    public async Task Expiry_IsALocalizedDurationFromTheInjectedClock(int seconds, string language, string expected)
    {
        var email = NewAddress();
        await SendPasswordResetAsync(new AccountEmailRecipient(email, "Ada", language), TimeSpan.FromSeconds(seconds));

        Assert.Contains(expected, factory.Emails.SingleTo(email).TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Link_IgnoresTheRequestsHostAndForwardedHeaders()
    {
        var email = NewAddress();
        using var client = factory.CreateClient(new() { BaseAddress = new Uri("https://localhost") });
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/test-email/password-reset?email={Uri.EscapeDataString(email)}");
        request.Headers.Host = "evil.example";
        request.Headers.Add("X-Forwarded-Host", "evil.example");
        request.Headers.Add("X-Forwarded-Proto", "http");
        request.Headers.Add("X-Original-Host", "evil.example");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync()); // the link never goes back to the client
        var message = factory.Emails.SingleTo(email);
        Assert.Contains("https://frontend.test/en/reset-password#token=" + Token, message.TextBody, StringComparison.Ordinal);
        Assert.DoesNotContain("evil.example", message.TextBody + message.HtmlBody, StringComparison.Ordinal);
    }

    [Fact]
    public void Links_PutTheTokenInTheFragment()
    {
        var links = factory.Services.GetRequiredService<IFrontendLinks>();

        var reset = links.PasswordReset("en", Token);
        var invitation = links.AcceptInvitation("bn", Token);

        Assert.Equal("https://frontend.test/en/reset-password#token=" + Token, reset.AbsoluteUri);
        Assert.Equal("/en/reset-password", reset.AbsolutePath);
        Assert.Empty(reset.Query);
        Assert.Equal("#token=" + Token, reset.Fragment);
        Assert.Equal("https://frontend.test/bn/accept-invitation#token=" + Token, invitation.AbsoluteUri);
    }

    [Theory]
    [InlineData("fr", Token)]
    [InlineData("", Token)]
    [InlineData("en/../admin", Token)]
    [InlineData("en", "")]
    [InlineData("en", "abc#x")]
    [InlineData("en", "abc/../x")]
    [InlineData("en", "abc?x=1")]
    [InlineData("en", "abc def")]
    public void Links_RejectUnsupportedLanguagesAndNonBase64UrlTokens(string language, string token)
    {
        var links = factory.Services.GetRequiredService<IFrontendLinks>();

        Assert.Throws<ArgumentException>(() => links.PasswordReset(language, token));
        Assert.Throws<ArgumentException>(() => links.AcceptInvitation(language, token));
    }

    [Fact]
    public void EmailMessage_ToString_MasksTheRecipientAndHidesTheBodies()
    {
        var message = new EmailMessage("ada.lovelace@example.com", "Ada", "Subject", "text " + Token, "<p>" + Token + "</p>");

        var printed = message.ToString();

        Assert.DoesNotContain(Token, printed, StringComparison.Ordinal);
        Assert.DoesNotContain("ada.lovelace@", printed, StringComparison.Ordinal);
    }

    private async Task SendPasswordResetAsync(AccountEmailRecipient recipient, TimeSpan lifetime)
    {
        var now = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(now);
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAccountEmails>().SendPasswordResetAsync(recipient, Token, now.Add(lifetime));
    }

    private async Task SendInvitationAsync(AccountEmailRecipient recipient, TimeSpan lifetime)
    {
        var now = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(now);
        await using var scope = factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<IAccountEmails>().SendInvitationAsync(recipient, Token, now.Add(lifetime));
    }

    private static string NewAddress() => $"email-{Guid.NewGuid():N}@example.com";
}

/// <summary>S1.4c: without a provider (Disabled, the default outside Development) nothing pretends to send.</summary>
public sealed class DisabledEmailTests(DisabledEmailApiFactory factory) : IClassFixture<DisabledEmailApiFactory>
{
    [Fact]
    public async Task DisabledSender_CannotDeliver_AndRefusesToSend()
    {
        var sender = factory.Services.GetRequiredService<IEmailSender>();

        Assert.False(sender.CanDeliver);
        Assert.Equal("DisabledEmailSender", sender.GetType().Name);
        await Assert.ThrowsAsync<EmailDeliveryUnavailableException>(() =>
            sender.SendAsync(new EmailMessage("a@example.com", "A", "S", "T", "H")));
    }

    [Fact]
    public async Task AccountEmails_WithoutDelivery_FailBeforeRendering()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var emails = scope.ServiceProvider.GetRequiredService<IAccountEmails>();

        await Assert.ThrowsAsync<EmailDeliveryUnavailableException>(() =>
            emails.SendPasswordResetAsync(new AccountEmailRecipient("a@example.com", "A", "en"), Token, DateTimeOffset.UtcNow.AddHours(1)));
        await Assert.ThrowsAsync<EmailDeliveryUnavailableException>(() =>
            emails.SendInvitationAsync(new AccountEmailRecipient("a@example.com", "A", "bn"), Token, DateTimeOffset.UtcNow.AddDays(7)));
    }

    private const string Token = EmailProbeController.Token;
}
