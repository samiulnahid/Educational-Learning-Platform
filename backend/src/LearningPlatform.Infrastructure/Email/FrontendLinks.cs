using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Common.Localization;
using Microsoft.Extensions.Options;

namespace LearningPlatform.Infrastructure.Email;

/// <summary>
/// <see cref="IFrontendLinks"/> from <c>Frontend:BaseUrl</c> only: no request, <c>Host</c> or forwarded host is
/// ever consulted, so links cannot be poisoned by a client. The token goes into the fragment
/// (<c>#token=…</c>), which browsers never send to servers.
/// </summary>
internal sealed class FrontendLinks(IOptions<FrontendOptions> options) : IFrontendLinks
{
    public Uri PasswordReset(string language, string token) => Build(language, "reset-password", token);

    public Uri AcceptInvitation(string language, string token) => Build(language, "accept-invitation", token);

    private Uri Build(string language, string page, string token)
    {
        if (!SupportedLanguages.IsSupported(language))
        {
            throw new ArgumentException("The link language must be a supported language.", nameof(language));
        }

        // Account tokens are base64url; anything else could alter the URL.
        if (string.IsNullOrEmpty(token) || !token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
        {
            throw new ArgumentException("The token must be a base64url value.", nameof(token));
        }

        var baseUrl = options.Value.BaseUrl!.Trim().TrimEnd('/');
        return new Uri($"{baseUrl}/{language}/{page}#token={token}", UriKind.Absolute);
    }
}
