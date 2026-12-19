using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Application.Content.Assets.Objects;
using LearningPlatform.Application.Content.Items;
using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Versions;

/// <summary>
/// The version actions of C0 (owner decisions OB-36–OB-40, C1–C5). Every action runs through
/// <see cref="ContentCommands"/> (class lock, then item lock, one transaction, one audit event) and checks, in order:
/// the version is visible to the caller (otherwise 404, like a missing version), who may act (author only, or an
/// independent reviewer), the current state, and the version token (409 when stale). The database enforces the state
/// machine and reviewer ≠ author again.
/// </summary>
public sealed class ContentVersionHandlers(
    ContentCommands commands,
    IContentItemRepository items,
    IAcademicAnchors anchors,
    ContentAccess access,
    ILocalizationSettingsReader localization,
    IAuditLog auditLog,
    TimeProvider timeProvider,
    ContentItemReads reads,
    IContentAssetRepository assets,
    IFileStore store,
    IContentAssetObjects objects,
    IQuestionRepository questions,
    ICqQuestionRepository cqQuestions,
    IContentVideoRepository videos)
{
    /// <summary>
    /// A new Draft version copied from an earlier version of the same item (the item's token): its translations and,
    /// OB-61, its files. Each file is copied to a new object of its own (one row per object, so deleting a file from the
    /// Draft never touches the source). Without files this is one transaction. With files:
    /// <list type="number">
    /// <item>a locked transaction checks the request and reads the source's files, and writes nothing;</item>
    /// <item>outside any lock, each file is streamed to a new object and verified against its recorded size and
    /// SHA-256 (the source is not a Draft, so its files cannot change meanwhile);</item>
    /// <item>a locked transaction checks everything again (and that the source's files are the same) and inserts the
    /// version, its translations, the file rows and the audit event.</item>
    /// </list>
    /// The whole creation runs within the copy deadline (OB-61, <see cref="ContentOperationBudget.Copy"/>; a stage or
    /// deadline timeout answers 503). Each new key is reserved in the database before its object is written. A refused
    /// or failed creation removes every copied object; when that fails, or the outcome of the final commit is unknown,
    /// the tracked objects are cleaned up by the Worker.
    /// </summary>
    public async Task<Result<ContentItemDetailResponse>> CreateVersionAsync(Guid itemId, CreateContentVersionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var operation = new ContentOperationDeadline(ContentOperationBudget.Copy, timeProvider, cancellationToken);
        try
        {
            return await CreateVersionWithinAsync(itemId, request, operation);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // A stage limit or the deadline, never the caller.
            return ContentErrors.AssetStorageUnavailable;
        }
    }

    private async Task<Result<ContentItemDetailResponse>> CreateVersionWithinAsync(Guid itemId, CreateContentVersionRequest request, ContentOperationDeadline operation)
    {
        using var check = operation.Stage(ContentOperationBudget.CopyCheck);
        var first = await commands.RunAsync<IReadOnlyList<ContentAssetRow>>(itemId, async (context, token) =>
        {
            var source = CheckCreateVersion(context, request);
            if (source.IsFailure)
            {
                return source.Error!;
            }

            var files = await assets.ListForVersionsAsync([source.Value.Id], token);
            if (files.Count > ContentAssetFiles.MaxPerVersion)
            {
                // Only possible for data from before the limit; the new Draft would start over it.
                return ContentErrors.AssetLimitReached;
            }

            if (files.Count == 0)
            {
                await InsertVersionAsync(context, source.Value, Guid.CreateVersion7(), [], token);
            }

            return Result<IReadOnlyList<ContentAssetRow>>.Success(files);
        }, timeProvider, check.Token);
        if (first.IsFailure)
        {
            return first.Error!;
        }

        if (first.Value.Count > 0)
        {
            var created = await CopyFilesThenCreateAsync(itemId, request, first.Value, operation);
            if (created.IsFailure)
            {
                return created.Error!;
            }
        }

        // The version exists: its detail is read with the caller's token only.
        return await reads.DetailAsync(itemId, operation.CallerToken);
    }

    /// <summary>
    /// Phases 2 and 3 of <see cref="CreateVersionAsync"/>. Every copied object is removed when the creation is known not
    /// to have committed (a failed copy, a refused or expired commit); when the commit throws otherwise its outcome may be
    /// unknown, so nothing is removed here: each object is then attached (kept) or still reserved (cleaned up later).
    /// </summary>
    private async Task<Result<bool>> CopyFilesThenCreateAsync(
        Guid itemId, CreateContentVersionRequest request, IReadOnlyList<ContentAssetRow> sourceFiles, ContentOperationDeadline operation)
    {
        var versionId = Guid.CreateVersion7();
        var copies = new List<NewContentAsset>(sourceFiles.Count);
        var removeCopies = true;
        try
        {
            foreach (var file in sourceFiles)
            {
                var copy = await CopyFileAsync(file, versionId, copies, operation);
                if (copy.IsFailure)
                {
                    return copy.Error!;
                }
            }

            Result<bool> created;
            removeCopies = false;
            try
            {
                using var attach = operation.Stage(ContentOperationBudget.Attach);
                created = await commands.RunAsync<bool>(itemId, async (context, token) =>
                {
                    var source = CheckCreateVersion(context, request);
                    if (source.IsFailure)
                    {
                        return source.Error!;
                    }

                    var current = await assets.ListForVersionsAsync([source.Value.Id], token);
                    if (!current.Select(file => file.Id).SequenceEqual(sourceFiles.Select(file => file.Id)))
                    {
                        return ContentErrors.VersionConflict;
                    }

                    await InsertVersionAsync(context, source.Value, versionId, copies, token);
                    return true;
                }, timeProvider, attach.Token);
            }
            catch (ContentAssetReservationExpiredException)
            {
                // Refused before the commit.
                removeCopies = true;
                return ContentErrors.AssetStorageUnavailable;
            }

            removeCopies = created.IsFailure;
            return created;
        }
        finally
        {
            if (removeCopies)
            {
                await ContentAssetCleanup.RemoveQuietlyAsync(store, copies.Select(copy => copy.StorageKey), timeProvider);
            }
        }
    }

    /// <summary>
    /// Streams one stored file to a new object, verified against its recorded size and digest: the new key is reserved
    /// after the source opened and before anything is written; opening and reading the source have one stage limit
    /// (<see cref="ContentOperationBudget.CopySource"/>; a stalled read is abandoned). The new row is added to
    /// <paramref name="copies"/> as soon as its object exists, so the caller can remove it.
    /// </summary>
    private async Task<Result<bool>> CopyFileAsync(ContentAssetRow file, Guid versionId, List<NewContentAsset> copies, ContentOperationDeadline operation)
    {
        var id = Guid.CreateVersion7();
        var key = StorageKeys.ContentAsset(id);
        try
        {
            using var source = operation.Stage(ContentOperationBudget.CopySource);
            await using var input = await store.OpenReadAsync(file.StorageKey, source.Token);
            if (input is null)
            {
                // Recorded but missing (the store logs it): the version cannot be copied faithfully.
                return ContentErrors.AssetStorageUnavailable;
            }

            await objects.ReserveWithinAsync(key, operation);
            await using var timed = new DeadlineReadStream(input, source.Token);
            await using var verified = new VerifiedCopyStream(timed, file.SizeBytes, file.Sha256);
            await store.WriteAsync(key, verified, operation.Token);
        }
        catch (ContentStageTimeoutException)
        {
            // The source did not arrive within its stage limit.
            return ContentErrors.AssetStorageUnavailable;
        }
        catch (FileStoreConflictException)
        {
            // Different content under the new key: never deleted automatically.
            await objects.TryQuarantineAsync(key);
            return ContentErrors.AssetStorageUnavailable;
        }
        catch (Exception exception) when (exception is FileStoreUnavailableException or IOException or UnauthorizedAccessException)
        {
            // The new object may still have been stored: it stays tracked and is cleaned up after the reservation expires.
            return ContentErrors.AssetStorageUnavailable;
        }

        copies.Add(new NewContentAsset(id, versionId, file.Kind, file.FileName, file.SizeBytes, file.Sha256, key, access.UserId, timeProvider.GetUtcNow()));
        return true;
    }

    /// <summary>The checks of a new version, in order; the source version on success.</summary>
    private Result<ContentVersionRow> CheckCreateVersion(ContentWriteContext context, CreateContentVersionRequest request)
    {
        if (context.Item.Status == ContentItemStatus.Archived)
        {
            return ContentErrors.ItemArchived;
        }

        if (!ContentVersionToken.Matches(request.Version, context.Item.Version))
        {
            return ContentErrors.VersionConflict;
        }

        if (context.Version(request.SourceVersionId) is not { } source || !CanSee(source))
        {
            return ContentErrors.VersionNotFound;
        }

        if (context.Locked.Versions.Any(version => ContentWorkflowPolicy.IsOpen(version.State)))
        {
            return ContentErrors.OpenVersionExists;
        }

        return source;
    }

    /// <summary>The version, its translations, its copied files (inserted after the Draft, as the trigger requires) and one audit event.</summary>
    private async Task InsertVersionAsync(
        ContentWriteContext context, ContentVersionRow source, Guid versionId, IReadOnlyList<NewContentAsset> files, CancellationToken token)
    {
        // L2.1: a lesson's new version starts with its source's kind (the database checks it again); a question has none.
        var version = new NewContentVersion(
            versionId, context.Item.Id, context.Locked.Versions.Max(existing => existing.Number) + 1, access.UserId, source.Id, context.Now,
            context.Item.ContentType == ContentType.TextNote ? source.Kind ?? TextNoteKind.Note : null);
        await items.InsertVersionAsync(version, token);
        // The source's texts are read only now, under the item lock (the lock itself carries languages only).
        var texts = await items.GetTranslationsAsync(source.Id, token);
        await items.ReplaceTranslationsAsync(version.Id, texts, context.Now, token);
        // L4: a question's new version starts from the source's question (new option ids; the source stays unchanged).
        if (context.Item.ContentType == ContentType.McqQuestion && await questions.GetAsync(source.Id, token) is { } question)
        {
            await questions.ReplaceAsync(version.Id, question.WithNewOptionIds(), context.Now, token);
        }

        // L6.2: a CQ's new version starts from the source's CQ (new part ids; the source stays unchanged).
        if (context.Item.ContentType == ContentType.CqQuestion && await cqQuestions.GetAsync(source.Id, token) is { } cqQuestion)
        {
            await cqQuestions.ReplaceAsync(version.Id, cqQuestion.WithNewPartIds(), context.Now, token);
        }

        foreach (var file in files)
        {
            await assets.InsertAsync(file, token);
        }

        // L3.1: a video's new version links its source's video while that video can still be used (it is not copied:
        // one provider video serves every version that links it).
        Guid? videoId = null;
        if (context.Item.ContentType == ContentType.Video
            && (await videos.ForVersionsAsync([source.Id], token)).GetValueOrDefault(source.Id) is { } video
            && video.Status is VideoStatus.AwaitingUpload or VideoStatus.Processing or VideoStatus.Ready)
        {
            await videos.LinkAsync(version.Id, video.Id, context.Now, token);
            videoId = video.Id;
        }

        var changes = new Dictionary<string, object?> { ["sourceVersionId"] = source.Id, ["languages"] = ContentAudit.Languages(texts) };
        if (version.Kind is { } kind)
        {
            changes["kind"] = kind.ToString();
        }

        if (files.Count > 0)
        {
            changes["assetCount"] = files.Count;
        }

        if (videoId is not null)
        {
            changes["videoId"] = videoId;
        }

        auditLog.Record(ContentAudit.Version(ContentAuditEvents.VersionCreated, context.Item, version.Id, version.Number, access.Role, changes));
    }

    /// <summary>
    /// Replaces the translations of the caller's own Draft and, L2.1, changes its lesson kind when one is given (only a
    /// Draft's kind changes; it is reviewed and published with the version).
    /// </summary>
    public Task<Result<ContentItemDetailResponse>> SaveDraftAsync(Guid itemId, Guid versionId, SaveTextNoteDraftRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ActAsync(itemId, versionId, request.Version, VersionActor.Author, async (context, version, token) =>
        {
            if (context.Item.ContentType != ContentType.TextNote)
            {
                // L4: a question's Draft is saved whole (QuestionHandlers.SaveDraftAsync).
                return ContentErrors.WrongContentType;
            }

            if (version.State != ContentVersionState.Draft)
            {
                return ContentErrors.VersionNotEditable;
            }

            var translations = ContentTranslations.Normalize(request.Translations);
            await items.ReplaceTranslationsAsync(version.Id, translations, context.Now, token);
            var changes = new Dictionary<string, object?> { ["languages"] = ContentAudit.Languages(translations) };
            if (ContentWorkflowPolicy.TryParseKind(request.Kind, out var kind) && kind != version.Kind)
            {
                await items.SetDraftKindAsync(version.Id, kind, token);
                changes["kind"] = kind.ToString();
                changes["previousKind"] = version.Kind?.ToString();
            }

            auditLog.Record(ContentAudit.Version(ContentAuditEvents.DraftUpdated, context.Item, version.Id, version.Number, access.Role, changes));
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Submits the caller's own Draft for review. The platform default language at this moment is stored with the
    /// version (C1 snapshot) and the version must have a title and body in it; from now on the version is immutable.
    /// </summary>
    public Task<Result<ContentItemDetailResponse>> SubmitAsync(Guid itemId, Guid versionId, ContentVersionActionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ActAsync(itemId, versionId, request.Version, VersionActor.Author, async (context, version, token) =>
        {
            if (!ContentWorkflowPolicy.IsAllowedTransition(version.State, ContentVersionState.Submitted))
            {
                return ContentErrors.InvalidTransition;
            }

            var required = (await localization.GetAsync(token)).DefaultLanguage;
            if (!version.LanguageCodes.Contains(required, StringComparer.Ordinal))
            {
                return ContentErrors.TranslationRequiredLanguage;
            }

            // L4: a question is submitted complete (2–8 options, one correct at least, every option in the required
            // language); the database checks the same.
            if (context.Item.ContentType == ContentType.McqQuestion
                && (await questions.GetAsync(version.Id, token) is not { } question || !question.IsCompleteIn(required)))
            {
                return ContentErrors.QuestionIncomplete;
            }

            // L6.2: a CQ is submitted complete (1–10 sub-questions, each with a prompt and a model answer in the required
            // language); the database checks the same.
            if (context.Item.ContentType == ContentType.CqQuestion
                && (await cqQuestions.GetAsync(version.Id, token) is not { } cqQuestion || !cqQuestion.IsCompleteIn(required)))
            {
                return ContentErrors.CqQuestionIncomplete;
            }

            // L3.1: a video is submitted with a video that finished processing; the database checks the same.
            if (await VideoNotReadyAsync(context.Item, version.Id, token) is { } notReady)
            {
                return notReady;
            }

            await items.SubmitAsync(version.Id, required, context.Now, token);
            auditLog.Record(ContentAudit.Version(ContentAuditEvents.VersionSubmitted, context.Item, version.Id, version.Number, access.Role,
                new Dictionary<string, object?> { ["requiredLanguage"] = required, ["languages"] = version.LanguageCodes.ToArray() }));
            return true;
        }, cancellationToken);
    }

    /// <summary>The author withdraws their own Submitted version from review (C2): final, never edited or resubmitted.</summary>
    public Task<Result<ContentItemDetailResponse>> RetractAsync(Guid itemId, Guid versionId, ContentVersionActionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ActAsync(itemId, versionId, request.Version, VersionActor.Author, async (context, version, token) =>
        {
            if (!ContentWorkflowPolicy.IsAllowedTransition(version.State, ContentVersionState.Retracted))
            {
                return ContentErrors.InvalidTransition;
            }

            await items.RetractAsync(version.Id, context.Now, token);
            auditLog.Record(ContentAudit.Version(ContentAuditEvents.VersionRetracted, context.Item, version.Id, version.Number, access.Role));
            return true;
        }, cancellationToken);
    }

    /// <summary>An independent reviewer requests a revision (final for the version; the author starts a new version).</summary>
    public Task<Result<ContentItemDetailResponse>> RequestRevisionAsync(Guid itemId, Guid versionId, RequestContentRevisionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ActAsync(itemId, versionId, request.Version, VersionActor.Reviewer, async (context, version, token) =>
        {
            if (!ContentWorkflowPolicy.IsAllowedTransition(version.State, ContentVersionState.RevisionRequested))
            {
                return ContentErrors.InvalidTransition;
            }

            var decision = new NewContentDecision(Guid.CreateVersion7(), version.Id, version.AuthorId, access.UserId,
                ContentDecisionKind.RevisionRequested, TextNoteText.NormalizeDecisionText(request.Comment), context.Now);
            await items.InsertDecisionAsync(decision, token);
            await items.RequestRevisionAsync(version.Id, decision.Id, token);
            auditLog.Record(ContentAudit.Version(ContentAuditEvents.RevisionRequested, context.Item, version.Id, version.Number, access.Role,
                new Dictionary<string, object?> { ["decisionId"] = decision.Id, ["comment"] = decision.Text }));
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// The one-step Approve &amp; Publish (OB-38) by an independent reviewer: refused when the anchor or any required
    /// ancestor is not published or its edition is not active (G8, read under the class lock). The current Published
    /// version becomes Superseded and the pointer moves, in one transaction.
    /// </summary>
    public Task<Result<ContentItemDetailResponse>> ApproveAndPublishAsync(Guid itemId, Guid versionId, ContentVersionActionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ActAsync(itemId, versionId, request.Version, VersionActor.Reviewer, async (context, version, token) =>
        {
            if (!ContentWorkflowPolicy.IsAllowedTransition(version.State, ContentVersionState.Published))
            {
                return ContentErrors.InvalidTransition;
            }

            if (await PublishableAsync(context.Item, token) is { } refused)
            {
                return refused;
            }

            if (await VideoNotReadyAsync(context.Item, version.Id, token) is { } notReady)
            {
                return notReady;
            }

            var decision = new NewContentDecision(Guid.CreateVersion7(), version.Id, version.AuthorId, access.UserId, ContentDecisionKind.Approved, null, context.Now);
            await items.InsertDecisionAsync(decision, token);
            await items.PublishAsync(context.Item.Id, version.Id, context.Item.PublishedVersionId, decision.Id, context.Now, token);
            auditLog.Record(ContentAudit.Version(ContentAuditEvents.VersionPublished, context.Item, version.Id, version.Number, access.Role,
                new Dictionary<string, object?> { ["decisionId"] = decision.Id, ["supersededVersionId"] = context.Item.PublishedVersionId }));
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Emergency withdrawal (OB-40) of the Published version, by a <c>content.withdraw</c> holder (authors included;
    /// no reviewer needed), with a category and a reason. Nothing is restored automatically: the item shows nothing.
    /// </summary>
    public Task<Result<ContentItemDetailResponse>> WithdrawAsync(Guid itemId, Guid versionId, WithdrawContentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ActAsync(itemId, versionId, request.Version, VersionActor.Anyone, async (context, version, token) =>
        {
            if (!ContentWorkflowPolicy.IsAllowedTransition(version.State, ContentVersionState.Withdrawn) || context.Item.PublishedVersionId != version.Id)
            {
                return ContentErrors.InvalidTransition;
            }

            var reason = TextNoteText.NormalizeDecisionText(request.Reason);
            if (!ContentWorkflowPolicy.TryParseCategory(request.Category, out var category) || reason is null)
            {
                return ContentErrors.WithdrawalReasonRequired;
            }

            await items.WithdrawAsync(context.Item.Id, version.Id, access.UserId, category, reason, context.Now, token);
            auditLog.Record(ContentAudit.Version(ContentAuditEvents.VersionWithdrawn, context.Item, version.Id, version.Number, access.Role,
                new Dictionary<string, object?> { ["category"] = category.ToString(), ["reason"] = reason }));
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Restores an earlier approved (Superseded, never withdrawn) version while nothing is published (owner decision 2),
    /// by a reviewer who is not that version's author, with a reason. The anchor must be publishable, as for a publish.
    /// </summary>
    public Task<Result<ContentItemDetailResponse>> RestoreAsync(Guid itemId, Guid versionId, RestoreContentRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ActAsync(itemId, versionId, request.Version, VersionActor.Reviewer, async (context, version, token) =>
        {
            if (context.Item.Status == ContentItemStatus.Archived)
            {
                return ContentErrors.ItemArchived;
            }

            if (context.Item.PublishedVersionId is not null)
            {
                return ContentErrors.RestorePublishedVersionExists;
            }

            if (version.State != ContentVersionState.Superseded)
            {
                return ContentErrors.RestoreTargetNotRestorable;
            }

            if (await PublishableAsync(context.Item, token) is { } refused)
            {
                return refused;
            }

            if (await VideoNotReadyAsync(context.Item, version.Id, token) is { } notReady)
            {
                return notReady;
            }

            var decision = new NewContentDecision(Guid.CreateVersion7(), version.Id, version.AuthorId, access.UserId,
                ContentDecisionKind.Restored, TextNoteText.NormalizeDecisionText(request.Reason), context.Now);
            await items.InsertDecisionAsync(decision, token);
            await items.RestoreAsync(context.Item.Id, version.Id, decision.Id, context.Now, token);
            auditLog.Record(ContentAudit.Version(ContentAuditEvents.VersionRestored, context.Item, version.Id, version.Number, access.Role,
                new Dictionary<string, object?> { ["decisionId"] = decision.Id, ["reason"] = decision.Text }));
            return true;
        }, cancellationToken);
    }

    /// <summary>The author archives their own Draft or Retracted version (C5); its history stays.</summary>
    public Task<Result<ContentItemDetailResponse>> ArchiveVersionAsync(Guid itemId, Guid versionId, ContentVersionActionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return ActAsync(itemId, versionId, request.Version, VersionActor.Author, async (context, version, token) =>
        {
            if (!ContentWorkflowPolicy.IsAllowedTransition(version.State, ContentVersionState.Archived))
            {
                return ContentErrors.InvalidTransition;
            }

            await items.ArchiveVersionAsync(version.Id, access.UserId, context.Now, token);
            auditLog.Record(ContentAudit.Version(ContentAuditEvents.VersionArchived, context.Item, version.Id, version.Number, access.Role,
                new Dictionary<string, object?> { ["from"] = version.State.ToString() }));
            return true;
        }, cancellationToken);
    }

    // ---- Shared ----

    private enum VersionActor
    {
        /// <summary>Only the version's author.</summary>
        Author,

        /// <summary>Anyone but the version's author (I-11), SuperAdmin included.</summary>
        Reviewer,

        /// <summary>Anyone holding the action's permission (withdrawal; authors included).</summary>
        Anyone,
    }

    private async Task<Result<ContentItemDetailResponse>> ActAsync(
        Guid itemId,
        Guid versionId,
        string? versionToken,
        VersionActor actor,
        Func<ContentWriteContext, ContentVersionRow, CancellationToken, Task<Result<bool>>> change,
        CancellationToken cancellationToken)
    {
        var result = await commands.RunAsync<bool>(itemId, async (context, token) =>
        {
            if (context.Version(versionId) is not { } version || !CanSee(version))
            {
                return ContentErrors.VersionNotFound;
            }

            if (actor == VersionActor.Author && version.AuthorId != access.UserId)
            {
                return ContentErrors.AuthorOnly;
            }

            if (actor == VersionActor.Reviewer && !ContentWorkflowPolicy.IsIndependent(access.UserId, version.AuthorId))
            {
                return ContentErrors.SelfReviewForbidden;
            }

            if (!ContentVersionToken.Matches(versionToken, version.Version))
            {
                return ContentErrors.VersionConflict;
            }

            return await change(context, version, token);
        }, timeProvider, cancellationToken);
        return result.IsFailure ? result.Error! : await reads.DetailAsync(itemId, cancellationToken);
    }

    private bool CanSee(ContentVersionRow version) =>
        ContentWorkflowPolicy.CanSee(version.State, version.SubmittedAt is not null, version.AuthorId, access.Viewer);

    /// <summary>
    /// L3.1: a Video version is submitted, approved, published and restored only with a linked video that finished
    /// processing (<c>422 content.video.not_ready</c>); the database refuses the same.
    /// </summary>
    private async Task<Error?> VideoNotReadyAsync(ContentItemRow item, Guid versionId, CancellationToken cancellationToken) =>
        item.ContentType == ContentType.Video
        && (await videos.ForVersionsAsync([versionId], cancellationToken)).GetValueOrDefault(versionId)?.Status != VideoStatus.Ready
            ? ContentErrors.VideoNotReady
            : null;

    private async Task<Error?> PublishableAsync(ContentItemRow item, CancellationToken cancellationToken) =>
        await anchors.CheckPublishableAsync(ContentWorkflowPolicy.NodeKindOf(item.AnchorKind), item.AnchorId, cancellationToken) switch
        {
            AnchorPublishability.Publishable => null,
            AnchorPublishability.EditionNotActive => ContentErrors.AnchorEditionNotActive,
            AnchorPublishability.NotFound => ContentErrors.AnchorNotFound,
            _ => ContentErrors.AnchorNotPublished,
        };
}

/// <summary>The normalized translations of a request (the validators already rejected invalid ones).</summary>
public static class ContentTranslations
{
    public static TextNoteContent[] Normalize(IReadOnlyList<TextNoteTranslationInput> translations) =>
        translations
            .Select(translation => new TextNoteContent(
                translation.LanguageCode,
                TextNoteText.NormalizeTitle(translation.Title) ?? throw new ArgumentException("Invalid title.", nameof(translations)),
                TextNoteText.NormalizeBody(translation.Body) ?? throw new ArgumentException("Invalid body.", nameof(translations))))
            .OrderBy(translation => translation.LanguageCode, StringComparer.Ordinal)
            .ToArray();
}
