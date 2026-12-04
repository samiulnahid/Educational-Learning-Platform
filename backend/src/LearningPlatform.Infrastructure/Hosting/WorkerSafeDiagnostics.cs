using Hangfire;
using Hangfire.Server;
using Microsoft.Extensions.Logging;
using Npgsql;
using HangfireLog = Hangfire.Logging;

namespace LearningPlatform.Infrastructure.Hosting;

/// <summary>
/// G1 S4b-1 (owner decision D-6; review finding L5): the Worker's exception summary for logs and Hangfire state. It keeps
/// what is actionable and safe (exception types, inner types, a PostgreSQL SQLSTATE, whether Npgsql considers the error
/// transient) and never an exception message: an Npgsql message can carry the server address and port, a PostgreSQL
/// message the database or user name, an application message an email address or a token.
/// </summary>
public static class WorkerExceptionSummary
{
    private const int MaxDepth = 4;

    public static string Describe(Exception exception)
    {
        ArgumentNullException.ThrowIfNull(exception);
        var parts = new List<string>(MaxDepth);
        for (var current = exception; current is not null && parts.Count < MaxDepth; current = current.InnerException)
        {
            parts.Add(current switch
            {
                PostgresException postgres => $"{current.GetType().FullName} [SQLSTATE {postgres.SqlState}]",
                NpgsqlException npgsql => $"{current.GetType().FullName} [transient {(npgsql.IsTransient ? "yes" : "no")}]",
                _ => current.GetType().FullName ?? current.GetType().Name,
            });
        }

        return string.Join(" <- ", parts);
    }
}

/// <summary>
/// Hangfire's log provider for the Worker (review finding L5). Hangfire logs through its own process-wide provider;
/// Hangfire.NetCore's default forwards the raw exception, so a storage error during a database outage would log the
/// Npgsql message (server address and port). This provider forwards every Hangfire message unchanged, at its level and
/// category, but replaces the exception with <see cref="WorkerExceptionSummary"/>.
/// </summary>
internal sealed class SanitizingHangfireLogProvider(ILoggerFactory loggerFactory) : HangfireLog.ILogProvider
{
    public HangfireLog.ILog GetLogger(string name) => new SanitizedLog(loggerFactory.CreateLogger(name));

    private sealed class SanitizedLog(ILogger logger) : HangfireLog.ILog
    {
        public bool Log(HangfireLog.LogLevel logLevel, Func<string>? messageFunc, Exception? exception = null)
        {
            var level = logLevel switch
            {
                HangfireLog.LogLevel.Trace => LogLevel.Trace,
                HangfireLog.LogLevel.Debug => LogLevel.Debug,
                HangfireLog.LogLevel.Info => LogLevel.Information,
                HangfireLog.LogLevel.Warn => LogLevel.Warning,
                HangfireLog.LogLevel.Error => LogLevel.Error,
                HangfireLog.LogLevel.Fatal => LogLevel.Critical,
                _ => LogLevel.Information,
            };

            if (messageFunc is null)
            {
                return logger.IsEnabled(level); // Hangfire's "is this level enabled?" probe
            }

            if (!logger.IsEnabled(level))
            {
                return false;
            }

            var message = messageFunc();
            if (exception is null)
            {
                logger.Log(level, "{HangfireMessage}", message);
            }
            else
            {
                logger.Log(level, "{HangfireMessage} (exception details withheld: {ExceptionSummary})", message, WorkerExceptionSummary.Describe(exception));
            }

            return true;
        }
    }
}

/// <summary>
/// Review finding L5: whatever fails a job (the job body, but also job activation and dependency injection, or a server
/// filter), the exception reaching Hangfire is <see cref="WorkerJobFailedException"/>, carrying only the exception
/// summary. This must happen before Hangfire creates the Failed state: a state filter that replaces a Failed state is too
/// late, because Hangfire also stores the replaced state (its "traversed" states), with the original exception. Hangfire's
/// automatic-retry reason text is built from this exception too. Cancellation at shutdown and Hangfire's own abort signal
/// pass through unchanged (they carry no message of ours), and the dispatch job's own
/// <see cref="OutboxDispatchCycleFailedException"/> is already sanitized.
/// </summary>
internal sealed class SanitizingJobPerformer(IBackgroundJobPerformer inner) : IBackgroundJobPerformer
{
    private const string FixedReason = "An exception occurred during performance of the job.";

    public object? Perform(PerformContext context)
    {
        try
        {
            return inner.Perform(context);
        }
        catch (JobAbortedException)
        {
            throw;
        }
        catch (OperationCanceledException) when (context.CancellationToken.ShutdownToken.IsCancellationRequested)
        {
            throw;
        }
        catch (JobPerformanceException exception)
        {
            throw new JobPerformanceException(FixedReason, Sanitize(exception.InnerException ?? exception));
        }
        catch (Exception exception)
        {
            throw Sanitize(exception);
        }
    }

    private static Exception Sanitize(Exception exception) => exception is OutboxDispatchCycleFailedException or WorkerJobFailedException
        ? exception
        : new WorkerJobFailedException(WorkerExceptionSummary.Describe(exception));
}

/// <summary>A job failed outside the dispatch job's own handling. Its message holds only the exception summary.</summary>
public sealed class WorkerJobFailedException(string summary)
    : Exception($"The job failed ({summary}). Details are withheld; the Worker log records the exception types only.");
