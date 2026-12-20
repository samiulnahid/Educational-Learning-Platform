using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Application.Subscription;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Student;

/// <summary>
/// L3.2b-1 Student video playback (owner decisions P1–P5, 2026-12-19). A short-lived playback address for a published
/// video lesson, created server-side by the video provider (P1: the provider's own token request, the one the staff
/// preview uses; no signing keys yet) only after the C.2 checks, in this order:
/// <list type="number">
/// <item>the lesson is a published, visible video in one of the Student's approved classes (Security's class scope:
/// approved access, an active account, a confirmed email; resolved on every request), else <c>404
/// content.item.not_found</c>, the same answer as for anything that does not exist;</item>
/// <item>an active subscription entitlement for its class, else <c>403 content.subscription_required</c>. A free-preview
/// designation never unlocks a video (P4, OB-7 (b));</item>
/// <item>the published version's own video is Ready (never another version's), else <c>422
/// content.video.playback_not_ready</c>;</item>
/// <item>the provider answers, else <c>503 content.video.provider_unavailable</c> (also when no provider is configured).</item>
/// </list>
/// The address lives <see cref="PlaybackLifetime"/> (P2) and is a credential: returned once, never stored, logged or
/// audited. A successful issue writes one audit event with metadata only (P5: the Student as actor, the item, the time
/// and the outcome). The request limits (P5) are enforced by the endpoint, which reports a violation through
/// <see cref="RecordRateLimitedAsync"/>.
/// </summary>
public sealed class StudentVideoPlaybackHandlers(
    StudentClassScope studentScope,
    ICurrentUser currentUser,
    IContentReadQueries queries,
    ISubscriptionEntitlements entitlements,
    IContentVideoRepository videos,
    IVideoProvider provider,
    ITransactionRunner transactions,
    IAuditLog auditLog)
{
    /// <summary>P2: how long a Student's playback address lives (the staff preview's lifetime).</summary>
    public static readonly TimeSpan PlaybackLifetime = TimeSpan.FromMinutes(10);

    /// <summary>The limit of playback requests per Student and video lesson (P5: 5 per minute).</summary>
    public const string RulePerVideo = "per_video";

    /// <summary>The limit of playback requests per Student over all video lessons (P5: 20 per minute).</summary>
    public const string RulePerStudent = "per_student";

    /// <summary>A playback address for the published video of <paramref name="itemId"/>, after every check.</summary>
    public async Task<Result<StudentVideoPlaybackResponse>> PlayAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (approved.Count == 0
            || await queries.GetVisiblePublishedAsync(itemId, cancellationToken) is not { ContentType: ContentType.Video } published
            || !approved.Contains(published.ClassId))
        {
            return ContentErrors.ItemNotFound;
        }

        // Two independent checks (BV-4): the entitlement, whatever the item's preview designation (OB-7 (b)).
        if (!await entitlements.HasActiveEntitlementAsync(StudentId, published.ClassId, cancellationToken))
        {
            return ContentErrors.SubscriptionRequired;
        }

        // Only the published version's video, and only once it is Ready (a newer Draft's upload never plays).
        var video = (await videos.ForVersionsAsync([published.VersionId], cancellationToken)).GetValueOrDefault(published.VersionId);
        if (video is not { Status: VideoStatus.Ready, ProviderVideoId: { } providerVideoId })
        {
            return ContentErrors.VideoPlaybackNotReady;
        }

        VideoPreviewTicket ticket;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ContentVideoHandlers.ProviderTimeout);
            ticket = await provider.CreatePreviewAsync(providerVideoId, PlaybackLifetime, timeout.Token);
        }
        catch (Exception exception) when (exception is VideoProviderUnavailableException
                                          || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return ContentErrors.VideoProviderUnavailable;
        }

        // Metadata only: never the address, a token or the provider's id. Written before the address is returned.
        await transactions.ExecuteAsync(
            _ =>
            {
                auditLog.Record(ItemEvent(ContentAuditEvents.VideoPlaybackIssued, AuditOutcome.Success, itemId, metadata: null));
                return Task.CompletedTask;
            },
            cancellationToken);
        return new StudentVideoPlaybackResponse(ticket.Provider, ticket.Url, ticket.ExpiresAt);
    }

    /// <summary>
    /// P5: records that the Student's playback requests went over <paramref name="rule"/> (<see cref="RulePerVideo"/> or
    /// <see cref="RulePerStudent"/>) as a security event. The item id is the requested one, recorded as given (nothing was
    /// read for it); the endpoint calls this at most once per Student, rule and window, so a flood writes one row.
    /// </summary>
    public Task RecordRateLimitedAsync(Guid itemId, string rule, CancellationToken cancellationToken = default)
    {
        if (rule is not (RulePerVideo or RulePerStudent))
        {
            throw new ArgumentOutOfRangeException(nameof(rule), rule, "Unknown playback limit.");
        }

        return transactions.ExecuteAsync(
            _ =>
            {
                auditLog.Record(ItemEvent(
                    ContentAuditEvents.VideoPlaybackRateLimited, AuditOutcome.Failure, itemId, new Dictionary<string, object?> { ["rule"] = rule }));
                return Task.CompletedTask;
            },
            cancellationToken);
    }

    private AuditEvent ItemEvent(string action, AuditOutcome outcome, Guid itemId, IReadOnlyDictionary<string, object?>? metadata) =>
        new(action, outcome)
        {
            ActorRole = currentUser.Role,
            EntityType = ContentAuditEvents.EntityItem,
            EntityId = itemId.ToString(),
            Metadata = metadata,
        };

    private Guid StudentId => currentUser.UserId ?? Guid.Empty;
}
