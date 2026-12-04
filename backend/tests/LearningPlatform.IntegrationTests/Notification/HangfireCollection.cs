namespace LearningPlatform.IntegrationTests.Notification;

/// <summary>
/// Every G1 S4b-1 test that starts a Worker host with Hangfire, or calls Hangfire directly. Hangfire keeps process-wide
/// state (its log provider, <c>JobStorage.Current</c>, <c>JobActivator.Current</c>), so these tests run one at a time and
/// never in parallel with each other (S4b-0 finding R-3). Production runs one Worker host per process.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class HangfireCollection
{
    public const string Name = "Hangfire (G1 S4b-1)";
}
