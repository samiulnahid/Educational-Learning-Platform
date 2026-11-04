using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LearningPlatform.API.Common.Json;

/// <summary>
/// Normalizes every string in JSON request bodies to Unicode NFC, so canonically equal text (for
/// example Bangla vowel signs typed as two code points) is stored and compared identically.
/// Output is written unchanged.
/// </summary>
public sealed class NormalizeToNfcJsonConverter : JsonConverter<string>
{
    public override bool HandleNull => false;

    public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var value = reader.GetString();
        return value is null || value.IsNormalized(NormalizationForm.FormC)
            ? value
            : value.Normalize(NormalizationForm.FormC);
    }

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
