using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;

namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// The <see cref="IHostEnvironment"/> a real host provides, for compositions built from a plain
/// <c>ServiceCollection</c> (the startup validators of S1.4c depend on the environment name).
/// </summary>
public sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
{
    public string EnvironmentName { get; set; } = environmentName;

    public string ApplicationName { get; set; } = "LearningPlatform.Tests";

    public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
