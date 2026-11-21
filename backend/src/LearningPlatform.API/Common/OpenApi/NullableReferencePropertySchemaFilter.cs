using System.Reflection;
using System.Text.Json;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace LearningPlatform.API.Common.OpenApi;

/// <summary>
/// Marks a property whose C# type is a nullable reference to another schema (for example
/// <c>MeStudentClassAccessResponse? StudentClassAccess</c>) as nullable in the OpenAPI document (S4.4, follow-up L1).
/// <see cref="ConfigureSwaggerOptions"/> mirrors C# nullability with <c>SupportNonNullableReferenceTypes</c>, but a
/// <c>$ref</c> cannot carry <c>nullable</c> itself, so such a property was only optional and the generated frontend type
/// lacked <c>| null</c> although the API sends <c>null</c>. Only these properties change: the reference is wrapped in
/// <c>allOf</c> with <c>nullable</c> (and keeps its description); every other schema stays as it was.
/// </summary>
internal sealed class NullableReferencePropertySchemaFilter : ISchemaFilter
{
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema target || target.Properties is not { Count: > 0 } properties || context.Type is null)
        {
            return;
        }

        var nullability = new NullabilityInfoContext();
        foreach (var property in context.Type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            // Assumes the API's camelCase JSON names (the default web naming policy). A property renamed with
            // [JsonPropertyName] would not be found here and would silently stay only optional: revisit this filter
            // if such overrides are introduced (S4.4 review follow-up L2).
            var name = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            if (!properties.TryGetValue(name, out var propertySchema)
                || propertySchema is not OpenApiSchemaReference reference
                || nullability.Create(property).ReadState != NullabilityState.Nullable)
            {
                continue;
            }

            properties[name] = new OpenApiSchema
            {
                Type = JsonSchemaType.Null,
                AllOf = [new OpenApiSchemaReference(reference.Reference.Id!, reference.Reference.HostDocument)],
                Description = reference.Description,
            };
        }
    }
}
