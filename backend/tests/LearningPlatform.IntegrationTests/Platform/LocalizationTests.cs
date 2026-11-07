using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Asp.Versioning;
using FluentValidation;
using LearningPlatform.API.Common;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Contracts.Platform;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// Request model whose validator uses FluentValidation's built-in (localized) messages.
/// </summary>
public sealed record LocalizedProbeRequest(string? Name);

public sealed class LocalizedProbeRequestValidator : AbstractValidator<LocalizedProbeRequest>
{
    public LocalizedProbeRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty();
    }
}

/// <summary>
/// Test-only endpoints for localized error responses and NFC normalization.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/test-localization")]
[AllowAnonymous]
public sealed class LocalizationProbeController : ApiControllerBase
{
    [HttpPost("validated")]
    public ActionResult<LocalizedProbeRequest> Validated(LocalizedProbeRequest request) => Ok(request);

    [HttpGet("explicit-error")]
    public ObjectResult ExplicitError() =>
        Problem(Error.NotFound("resource.not_found", "Chapter 7 was not found."));

    [HttpGet("unhandled")]
    public IActionResult Unhandled() =>
        throw new InvalidOperationException("Sensitive internal detail: connection to db-host-17 failed.");
}

public sealed class LocalizationApiFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.AddControllers().AddApplicationPart(typeof(LocalizationProbeController).Assembly);
            services.AddScoped<IValidator<LocalizedProbeRequest>, LocalizedProbeRequestValidator>();
        });
    }
}

/// <summary>
/// The database is unreachable here, so the platform default comes from configuration
/// (<c>Localization:DefaultLanguage = bn</c> in appsettings.json).
/// </summary>
public sealed class LocalizationTests(LocalizationApiFactory factory) : IClassFixture<LocalizationApiFactory>
{
    private const string BanglaNotFoundTitle = "খুঁজে পাওয়া যায়নি";

    [Fact]
    public async Task GetLocalization_WhenDatabaseUnavailable_ReturnsConfiguredDefaultAndSupportedLanguages()
    {
        using var client = factory.CreateBrowserClient();

        var settings = await client.GetFromJsonAsync<LocalizationSettingsResponse>("/api/v1/localization");

        Assert.NotNull(settings);
        Assert.Equal("bn", settings.DefaultLanguage);
        Assert.Equal(["bn", "en"], settings.Languages.Select(l => l.Code));
        Assert.Equal("বাংলা", settings.Languages[0].NativeName);
    }

    [Theory]
    [InlineData("en", "en", "Not Found")]
    [InlineData("en-US,en;q=0.9", "en", "Not Found")]
    [InlineData("bn", "bn", BanglaNotFoundTitle)]
    [InlineData("bn-BD", "bn", BanglaNotFoundTitle)]
    [InlineData("fr-FR, de;q=0.8", "bn", BanglaNotFoundTitle)]
    [InlineData(null, "bn", BanglaNotFoundTitle)]
    public async Task NotFound_UsesRequestLanguage_AndKeepsCode(string? acceptLanguage, string expectedLanguage, string expectedTitle)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/does-not-exist");
        if (acceptLanguage is not null)
        {
            request.Headers.TryAddWithoutValidation("Accept-Language", acceptLanguage);
        }

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(expectedLanguage, response.Content.Headers.ContentLanguage.Single());
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(expectedTitle, body.RootElement.GetProperty("title").GetString());
        Assert.Equal("resource.not_found", body.RootElement.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("en", "Validation failed", "One or more fields are invalid.")]
    [InlineData("bn", "যাচাইকরণ ব্যর্থ হয়েছে", "এক বা একাধিক ঘরের তথ্য সঠিক নয়।")]
    public async Task ValidationFailure_IsLocalized_IncludingFluentValidationMessages(string language, string title, string detail)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/test-localization/validated")
        {
            Content = JsonContent.Create(new LocalizedProbeRequest("")),
        };
        request.Headers.Add("Accept-Language", language);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(title, body.RootElement.GetProperty("title").GetString());
        Assert.Equal(detail, body.RootElement.GetProperty("detail").GetString());
        Assert.Equal("validation.failed", body.RootElement.GetProperty("code").GetString());
        var message = body.RootElement.GetProperty("errors").GetProperty("name")[0].GetString()!;
        if (language == "bn")
        {
            Assert.Matches(@"\p{IsBengali}", message);
        }
        else
        {
            Assert.Contains("must not be empty", message);
        }
    }

    [Fact]
    public async Task MalformedJson_FrameworkValidationTitle_IsLocalized()
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/v1/test-localization/validated")
        {
            Content = new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("Accept-Language", "bn");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("এক বা একাধিক যাচাইকরণ ত্রুটি হয়েছে।", body.RootElement.GetProperty("title").GetString());
        Assert.Equal("validation.failed", body.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task ExplicitErrorMessage_IsNotReplaced()
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/test-localization/explicit-error");
        request.Headers.Add("Accept-Language", "bn");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Chapter 7 was not found.", body.RootElement.GetProperty("title").GetString());
        Assert.Equal("resource.not_found", body.RootElement.GetProperty("code").GetString());
    }

    [Theory]
    [InlineData("en", "An unexpected error occurred")]
    [InlineData("bn", "একটি অপ্রত্যাশিত ত্রুটি ঘটেছে")]
    public async Task UnhandledException_IsLocalized_AndLeaksNoInternals(string language, string title)
    {
        using var client = factory.CreateBrowserClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/test-localization/unhandled");
        request.Headers.Add("Accept-Language", language);

        var response = await client.SendAsync(request);
        var json = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        using var body = JsonDocument.Parse(json);
        Assert.Equal(title, body.RootElement.GetProperty("title").GetString());
        Assert.Equal("server.error", body.RootElement.GetProperty("code").GetString());
        Assert.DoesNotContain("db-host-17", json);
        Assert.DoesNotContain("Sensitive", json);
    }

    [Fact]
    public async Task JsonStrings_AreNormalizedToNfc()
    {
        using var client = factory.CreateBrowserClient();
        // "é" as e + combining acute, and Bangla "ো" as ে + া (both decomposed).
        var decomposed = "Résumé কো";

        var response = await client.PostAsJsonAsync("/api/v1/test-localization/validated", new LocalizedProbeRequest(decomposed));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var echoed = await response.Content.ReadFromJsonAsync<LocalizedProbeRequest>();
        Assert.Equal("Résumé কো", echoed!.Name);
    }
}
