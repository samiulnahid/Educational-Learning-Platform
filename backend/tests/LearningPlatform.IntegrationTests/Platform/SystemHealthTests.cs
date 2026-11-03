using System.Net;
using System.Text.Json;
using LearningPlatform.IntegrationTests.Infrastructure;

namespace LearningPlatform.IntegrationTests.Platform;

public sealed class SystemHealthTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task GetHealth_WhenDependenciesUnreachable_ReturnsOkWithUnhealthyReport()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/system/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Unhealthy", body.RootElement.GetProperty("status").GetString());
        var checks = body.RootElement.GetProperty("checks").EnumerateArray().ToList();
        Assert.Equal(["postgres", "redis"], checks.Select(c => c.GetProperty("name").GetString()).Order());
        Assert.All(checks, c => Assert.Equal("Unhealthy", c.GetProperty("status").GetString()));
    }

    [Theory]
    [InlineData("/api/v1/system/health")]
    [InlineData("/health/ready")]
    public async Task HealthResponses_ContainOnlySanitizedFields(string path)
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync(path);
        var json = await response.Content.ReadAsStringAsync();

        using var body = JsonDocument.Parse(json);
        Assert.Equal(["checks", "status", "totalDurationMs"], PropertyNames(body.RootElement));
        Assert.All(
            body.RootElement.GetProperty("checks").EnumerateArray(),
            check => Assert.Equal(["durationMs", "name", "status"], PropertyNames(check)));

        // Unreachable dependencies produce exceptions in the checks; none of their details may leak.
        Assert.DoesNotContain("127.0.0.1", json);
        Assert.DoesNotContain("Password", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("exception", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task OpenApiDocument_DescribesSystemHealth()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/swagger/v1/swagger.json");

        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.True(body.RootElement.GetProperty("paths").TryGetProperty("/api/v1/system/health", out _));
        var schemas = body.RootElement.GetProperty("components").GetProperty("schemas");
        Assert.True(schemas.TryGetProperty("LearningPlatform.Contracts.System.HealthReportResponse", out _));
        var states = schemas.GetProperty("LearningPlatform.Contracts.System.HealthState").GetProperty("enum")
            .EnumerateArray().Select(v => v.GetString()).ToList();
        Assert.Equal(["Healthy", "Degraded", "Unhealthy"], states);
    }

    private static List<string> PropertyNames(JsonElement element) =>
        element.EnumerateObject().Select(p => p.Name).Order().ToList();
}
