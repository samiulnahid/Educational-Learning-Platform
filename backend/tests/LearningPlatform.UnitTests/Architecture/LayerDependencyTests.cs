using System.Reflection;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Common;
using NetArchTest.Rules;

namespace LearningPlatform.UnitTests.Architecture;

/// <summary>
/// Enforces the Clean Architecture dependency rules documented in docs/architecture/backend-architecture.md §4.
/// </summary>
public sealed class LayerDependencyTests
{
    private const string DomainNamespace = "LearningPlatform.Domain";
    private const string ApplicationNamespace = "LearningPlatform.Application";
    private const string ContractsNamespace = "LearningPlatform.Contracts";
    private const string InfrastructureNamespace = "LearningPlatform.Infrastructure";
    private const string ApiNamespace = "LearningPlatform.API";
    private const string WorkerNamespace = "LearningPlatform.Worker";

    private static readonly Assembly DomainAssembly = typeof(Entity).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(global::LearningPlatform.Application.DependencyInjection).Assembly;
    private static readonly Assembly ContractsAssembly = typeof(PagedResponse<>).Assembly;

    [Fact]
    public void Domain_DoesNotDependOnOtherLayersOrFrameworks()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                ApplicationNamespace,
                ContractsNamespace,
                InfrastructureNamespace,
                ApiNamespace,
                WorkerNamespace,
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore",
                "Npgsql",
                "Hangfire")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Application_DoesNotDependOnInfrastructureOrHosts()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                InfrastructureNamespace,
                ApiNamespace,
                WorkerNamespace,
                "Microsoft.AspNetCore",
                "Npgsql",
                "Hangfire") // G1 S4b-1: Hangfire stays in Infrastructure.Hosting (the Worker's composition)
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Fact]
    public void Contracts_DependOnNothingInTheSolution()
    {
        var result = Types.InAssembly(ContractsAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                DomainNamespace,
                ApplicationNamespace,
                InfrastructureNamespace,
                ApiNamespace,
                WorkerNamespace,
                "Hangfire")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    /// <summary>
    /// security-zone §4: ASP.NET Core Identity stays in Infrastructure. Domain, Application and the
    /// API contracts work through purpose-built interfaces and never see Identity types.
    /// </summary>
    [Fact]
    public void DomainApplicationAndContracts_DoNotDependOnAspNetCoreIdentity()
    {
        var result = Types.InAssemblies([DomainAssembly, ApplicationAssembly, ContractsAssembly])
            .ShouldNot()
            .HaveDependencyOnAny("Microsoft.AspNetCore.Identity", "Microsoft.Extensions.Identity")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    /// <summary>Tokens are an API concern (S1.3): only the API project knows JWT and the authentication handlers.</summary>
    [Fact]
    public void DomainApplicationAndContracts_DoNotDependOnTokenOrAuthenticationLibraries()
    {
        var result = Types.InAssemblies([DomainAssembly, ApplicationAssembly, ContractsAssembly])
            .ShouldNot()
            .HaveDependencyOnAny("Microsoft.IdentityModel", "System.IdentityModel", "Microsoft.AspNetCore.Authentication")
            .GetResult();

        Assert.True(result.IsSuccessful, Describe(result));
    }

    [Theory]
    [InlineData(typeof(Entity))]
    [InlineData(typeof(PagedResponse<>))]
    public void DomainAndContracts_ReferenceNoSolutionAssemblies(Type marker)
    {
        var references = marker.Assembly.GetReferencedAssemblies()
            .Where(a => a.Name?.StartsWith("LearningPlatform.", StringComparison.Ordinal) == true)
            .Select(a => a.Name)
            .ToList();

        Assert.Empty(references);
    }

    private static string Describe(TestResult result) =>
        result.IsSuccessful
            ? string.Empty
            : "Violating types: " + string.Join(", ", result.FailingTypeNames ?? []);
}
