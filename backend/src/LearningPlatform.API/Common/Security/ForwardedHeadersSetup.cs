using System.Net;
using Microsoft.AspNetCore.HttpOverrides;

namespace LearningPlatform.API.Common.Security;

/// <summary>
/// Trusted reverse proxies (section <c>ForwardedHeaders</c>, S1.3g). TLS terminates at the proxy, so the
/// API learns the client address and the original scheme from <c>X-Forwarded-For</c> /
/// <c>X-Forwarded-Proto</c>, but only when the request comes from a trusted proxy. The client address is
/// the rate-limit partition and is stored with sessions and audit events; the scheme decides whether the
/// <c>Secure</c> antiforgery cookie can be issued.
/// <list type="bullet">
/// <item>Default: only loopback proxies are trusted (ASP.NET Core's default).</item>
/// <item><c>ForwardedHeaders:KnownProxies</c> (IP addresses) and <c>ForwardedHeaders:KnownNetworks</c>
/// (CIDR, e.g. <c>10.0.0.0/8</c>) add the deployment's proxies. Invalid entries stop the host at startup.</item>
/// <item>Only the last hop is used (<c>ForwardLimit = 1</c>), so a client cannot spoof its address by
/// sending its own <c>X-Forwarded-For</c> through the proxy.</item>
/// </list>
/// </summary>
public static class ForwardedHeadersSetup
{
    public const string SectionName = "ForwardedHeaders";

    public static IServiceCollection AddTrustedProxies(this IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(SectionName);
        var proxies = Parse<IPAddress>(
            section.GetSection("KnownProxies"),
            "KnownProxies",
            (string value, out IPAddress result) => IPAddress.TryParse(value, out result!));
        var networks = Parse<System.Net.IPNetwork>(section.GetSection("KnownNetworks"), "KnownNetworks", System.Net.IPNetwork.TryParse);

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = 1;
            foreach (var proxy in proxies)
            {
                options.KnownProxies.Add(proxy);
            }

            foreach (var network in networks)
            {
                options.KnownIPNetworks.Add(network);
            }
        });

        return services;
    }

    private delegate bool TryParser<T>(string value, out T result);

    private static List<T> Parse<T>(IConfigurationSection section, string name, TryParser<T> tryParse)
    {
        var values = new List<T>();
        foreach (var child in section.GetChildren())
        {
            if (string.IsNullOrWhiteSpace(child.Value))
            {
                continue;
            }

            if (!tryParse(child.Value.Trim(), out var value))
            {
                throw new InvalidOperationException(
                    $"{SectionName}:{name}:{child.Key} is not a valid {(name == "KnownProxies" ? "IP address" : "CIDR network (e.g. 10.0.0.0/8)")}.");
            }

            values.Add(value);
        }

        return values;
    }
}
