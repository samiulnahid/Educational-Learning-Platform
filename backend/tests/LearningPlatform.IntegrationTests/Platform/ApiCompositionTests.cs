using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// Regression (found in S1.4d): in Development the host validates every registration and its scopes when it
/// starts, but the test hosts run as <c>Testing</c>, where it does not. A singleton that depended on a scoped
/// service (the email rate limiters on Identity's <c>ILookupNormalizer</c>) passed every test and stopped the
/// API from starting in Development. This builds the API with the same validation; no database is contacted.
/// </summary>
public sealed class ApiCompositionTests
{
    [Fact]
    public void ApiServices_AreValid_WithScopeAndBuildValidation()
    {
        using var factory = new ApiFactory().WithWebHostBuilder(builder =>
            builder.UseDefaultServiceProvider(options =>
            {
                options.ValidateScopes = true;
                options.ValidateOnBuild = true;
            }));

        using var client = factory.CreateClient();

        Assert.NotNull(factory.Services.GetRequiredService<LearningPlatform.API.Common.RateLimiting.LoginEmailRateLimiter>());
        Assert.NotNull(factory.Services.GetRequiredService<LearningPlatform.API.Common.RateLimiting.ForgotPasswordEmailRateLimiter>());
    }
}
