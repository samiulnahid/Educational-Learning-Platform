using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content.Items;
using LearningPlatform.Application.Content.Versions;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Videos;

/// <summary>
/// L3.1 video lessons (owner decisions D1–D3, 2026-12-18). A video is a content item of type <see cref="ContentType.Video"/>,
/// so it follows the whole C0 workflow (versions, submit, independent review, approve and publish, withdraw, restore,
/// archive; the class scope; one audit event per change in the same transaction). Only these need video handling:
/// <list type="bullet">
/// <item><b>Create</b> on a Topic or Subtopic only (D2), with title and description translations.</item>
/// <item><b>Upload</b> (the Draft's author, for a file of a declared size within the limit; L3.2a: a resumable tus
/// upload, created by the provider for that size): three steps, so no provider call runs inside a database transaction.
/// (1) Under the class and item locks a <see cref="VideoStatus.Reserved"/> row is inserted for the Draft (at most one per
/// Draft, enforced by the database; a concurrent second request is <c>409 content.video.upload_in_progress</c>).
/// (2) The provider creates the video and a one-time upload address. (3) Under the locks again the provider's id is
/// recorded and the video linked to the Draft, replacing an earlier one; if the Draft changed meanwhile, or the provider
/// failed, the reservation ends <see cref="VideoStatus.Abandoned"/> (kept, so L3.2 can delete the provider's copy). The
/// provider id always comes from the provider's answer, never from the browser; the address is returned once and never
/// stored, logged or audited.</item>
/// <item><b>Refresh</b>: asks the provider for a pending video's state and records it through the database function,
/// which also fails a video over its limits (D3). L3.2a decision A11: a video the provider does not know, or whose
/// upload never arrived, becomes Failed (Missing) only once its upload address has expired plus <see cref="MissingGrace"/>.</item>
/// <item><b>Remove</b> the Draft's video, and the staff <b>preview</b> of a ready video.</item>
/// </list>
/// Submitting, approving and publishing need a ready video (<see cref="ContentVersionHandlers"/> and the database).
/// </summary>
public sealed class ContentVideoHandlers(
    ITransactionRunner transactions,
    IContentItemRepository items,
    IContentReadQueries queries,
    IContentVideoRepository videos,
    IVideoProvider provider,
    VideoUploadLimits limits,
    IAcademicAnchors anchors,
    ContentAccess access,
    ContentCommands commands,
    IAuditLog auditLog,
    TimeProvider timeProvider,
    ContentItemReads reads)
{
    /// <summary>A reservation older than this, still waiting for the provider, is treated as abandoned.</summary>
    public static readonly TimeSpan StaleReservation = TimeSpan.FromMinutes(2);

    /// <summary>How long one provider call may take.</summary>
    public static readonly TimeSpan ProviderTimeout = TimeSpan.FromSeconds(30);

    /// <summary>How long a staff preview address lives.</summary>
    public static readonly TimeSpan PreviewLifetime = TimeSpan.FromMinutes(10);

    /// <summary>
    /// L3.2a decision A11: how long after its upload address expired a video the provider does not know (or that is still
    /// waiting for its upload) stays pending before it becomes Failed (Missing).
    /// </summary>
    public static readonly TimeSpan MissingGrace = TimeSpan.FromMinutes(15);

    /// <summary>A Video item with its first Draft version, on a Topic or Subtopic in the caller's class scope.</summary>
    public async Task<Result<ContentItemDetailResponse>> CreateAsync(CreateVideoRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ContentWorkflowPolicy.TryParseAnchorKind(request.AnchorKind, out var anchorKind);
        if (!ContentWorkflowPolicy.AllowsVideo(anchorKind))
        {
            return ContentErrors.VideoAnchorNotAllowed;
        }

        var nodeKind = ContentWorkflowPolicy.NodeKindOf(anchorKind);
        var location = await anchors.LocateAsync(nodeKind, request.AnchorId, cancellationToken);
        if (location is null || !await access.CanAccessClassAsync(location.ClassId, cancellationToken))
        {
            return ContentErrors.AnchorNotFound;
        }

        var translations = ContentTranslations.Normalize(request.Translations);
        var created = await transactions.ExecuteWithOutcomeAsync<Result<Guid>>(async token =>
        {
            // Class lock first (G8), then the anchor again on committed state.
            if (!await anchors.LockClassAsync(location.ClassId, token)
                || await anchors.LocateAsync(nodeKind, request.AnchorId, token) is not { } current
                || current.ClassId != location.ClassId)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(ContentErrors.AnchorNotFound);
            }

            var now = timeProvider.GetUtcNow();
            var item = new NewContentItem(Guid.CreateVersion7(), location.ClassId, anchorKind, request.AnchorId, ContentType.Video, access.UserId, now);
            var version = new NewContentVersion(Guid.CreateVersion7(), item.Id, 1, access.UserId, null, now);
            await items.InsertItemAsync(item, token);
            await items.InsertVersionAsync(version, token);
            await items.ReplaceTranslationsAsync(version.Id, translations, now, token);
            auditLog.Record(ContentAudit.Item(ContentAuditEvents.ItemCreated, item.AsRow(), access.Role,
                new Dictionary<string, object?> { ["versionId"] = version.Id, ["languages"] = ContentAudit.Languages(translations) }));
            return TransactionOutcome<Result<Guid>>.Commit(item.Id);
        }, cancellationToken);
        return created.IsFailure ? created.Error! : await reads.DetailAsync(created.Value, cancellationToken);
    }

    /// <summary>Replaces the title and description translations of the caller's own video Draft (with the version's token).</summary>
    public async Task<Result<ContentItemDetailResponse>> SaveDraftAsync(
        Guid itemId, Guid versionId, SaveVideoDraftRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await commands.RunAsync<bool>(itemId, async (context, token) =>
        {
            if (OwnDraft(context, versionId, request.Version) is { } refused)
            {
                return refused;
            }

            var translations = ContentTranslations.Normalize(request.Translations);
            await items.ReplaceTranslationsAsync(versionId, translations, context.Now, token);
            var version = context.Version(versionId)!;
            auditLog.Record(ContentAudit.Version(ContentAuditEvents.DraftUpdated, context.Item, version.Id, version.Number, access.Role,
                new Dictionary<string, object?> { ["languages"] = ContentAudit.Languages(translations) }));
            return true;
        }, timeProvider, cancellationToken);
        return result.IsFailure ? result.Error! : await reads.DetailAsync(itemId, cancellationToken);
    }

    /// <summary>
    /// A one-time upload address for a new video of the caller's own Draft (with the version's token), linked to the Draft
    /// in place of any earlier video. See the class summary for the three steps.
    /// </summary>
    public async Task<Result<ContentVideoUploadResponse>> ReserveUploadAsync(
        Guid itemId, Guid versionId, ReserveVideoUploadRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // 1. The reservation, under the class and item locks.
        var videoId = Guid.CreateVersion7();
        var reserved = await commands.RunAsync<bool>(itemId, async (context, token) =>
        {
            if (OwnDraft(context, versionId, request.Version) is { } refused)
            {
                return refused;
            }

            if (request.SizeBytes > limits.MaxBytes)
            {
                return ContentErrors.VideoTooLarge;
            }

            if (await videos.FindPendingReservationAsync(versionId, token) is { } pending)
            {
                if (pending.CreatedAt > context.Now - StaleReservation)
                {
                    return ContentErrors.VideoUploadInProgress;
                }

                // A reservation whose request never came back (a crash, a lost connection): abandoned, kept for L3.2.
                await videos.RecordStatusAsync(new VideoStatusChange(pending.Id, VideoStatus.Abandoned, Failure: VideoFailure.NotAttached), context.Now, token);
            }

            await videos.InsertReservationAsync(
                new NewContentVideo(videoId, itemId, versionId, context.Item.ClassId, limits.MaxBytes, limits.MaxDurationSeconds, access.UserId, context.Now),
                token);
            return true;
        }, timeProvider, cancellationToken);
        if (reserved.IsFailure)
        {
            return reserved.Error!;
        }

        // 2. The provider, outside any transaction and within its own time limit.
        VideoUploadTicket ticket;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ProviderTimeout);
            ticket = await provider.CreateUploadAsync(videoId, limits, request.SizeBytes, timeout.Token);
        }
        catch (Exception exception) when (exception is VideoProviderUnavailableException or OperationCanceledException)
        {
            // Nothing was attached; the reservation ends Abandoned even when the caller went away.
            await AbandonAsync(videoId, providerVideoId: null);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            return ContentErrors.VideoProviderUnavailable;
        }

        // 3. The attachment, under the locks again; a Draft that changed meanwhile keeps its video.
        var attached = await commands.RunAsync<bool>(itemId, async (context, token) =>
        {
            if (context.Version(versionId) is not { } version
                || version.State != ContentVersionState.Draft
                || version.AuthorId != access.UserId
                || context.Item.Status != ContentItemStatus.Active)
            {
                await videos.RecordStatusAsync(new VideoStatusChange(videoId, VideoStatus.Abandoned, ticket.ProviderVideoId, Failure: VideoFailure.NotAttached), context.Now, token);
                return false;
            }

            var recorded = await videos.RecordStatusAsync(
                new VideoStatusChange(videoId, VideoStatus.AwaitingUpload, ticket.ProviderVideoId, ticket.ExpiresAt), context.Now, token);
            if (recorded.To != VideoStatus.AwaitingUpload)
            {
                // A newer request abandoned this reservation as stale meanwhile; the provider id is recorded for cleanup.
                return false;
            }

            var previous = (await videos.ForVersionsAsync([versionId], token)).GetValueOrDefault(versionId);
            await videos.LinkAsync(versionId, videoId, context.Now, token);
            auditLog.Record(ContentAudit.Version(ContentAuditEvents.VideoUploadReserved, context.Item, version.Id, version.Number, access.Role,
                new Dictionary<string, object?>
                {
                    ["videoId"] = videoId,
                    ["replacedVideoId"] = previous?.Id,
                    ["maxBytes"] = limits.MaxBytes,
                    ["maxDurationSeconds"] = limits.MaxDurationSeconds,
                }));
            return true;
        }, timeProvider, CancellationToken.None);
        if (attached.IsFailure)
        {
            // The item left the caller's scope or disappeared: the reservation stays Reserved and is abandoned as stale.
            await AbandonAsync(videoId, ticket.ProviderVideoId);
            return attached.Error!;
        }

        if (!attached.Value)
        {
            return ContentErrors.VersionNotEditable;
        }

        // The recorded expiry (the database's precision), so the video and the address always agree.
        var video = ToResponse((await videos.GetAsync(videoId, cancellationToken))!);
        return new ContentVideoUploadResponse(video, ticket.UploadUrl, video.UploadExpiresAt ?? ticket.ExpiresAt);
    }

    /// <summary>
    /// Asks the provider for the state of a version's pending video and records it (any content permission; the version
    /// must be visible to the caller). A finished video is answered as it is, without asking the provider.
    /// </summary>
    public async Task<Result<ContentVideoResponse>> RefreshAsync(Guid itemId, Guid versionId, CancellationToken cancellationToken = default)
    {
        var found = await VisibleVideoAsync(itemId, versionId, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var video = found.Value;
        if (!video.IsPending || video.ProviderVideoId is null)
        {
            return ToResponse(video);
        }

        VideoProviderStatus status;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ProviderTimeout);
            status = await provider.GetStatusAsync(video.ProviderVideoId, timeout.Token);
        }
        catch (Exception exception) when (exception is VideoProviderUnavailableException
                                          || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return ContentErrors.VideoProviderUnavailable;
        }

        if (ChangeOf(video, status, timeProvider.GetUtcNow()) is not { } change)
        {
            return ToResponse(video);
        }

        var recorded = await commands.RunAsync<bool>(itemId, async (context, token) =>
        {
            var transition = await videos.RecordStatusAsync(change, context.Now, token);
            if (transition.Changed && context.Version(versionId) is { } version)
            {
                auditLog.Record(ContentAudit.Version(ContentAuditEvents.VideoStatusChanged, context.Item, version.Id, version.Number, access.Role,
                    new Dictionary<string, object?>
                    {
                        ["videoId"] = video.Id,
                        ["from"] = transition.From.ToString(),
                        ["to"] = transition.To.ToString(),
                        ["failureCode"] = transition.Failure?.ToString(),
                        ["sizeBytes"] = change.SizeBytes,
                        ["durationSeconds"] = change.DurationSeconds,
                    }));
            }

            return true;
        }, timeProvider, cancellationToken);
        if (recorded.IsFailure)
        {
            return recorded.Error!;
        }

        return ToResponse((await videos.GetAsync(video.Id, cancellationToken))!);
    }

    /// <summary>Removes the video of the caller's own Draft (the video row stays; L3.2 deletes the provider's copy).</summary>
    public async Task<Result<bool>> RemoveAsync(Guid itemId, Guid versionId, CancellationToken cancellationToken = default)
    {
        return await commands.RunAsync<bool>(itemId, async (context, token) =>
        {
            if (OwnDraft(context, versionId, versionToken: null) is { } refused)
            {
                return refused;
            }

            var linked = (await videos.ForVersionsAsync([versionId], token)).GetValueOrDefault(versionId);
            if (linked is null || !await videos.UnlinkAsync(versionId, token))
            {
                return ContentErrors.VideoNotFound;
            }

            var version = context.Version(versionId)!;
            auditLog.Record(ContentAudit.Version(ContentAuditEvents.VideoRemoved, context.Item, version.Id, version.Number, access.Role,
                new Dictionary<string, object?> { ["videoId"] = linked.Id, ["status"] = linked.Status.ToString() }));
            return true;
        }, timeProvider, cancellationToken);
    }

    /// <summary>
    /// A short-lived staff preview of a version's ready video (any content permission; the version must be visible to
    /// the caller, so a reviewer previews what was submitted). Not audited: it changes nothing.
    /// </summary>
    public async Task<Result<ContentVideoPreviewResponse>> PreviewAsync(Guid itemId, Guid versionId, CancellationToken cancellationToken = default)
    {
        var found = await VisibleVideoAsync(itemId, versionId, cancellationToken);
        if (found.IsFailure)
        {
            return found.Error!;
        }

        var video = found.Value;
        if (video.Status != VideoStatus.Ready || video.ProviderVideoId is null)
        {
            return ContentErrors.VideoNotReady;
        }

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(ProviderTimeout);
            var ticket = await provider.CreatePreviewAsync(video.ProviderVideoId, PreviewLifetime, timeout.Token);
            return new ContentVideoPreviewResponse(ticket.Provider, ticket.Url, ticket.ExpiresAt);
        }
        catch (Exception exception) when (exception is VideoProviderUnavailableException
                                          || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return ContentErrors.VideoProviderUnavailable;
        }
    }

    /// <summary>
    /// The status change a provider report at <paramref name="now"/> means for a video; <c>null</c> when nothing changes.
    /// A video the provider does not know, or one still waiting for its upload, becomes Failed (Missing) only after its
    /// upload address expired plus <see cref="MissingGrace"/> (A11); before that nothing changes.
    /// </summary>
    internal static VideoStatusChange? ChangeOf(ContentVideoRow video, VideoProviderStatus status, DateTimeOffset now) =>
        ChangeOf(video.Id, video.Status, video.UploadExpiresAt, status, now);

    /// <summary>
    /// <see cref="ChangeOf(ContentVideoRow, VideoProviderStatus, DateTimeOffset)"/> from the three fields it reads (the
    /// Worker's claimed videos, L3.2a B2): the API and the Worker share one mapping and one grace.
    /// </summary>
    internal static VideoStatusChange? ChangeOf(
        Guid videoId, VideoStatus current, DateTimeOffset? uploadExpiresAt, VideoProviderStatus status, DateTimeOffset now) => status.State switch
    {
        VideoProviderState.AwaitingUpload when current == VideoStatus.AwaitingUpload && PastGrace(uploadExpiresAt, now) =>
            new VideoStatusChange(videoId, VideoStatus.Failed, Failure: VideoFailure.Missing),
        VideoProviderState.Processing when current == VideoStatus.AwaitingUpload =>
            new VideoStatusChange(videoId, VideoStatus.Processing, SizeBytes: status.SizeBytes),
        VideoProviderState.Ready when current is VideoStatus.AwaitingUpload or VideoStatus.Processing =>
            new VideoStatusChange(videoId, VideoStatus.Ready, SizeBytes: status.SizeBytes, DurationSeconds: status.DurationSeconds),
        VideoProviderState.Failed when current is VideoStatus.AwaitingUpload or VideoStatus.Processing =>
            new VideoStatusChange(videoId, VideoStatus.Failed, Failure: VideoFailure.ProviderError),
        VideoProviderState.Missing when current is VideoStatus.AwaitingUpload or VideoStatus.Processing && PastGrace(uploadExpiresAt, now) =>
            new VideoStatusChange(videoId, VideoStatus.Failed, Failure: VideoFailure.Missing),
        _ => null,
    };

    /// <summary>Whether the video's upload address expired more than <see cref="MissingGrace"/> before <paramref name="now"/>.</summary>
    private static bool PastGrace(DateTimeOffset? uploadExpiresAt, DateTimeOffset now) =>
        uploadExpiresAt is not { } expires || now >= expires + MissingGrace;

    internal static ContentVideoResponse ToResponse(ContentVideoRow video) =>
        new(
            video.Id,
            video.Status.ToString(),
            video.FailureCode?.ToString(),
            video.MaxBytes,
            video.MaxDurationSeconds,
            video.SizeBytes,
            video.DurationSeconds,
            video.Status == VideoStatus.AwaitingUpload ? video.UploadExpiresAt : null,
            video.StatusChangedAt,
            video.ReadyAt);

    /// <summary>
    /// The checks of every author action on a video Draft, in the C0 order: visible (else 404), the author only, the token
    /// (when given), then a Draft of a Video item.
    /// </summary>
    private Error? OwnDraft(ContentWriteContext context, Guid versionId, string? versionToken)
    {
        if (context.Version(versionId) is not { } version
            || !ContentWorkflowPolicy.CanSee(version.State, version.SubmittedAt is not null, version.AuthorId, access.Viewer))
        {
            return ContentErrors.VersionNotFound;
        }

        if (version.AuthorId != access.UserId)
        {
            return ContentErrors.AuthorOnly;
        }

        if (versionToken is not null && !ContentVersionToken.Matches(versionToken, version.Version))
        {
            return ContentErrors.VersionConflict;
        }

        if (context.Item.ContentType != ContentType.Video)
        {
            return ContentErrors.WrongContentType;
        }

        return version.State != ContentVersionState.Draft ? ContentErrors.VersionNotEditable : null;
    }

    /// <summary>The linked video of a version the caller may see (any content permission, class scope; else 404 or 403).</summary>
    private async Task<Result<ContentVideoRow>> VisibleVideoAsync(Guid itemId, Guid versionId, CancellationToken cancellationToken)
    {
        if (!access.HasAnyContentPermission)
        {
            return ContentErrors.Forbidden;
        }

        var classId = await items.LocateItemAsync(itemId, cancellationToken);
        if (classId is null || !await access.CanAccessClassAsync(classId.Value, cancellationToken))
        {
            return ContentErrors.ItemNotFound;
        }

        if (await queries.GetVersionAsync(itemId, versionId, cancellationToken) is not { } row
            || !ContentWorkflowPolicy.CanSee(row.Version.State, row.Version.SubmittedAt is not null, row.Version.AuthorId, access.Viewer))
        {
            return ContentErrors.VersionNotFound;
        }

        return (await videos.ForVersionsAsync([versionId], cancellationToken)).GetValueOrDefault(versionId) is { } video
            ? video
            : ContentErrors.VideoNotFound;
    }

    /// <summary>Ends an unattached reservation as Abandoned, in its own short transaction, whatever the caller's state.</summary>
    private async Task AbandonAsync(Guid videoId, string? providerVideoId)
    {
        using var timeout = new CancellationTokenSource(ProviderTimeout);
        await transactions.ExecuteAsync(
            token => videos.RecordStatusAsync(new VideoStatusChange(videoId, VideoStatus.Abandoned, providerVideoId, Failure: VideoFailure.NotAttached), timeProvider.GetUtcNow(), token),
            timeout.Token);
    }
}
