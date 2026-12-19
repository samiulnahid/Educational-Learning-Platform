using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Application.Content.Versions;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Application.Content.Videos;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Items;

/// <summary>
/// Creating and archiving content items, and the admin reads (C0). Reading needs any one of the three content
/// permissions (C0 §6) and the class scope; versions the caller may not see are left out, and an item with no
/// visible version is answered as not found.
/// </summary>
public sealed class ContentItemHandlers(
    ITransactionRunner transactions,
    IContentItemRepository items,
    IAcademicAnchors anchors,
    ContentAccess access,
    ContentCommands commands,
    IAuditLog auditLog,
    TimeProvider timeProvider,
    ContentItemReads reads)
{
    /// <summary>
    /// A TextNote item with its first Draft version, anchored to an existing (not deleted) L1 node or a Class in the
    /// caller's class scope. The anchor need not be published yet: publishing checks it (G8). L2.1: the version has the
    /// requested lesson kind (<c>Note</c> by default) and the item goes after the anchor's last item.
    /// </summary>
    public async Task<Result<ContentItemDetailResponse>> CreateTextNoteAsync(CreateTextNoteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ContentWorkflowPolicy.TryParseAnchorKind(request.AnchorKind, out var anchorKind);
        var nodeKind = ContentWorkflowPolicy.NodeKindOf(anchorKind);
        var location = await anchors.LocateAsync(nodeKind, request.AnchorId, cancellationToken);
        if (location is null || !await access.CanAccessClassAsync(location.ClassId, cancellationToken))
        {
            return ContentErrors.AnchorNotFound;
        }

        var translations = ContentTranslations.Normalize(request.Translations);
        var kind = ContentWorkflowPolicy.TryParseKind(request.Kind, out var requested) ? requested : TextNoteKind.Note;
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
            var item = new NewContentItem(Guid.CreateVersion7(), location.ClassId, anchorKind, request.AnchorId, ContentType.TextNote, access.UserId, now);
            var version = new NewContentVersion(Guid.CreateVersion7(), item.Id, 1, access.UserId, null, now, kind);
            await items.InsertItemAsync(item, token);
            await items.InsertVersionAsync(version, token);
            await items.ReplaceTranslationsAsync(version.Id, translations, now, token);
            auditLog.Record(ContentAudit.Item(ContentAuditEvents.ItemCreated, item.AsRow(), access.Role,
                new Dictionary<string, object?>
                {
                    ["versionId"] = version.Id, ["languages"] = ContentAudit.Languages(translations), ["kind"] = kind.ToString(),
                }));
            return TransactionOutcome<Result<Guid>>.Commit(item.Id);
        }, cancellationToken);
        return created.IsFailure ? created.Error! : await reads.DetailAsync(created.Value, cancellationToken);
    }

    /// <summary>
    /// Archives an item (C5): only when it has no Draft, Submitted or Published version; nobody else's version is changed
    /// (Drafts are archived by their authors, Submitted versions are retracted first). Final; the history stays.
    /// </summary>
    public async Task<Result<ContentItemDetailResponse>> ArchiveItemAsync(Guid itemId, ArchiveContentItemRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await commands.RunAsync<bool>(itemId, async (context, token) =>
        {
            // An item the caller cannot see (only someone else's Drafts) is answered as missing, as on reads.
            var viewer = access.Viewer;
            if (!context.Locked.Versions.Any(version => ContentWorkflowPolicy.CanSee(version.State, version.SubmittedAt is not null, version.AuthorId, viewer)))
            {
                return ContentErrors.ItemNotFound;
            }

            if (context.Item.Status == ContentItemStatus.Archived)
            {
                return ContentErrors.ItemArchived;
            }

            if (!ContentVersionToken.Matches(request.Version, context.Item.Version))
            {
                return ContentErrors.VersionConflict;
            }

            if (context.Item.PublishedVersionId is not null || context.Locked.Versions.Any(version => version.State == ContentVersionState.Published))
            {
                return ContentErrors.ItemHasPublishedVersion;
            }

            if (context.Locked.Versions.Any(version => ContentWorkflowPolicy.IsOpen(version.State)))
            {
                return ContentErrors.ItemHasOpenVersion;
            }

            await items.ArchiveItemAsync(itemId, access.UserId, context.Now, token);
            auditLog.Record(ContentAudit.Item(ContentAuditEvents.ItemArchived, context.Item, access.Role));
            return true;
        }, timeProvider, cancellationToken);
        return result.IsFailure ? result.Error! : await reads.DetailAsync(itemId, cancellationToken);
    }

    /// <summary>
    /// C.2: sets or clears the item's free-preview designation (<c>content.preview</c>, checked by the API; class scope).
    /// Setting it needs an Active item with a Published version whose anchor chain is publishable now (checked under the
    /// class lock); clearing needs an Active item. The same value again changes and audits nothing. Every change is
    /// audited in the same transaction. A preview opens only this item's published text to Students (never its files).
    /// </summary>
    public async Task<Result<ContentItemDetailResponse>> SetPreviewAsync(Guid itemId, SetContentPreviewRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await commands.RunAsync<bool>(itemId, async (context, token) =>
        {
            // An item the caller cannot see (only someone else's Drafts) is answered as missing, as on reads.
            var viewer = access.Viewer;
            if (!context.Locked.Versions.Any(version => ContentWorkflowPolicy.CanSee(version.State, version.SubmittedAt is not null, version.AuthorId, viewer)))
            {
                return ContentErrors.ItemNotFound;
            }

            if (context.Item.Status == ContentItemStatus.Archived)
            {
                return ContentErrors.ItemArchived;
            }

            if (!ContentVersionToken.Matches(request.Version, context.Item.Version))
            {
                return ContentErrors.VersionConflict;
            }

            if (context.Item.ContentType != ContentType.TextNote)
            {
                // L4: questions are never previews on their own (answer keys); a preview quiz opens practice instead.
                return ContentErrors.PreviewNotSupported;
            }

            if (request.Preview == context.Item.IsPreview)
            {
                return true;
            }

            if (request.Preview)
            {
                if (context.Item.PublishedVersionId is null)
                {
                    return ContentErrors.PreviewNotPublished;
                }

                var anchor = await anchors.CheckPublishableAsync(ContentWorkflowPolicy.NodeKindOf(context.Item.AnchorKind), context.Item.AnchorId, token);
                if (anchor != AnchorPublishability.Publishable)
                {
                    return anchor == AnchorPublishability.EditionNotActive ? ContentErrors.AnchorEditionNotActive : ContentErrors.AnchorNotPublished;
                }
            }

            await items.SetPreviewAsync(itemId, request.Preview, token);
            auditLog.Record(ContentAudit.Item(
                request.Preview ? ContentAuditEvents.ItemPreviewSet : ContentAuditEvents.ItemPreviewCleared,
                context.Item,
                access.Role,
                new Dictionary<string, object?> { ["preview"] = request.Preview, ["publishedVersionId"] = context.Item.PublishedVersionId }));
            return true;
        }, timeProvider, cancellationToken);
        return result.IsFailure ? result.Error! : await reads.DetailAsync(itemId, cancellationToken);
    }

    /// <summary>The items of one anchor the caller may see (any content permission; class scope; read rules).</summary>
    public async Task<Result<PagedResponse<ContentItemSummaryResponse>>> ListAsync(ContentItemListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!access.HasAnyContentPermission)
        {
            return ContentErrors.Forbidden;
        }

        ContentWorkflowPolicy.TryParseAnchorKind(request.AnchorKind, out var anchorKind);
        var location = await anchors.LocateAsync(ContentWorkflowPolicy.NodeKindOf(anchorKind), request.AnchorId!.Value, cancellationToken);
        if (location is null || !await access.CanAccessClassAsync(location.ClassId, cancellationToken))
        {
            return ContentErrors.AnchorNotFound;
        }

        ContentType? contentType = ContentWorkflowPolicy.TryParseContentType(request.ContentType, out var parsed) ? parsed : null;
        TextNoteKind? kind = ContentWorkflowPolicy.TryParseKind(request.Kind, out var parsedKind) ? parsedKind : null;
        return await reads.ListAsync(anchorKind, request.AnchorId!.Value, contentType, kind, request.Page, request.PageSize, cancellationToken);
    }

    /// <summary>One version of an item with its full text (any content permission; class scope; read rules).</summary>
    public async Task<Result<ContentVersionResponse>> GetVersionAsync(Guid itemId, Guid versionId, CancellationToken cancellationToken = default)
    {
        if (!access.HasAnyContentPermission)
        {
            return ContentErrors.Forbidden;
        }

        var classId = await items.LocateItemAsync(itemId, cancellationToken);
        return classId is null || !await access.CanAccessClassAsync(classId.Value, cancellationToken)
            ? ContentErrors.ItemNotFound
            : await reads.VersionAsync(itemId, versionId, cancellationToken);
    }

    /// <summary>One item with the versions the caller may see.</summary>
    public async Task<Result<ContentItemDetailResponse>> GetAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        if (!access.HasAnyContentPermission)
        {
            return ContentErrors.Forbidden;
        }

        var classId = await items.LocateItemAsync(itemId, cancellationToken);
        return classId is null || !await access.CanAccessClassAsync(classId.Value, cancellationToken)
            ? ContentErrors.ItemNotFound
            : await reads.DetailAsync(itemId, cancellationToken);
    }
}

/// <summary>Maps the content rows to responses, applying the read-access rules for the caller (C0 §6).</summary>
public sealed class ContentItemReads(
    IContentReadQueries queries,
    IContentAssetRepository assets,
    ContentAccess access,
    ILocalizationSettingsReader localization,
    IQuestionReadQueries questions,
    ICqQuestionReadQueries cqQuestions,
    IContentVideoRepository videos)
{
    public async Task<Result<ContentItemDetailResponse>> DetailAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        if (await queries.GetItemAsync(itemId, cancellationToken) is not { } detail)
        {
            return ContentErrors.ItemNotFound;
        }

        var viewer = access.Viewer;
        var visible = detail.Versions
            .Where(version => ContentWorkflowPolicy.CanSee(version.State, version.SubmittedAt is not null, version.AuthorId, viewer))
            .OrderByDescending(version => version.Number)
            .ToArray();
        if (visible.Length == 0)
        {
            return ContentErrors.ItemNotFound;
        }

        var languages = await LanguagesAsync(cancellationToken);

        // OB-61: the file metadata of the visible versions only, in one query (never bytes or storage keys).
        var files = (await assets.ListForVersionsAsync(visible.Select(version => version.Id).ToArray(), cancellationToken))
            .ToLookup(asset => asset.VersionId);

        // Full text only for the open (Draft or Submitted) and the Published version, so the response does not grow
        // with the text of every kept version (OB-39); any other version's text is read on demand (VersionAsync).
        var withText = visible.Where(CarriesText).Select(version => version.Id).ToArray();
        var texts = (await queries.GetTranslationsAsync(withText, cancellationToken)).ToLookup(text => text.VersionId, text => text.Text);
        // L4: a question version carries its question (with the key: admin only) exactly when it carries its text.
        var questionsOf = detail.Item.ContentType == ContentType.McqQuestion
            ? await questions.GetAsync(withText, cancellationToken)
            : new Dictionary<Guid, QuestionContent>();
        // L6.2: a CQ version carries its CQ (with the model answers and marking guides: admin only) the same way.
        var cqQuestionsOf = detail.Item.ContentType == ContentType.CqQuestion
            ? await cqQuestions.GetAsync(withText, cancellationToken)
            : new Dictionary<Guid, CqQuestionContent>();
        // L3.1: the video status of every visible version (staff only; never the provider's id or an address).
        var videosOf = detail.Item.ContentType == ContentType.Video
            ? await videos.ForVersionsAsync(visible.Select(version => version.Id).ToArray(), cancellationToken)
            : new Dictionary<Guid, ContentVideoRow>();
        var titles = detail.Titles.ToLookup(title => title.VersionId);
        var decisions = detail.Decisions.ToLookup(decision => decision.VersionId);
        var versions = visible.Select(version => ToResponse(
            version,
            titles[version.Id].Select(title => title.LanguageCode),
            withText.Contains(version.Id) ? texts[version.Id] : null,
            decisions[version.Id],
            files[version.Id],
            questionsOf.GetValueOrDefault(version.Id),
            cqQuestionsOf.GetValueOrDefault(version.Id),
            videosOf.GetValueOrDefault(version.Id))).ToArray();
        var titled = Title(visible.Select(version => (version.Id, version.State,
            titles[version.Id].Select(title => new TextNoteContent(title.LanguageCode, title.Title, string.Empty)).ToArray() as IReadOnlyList<TextNoteContent>,
            version.Kind)),
            detail.Item.PublishedVersionId, languages);
        return new ContentItemDetailResponse(Summary(detail.Item, titled), versions);
    }

    /// <summary>
    /// One version of the item with its full text, when the caller may see it (the read rules); a version of another
    /// item, or one the caller may not see, is answered as not found. The caller checked permission and class scope.
    /// </summary>
    public async Task<Result<ContentVersionResponse>> VersionAsync(Guid itemId, Guid versionId, CancellationToken cancellationToken = default)
    {
        if (await queries.GetVersionAsync(itemId, versionId, cancellationToken) is not { } row
            || !ContentWorkflowPolicy.CanSee(row.Version.State, row.Version.SubmittedAt is not null, row.Version.AuthorId, access.Viewer))
        {
            return ContentErrors.VersionNotFound;
        }

        var files = await assets.ListForVersionsAsync([versionId], cancellationToken);
        // Each read returns only versions of its own content type (an McqQuestion or a CqQuestion item).
        var question = (await questions.GetAsync([versionId], cancellationToken)).GetValueOrDefault(versionId);
        var cqQuestion = question is null ? (await cqQuestions.GetAsync([versionId], cancellationToken)).GetValueOrDefault(versionId) : null;
        var video = (await videos.ForVersionsAsync([versionId], cancellationToken)).GetValueOrDefault(versionId);
        return ToResponse(row.Version, row.Translations.Select(text => text.LanguageCode), row.Translations, row.Decisions, files, question, cqQuestion, video);
    }

    /// <summary>Whether an item response carries the version's full text: the open (Draft or Submitted) and the Published version.</summary>
    internal static bool CarriesText(ContentVersion version) =>
        ContentWorkflowPolicy.IsOpen(version.State) || version.State == ContentVersionState.Published;

    private static ContentVersionResponse ToResponse(
        ContentVersion version,
        IEnumerable<string> languages,
        IEnumerable<TextNoteContent>? texts,
        IEnumerable<ContentVersionDecision> decisions,
        IEnumerable<ContentAssetRow> files,
        QuestionContent? question,
        CqQuestionContent? cqQuestion,
        ContentVideoRow? video) =>
        new(
            version.Id,
            version.Number,
            version.State.ToString(),
            version.AuthorId,
            version.SourceVersionId,
            version.RequiredLanguageCode,
            version.CreatedAt,
            version.SubmittedAt,
            version.RetractedAt,
            version.PublishedAt,
            version.SupersededAt,
            version.WithdrawnAt,
            version.WithdrawnBy,
            version.WithdrawalReasonCategory?.ToString(),
            version.WithdrawalReason,
            version.ArchivedAt,
            languages.Order(StringComparer.Ordinal).ToArray(),
            texts?.OrderBy(text => text.LanguageCode, StringComparer.Ordinal)
                .Select(text => new TextNoteTranslationResponse(text.LanguageCode, text.Title, text.Body))
                .ToArray(),
            decisions.OrderBy(decision => decision.CreatedAt)
                .Select(decision => new ContentDecisionResponse(decision.Id, decision.Kind.ToString(), decision.ActorId, decision.Text, decision.CreatedAt))
                .ToArray(),
            ContentVersionToken.Format(version.Version),
            files.Select(ContentAssetHandlers.ToResponse).ToArray(),
            question is null ? null : ToResponse(question),
            cqQuestion is null ? null : ToResponse(cqQuestion),
            version.Kind?.ToString(),
            video is null ? null : ContentVideoHandlers.ToResponse(video));

    internal static McqQuestionResponse ToResponse(QuestionContent question) =>
        new(
            question.Difficulty.ToString(),
            question.Tags.ToArray(),
            question.Options.Select((option, index) => new McqOptionResponse(
                option.Id, index + 1, option.IsCorrect, option.Texts.Select(text => new QuestionTextResponse(text.LanguageCode, text.Text)).ToArray())).ToArray(),
            question.Explanations.Select(text => new QuestionTextResponse(text.LanguageCode, text.Text)).ToArray());

    internal static CqQuestionResponse ToResponse(CqQuestionContent question) =>
        new(
            question.Difficulty.ToString(),
            question.Tags.ToArray(),
            question.TotalMarks,
            question.Parts.Select((part, index) => new CqPartResponse(
                part.Id, index + 1, part.Marks, Texts(part.Prompts), Texts(part.ModelAnswers), Texts(part.MarkingGuides))).ToArray());

    private static QuestionTextResponse[] Texts(IEnumerable<QuestionText> texts) =>
        texts.Select(text => new QuestionTextResponse(text.LanguageCode, text.Text)).ToArray();

    public async Task<PagedResponse<ContentItemSummaryResponse>> ListAsync(
        ContentAnchorKind anchorKind, Guid anchorId, ContentType? contentType, TextNoteKind? kind, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var (rows, total) = await queries.ListItemsAsync(anchorKind, anchorId, contentType, kind, access.Viewer, page, pageSize, cancellationToken);
        return new PagedResponse<ContentItemSummaryResponse>(await SummariesAsync(rows, cancellationToken), page, pageSize, total);
    }

    /// <summary>
    /// The summaries of listed items for the caller: the title and kind of each item's shown version (the read rules are
    /// applied again here, so a query bug cannot widen access).
    /// </summary>
    public async Task<ContentItemSummaryResponse[]> SummariesAsync(IReadOnlyList<ContentItemListRow> rows, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var viewer = access.Viewer;
        var languages = await LanguagesAsync(cancellationToken);
        return rows
            .Select(row => Summary(row.Item, Title(
                row.Versions
                    .Where(version => ContentWorkflowPolicy.CanSee(version.State, version.WasSubmitted, version.AuthorId, viewer))
                    .Select(version => (version.Id, version.State, version.Translations, version.Kind)),
                row.Item.PublishedVersionId,
                languages)))
            .ToArray();
    }

    private static ContentItemSummaryResponse Summary(ContentItem item, (string? Title, string? Language, TextNoteKind? Kind) title) =>
        new(item.Id, item.ContentType.ToString(), item.AnchorKind.ToString(), item.AnchorId, item.ClassId, item.Status.ToString(),
            item.PublishedVersionId, item.IsPreview, title.Title, title.Language, item.CreatedAt, ContentVersionToken.Format(item.Version),
            title.Kind?.ToString(), item.SortOrder);

    /// <summary>
    /// The title of the published version, else of the newest visible version, in the first available language, and
    /// that version's lesson kind (L2.1).
    /// </summary>
    private static (string? Title, string? Language, TextNoteKind? Kind) Title(
        IEnumerable<(Guid Id, ContentVersionState State, IReadOnlyList<TextNoteContent> Translations, TextNoteKind? Kind)> versions,
        Guid? publishedVersionId,
        IReadOnlyList<string> languages)
    {
        var ordered = versions.ToArray();
        var chosen = ordered.FirstOrDefault(version => version.Id == publishedVersionId);
        if (chosen.Translations is null)
        {
            chosen = ordered.FirstOrDefault();
        }

        if (chosen.Translations is not { Count: > 0 } texts)
        {
            return (null, null, chosen.Kind);
        }

        var text = languages.Select(language => texts.FirstOrDefault(candidate => candidate.LanguageCode == language)).FirstOrDefault(candidate => candidate is not null)
            ?? texts.OrderBy(candidate => candidate.LanguageCode, StringComparer.Ordinal).First();
        return (text.Title, text.LanguageCode, chosen.Kind);
    }

    private async Task<IReadOnlyList<string>> LanguagesAsync(CancellationToken cancellationToken)
    {
        var settings = await localization.GetAsync(cancellationToken);
        var interfaceLanguage = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        return new[] { interfaceLanguage, settings.DefaultLanguage }.Distinct(StringComparer.Ordinal).ToArray();
    }
}
