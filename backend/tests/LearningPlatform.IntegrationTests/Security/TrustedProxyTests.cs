using System.Net;
using System.Net.Http.Json;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>
/// Test-only: the connecting address comes from <c>X-Test-Remote-Ip</c> (the in-memory test server has
/// none), so a request can arrive "from" a trusted or an untrusted proxy.
/// </summary>
internal sealed class TestRemoteIpStartupFilter : IStartupFilter
{
    public const string Header = "X-Test-Remote-Ip";

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(async (context, nextMiddleware) =>
        {
            if (context.Request.Headers.TryGetValue(Header, out var value))
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(value.ToString());
            }

            await nextMiddleware();
        });
        next(app);
    };
}

/// <summary>Trusts the proxy 10.0.0.5 and the network 10.1.0.0/16; real rate limits.</summary>
public sealed class TrustedProxyApiFactory : LoginApiFactory
{
    public const string TrustedProxy = "10.0.0.5";
    public const string TrustedNetworkProxy = "10.1.2.3";
    public const string UntrustedProxy = "10.0.0.9";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        ApiFactory.UseRealRateLimits(builder);
        builder.UseSetting("ForwardedHeaders:KnownProxies:0", TrustedProxy);
        builder.UseSetting("ForwardedHeaders:KnownNetworks:0", "10.1.0.0/16");
        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter, TestRemoteIpStartupFilter>());
    }
}

/// <summary>
/// S1.3g hardening: behind a reverse proxy, the client address (rate-limit partition, session and audit IP)
/// and the original scheme are taken from <c>X-Forwarded-*</c> only when the request comes from a configured,
/// trusted proxy, and only from the last hop.
/// </summary>
public sealed class TrustedProxyTests(TrustedProxyApiFactory factory) : IClassFixture<TrustedProxyApiFactory>
{
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    [Theory]
    [InlineData(TrustedProxyApiFactory.TrustedProxy, "203.0.113.10", "203.0.113.10")]
    [InlineData(TrustedProxyApiFactory.TrustedNetworkProxy, "203.0.113.11", "203.0.113.11")]
    [InlineData(TrustedProxyApiFactory.UntrustedProxy, "203.0.113.12", TrustedProxyApiFactory.UntrustedProxy)]
    [InlineData(TrustedProxyApiFactory.TrustedProxy, "198.51.100.66, 203.0.113.13", "203.0.113.13")] // a client-supplied hop is ignored
    public async Task ClientAddress_ComesFromForwardedHeaders_OnlyViaATrustedProxy(string remoteIp, string forwardedFor, string expectedClientIp)
    {
        var email = $"proxy@{Guid.NewGuid():N}.example.com";

        var response = await LoginAsync(email, remoteIp, forwardedFor);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(expectedClientIp, _db.Single(
            $"SELECT ip_address FROM audit.audit_logs WHERE action = 'auth.sign_in_failed' AND metadata->>'email' = '{LearningPlatform.Application.Common.Privacy.EmailMask.Mask(email)}'"));
    }

    [Fact]
    public async Task RateLimit_IsPerClient_BehindATrustedProxy()
    {
        const string clientA = "203.0.113.50";
        const string clientB = "203.0.113.51";

        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync($"a{i}@{Guid.NewGuid():N}.example.com", TrustedProxyApiFactory.TrustedProxy, clientA)).StatusCode);
        }

        await LoginRateLimitTests.AssertRateLimitedAsync(await LoginAsync($"a@{Guid.NewGuid():N}.example.com", TrustedProxyApiFactory.TrustedProxy, clientA));
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync($"b@{Guid.NewGuid():N}.example.com", TrustedProxyApiFactory.TrustedProxy, clientB)).StatusCode);
    }

    /// <summary>TLS ends at the proxy: the Secure antiforgery cookie can be issued only if the forwarded scheme is trusted.</summary>
    [Theory]
    [InlineData(TrustedProxyApiFactory.TrustedProxy, HttpStatusCode.OK)]
    [InlineData(TrustedProxyApiFactory.UntrustedProxy, HttpStatusCode.InternalServerError)]
    public async Task ForwardedHttpsScheme_IsHonoredOnlyFromATrustedProxy(string remoteIp, HttpStatusCode expected)
    {
        using var client = factory.CreateDefaultClient(new Uri("http://localhost")); // plain HTTP between proxy and API
        using var request = new HttpRequestMessage(HttpMethod.Get, TestFrontend.CsrfPath);
        request.Headers.Add(TestRemoteIpStartupFilter.Header, remoteIp);
        request.Headers.Add("X-Forwarded-For", "203.0.113.70");
        request.Headers.Add("X-Forwarded-Proto", "https");

        Assert.Equal(expected, (await client.SendAsync(request)).StatusCode);
    }

    [Theory]
    [InlineData("ForwardedHeaders:KnownProxies:0", "not-an-ip")]
    [InlineData("ForwardedHeaders:KnownNetworks:0", "10.0.0.0/99")]
    public void InvalidTrustedProxyConfiguration_StopsTheHost(string key, string value)
    {
        using var invalid = new ApiFactory().WithWebHostBuilder(builder => builder.UseSetting(key, value));

        var exception = Assert.ThrowsAny<Exception>(() => invalid.CreateClient());

        Assert.Contains(key, exception.ToString(), StringComparison.Ordinal);
    }

    private async Task<HttpResponseMessage> LoginAsync(string email, string remoteIp, string forwardedFor)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/login")
        {
            Content = JsonContent.Create(new LoginRequest(email, "wrong-password-x")),
        };
        request.Headers.Add(TestRemoteIpStartupFilter.Header, remoteIp);
        request.Headers.Add("X-Forwarded-For", forwardedFor);
        return await client.SendAsync(request);
    }
}
