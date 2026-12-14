using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content.Items;
using LearningPlatform.Application.Content.Versions;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Questions;

/// <summary>
/// The L4 question bank (owner decisions of 2026-12-14). An MCQ question is a content item of type
/// <see cref="ContentType.McqQuestion"/>, so it follows the whole C0 workflow (versions, submit, independent review,
/// approve and publish, withdraw, restore, archive; the class scope; one audit event per change); only creating it and
/// editing a Draft need the question shape. The label is the translation's title, the stem its body.
/// </summary>
public sealed class QuestionHandlers(
    ITransactionRunner transactions,
    IContentItemRepository items,
    IQuestionRepository questions,
    IQuestionReadQueries questionReads,
    IContentReadQueries contentReads,
    IAcademicAnchors anchors,
    ContentAccess access,
    ContentCommands commands,
    IAuditLog auditLog,
    TimeProvider timeProvider,
    ContentItemReads reads)
{
    /// <summary>An McqQuestion item with its first Draft version (the same anchor rules as a TextNote).</summary>
    public async Task<Result<ContentItemDetailResponse>> CreateAsync(CreateMcqQuestionRequest request, CancellationToken cancellationToken = default)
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
        var question = Normalize(request.Difficulty, request.Tags, request.Options, request.Explanations);
        var created = await transactions.ExecuteWithOutcomeAsync<Result<Guid>>(async token =>
        {
            if (!await anchors.LockClassAsync(location.ClassId, token)
                || await anchors.LocateAsync(nodeKind, request.AnchorId, token) is not { } current
                || current.ClassId != location.ClassId)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(ContentErrors.AnchorNotFound);
            }

            var now = timeProvider.GetUtcNow();
            var item = new NewContentItem(Guid.CreateVersion7(), location.ClassId, anchorKind, request.AnchorId, ContentType.McqQuestion, access.UserId, now);
            var version = new NewContentVersion(Guid.CreateVersion7(), item.Id, 1, access.UserId, null, now);
            await items.InsertItemAsync(item, token);
            await items.InsertVersionAsync(version, token);
            await items.ReplaceTranslationsAsync(version.Id, translations, now, token);
            await questions.ReplaceAsync(version.Id, question, now, token);
            auditLog.Record(ContentAudit.Item(ContentAuditEvents.ItemCreated, item.AsRow(), access.Role, Changes(version.Id, translations, question)));
            return TransactionOutcome<Result<Guid>>.Commit(item.Id);
        }, cancellationToken);
        return created.IsFailure ? created.Error! : await reads.DetailAsync(created.Value, cancellationToken);
    }

    /// <summary>
    /// Replaces the whole question of the caller's own Draft (label and stem translations, difficulty, tags, options,
    /// explanations), with the version's token. The same checks and order as every version action: visible, author only,
    /// token, then a Draft of an McqQuestion item.
    /// </summary>
    public async Task<Result<ContentItemDetailResponse>> SaveDraftAsync(
        Guid itemId, Guid versionId, SaveMcqQuestionDraftRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await commands.RunAsync<bool>(itemId, async (context, token) =>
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

            if (!ContentVersionToken.Matches(request.Version, version.Version))
            {
                return ContentErrors.VersionConflict;
            }

            if (context.Item.ContentType != ContentType.McqQuestion)
            {
                return ContentErrors.WrongContentType;
            }

            if (version.State != ContentVersionState.Draft)
            {
                return ContentErrors.VersionNotEditable;
            }

            var translations = ContentTranslations.Normalize(request.Translations);
            var question = Normalize(request.Difficulty, request.Tags, request.Options, request.Explanations);
            await items.ReplaceTranslationsAsync(version.Id, translations, context.Now, token);
            await questions.ReplaceAsync(version.Id, question, context.Now, token);
            auditLog.Record(ContentAudit.Version(ContentAuditEvents.DraftUpdated, context.Item, version.Id, version.Number, access.Role,
                Changes(null, translations, question)));
            return true;
        }, timeProvider, cancellationToken);
        return result.IsFailure ? result.Error! : await reads.DetailAsync(itemId, cancellationToken);
    }

    /// <summary>
    /// OB-41: other questions of the item's class whose stem is exactly the same text as a stem of this item's newest
    /// visible version (per language, normalized). A warning for the author only; nothing is merged or blocked.
    /// </summary>
    public async Task<Result<IReadOnlyList<QuestionDuplicateResponse>>> DuplicatesAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        if (!access.HasAnyContentPermission)
        {
            return ContentErrors.Forbidden;
        }

        var classId = await items.LocateItemAsync(itemId, cancellationToken);
        if (classId is null || !await access.CanAccessClassAsync(classId.Value, cancellationToken)
            || await contentReads.GetItemAsync(itemId, cancellationToken) is not { } detail)
        {
            return ContentErrors.ItemNotFound;
        }

        var viewer = access.Viewer;
        var newest = detail.Versions
            .Where(version => ContentWorkflowPolicy.CanSee(version.State, version.SubmittedAt is not null, version.AuthorId, viewer))
            .MaxBy(version => version.Number);
        if (newest is null)
        {
            return ContentErrors.ItemNotFound;
        }

        if (detail.Item.ContentType != ContentType.McqQuestion)
        {
            return ContentErrors.WrongContentType;
        }

        var stems = (await contentReads.GetTranslationsAsync([newest.Id], cancellationToken))
            .Select(text => new QuestionStemKey(text.Text.LanguageCode, QuestionRules.DuplicateKey(text.Text.Body)))
            .ToArray();
        var duplicates = await questionReads.FindDuplicatesAsync(classId.Value, itemId, stems, access.UserId, cancellationToken);
        return duplicates.Select(row => new QuestionDuplicateResponse(row.ItemId, row.Title, row.LanguageCode)).ToArray();
    }

    /// <summary>The normalized question of a request (the validators already rejected invalid ones); new option ids.</summary>
    internal static QuestionContent Normalize(
        string difficulty, IReadOnlyList<string> tags, IReadOnlyList<McqOptionInput> options, IReadOnlyList<QuestionTextInput> explanations)
    {
        if (!ContentWorkflowPolicy.TryParseDifficulty(difficulty, out var parsed))
        {
            throw new ArgumentException("Invalid difficulty.", nameof(difficulty));
        }

        return new QuestionContent(
            parsed,
            tags.Select(tag => QuestionRules.NormalizeTag(tag) ?? throw new ArgumentException("Invalid tag.", nameof(tags))).ToArray(),
            options.Select(option => new QuestionOptionContent(
                Guid.CreateVersion7(),
                option.IsCorrect,
                Texts(option.Texts, QuestionRules.NormalizeOptionText))).ToArray(),
            Texts(explanations, QuestionRules.NormalizeExplanation));
    }

    private static QuestionText[] Texts(IReadOnlyList<QuestionTextInput> texts, Func<string?, string?> normalize) =>
        texts.Select(text => new QuestionText(text.LanguageCode, normalize(text.Text) ?? throw new ArgumentException("Invalid text.", nameof(texts))))
            .OrderBy(text => text.LanguageCode, StringComparer.Ordinal)
            .ToArray();

    /// <summary>What the audit event records: languages and the shape of the question, never the texts or the key.</summary>
    private static Dictionary<string, object?> Changes(Guid? versionId, IEnumerable<TextNoteContent> translations, QuestionContent question)
    {
        var changes = new Dictionary<string, object?>
        {
            ["languages"] = ContentAudit.Languages(translations),
            ["difficulty"] = question.Difficulty.ToString(),
            ["tags"] = question.Tags.ToArray(),
            ["optionCount"] = question.Options.Count,
            ["correctOptionCount"] = question.Options.Count(option => option.IsCorrect),
        };
        if (versionId is not null)
        {
            changes["versionId"] = versionId;
        }

        return changes;
    }
}
