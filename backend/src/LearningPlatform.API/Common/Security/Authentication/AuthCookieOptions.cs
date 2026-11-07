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
    /// The <c>Domain</c> attribute of <c>lp_at</c> and <c>lp_rt</c>. Unset (host-only cookies) until the
    /// deployment domain is decided; then e.g. <c>example.com</c> so <c>www.</c> and <c>api.</c> share them.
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
