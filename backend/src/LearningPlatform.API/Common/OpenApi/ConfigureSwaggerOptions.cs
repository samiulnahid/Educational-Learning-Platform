using Asp.Versioning.ApiExplorer;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace LearningPlatform.API.Common.OpenApi;

/// <summary>
/// Creates one OpenAPI document per discovered API version and includes XML comments from
/// the API and Contracts assemblies.
/// </summary>
public sealed class ConfigureSwaggerOptions(IApiVersionDescriptionProvider provider) : IConfigureOptions<SwaggerGenOptions>
{
    public void Configure(SwaggerGenOptions options)
    {
        foreach (var description in provider.ApiVersionDescriptions)
        {
            options.SwaggerDoc(description.GroupName, new OpenApiInfo
            {
                Title = "LearningPlatform API",
                Version = description.ApiVersion.ToString(),
                Description = description.IsDeprecated
                    ? "This API version is deprecated."
                    : "Class 5–12 learning platform API.",
            });
        }

        // Use full type names so DTOs with the same name in different modules don't collide.
        options.CustomSchemaIds(type => type.FullName?.Replace('+', '.'));

        // Mirror C# nullability in the schema, so generated frontend types are exact:
        // `string` is required and non-null, `string?` is optional and nullable.
        options.SupportNonNullableReferenceTypes();
        options.NonNullableReferenceTypesAsRequired();

        // S4.4 (L1): a nullable reference to another schema is nullable too, not only optional.
        options.SchemaFilter<NullableReferencePropertySchemaFilter>();

        foreach (var xmlFile in new[] { "LearningPlatform.API.xml", "LearningPlatform.Contracts.xml" })
        {
            var path = Path.Combine(AppContext.BaseDirectory, xmlFile);
            if (File.Exists(path))
            {
                options.IncludeXmlComments(path);
            }
        }
    }
}
