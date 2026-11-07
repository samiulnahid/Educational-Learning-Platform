using Microsoft.Extensions.Options;

namespace LearningPlatform.API.Common.Security.Authentication;

/// <summary>
/// Access-token settings (decision S1-B), section <c>Jwt</c>. <see cref="Issuer"/>, <see cref="Audience"/>
/// and <see cref="AccessTokenMinutes"/> are in <c>appsettings.json</c>; <see cref="SigningKey"/> and
/// <see cref="PreviousSigningKeys"/> are secrets, set only in user secrets (Development) or environment
/// variables (<c>Jwt__SigningKey</c>, <c>Jwt__PreviousSigningKeys__0</c>).
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    /// <summary>HMAC-SHA256 keys must have at least 256 bits.</summary>
    public const int MinimumKeyBytes = 32;

    public string Issuer { get; set; } = string.Empty;

    public string Audience { get; set; } = string.Empty;

    /// <summary>Base64-encoded random key that signs new tokens.</summary>
    public string? SigningKey { get; set; }

    /// <summary>
    /// Base64-encoded earlier keys, still accepted for validation during a rotation. Keep each for
    /// at least the access-token lifetime, then remove it.
    /// </summary>
    public string[] PreviousSigningKeys { get; set; } = [];

    /// <summary>Access-token lifetime (D15: 15 minutes).</summary>
    public int AccessTokenMinutes { get; set; } = 15;
}

/// <summary>
/// Validates <see cref="JwtOptions"/> when the API host starts (not when services are registered, so
/// the bootstrap command mode never needs JWT settings). Messages name the setting, never its value.
/// </summary>
public sealed class JwtOptionsValidator : IValidateOptions<JwtOptions>
{
    public ValidateOptionsResult Validate(string? name, JwtOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            failures.Add("Jwt:Issuer is required.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience))
        {
            failures.Add("Jwt:Audience is required.");
        }

        if (string.IsNullOrWhiteSpace(options.SigningKey))
        {
            failures.Add(
                "Jwt:SigningKey is required. Set it in user secrets (Development) or as the environment variable " +
                "Jwt__SigningKey; see backend/README.md.");
        }
        else if (!IsValidKey(options.SigningKey))
        {
            failures.Add($"Jwt:SigningKey must be base64 and decode to at least {MinimumKeyBits} bits.");
        }

        for (var i = 0; i < options.PreviousSigningKeys.Length; i++)
        {
            if (!IsValidKey(options.PreviousSigningKeys[i]))
            {
                failures.Add($"Jwt:PreviousSigningKeys:{i} must be base64 and decode to at least {MinimumKeyBits} bits.");
            }
        }

        if (options.AccessTokenMinutes is < 1 or > 60)
        {
            failures.Add("Jwt:AccessTokenMinutes must be between 1 and 60.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    private const int MinimumKeyBits = JwtOptions.MinimumKeyBytes * 8;

    internal static bool IsValidKey(string? base64) => TryDecodeKey(base64, out _);

    internal static bool TryDecodeKey(string? base64, out byte[] key)
    {
        key = [];
        if (string.IsNullOrWhiteSpace(base64))
        {
            return false;
        }

        var buffer = new byte[base64.Length];
        if (!Convert.TryFromBase64String(base64.Trim(), buffer, out var written) || written < JwtOptions.MinimumKeyBytes)
        {
            return false;
        }

        key = buffer[..written];
        return true;
    }
}
