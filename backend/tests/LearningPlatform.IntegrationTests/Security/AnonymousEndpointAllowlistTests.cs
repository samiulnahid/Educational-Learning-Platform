using System.Net;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>
/// Secure by default (security-zone §7, D-11, D-12): exactly the endpoints on the approved list are
/// anonymous, and every other endpoint of the real API rejects anonymous callers. Adding an anonymous
/// endpoint therefore requires updating this list on purpose.
/// </summary>
public sealed class AnonymousEndpointAllowlistTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    /// <summary>"METHODS route" of every approved anonymous endpoint. Health checks accept any method.</summary>
    private static readonly string[] Allowlist =
    [
        "* health/live",
        "* health/ready",
        "GET api/v{version:apiVersion}/auth/csrf",
        // S2.5-3: no session exists before the second factor; these accept only the purpose-bound lp_2fa challenge.
        "POST api/v{version:apiVersion}/auth/2fa/verify",
        "POST api/v{version:apiVersion}/me/2fa/enable",
        "POST api/v{version:apiVersion}/me/2fa/setup",
        "POST api/v{version:apiVersion}/auth/accept-invitation",
        "POST api/v{version:apiVersion}/auth/forgot-password",
        "POST api/v{version:apiVersion}/auth/login",
        "POST api/v{version:apiVersion}/auth/logout",
        "POST api/v{version:apiVersion}/auth/refresh",
        "POST api/v{version:apiVersion}/auth/reset-password",
        "GET api/v{version:apiVersion}/localization",
        "GET api/v{version:apiVersion}/system/health",
        "GET api/v{version:apiVersion}/system/info",
    ];

    [Fact]
    public void AnonymousEndpoints_AreExactlyTheApprovedList()
    {
        var anonymous = Endpoints()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
            .Select(Describe)
            .Order(StringComparer.Ordinal);

        Assert.Equal(Allowlist.Order(StringComparer.Ordinal), anonymous);
    }

    [Fact]
    public async Task EveryOtherEndpoint_RejectsAnonymousCallers()
    {
        using var client = factory.CreateClient();
        var protectedEndpoints = Endpoints()
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
            .ToList();

        foreach (var endpoint in protectedEndpoints)
        {
            foreach (var method in Methods(endpoint))
            {
                using var request = new HttpRequestMessage(new HttpMethod(method), "/" + FillRoute(endpoint.RoutePattern.RawText!));
                // An allowed origin passes the CSRF origin check, so the authorization result is what is observed.
                request.Headers.Add("Origin", TestFrontend.Origin);
                var response = await client.SendAsync(request);
                Assert.True(
                    response.StatusCode == HttpStatusCode.Unauthorized,
                    $"{method} {endpoint.RoutePattern.RawText} answered {response.StatusCode} without a session");
            }
        }
    }

    private List<RouteEndpoint> Endpoints()
    {
        using var _ = factory.CreateClient(); // starts the host, so every endpoint is mapped
        return factory.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>().ToList();
    }

    private static string Describe(RouteEndpoint endpoint) =>
        $"{string.Join(',', Methods(endpoint))} {endpoint.RoutePattern.RawText!.TrimStart('/')}";

    private static IReadOnlyList<string> Methods(RouteEndpoint endpoint) =>
        endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods is { Count: > 0 } methods
            ? methods.Order(StringComparer.Ordinal).ToList()
            : ["*"];

    // A route value of the right type, so the request reaches the endpoint: an integer for `:int` (L6.1's answer
    // position), 64 hex digits for `:length(64)` (the fake video upload token, L3.1/L3.2a), the first alternative of a
    // `:regex(^(a|b)$)` (L9a's bookmark kind), a GUID for everything else.
    private static string FillRoute(string pattern) =>
        System.Text.RegularExpressions.Regex.Replace(
            pattern.TrimStart('/').Replace("{version:apiVersion}", "1", StringComparison.Ordinal),
            "\\{[^}]+\\}",
            match => match.Value switch
            {
                var value when value.EndsWith(":int}", StringComparison.Ordinal) => "1",
                var value when value.EndsWith(":length(64)}", StringComparison.Ordinal) => new string('a', 64),
                var value when System.Text.RegularExpressions.Regex.Match(value, ":regex\\(\\^\\(([^|)]+)") is { Success: true } alternative =>
                    alternative.Groups[1].Value,
                _ => Guid.NewGuid().ToString(),
            });
}
