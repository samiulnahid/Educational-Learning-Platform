using Hangfire;
using Hangfire.Client;
using Hangfire.States;
using LearningPlatform.Infrastructure.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NetArchTest.Rules;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// G1 S4b-1, Option A (owner decision of 2026-12-04): the API ships the Hangfire assemblies (Infrastructure references
/// them) but uses none of them. Hangfire code lives only in <c>LearningPlatform.Infrastructure.Hosting</c>, the Worker's
/// composition; the API has no Hangfire type, no Hangfire service and no Hangfire hosted service; there is no dashboard
/// and no Hangfire.AspNetCore. These tests prove code and DI isolation only. Database isolation additionally requires the
/// deployed API to connect as lp_api (no USAGE on hangfire, tested in HangfireInstallerTests) or a similar identity; no
/// configuration does that yet (a Deployment Readiness / G1-6 prerequisite).
/// </summary>
public sealed class HangfireBoundaryTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static readonly System.Reflection.Assembly Api = typeof(Program).Assembly;
    private static readonly System.Reflection.Assembly Infrastructure = typeof(WorkerHost).Assembly;

    [Fact]
    public void TheApiAssembly_HasNoHangfireDependency()
    {
        var result = Types.InAssembly(Api).ShouldNot().HaveDependencyOn("Hangfire").GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
        Assert.DoesNotContain(Api.GetReferencedAssemblies(), name => name.Name!.StartsWith("Hangfire", StringComparison.Ordinal));
    }

    [Fact]
    public void InInfrastructure_OnlyTheWorkersHostingNamespaceUsesHangfire()
    {
        var result = Types.InAssembly(Infrastructure)
            .That().HaveDependencyOn("Hangfire")
            .Should().ResideInNamespace("LearningPlatform.Infrastructure.Hosting")
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
        Assert.NotEmpty(Types.InAssembly(Infrastructure).That().HaveDependencyOn("Hangfire").GetTypes()); // the rule is not vacuous
    }

    [Fact]
    public void NoDashboardAndNoHangfireAspNetCore_Anywhere()
    {
        var result = Types.InAssemblies([Api, Infrastructure])
            .ShouldNot().HaveDependencyOnAny("Hangfire.Dashboard", "Hangfire.AspNetCore", "Hangfire.DashboardOptions")
            .GetResult();

        Assert.True(result.IsSuccessful, string.Join(", ", result.FailingTypeNames ?? []));
        Assert.DoesNotContain(AppDomain.CurrentDomain.GetAssemblies(), assembly => assembly.GetName().Name == "Hangfire.AspNetCore");
        Assert.DoesNotContain(
            Infrastructure.GetReferencedAssemblies(), name => name.Name is "Hangfire.AspNetCore");
    }

    [Fact]
    public void TheApi_RegistersNoHangfireService_AndNoHangfireHostedService()
    {
        IReadOnlyList<ServiceDescriptor> registrations = [];
        using var api = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => registrations = [.. services]));
        _ = api.Services; // builds the API host, which captures its final service collection

        Assert.NotEmpty(registrations);
        Assert.DoesNotContain(registrations, descriptor => IsHangfire(descriptor.ServiceType) || IsHangfire(descriptor.ImplementationType)
            || (descriptor.IsKeyedService ? IsHangfire(descriptor.KeyedImplementationType) : false)
            || (descriptor.ImplementationInstance is { } instance && IsHangfire(instance.GetType())));

        var isService = api.Services.GetRequiredService<IServiceProviderIsService>();
        foreach (var type in new[]
        {
            typeof(JobStorage), typeof(IBackgroundJobClient), typeof(IRecurringJobManager), typeof(IGlobalConfiguration),
            typeof(JobActivator), typeof(IBackgroundJobFactory), typeof(IBackgroundJobStateChanger), typeof(OutboxDispatchJob),
        })
        {
            Assert.False(isService.IsService(type), $"{type.Name} is registered in the API");
        }

        var hosted = api.Services.GetServices<IHostedService>().Select(service => service.GetType()).ToList();
        Assert.NotEmpty(hosted);
        Assert.DoesNotContain(hosted, IsHangfire);
        Assert.DoesNotContain(hosted, type => type.Name is "HangfireSchemaStartupGate" or "RecurringJobRegistration");
    }

    private static bool IsHangfire(Type? type) =>
        type is not null && (type.Assembly.GetName().Name!.StartsWith("Hangfire", StringComparison.Ordinal)
                             || type.Namespace?.StartsWith("Hangfire", StringComparison.Ordinal) == true
                             || type == typeof(OutboxDispatchJob));
}
