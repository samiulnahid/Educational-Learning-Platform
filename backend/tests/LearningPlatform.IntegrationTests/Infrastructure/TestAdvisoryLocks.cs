namespace LearningPlatform.IntegrationTests.Infrastructure;

/// <summary>
/// M1 (D2): the API's role and class locks are transaction-scoped advisory locks. Tests that hold one (to make an API
/// request wait) write the statement out here, independently of the production code: if the API derived a different key,
/// it would not wait for the test's lock and the waiting assertions would fail. The scope literal stays in the statement
/// text, so a waiting API backend is still found in <c>pg_stat_activity</c> by "academic.classes" or "identity.roles".
/// </summary>
internal static class TestAdvisoryLocks
{
    public static string Class(Guid classId) => Lock("academic.classes", classId);

    public static string Role(Guid roleId) => Lock("identity.roles", roleId);

    /// <summary>The key of a lock, as a bigint expression (for <c>pg_locks</c> checks).</summary>
    public static string Key(string scope, Guid id) => $"hashtextextended('{scope}:{id:D}', 0)";

    private static string Lock(string scope, Guid id) => $"SELECT pg_advisory_xact_lock({Key(scope, id)})";
}
