using System.Text.Json;
using LearningPlatform.IntegrationTests.Infrastructure;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// S4.4 (follow-up L1): a nullable reference property is nullable in the OpenAPI document, so the generated frontend types
/// say <c>| null</c> where the API sends <c>null</c>; non-nullable references stay plain, required <c>$ref</c>s.
/// </summary>
public sealed class OpenApiNullabilityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string Prefix = "LearningPlatform.Contracts.Identity.";

    [Theory]
    [InlineData("MeResponse", "studentClassAccess", "MeStudentClassAccessResponse")]
    [InlineData("UserClassAccessResponse", "student", "StudentClassProfileResponse")]
    public async Task NullableReferenceProperties_AreNullable_AndKeepTheirReference(string schema, string property, string referenced)
    {
        using var document = await SwaggerAsync();
        var target = Schema(document, schema);
        var value = target.GetProperty("properties").GetProperty(property);

        Assert.True(value.TryGetProperty("nullable", out var nullable) && nullable.GetBoolean(), value.GetRawText());
        var allOf = Assert.Single(value.GetProperty("allOf").EnumerateArray());
        Assert.Equal($"#/components/schemas/{Prefix}{referenced}", allOf.GetProperty("$ref").GetString());
        Assert.DoesNotContain(property, Required(target)); // nullable, therefore not required (as before)
    }

    [Theory]
    [InlineData("MeResponse", "session", "MeSessionResponse")]
    [InlineData("RoleResponse", "permissions", null)]
    public async Task NonNullableProperties_AreUnchanged(string schema, string property, string? referenced)
    {
        using var document = await SwaggerAsync();
        var target = Schema(document, schema);
        var value = target.GetProperty("properties").GetProperty(property);

        Assert.False(value.TryGetProperty("nullable", out _), value.GetRawText());
        Assert.False(value.TryGetProperty("allOf", out _), value.GetRawText());
        if (referenced is not null)
        {
            Assert.Equal($"#/components/schemas/{Prefix}{referenced}", value.GetProperty("$ref").GetString());
        }

        Assert.Contains(property, Required(target));
    }

    /// <summary>C0 read path: a version's text may be left out (<c>translations: null</c>); its languages are always sent.</summary>
    [Fact]
    public async Task ContentVersionResponse_TranslationsAreNullable_LanguagesAreRequired()
    {
        using var document = await SwaggerAsync();
        var target = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty("LearningPlatform.Contracts.Content.ContentVersionResponse");
        var properties = target.GetProperty("properties");

        var translations = properties.GetProperty("translations");
        Assert.True(translations.TryGetProperty("nullable", out var nullable) && nullable.GetBoolean(), translations.GetRawText());
        Assert.Equal("array", translations.GetProperty("type").GetString());
        Assert.DoesNotContain("translations", Required(target));

        var languages = properties.GetProperty("languages");
        Assert.False(languages.TryGetProperty("nullable", out _), languages.GetRawText());
        Assert.Equal("string", languages.GetProperty("items").GetProperty("type").GetString());
        Assert.Contains("languages", Required(target));
    }

    private async Task<JsonDocument> SwaggerAsync()
    {
        using var client = factory.CreateClient();
        return JsonDocument.Parse(await client.GetStringAsync("/swagger/v1/swagger.json"));
    }

    private static JsonElement Schema(JsonDocument document, string name) =>
        document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(Prefix + name);

    private static string[] Required(JsonElement schema) =>
        schema.TryGetProperty("required", out var required) ? required.EnumerateArray().Select(entry => entry.GetString()!).ToArray() : [];
}
