using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Platform.Localization;

namespace LearningPlatform.Infrastructure.Email;

/// <summary>
/// <see cref="IAccountEmails"/>: renders the bilingual templates (<c>Email/Templates/{purpose}.{language}.template</c>,
/// embedded) and hands the message to <see cref="IEmailSender"/>. The language is the recipient's preference,
/// else the platform default. Placeholders: <c>{{name}}</c>, <c>{{link}}</c>, <c>{{expiry}}</c>; every value is
/// HTML-encoded in the HTML body, and the name is cleaned of control characters and shortened.
/// </summary>
internal sealed class AccountEmails(
    IEmailSender sender,
    IFrontendLinks links,
    ILocalizationSettingsReader localization,
    TimeProvider timeProvider) : IAccountEmails
{
    private const int MaxNameLength = 100;

    public async Task SendPasswordResetAsync(AccountEmailRecipient recipient, string token, DateTimeOffset expiresAt, CancellationToken cancellationToken = default)
    {
        var language = await LanguageOf(recipient, cancellationToken);
        await SendAsync("password-reset", language, recipient, links.PasswordReset(language, token), expiresAt, cancellationToken);
    }

    public async Task SendInvitationAsync(AccountEmailRecipient recipient, string token, DateTimeOffset expiresAt, CancellationToken cancellationToken = default)
    {
        var language = await LanguageOf(recipient, cancellationToken);
        await SendAsync("invitation", language, recipient, links.AcceptInvitation(language, token), expiresAt, cancellationToken);
    }

    private async Task SendAsync(string purpose, string language, AccountEmailRecipient recipient, Uri link, DateTimeOffset expiresAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(recipient);
        if (!sender.CanDeliver)
        {
            throw new EmailDeliveryUnavailableException();
        }

        var template = EmailTemplates.Get(purpose, language);
        var values = new Dictionary<string, string>
        {
            ["name"] = CleanName(recipient.FullName),
            ["link"] = link.AbsoluteUri,
            ["expiry"] = EmailTemplates.FormatDuration(expiresAt - timeProvider.GetUtcNow(), language),
        };

        await sender.SendAsync(
            new EmailMessage(
                recipient.Email,
                values["name"],
                EmailTemplates.Fill(template.Subject, values, html: false),
                EmailTemplates.Fill(template.Text, values, html: false),
                EmailTemplates.Fill(template.Html, values, html: true)),
            cancellationToken);
    }

    private async Task<string> LanguageOf(AccountEmailRecipient recipient, CancellationToken cancellationToken) =>
        SupportedLanguages.IsSupported(recipient.LanguageCode)
            ? recipient.LanguageCode!
            : (await localization.GetAsync(cancellationToken)).DefaultLanguage;

    private static string CleanName(string fullName)
    {
        var cleaned = new string(fullName.Where(c => !char.IsControl(c)).ToArray()).Trim();
        return cleaned.Length <= MaxNameLength ? cleaned : cleaned[..MaxNameLength];
    }
}

/// <summary>The embedded bilingual templates and their placeholder rendering.</summary>
internal static partial class EmailTemplates
{
    private static readonly ConcurrentDictionary<string, Template> Cache = new(StringComparer.Ordinal);

    public sealed record Template(string Subject, string Text, string Html);

    public static Template Get(string purpose, string language) =>
        Cache.GetOrAdd($"{purpose}.{language}", Load);

    /// <summary>
    /// Single pass, so a value that itself contains <c>{{…}}</c> (e.g. a user's name) is never expanded.
    /// In HTML every value is encoded.
    /// </summary>
    public static string Fill(string template, IReadOnlyDictionary<string, string> values, bool html) =>
        Placeholder().Replace(template, match =>
            values.TryGetValue(match.Groups[1].Value, out var value)
                ? html ? WebUtility.HtmlEncode(value) : value
                : match.Value);

    [GeneratedRegex(@"\{\{([a-z]+)\}\}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();

    /// <summary>"60 minutes" / "7 days" (Bangla: "60 মিনিট" / "7 দিন"), Western digits.</summary>
    public static string FormatDuration(TimeSpan remaining, string language)
    {
        var bangla = language == SupportedLanguages.Bangla;
        if (remaining >= TimeSpan.FromDays(1))
        {
            var days = (int)Math.Round(remaining.TotalDays, MidpointRounding.AwayFromZero);
            return bangla ? $"{days} দিন" : days == 1 ? "1 day" : $"{days} days";
        }

        var minutes = Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes - 0.01));
        return bangla ? $"{minutes} মিনিট" : minutes == 1 ? "1 minute" : $"{minutes} minutes";
    }

    /// <summary>Parses "Subject: …", then the "--- text" and "--- html" sections of an embedded template.</summary>
    private static Template Load(string name)
    {
        var resource = $"EmailTemplates.{name}.template";
        using var stream = typeof(EmailTemplates).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Email template '{resource}' is missing.");
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var content = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);

        var subjectEnd = content.IndexOf('\n', StringComparison.Ordinal);
        var textStart = content.IndexOf("--- text\n", StringComparison.Ordinal);
        var htmlStart = content.IndexOf("--- html\n", StringComparison.Ordinal);
        if (!content.StartsWith("Subject: ", StringComparison.Ordinal) || textStart < 0 || htmlStart < textStart)
        {
            throw new InvalidOperationException($"Email template '{resource}' is malformed.");
        }

        return new Template(
            content["Subject: ".Length..subjectEnd].Trim(),
            content[(textStart + "--- text\n".Length)..htmlStart].Trim() + "\n",
            content[(htmlStart + "--- html\n".Length)..].Trim() + "\n");
    }
}
