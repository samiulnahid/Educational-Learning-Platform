using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Asp.Versioning;
using FluentValidation;
using LearningPlatform.API.Common;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// Request model with a registered validator (registered only in <see cref="ValidationApiFactory"/>).
/// </summary>
public sealed record ProbeRequest(string? Name, int Age);

/// <summary>
/// Request model without a validator: the filter must leave it alone.
/// </summary>
public sealed record UnvalidatedProbeRequest(string? Name);

public sealed class ProbeRequestValidator : AbstractValidator<ProbeRequest>
{
    public ProbeRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Name is required.");
        RuleFor(x => x.Age).InclusiveBetween(5, 20).WithMessage("Age must be between 5 and 20.");
    }
}

/// <summary>
/// Test-only endpoints that exercise the global FluentValidation action filter.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/test-validation")]
[AllowAnonymous]
public sealed class ValidationProbeController : ApiControllerBase
{
    [HttpPost("validated")]
    public ActionResult<ProbeRequest> Validated(ProbeRequest request) => Ok(request);

    [HttpPost("unvalidated")]
    public ActionResult<UnvalidatedProbeRequest> Unvalidated(UnvalidatedProbeRequest request) => Ok(request);

    /// <summary>An expected failure returned by a controller (<c>Result</c> error → <c>LocalizedProblem</c>).</summary>
    /// <summary>An unexpected failure: the exception handler's 500 (which clears the response's headers first).</summary>
    [HttpGet("unexpected-failure")]
    public IActionResult UnexpectedFailure() => throw new InvalidOperationException("probe internals: secret-ish detail");

    [HttpGet("result-error")]
    public IActionResult ResultError() =>
        LocalizedProblem(LearningPlatform.Application.Common.Results.Error.NotFound("probe.not_found", "Probe not found."));
}

public sealed class ValidationApiFactory : ApiFactory
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureTestServices(services =>
        {
            services.AddControllers().AddApplicationPart(typeof(ValidationProbeController).Assembly);
            services.AddScoped<IValidator<ProbeRequest>, ProbeRequestValidator>();
        });
    }
}

public sealed class ValidationTests(ValidationApiFactory factory) : IClassFixture<ValidationApiFactory>
{
    [Fact]
    public async Task Post_ValidRequest_ReachesAction()
    {
        using var client = factory.CreateBrowserClient();

        var response = await client.PostAsJsonAsync("/api/v1/test-validation/validated", new ProbeRequest("Rafi", 12));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var echoed = await response.Content.ReadFromJsonAsync<ProbeRequest>();
        Assert.Equal(new ProbeRequest("Rafi", 12), echoed);
    }

    [Fact]
    public async Task Post_InvalidRequest_ReturnsStandardValidationProblem()
    {
        using var client = factory.CreateBrowserClient();

        var response = await client.PostAsJsonAsync("/api/v1/test-validation/validated", new ProbeRequest("", 40));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = body.RootElement;
        Assert.Equal("validation.failed", root.GetProperty("code").GetString());
        Assert.Equal(400, root.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrEmpty(root.GetProperty("traceId").GetString()));
        Assert.False(string.IsNullOrEmpty(root.GetProperty("correlationId").GetString()));
        var errors = root.GetProperty("errors");
        Assert.Equal("Name is required.", errors.GetProperty("name")[0].GetString());
        Assert.Equal("Age must be between 5 and 20.", errors.GetProperty("age")[0].GetString());
    }

    [Fact]
    public async Task Post_ModelWithoutValidator_IsNotValidated()
    {
        using var client = factory.CreateBrowserClient();

        var response = await client.PostAsJsonAsync("/api/v1/test-validation/unvalidated", new UnvalidatedProbeRequest(""));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // ---- S1.8: every error is RFC 9457 application/problem+json, without parser internals ----

    [Theory]
    [InlineData("{ not json")]
    [InlineData("{\"name\": \"Rafi\", \"age\": \"twelve\"}")]
    [InlineData("[1, 2, 3]")]
    [InlineData("")]
    public async Task Post_UnreadableBody_IsAProblemJsonValidationError_WithoutParserDetails(string json)
    {
        using var client = factory.CreateBrowserClient();
        using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        var response = await client.PostAsync("/api/v1/test-validation/validated", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var text = await response.Content.ReadAsStringAsync();
        using var body = JsonDocument.Parse(text);
        Assert.Equal("validation.failed", body.RootElement.GetProperty("code").GetString());
        Assert.Equal(400, body.RootElement.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrEmpty(body.RootElement.GetProperty("traceId").GetString()));
        // No System.Text.Json internals (exception messages, byte positions, CLR types) reach the client.
        foreach (var internals in new[] { "LineNumber", "BytePositionInLine", "System.", "JsonException", "invalid start", "could not be converted" })
        {
            Assert.DoesNotContain(internals, text, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task ControllerResultErrors_AreProblemJson_WhileSuccessStaysJson()
    {
        using var client = factory.CreateBrowserClient();

        var error = await client.GetAsync("/api/v1/test-validation/result-error");
        Assert.Equal(HttpStatusCode.NotFound, error.StatusCode);
        Assert.Equal("application/problem+json", error.Content.Headers.ContentType?.MediaType);
        using (var body = JsonDocument.Parse(await error.Content.ReadAsStringAsync()))
        {
            Assert.Equal("probe.not_found", body.RootElement.GetProperty("code").GetString());
        }

        var ok = await client.PostAsJsonAsync("/api/v1/test-validation/validated", new ProbeRequest("Rafi", 12));
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("application/json", ok.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Post_MalformedJson_ReturnsValidationProblemFromModelBinding()
    {
        using var client = factory.CreateBrowserClient();
        using var content = new StringContent("{ not json", System.Text.Encoding.UTF8, "application/json");

        var response = await client.PostAsync("/api/v1/test-validation/validated", content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var body = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("validation.failed", body.RootElement.GetProperty("code").GetString());
    }
}
