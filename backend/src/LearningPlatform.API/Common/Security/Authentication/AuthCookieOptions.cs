using Microsoft.Extensions.Options;

namespace LearningPlatform.API.Common.Security.Authentication;

/// <summary>
/// Cookie settings shared by the API's security cookies (section <c>Auth:Cookies</c>, security-zone §5.1).
/// </summary>
public sealed class AuthCookieOptions
{
    public const string SectionName = "Auth:Cookies";

    /// <summary>
    /// The <c>Secure</c> attribute. <c>true</c> by default; only Development may turn it off (plain
    /// <c>http://localhost</c>). Validated when the host starts.
    /// </summary>
    public bool Secure { get; set; } = true;

    /// <summary>
    /// The <c>Domain</c> attribute of <c>lp_at</c> and <c>lp_rt</c>. Leave it unset (host-only cookies): the approved
    /// production layout serves the frontend and the API from one host (<c>https://&lt;domain&gt;</c>, the API under
    /// <c>/api</c>; S2.8 decision G1), so no parent-domain cookie is needed, and setting one would expose the cookies to
    /// every subdomain.
    /// </summary>
    public string? Domain { get; set; }
}

/// <summary>Refuses <c>Auth:Cookies:Secure = false</c> outside Development.</summary>
public sealed class AuthCookieOptionsValidator(IHostEnvironment environment) : IValidateOptions<AuthCookieOptions>
{
    public ValidateOptionsResult Validate(string? name, AuthCookieOptions options) =>
        options.Secure || environment.IsDevelopment()
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("Auth:Cookies:Secure must be true outside Development.");
}
