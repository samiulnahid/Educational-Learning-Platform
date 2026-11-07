using System.Net;
using LearningPlatform.API.Common.Security.Csrf;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Net.Http.Headers;

namespace LearningPlatform.IntegrationTests.Security;

/// <summary>
/// The anti-forgery tokens use the real Data Protection key ring: persisted in PostgreSQL and
/// encrypted with the certificate (D7). A token issued by one API instance is accepted by another
/// instance sharing that key ring.
/// </summary>
public sealed class CsrfWithDatabaseTests(ContainersApiFactory factory) : IClassFixture<ContainersApiFactory>
{
    [Fact]
    public async Task Token_FromTheDatabaseKeyRing_IsAcceptedByAnotherInstance()
    {
        using var issuer = factory.CreateDefaultClient(TestFrontend.BaseAddress);
        var csrf = await TestFrontend.FetchCsrfAsync(issuer);

        // A second host on the same database = a second API instance with the shared key ring.
        await using var secondInstance = factory.WithWebHostBuilder(_ => { });
        using var other = secondInstance.CreateDefaultClient(TestFrontend.BaseAddress);
        using var forged = new HttpRequestMessage(HttpMethod.Post, "/health/live");
        forged.Headers.Add(HeaderNames.Origin, TestFrontend.Origin);
        forged.Headers.Add(HeaderNames.Cookie, csrf.Cookie);
        forged.Headers.Add(CsrfSetup.HeaderName, csrf.RequestToken + "x");
        using var valid = new HttpRequestMessage(HttpMethod.Post, "/health/live");
        valid.Headers.Add(HeaderNames.Origin, TestFrontend.Origin);
        valid.Headers.Add(HeaderNames.Cookie, csrf.Cookie);
        valid.Headers.Add(CsrfSetup.HeaderName, csrf.RequestToken);

        Assert.Equal(HttpStatusCode.Forbidden, (await other.SendAsync(forged)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await other.SendAsync(valid)).StatusCode);
    }
}
