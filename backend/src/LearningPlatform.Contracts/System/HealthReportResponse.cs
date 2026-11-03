namespace LearningPlatform.Contracts.System;

/// <summary>
/// Health of a component or of the whole API.
/// </summary>
public enum HealthState
{
    /// <summary>Working normally.</summary>
    Healthy,

    /// <summary>Working with reduced functionality.</summary>
    Degraded,

    /// <summary>Not working.</summary>
    Unhealthy,
}

/// <summary>
/// Sanitized health report: overall state plus one entry per dependency. It never contains
/// connection details, exception messages or configuration values.
/// </summary>
/// <param name="Status">Worst state of all checks.</param>
/// <param name="TotalDurationMs">Time taken to run all checks, in milliseconds.</param>
/// <param name="Checks">One entry per dependency check (for example <c>postgres</c>, <c>redis</c>).</param>
public sealed record HealthReportResponse(HealthState Status, double TotalDurationMs, IReadOnlyList<HealthCheckResponse> Checks);

/// <summary>
/// Result of a single dependency check.
/// </summary>
/// <param name="Name">Check name.</param>
/// <param name="Status">State reported by the check.</param>
/// <param name="DurationMs">Time taken by the check, in milliseconds.</param>
public sealed record HealthCheckResponse(string Name, HealthState Status, double DurationMs);
