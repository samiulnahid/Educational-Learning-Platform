using System.Net;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// API host with the same explicit development origins as appsettings.Development.json.
/// </summary>
public sealed class CorsApiFactory : ApiFactory
{
    public const string DevOrigin = "http://localhost:15300";
    public const string E2EOrigin = "http://localhost:15400";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Cors:AllowedOrigins:0", DevOrigin);
        builder.UseSetting("Cors:AllowedOrigins:1", E2EOrigin);
    }
}

public sealed class CorsTests(CorsApiFactory factory) : IClassFixture<CorsApiFactory>
{
    [Theory]
    [InlineData(CorsApiFactory.DevOrigin)]
    [InlineData(CorsApiFactory.E2EOrigin)]
    public async Task Preflight_FromAllowedOrigin_AllowsCredentials(string origin)
    {
        using var client = factory.CreateClient();

        var response = await client.SendAsync(Preflight(origin));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(origin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        Assert.Equal("true", response.Headers.GetValues("Access-Control-Allow-Credentials").Single());
    }

    [Theory]
    [InlineData("http://localhost:3000")]
    [InlineData("http://127.0.0.1:15300")]
    [InlineData("https://evil.example")]
    public async Task Preflight_FromOtherOrigin_IsNotAllowed(string origin)
    {
        using var client = factory.CreateClient();

        var response = await client.SendAsync(Preflight(origin));

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.False(response.Headers.Contains("Access-Control-Allow-Credentials"));
    }

    [Fact]
    public async Task Get_FromAllowedOrigin_ExposesCorrelationId()
    {
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/system/info");
        request.Headers.Add("Origin", CorsApiFactory.DevOrigin);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(CorsApiFactory.DevOrigin, response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        var exposed = response.Headers.GetValues("Access-Control-Expose-Headers").Single();
        Assert.Contains("X-Correlation-Id", exposed, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("http://*.example.com")]
    [InlineData("http://localhost:15300/app")]
    [InlineData("localhost:15300")]
    [InlineData("ftp://localhost")]
    public void Startup_WithInvalidOrigin_Fails(string origin)
    {
        using var invalid = factory.WithWebHostBuilder(builder => builder.UseSetting("Cors:AllowedOrigins:0", origin));

        var exception = Assert.ThrowsAny<Exception>(() => invalid.CreateClient());

        Assert.Contains("Invalid CORS origin", FlattenMessages(exception));
    }

    private static HttpRequestMessage Preflight(string origin)
    {
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/v1/system/info");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "GET");
        request.Headers.Add("Access-Control-Request-Headers", "x-correlation-id");
        return request;
    }

    private static string FlattenMessages(Exception exception)
    {
        var messages = new List<string>();
        for (var current = exception; current is not null; current = current.InnerException)
        {
            messages.Add(current.Message);
        }

        return string.Join(" | ", messages);
    }
}
