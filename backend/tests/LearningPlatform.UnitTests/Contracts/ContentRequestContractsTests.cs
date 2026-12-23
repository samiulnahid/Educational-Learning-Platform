using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using LearningPlatform.Contracts.Content;

namespace LearningPlatform.UnitTests.Contracts;

/// <summary>
/// C0 follow-up: content request bodies accept exactly their declared fields. Ids come only from the route and the
/// session, so an extra field (an item, version or author id, a state) must make the body unreadable, never be ignored.
/// </summary>
public sealed class ContentRequestContractsTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>Every JSON body of the content API: the records named *Request or *Input, except the query-bound list requests.</summary>
    public static TheoryData<Type> BodyContracts()
    {
        var data = new TheoryData<Type>();
        foreach (var type in typeof(CreateTextNoteRequest).Assembly.GetTypes()
                     .Where(type => type.Namespace == typeof(CreateTextNoteRequest).Namespace || type.Namespace == typeof(LearningPlatform.Contracts.Assessment.CreateQuizRequest).Namespace
                         || type.Namespace == typeof(LearningPlatform.Contracts.StudentTools.SaveStudentNoteRequest).Namespace)
                     .Where(type => type.Name.EndsWith("Request", StringComparison.Ordinal) || type.Name.EndsWith("Input", StringComparison.Ordinal))
                     .Where(type => !type.Name.EndsWith("ListRequest", StringComparison.Ordinal))
                     .OrderBy(type => type.Name, StringComparer.Ordinal))
        {
            data.Add(type);
        }

        return data;
    }

    [Fact]
    public void BodyContracts_AreDiscovered()
    {
        Assert.Equal(39, BodyContracts().Count); // C0–C.2 (10), L4 questions (4), L5 quizzes and attempts (8), L6.1 tests and attempts (6), L6.2 CQs (3), L6.3 CQ answers and grades (2), L2.1 lesson order (1), L3.1 videos (2), L3.2a video upload reservation (1), L8a revision start (1), L9a note save (1)
    }

    [Theory]
    [MemberData(nameof(BodyContracts))]
    public void BodyContract_DisallowsUnknownJsonFields(Type type)
    {
        var attribute = type.GetCustomAttribute<JsonUnmappedMemberHandlingAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(JsonUnmappedMemberHandling.Disallow, attribute.UnmappedMemberHandling);
    }

    [Fact]
    public void Deserialize_WithAnUnknownField_Throws_AlsoInANestedTranslation()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<ContentVersionActionRequest>("""{"version":"v","versionId":"x"}""", Web));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SaveTextNoteDraftRequest>(
            """{"version":"v","translations":[{"languageCode":"en","title":"T","body":"B","id":"x"}]}""", Web));
    }

    [Fact]
    public void Deserialize_WithExactlyTheDeclaredFields_InAnyCase_Succeeds()
    {
        var request = JsonSerializer.Deserialize<WithdrawContentRequest>("""{"Version":"v","category":"Other","REASON":"r"}""", Web);

        Assert.Equal(new WithdrawContentRequest("v", "Other", "r"), request);
    }
}
