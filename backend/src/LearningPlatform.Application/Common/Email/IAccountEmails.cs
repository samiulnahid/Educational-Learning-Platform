namespace LearningPlatform.Application.Common.Email;

/// <summary>
/// The account emails (S1.4): bilingual (English and Bangla) templates with a plain-text and an HTML body,
/// in the recipient's language (else the platform default), with the one-time link built by
/// <see cref="IFrontendLinks"/>. Placeholders are HTML-encoded in the HTML body. Throws
/// <see cref="EmailDeliveryUnavailableException"/> when delivery is disabled.
/// </summary>
public interface IAccountEmails
{
    Task SendPasswordResetAsync(AccountEmailRecipient recipient, string token, DateTimeOffset expiresAt, CancellationToken cancellationToken = default);

    Task SendInvitationAsync(AccountEmailRecipient recipient, string token, DateTimeOffset expiresAt, CancellationToken cancellationToken = default);
}

/// <param name="LanguageCode">The recipient's preferred language; <c>null</c> or unsupported uses the platform default.</param>
public sealed record AccountEmailRecipient(string Email, string FullName, string? LanguageCode);

/// <summary>
/// Links into the frontend for account emails, built only from the configured <c>Frontend:BaseUrl</c>
/// (never from the request's <c>Host</c> or forwarded host). The token is placed in the URL fragment, so it
/// never reaches web-server logs, proxies or <c>Referer</c> headers.
/// </summary>
public interface IFrontendLinks
{
    /// <summary><c>{BaseUrl}/{language}/reset-password#token={token}</c>.</summary>
    Uri PasswordReset(string language, string token);

    /// <summary><c>{BaseUrl}/{language}/accept-invitation#token={token}</c>.</summary>
    Uri AcceptInvitation(string language, string token);
}
