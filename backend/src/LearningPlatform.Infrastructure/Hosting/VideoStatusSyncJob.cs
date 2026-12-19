using System.Diagnostics;
using Hangfire;
using LearningPlatform.Application.Content.Videos.StatusSync;
using LearningPlatform.Infrastructure.Video;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LearningPlatform.Infrastructure.Hosting;

/// <summary>
/// The minute video status synchronization (L3.2a B2, <see cref="WorkerHangfire.VideoStatusSyncJobId"/>): one run of
/// <see cref="SyncVideoStatusesHandler"/> (at most 10 videos within 40 seconds). It is registered only when
/// <c>Video:Provider</c> is Cloudflare Stream (owner decision D1), and it checks that again before every run, so a
/// Development or unconfigured Worker never polls: the fake provider lives in each process's memory and would answer
/// every video of the API as Missing. The database claims and leases make overlapping or interrupted runs safe, so
/// Hangfire never retries (<c>Attempts = 0</c>): the next minute's run continues.
/// <para>
/// Each run has its own activity (its trace id) and a new correlation id (D4); both go into the audit rows of the
/// changes and the log scope. Diagnostics as for the other jobs (D-6): counts and fixed categories only, never a video
/// id, provider id, address or response; a failure is logged as its sanitized summary only and replaced by
/// <see cref="WorkerJobFailedException"/>; a cancellation during shutdown becomes a fresh
/// <see cref="OperationCanceledException"/>. The mass-Missing safeguard (D2) logs a critical event.
/// </para>
/// </summary>
public sealed class VideoStatusSyncJob(SyncVideoStatusesHandler handler, IOptions<VideoOptions> video, ILogger<VideoStatusSyncJob> logger)
{
    /// <summary>The activity each run starts (its trace id goes into the audit rows).</summary>
    public const string ActivityName = "LearningPlatform.Worker.VideoStatusSync";

    /// <summary>D1: whether the configured provider may be polled (Cloudflare Stream only).</summary>
    public static bool IsEnabled(VideoOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.Provider == VideoOptions.CloudflareStreamProvider;
    }

    [AutomaticRetry(Attempts = 0)]
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!IsEnabled(video.Value))
        {
            logger.LogWarning("Video status synchronization skipped: the video provider is not Cloudflare Stream.");
            return;
        }

        using var activity = new Activity(ActivityName).SetIdFormat(ActivityIdFormat.W3C).Start();
        var run = new VideoStatusSyncRun(Guid.NewGuid().ToString("N"), activity.TraceId.ToHexString());
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = run.CorrelationId });
        try
        {
            var result = await handler.RunOnceAsync(run, cancellationToken);
            if (result.MassMissing)
            {
                logger.LogCritical(
                    "Video status synchronization set aside {MissingReports} Missing reports of {Answered} answers (mass-Missing safeguard): no video was failed as Missing. Check the Worker's video provider account and credential.",
                    result.MissingSuppressed, result.Answered);
            }

            if (result.Stop == VideoStatusSyncStop.ProviderFailure)
            {
                logger.LogWarning(
                    "Video status synchronization stopped at a provider failure ({Failure}); {Unpolled} claimed videos recover through their lease.",
                    result.Failure, result.Unpolled);
            }

            logger.LogInformation(
                "Video status synchronization ended ({Stop}): claimed {Claimed}, answered {Answered}, changed {Changed}, unchanged {Unchanged}, lost claims {LostClaims}, unpolled {Unpolled}.",
                result.Stop, result.Claimed, result.Answered, result.Changed, result.Unchanged, result.LostClaims, result.Unpolled);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception exception)
        {
            var summary = WorkerExceptionSummary.Describe(exception);
            logger.LogError("The video status synchronization failed ({ExceptionType}); its claims recover through their leases.", summary);
            throw new WorkerJobFailedException(summary);
        }
    }
}
