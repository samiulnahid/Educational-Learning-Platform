using System.Net;
using System.Text.Json;
using LearningPlatform.IntegrationTests.Infrastructure;

namespace LearningPlatform.IntegrationTests.Platform;

public sealed class ReadinessWithContainersTests(ContainersApiFactory factory) : IClassFixture<ContainersApiFactory>
{
    [Fact]
    public async Task Ready_WhenPostgresAndRedisAvailable_ReturnsOk()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var (status, checks) = await ReadHealthAsync(response);
        Assert.Equal("Healthy", status);
        Assert.Equal("Healthy", checks["postgres"]);
        Assert.Equal("Healthy", checks["redis"]);
    }

    [Fact]
    public async Task SystemHealth_WhenPostgresAndRedisAvailable_ReportsHealthy()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/system/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var (status, checks) = await ReadHealthAsync(response);
        Assert.Equal("Healthy", status);
        Assert.Equal("Healthy", checks["postgres"]);
        Assert.Equal("Healthy", checks["redis"]);
    }

    internal static async Task<(string? Status, Dictionary<string, string?> Checks)> ReadHealthAsync(HttpResponseMessage response)
    {
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var checks = body.RootElement.GetProperty("checks").EnumerateArray()
            .ToDictionary(c => c.GetProperty("name").GetString()!, c => c.GetProperty("status").GetString());
        return (body.RootElement.GetProperty("status").GetString(), checks);
    }
}

public sealed class ReadinessWithRedisUnavailableTests(RedisUnavailableApiFactory factory) : IClassFixture<RedisUnavailableApiFactory>
{
    [Fact]
    public async Task Ready_WhenRedisUnavailable_ReturnsServiceUnavailableAndReportsRedis()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var (status, checks) = await ReadinessWithContainersTests.ReadHealthAsync(response);
        Assert.Equal("Unhealthy", status);
        Assert.Equal("Healthy", checks["postgres"]);
        Assert.Equal("Unhealthy", checks["redis"]);
    }
}
