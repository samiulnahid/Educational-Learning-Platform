using LearningPlatform.Application;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Infrastructure;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace LearningPlatform.IntegrationTests.Platform;

/// <summary>
/// Regression (found in S1.3e): the Worker registers the shared Application and Infrastructure services
/// and, in Development, validates every registration when it starts. A use case that needs a service only
/// the API registers (S1.3d's <c>AuthenticationSettings</c>) made the Worker fail to start. This builds the
/// Worker's composition (Worker/Program.cs) with the same validation; no database is contacted.
/// </summary>
public sealed class WorkerCompositionTests
{
    [Theory]
    [InlineData("Development", "http://localhost:15300")]
    [InlineData("Production", "https://www.example.com")]
    public void WorkerServices_CanAllBeConstructed(string environment, string frontendBaseUrl)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Postgres"] = ApiFactory.UnreachablePostgres,
                ["ConnectionStrings:Redis"] = ApiFactory.UnreachableRedis,
                ["Localization:DefaultLanguage"] = "bn",
                ["DataProtection:Certificate:Path"] = TestCertificates.Shared.Path,
                ["DataProtection:Certificate:Password"] = TestCertificates.Shared.Password,
                ["Frontend:BaseUrl"] = frontendBaseUrl,
            })
            .Build();

        var services = new ServiceCollection()
            .AddLogging()
            .AddApplication()
            .AddInfrastructure(configuration)
            .AddScoped<ICurrentUser, WorkerLikeUser>()
            .AddSingleton<IRequestContext, WorkerLikeRequest>()
            .AddSingleton<ICurrentUserProfile, WorkerLikeProfile>()
            .AddSingleton<IHostEnvironment>(new TestHostEnvironment(environment));

        using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.NotNull(provider);

        // S1.4c: the account-token and email services resolve in the Worker too (validated options included).
        using var scope = provider.CreateScope();
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IAccountTokenStore>());
        Assert.NotNull(scope.ServiceProvider.GetRequiredService<IAccountEmails>());
        Assert.False(scope.ServiceProvider.GetRequiredService<IEmailSender>().CanDeliver);
    }

    private sealed class WorkerLikeUser : ICurrentUser
    {
        public Guid? UserId => null;

        public Guid? SessionId => null;

        public string? Role => null;

        public bool IsAuthenticated => false;
    }

    private sealed class WorkerLikeProfile : ICurrentUserProfile
    {
        public CurrentUserProfile? Profile => null;
    }

    private sealed class WorkerLikeRequest : IRequestContext
    {
        public string? IpAddress => null;

        public string? UserAgent => null;

        public string? CorrelationId => null;

        public string? TraceId => null;
    }
}
