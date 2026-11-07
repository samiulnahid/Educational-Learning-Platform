using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace LearningPlatform.Application.Common.Auditing;

/// <summary>
/// Turns audit <c>changes</c>/<c>metadata</c> into JSON with sensitive values replaced by
/// <see cref="RedactedValue"/> (security-zone §9). It works recursively through nested objects and
/// arrays and is case-insensitive.
/// <list type="bullet">
/// <item><b>By field name</b>, matched on whole words of the name (camelCase, snake_case, kebab-case),
/// so ordinary fields stay readable: <c>password</c>, <c>apiKey</c>, <c>refresh_token</c>,
/// <c>securityStamp</c> and <c>Authorization</c> are redacted; <c>keyboardLayout</c>, <c>keyId</c>,
/// <c>tokenCount</c>, <c>languageCode</c> and <c>authorizationPolicy</c> are not (word lists below).</item>
/// <item><b>By value</b>: JWT-like strings, <c>Bearer</c>/<c>Basic</c> credentials, PEM blocks,
/// <c>password=</c>-style assignments (connection strings) and long opaque secrets (hex digests or
/// random base64), whatever the field is called.</item>
/// </list>
/// A document longer than <see cref="MaxJsonLength"/> characters is replaced by a truncation marker.
/// </summary>
public static partial class AuditRedactor
{
    public const string RedactedValue = "[redacted]";
    public const int MaxJsonLength = 16 * 1024;
    public const string TruncatedJson = """{"_truncated":true}""";

    /// <summary>A field whose name contains one of these words is always redacted.</summary>
    private static readonly HashSet<string> SensitiveWords = new(StringComparer.Ordinal)
    {
        "password", "passwords", "passwd", "pwd", "passphrase",
        "secret", "secrets", "cookie", "cookies", "credential", "credentials",
        "certificate", "certificates", "cert", "pfx",
        "otp", "totp", "pin", "recovery", "signature",
    };

    /// <summary>
    /// Sensitive (apiKey, signing_key, refresh_token, tokenHash) unless the next word only describes
    /// it (keyId, tokenCount, tokenType).
    /// </summary>
    private static readonly HashSet<string> DescribedSecretWords = new(StringComparer.Ordinal) { "key", "keys", "token", "tokens" };

    private static readonly HashSet<string> Descriptors = new(StringComparer.Ordinal)
    {
        "id", "ids", "name", "names", "count", "type", "types", "version", "purpose", "expiry", "expires", "lifetime",
    };

    /// <summary>Two-word names that are sensitive although each word alone is not.</summary>
    private static readonly (string First, string Second)[] SensitivePairs =
    [
        ("security", "stamp"),
        ("connection", "string"),
        ("authorization", "header"),
        ("authorization", "value"),
    ];

    /// <summary>"code" is sensitive alone or after one of these (verificationCode); errorCode is not.</summary>
    private static readonly HashSet<string> SecretCodeQualifiers = new(StringComparer.Ordinal)
    {
        "verification", "reset", "auth", "authentication", "confirmation", "invitation", "mfa", "access", "security",
    };

    private static readonly JsonSerializerOptions SerializerOptions = new();

    /// <summary>Redacted JSON for the values, or <c>null</c> when there are none.</summary>
    public static string? ToJson(IReadOnlyDictionary<string, object?>? values)
    {
        if (values is null || values.Count == 0)
        {
            return null;
        }

        var redacted = Redact(JsonSerializer.SerializeToNode(values, SerializerOptions));
        var json = redacted?.ToJsonString(SerializerOptions);
        return json is { Length: > MaxJsonLength } ? TruncatedJson : json;
    }

    /// <summary>Whether a field with this name holds a secret.</summary>
    public static bool IsSensitiveName(string name)
    {
        var words = SplitWords(name);
        for (var i = 0; i < words.Count; i++)
        {
            var word = words[i];
            var next = i + 1 < words.Count ? words[i + 1] : null;
            var previous = i > 0 ? words[i - 1] : null;

            if (SensitiveWords.Contains(word)
                || (DescribedSecretWords.Contains(word) && (next is null || !Descriptors.Contains(next)))
                || (words.Count == 1 && word is "authorization" or "code")
                || (word == "code" && previous is not null && SecretCodeQualifiers.Contains(previous))
                || (next is not null && SensitivePairs.Contains((word, next))))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a value looks like a credential or token, whatever its field is called.</summary>
    public static bool IsSensitiveValue(string value) =>
        value.Length > 0
        && (JwtLike().IsMatch(value)
            || AuthorizationValue().IsMatch(value)
            || value.Contains("-----BEGIN", StringComparison.Ordinal)
            || SecretAssignment().IsMatch(value)
            || LooksLikeOpaqueSecret(value));

    private static JsonNode? Redact(JsonNode? node) => node switch
    {
        JsonObject obj => RedactObject(obj),
        JsonArray array => new JsonArray(array.Select(item => Redact(item?.DeepClone())).ToArray()),
        JsonValue value when value.TryGetValue<string>(out var text) && IsSensitiveValue(text) => JsonValue.Create(RedactedValue),
        _ => node,
    };

    private static JsonObject RedactObject(JsonObject source)
    {
        var result = new JsonObject();
        foreach (var (name, value) in source)
        {
            result[name] = IsSensitiveName(name) ? JsonValue.Create(RedactedValue) : Redact(value?.DeepClone());
        }

        return result;
    }

    /// <summary>Hex digests (40+ hex characters) or random base64/base64url (40+ characters mixing cases and digits).</summary>
    private static bool LooksLikeOpaqueSecret(string value) =>
        value.Length >= 40
        && (HexOnly().IsMatch(value)
            || (Base64Chars().IsMatch(value) && value.Any(char.IsAsciiDigit) && value.Any(char.IsAsciiLetterUpper) && value.Any(char.IsAsciiLetterLower)));

    private static List<string> SplitWords(string name) =>
        WordBoundary().Split(name)
            .Where(part => part.Length > 0)
            .Select(part => part.ToLowerInvariant())
            .ToList();

    // Splits on separators and camelCase / acronym boundaries: "APIKey" -> API, Key; "refresh_token" -> refresh, token.
    [GeneratedRegex("[^A-Za-z0-9]+|(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])")]
    private static partial Regex WordBoundary();

    [GeneratedRegex("^eyJ[A-Za-z0-9_-]{5,}\\.[A-Za-z0-9_-]{5,}\\.[A-Za-z0-9_-]*$")]
    private static partial Regex JwtLike();

    [GeneratedRegex("^\\s*(Bearer|Basic)\\s+\\S+", RegexOptions.IgnoreCase)]
    private static partial Regex AuthorizationValue();

    [GeneratedRegex("(password|pwd|secret|token|apikey|api_key)\\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex SecretAssignment();

    [GeneratedRegex("^[0-9a-fA-F]+$")]
    private static partial Regex HexOnly();

    [GeneratedRegex("^[A-Za-z0-9+/_=-]+$")]
    private static partial Regex Base64Chars();
}
