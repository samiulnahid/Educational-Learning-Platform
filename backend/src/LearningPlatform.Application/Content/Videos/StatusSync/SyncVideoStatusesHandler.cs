using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Videos.StatusSync;

/// <summary>
/// The limits of one video status synchronization run (L3.2a B2; owner decisions A11, D2 and D3 of 2026-12-19). A run
/// is bounded by construction: the claim, then a provider call only while the time left covers that call plus the
/// record of every answer so far and of this one, then the records. Defaults: at most 10 videos, 5-second provider calls,
/// a 40-second run, well inside the 5-minute claim lease and Hangfire's 30-minute invisibility timeout, so a healthy run
/// never outlives its claims and is never dispatched twice. Throughput: at most 10 videos a minute.
/// </summary>
public sealed class VideoStatusSyncSettings
{
    /// <summary>The claim lease fixed in <c>content.claim_video_status_checks</c>.</summary>
    public static readonly TimeSpan ClaimLease = TimeSpan.FromMinutes(5);

    /// <summary>How long after a completed check a video is due again (fixed in <c>content.record_video_status_check</c>).</summary>
    public static readonly TimeSpan RecheckInterval = TimeSpan.FromMinutes(1);

    /// <summary>Hangfire's invisibility timeout (the package default the Worker keeps, D-9).</summary>
    public static readonly TimeSpan InvisibilityTimeout = TimeSpan.FromMinutes(30);

    /// <summary>The most videos one claim may take (A11; fixed in <c>content.claim_video_status_checks</c>).</summary>
    public const int MaxClaim = 10;

    /// <summary>D3: the longest run.</summary>
    public static readonly TimeSpan MaxRunDeadline = TimeSpan.FromSeconds(40);

    /// <summary>D3: the longest single provider call.</summary>
    public static readonly TimeSpan MaxProviderTimeout = TimeSpan.FromSeconds(5);

    /// <summary>D2: the fewest Missing reports in one run that can be a mass Missing.</summary>
    public const int MassMissingMinimum = 3;

    public int BatchSize { get; init; } = MaxClaim;

    public TimeSpan ClaimTimeout { get; init; } = TimeSpan.FromSeconds(5);

    public TimeSpan ProviderTimeout { get; init; } = MaxProviderTimeout;

    public TimeSpan RecordTimeout { get; init; } = TimeSpan.FromSeconds(2);

    public TimeSpan RunDeadline { get; init; } = MaxRunDeadline;

    /// <summary>Throws when the limits break D3 or cannot guarantee a run within its deadline, its claims and Hangfire's timeout.</summary>
    public void Validate()
    {
        var positive = ClaimTimeout > TimeSpan.Zero && ProviderTimeout > TimeSpan.Zero && RecordTimeout > TimeSpan.Zero
            && RunDeadline > TimeSpan.Zero;
        if (!positive || BatchSize is < 1 or > MaxClaim
            || ProviderTimeout > MaxProviderTimeout
            || RunDeadline > MaxRunDeadline
            || ClaimTimeout + ProviderTimeout + RecordTimeout > RunDeadline
            || ClaimLease < 5 * RunDeadline
            || 5 * RunDeadline > InvisibilityTimeout)
        {
            throw new InvalidOperationException("The video status synchronization limits are inconsistent.");
        }
    }
}

/// <summary>The run's identifiers for the audit rows and the logs (D4): a correlation id per run and the run's trace id.</summary>
public sealed record VideoStatusSyncRun(string CorrelationId, string? TraceId);

/// <summary>Why the provider calls of a run ended.</summary>
public enum VideoStatusSyncStop
{
    /// <summary>Every claimed video was checked.</summary>
    Completed,

    /// <summary>The run budget left no time for another provider call (D3); the rest recover through their lease.</summary>
    Budget,

    /// <summary>A provider call failed transiently (D3: polling stops at the first one); the rest recover through their lease.</summary>
    ProviderFailure,
}

/// <summary>
/// What one run did, counts and categories only (never a video id, provider id, address or response). <c>Unpolled</c>
/// videos stay claimed until their lease ends. <c>MissingSuppressed</c> is the number of Missing reports set aside by the
/// mass-Missing safeguard (D2), 0 when it did not trigger.
/// </summary>
public sealed record VideoStatusSyncResult(
    int Claimed,
    int Answered,
    int Changed,
    int Unchanged,
    int LostClaims,
    int Unpolled,
    int MissingSuppressed,
    VideoStatusSyncStop Stop,
    VideoProviderFailure? Failure)
{
    /// <summary>Whether the D2 safeguard set aside this run's Missing reports.</summary>
    public bool MassMissing => MissingSuppressed > 0;
}

/// <summary>
/// One run of the L3.2a B2 video status synchronization (the Worker's minute job, registered only when the provider is
/// Cloudflare Stream, D1). In order:
/// <list type="number">
/// <item>Claims at most <see cref="VideoStatusSyncSettings.BatchSize"/> due videos (the database decides which).</item>
/// <item>Asks the provider for each, one after another, each call within
/// <see cref="VideoStatusSyncSettings.ProviderTimeout"/> and only while the run budget covers it (D3). The first
/// transient failure (any <see cref="VideoProviderUnavailableException"/> or a timeout) stops the calls (D3).</item>
/// <item>Mass-Missing safeguard (D2): when at least <see cref="VideoStatusSyncSettings.MassMissingMinimum"/> answers, and
/// more than half of the answers, report Missing, none of the Missing reports is applied (a wrong account or a
/// provider fault must not fail every pending video); those videos are recorded as checked without a change.</item>
/// <item>Records each answer in its own transaction through the shared mapping and grace
/// (<see cref="ContentVideoHandlers.ChangeOf(Guid, VideoStatus, DateTimeOffset?, VideoProviderStatus, DateTimeOffset)"/>,
/// A11), fenced by the claim; the database writes the status and its audit row atomically (A4).</item>
/// </list>
/// Fails closed: a database error ends the run (its claims recover through the lease); nothing changes for a video the
/// provider did not answer. Logs nothing (the job logs the counts).
/// </summary>
public sealed class SyncVideoStatusesHandler(
    IVideoStatusSyncStore store,
    IVideoProvider provider,
    VideoStatusSyncSettings settings,
    TimeProvider timeProvider)
{
    public async Task<VideoStatusSyncResult> RunOnceAsync(VideoStatusSyncRun run, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        settings.Validate();
        var started = timeProvider.GetTimestamp();
        var claims = await BoundedAsync(settings.ClaimTimeout, token => store.ClaimAsync(settings.BatchSize, token), cancellationToken);

        var answers = new List<(ClaimedVideoCheck Claim, VideoProviderStatus Status, DateTimeOffset At)>(claims.Count);
        var stop = VideoStatusSyncStop.Completed;
        VideoProviderFailure? failure = null;
        foreach (var claim in claims)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Never start a call that might leave no time to record every answer within the run budget.
            var needed = settings.ProviderTimeout + ((answers.Count + 1) * settings.RecordTimeout);
            if (settings.RunDeadline - timeProvider.GetElapsedTime(started) < needed)
            {
                stop = VideoStatusSyncStop.Budget;
                break;
            }

            try
            {
                var status = await BoundedAsync(
                    settings.ProviderTimeout, token => provider.GetStatusAsync(claim.ProviderVideoId, token), cancellationToken);
                answers.Add((claim, status, timeProvider.GetUtcNow()));
            }
            catch (VideoProviderUnavailableException exception)
            {
                stop = VideoStatusSyncStop.ProviderFailure;
                failure = exception.Failure;
                break;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                stop = VideoStatusSyncStop.ProviderFailure;
                failure = VideoProviderFailure.Timeout;
                break;
            }
        }

        var missing = answers.Count(answer => answer.Status.State == VideoProviderState.Missing);
        var massMissing = missing >= VideoStatusSyncSettings.MassMissingMinimum && missing * 2 > answers.Count;

        int changed = 0, unchanged = 0, lost = 0;
        foreach (var (claim, status, at) in answers)
        {
            var change = massMissing && status.State == VideoProviderState.Missing
                ? null
                : ContentVideoHandlers.ChangeOf(claim.VideoId, claim.Status, claim.UploadExpiresAt, status, at);
            var outcome = await BoundedAsync(
                settings.RecordTimeout,
                token => store.RecordAsync(new VideoCheckResult(claim, change, at, run.CorrelationId, run.TraceId), token),
                cancellationToken);
            switch (outcome)
            {
                case VideoCheckOutcome.Changed:
                    changed++;
                    break;
                case VideoCheckOutcome.Unchanged:
                    unchanged++;
                    break;
                default:
                    lost++;
                    break;
            }
        }

        return new VideoStatusSyncResult(
            claims.Count, answers.Count, changed, unchanged, lost, claims.Count - answers.Count, massMissing ? missing : 0, stop, failure);
    }

    private async Task<T> BoundedAsync<T>(TimeSpan limit, Func<CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        using var timeout = new CancellationTokenSource(limit, timeProvider);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        return await operation(linked.Token);
    }
}
