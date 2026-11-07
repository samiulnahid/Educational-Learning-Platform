using System.Diagnostics;
using LearningPlatform.Application.Common.Abstractions;

namespace LearningPlatform.Worker.Common;

/// <summary>
/// <see cref="IRequestContext"/> for background jobs: there is no client, so only the trace id of
/// the current activity is known.
/// </summary>
public sealed class SystemRequestContext : IRequestContext
{
    public string? IpAddress => null;

    public string? UserAgent => null;

    public string? CorrelationId => null;

    public string? TraceId => Activity.Current?.TraceId.ToString();
}
