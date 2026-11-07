namespace LearningPlatform.Application.Common.Abstractions;

/// <summary>
/// Where the current operation comes from, for audit records: the HTTP request in the API, nothing
/// in the Worker, the command run in command mode. Never used for authorization decisions.
/// </summary>
public interface IRequestContext
{
    /// <summary>Client IP address, when there is a request.</summary>
    string? IpAddress { get; }

    string? UserAgent { get; }

    /// <summary>The <c>X-Correlation-Id</c> of the request, or the id of a command run.</summary>
    string? CorrelationId { get; }

    /// <summary>W3C trace id of the current activity, when tracing is active.</summary>
    string? TraceId { get; }
}
