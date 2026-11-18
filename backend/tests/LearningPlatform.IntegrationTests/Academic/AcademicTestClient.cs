using System.Net;
using System.Text;
using System.Text.Json;
using LearningPlatform.Contracts.Academic;
using LearningPlatform.Domain.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Academic;

/// <summary>
/// HTTP and SQL helpers for the academic API tests (L1.2b), against DISPOSABLE databases only. Requests go through the
/// browser client, which adds the frontend Origin and a CSRF token to every write.
/// </summary>
public sealed class AcademicTestClient(WebApplicationFactory<Program> factory, string connectionString)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static readonly Guid Edition = AcademicReferenceData.InitialEditionId;

    public TestDatabase Db { get; } = new(connectionString);

    /// <summary>No academic items (direct SQL, children first) and no AcademicAdmin mappings.</summary>
    public void Reset() => Db.Execute(
        $"DELETE FROM identity.role_permissions WHERE role_id = '{LearningPlatform.Domain.Identity.SystemRoles.AcademicAdminId}'; " +
        "DELETE FROM academic.subtopic_translations; DELETE FROM academic.subtopics; " +
        "DELETE FROM academic.topic_translations; DELETE FROM academic.topics; " +
        "DELETE FROM academic.chapter_translations; DELETE FROM academic.chapters; " +
        "DELETE FROM academic.subject_translations; DELETE FROM academic.subject_groups; DELETE FROM academic.subjects;");

    public static CreateSubjectRequest NewSubject(string code) => new(Edition, code, [], [new("bn", $"বিষয় {code}", null)]);

    public static CreateAcademicNodeRequest NewNode(string name, string language = "bn") => new([new(language, name, null)]);

    public async Task<AcademicNodeDetailResponse> CreateSubjectAsync(TestSessions.SignedIn caller, Guid classId, CreateSubjectRequest request) =>
        await ReadAsync<AcademicNodeDetailResponse>(
            await SendAsync(HttpMethod.Post, $"/api/v1/academic/classes/{classId}/subjects", caller, request), HttpStatusCode.Created);

    /// <summary>Creates a chapter under a subject, a topic under a chapter or a subtopic under a topic.</summary>
    public async Task<AcademicNodeDetailResponse> CreateChildAsync(TestSessions.SignedIn caller, string parentSegment, Guid parentId, string childSegment, CreateAcademicNodeRequest request) =>
        await ReadAsync<AcademicNodeDetailResponse>(
            await SendAsync(HttpMethod.Post, $"/api/v1/academic/{parentSegment}/{parentId}/{childSegment}", caller, request), HttpStatusCode.Created);

    public Task<HttpResponseMessage> LifecycleAsync(TestSessions.SignedIn caller, string segment, AcademicNodeDetailResponse item, string operation) =>
        SendAsync(HttpMethod.Post, $"/api/v1/academic/{segment}/{item.Node.Id}/{operation}", caller, new AcademicVersionRequest(item.Node.Version));

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, TestSessions.SignedIn? caller, object? body = null, string language = "en") =>
        SendRawAsync(method, path, caller, body is null ? null : JsonSerializer.Serialize(body, Json), language);

    public async Task<HttpResponseMessage> SendRawAsync(HttpMethod method, string path, TestSessions.SignedIn? caller, string? json, string language = "en")
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(method, path);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        request.Headers.Add("Accept-Language", language);
        if (caller is not null)
        {
            request.Headers.Add("Cookie", caller.Cookie);
        }

        return await client.SendAsync(request);
    }

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        using (response)
        {
            var text = await response.Content.ReadAsStringAsync();
            Assert.True(expected == response.StatusCode, $"Expected {expected}, got {response.StatusCode}: {text}");
            return JsonSerializer.Deserialize<T>(text, Json)!;
        }
    }

    /// <summary>Asserts the status and the problem <c>code</c>; returns the body.</summary>
    public static async Task<string> AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        using (response)
        {
            var json = await response.Content.ReadAsStringAsync();
            Assert.True(status == response.StatusCode, $"Expected {status}, got {response.StatusCode}: {json}");
            using var body = JsonDocument.Parse(json);
            Assert.Equal(code, body.RootElement.GetProperty("code").GetString());
            return json;
        }
    }

    /// <summary>A valid Bangla-named item inserted by SQL (test data): returns its id.</summary>
    public Guid InsertSubject(Guid classId, string code, int order = 1)
    {
        var id = Guid.NewGuid();
        Db.Execute($"INSERT INTO academic.subjects (id, edition_id, class_id, code, display_order, created_at) VALUES ('{id}', '{Edition}', '{classId}', '{code}', {order}, now()); " +
            $"INSERT INTO academic.subject_translations (subject_id, language_code, name, created_at) VALUES ('{id}', 'bn', 'বিষয় {code}', now());");
        return id;
    }

    public Guid InsertChild(string table, string parentColumn, Guid parentId, int order = 1)
    {
        var id = Guid.NewGuid();
        var singular = table.TrimEnd('s');
        Db.Execute($"INSERT INTO academic.{table} (id, {parentColumn}, display_order, created_at) VALUES ('{id}', '{parentId}', {order}, now()); " +
            $"INSERT INTO academic.{singular}_translations ({singular}_id, language_code, name, created_at) VALUES ('{id}', 'bn', 'আইটেম {order}', now());");
        return id;
    }

    /// <summary>
    /// Waits (bounded) until at least <paramref name="minimum"/> backends wait on a lock while running SQL that contains
    /// <paramref name="fragment"/> (observed in <c>pg_stat_activity</c>, so the request itself reached PostgreSQL).
    /// </summary>
    public async Task WaitForLockWaiterAsync(string fragment, TimeSpan timeout, int minimum = 1)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            await using var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND query LIKE @fragment", connection);
            command.Parameters.AddWithValue("fragment", $"%{fragment}%");
            if ((long)(await command.ExecuteScalarAsync())! >= minimum)
            {
                return;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException($"Fewer than {minimum} backends waited on a lock for '{fragment}' within {timeout}.");
    }
}
