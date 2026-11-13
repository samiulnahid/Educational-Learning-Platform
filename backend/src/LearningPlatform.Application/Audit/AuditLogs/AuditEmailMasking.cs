using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using LearningPlatform.Application.Common.Privacy;

namespace LearningPlatform.Application.Audit.AuditLogs;

/// <summary>
/// Output masking of email addresses in an audit event's <c>changes</c> and <c>metadata</c> (S2.3, decision D1),
/// on top of the write-time redaction. Narrow on purpose: only email addresses inside string values are replaced
/// (with <see cref="EmailMask"/>, <c>a***@example.com</c>), anywhere in the JSON tree; property names, numbers,
/// booleans, other text and the structure stay as they are. Already masked addresses are left alone. Stored rows
/// are never changed.
/// </summary>
public static partial class AuditEmailMasking
{
    /// <summary>The JSON with email addresses masked, or <c>null</c> for no value or a JSON <c>null</c>.</summary>
    public static JsonElement? MaskJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        var masked = Mask(JsonNode.Parse(json));
        if (masked is null)
        {
            return null;
        }

        using var document = JsonDocument.Parse(masked.ToJsonString());
        return document.RootElement.Clone();
    }

    /// <summary>Every email address in the text, masked; all other characters unchanged.</summary>
    public static string MaskText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        try
        {
            return EmailAddress().Replace(text, match => EmailMask.Mask(match.Value));
        }
        catch (RegexMatchTimeoutException)
        {
            // Fail closed: never return text that could not be checked.
            return "***";
        }
    }

    private static JsonNode? Mask(JsonNode? node) => node switch
    {
        JsonObject obj => new JsonObject(obj.Select(property =>
            KeyValuePair.Create(property.Key, Mask(property.Value)))),
        JsonArray array => new JsonArray(array.Select(Mask).ToArray()),
        JsonValue value when value.GetValueKind() == JsonValueKind.String =>
            JsonValue.Create(MaskText(value.GetValue<string>())),
        _ => node?.DeepClone(),
    };

    // A local part of the usual characters (never "*", so masked addresses do not match again), "@", and a domain
    // with at least one dot. Not preceded by a local-part character, so a match always starts at the address.
    [GeneratedRegex(
        @"(?<![A-Za-z0-9._%+\-])[A-Za-z0-9._%+\-]+@[A-Za-z0-9](?:[A-Za-z0-9\-]{0,61}[A-Za-z0-9])?(?:\.[A-Za-z0-9](?:[A-Za-z0-9\-]{0,61}[A-Za-z0-9])?)+",
        RegexOptions.CultureInvariant,
        matchTimeoutMilliseconds: 250)]
    private static partial Regex EmailAddress();
}
