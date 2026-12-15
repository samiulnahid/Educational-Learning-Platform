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
/// L6.2 CQ authoring (owner decision L6-D11, 2026-12-15). A CQ is a content item of type <see cref="ContentType.CqQuestion"/>,
/// so it follows the whole C0 workflow (versions, submit, independent review, approve and publish, withdraw, restore,
/// archive; the class scope; one audit event per change); only creating it and editing a Draft need the CQ shape. The
/// label is the translation's title, the stem its body. The audit records the shape only, never a prompt, model answer
/// or marking guide.
/// </summary>
public sealed class CqQuestionHandlers(
    ITransactionRunner transactions,
    IContentItemRepository items,
    ICqQuestionRepository cqQuestions,
    IAcademicAnchors anchors,
    ContentAccess access,
    ContentCommands commands,
    IAuditLog auditLog,
    TimeProvider timeProvider,
    ContentItemReads reads)
{
    /// <summary>A CqQuestion item with its first Draft version (the same anchor rules as a TextNote).</summary>
    public async Task<Result<ContentItemDetailResponse>> CreateAsync(CreateCqQuestionRequest request, CancellationToken cancellationToken = default)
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
        var question = Normalize(request.Difficulty, request.Tags, request.Parts);
        var created = await transactions.ExecuteWithOutcomeAsync<Result<Guid>>(async token =>
        {
            if (!await anchors.LockClassAsync(location.ClassId, token)
                || await anchors.LocateAsync(nodeKind, request.AnchorId, token) is not { } current
                || current.ClassId != location.ClassId)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(ContentErrors.AnchorNotFound);
            }

            var now = timeProvider.GetUtcNow();
            var item = new NewContentItem(Guid.CreateVersion7(), location.ClassId, anchorKind, request.AnchorId, ContentType.CqQuestion, access.UserId, now);
            var version = new NewContentVersion(Guid.CreateVersion7(), item.Id, 1, access.UserId, null, now);
            await items.InsertItemAsync(item, token);
            await items.InsertVersionAsync(version, token);
            await items.ReplaceTranslationsAsync(version.Id, translations, now, token);
            await cqQuestions.ReplaceAsync(version.Id, question, now, token);
            auditLog.Record(ContentAudit.Item(ContentAuditEvents.ItemCreated, item.AsRow(), access.Role, Changes(version.Id, translations, question)));
            return TransactionOutcome<Result<Guid>>.Commit(item.Id);
        }, cancellationToken);
        return created.IsFailure ? created.Error! : await reads.DetailAsync(created.Value, cancellationToken);
    }

    /// <summary>
    /// Replaces the whole CQ of the caller's own Draft (label and stem translations, difficulty, tags, parts), with the
    /// version's token. The same checks and order as every version action: visible, author only, token, then a Draft of a
    /// CqQuestion item.
    /// </summary>
    public async Task<Result<ContentItemDetailResponse>> SaveDraftAsync(
        Guid itemId, Guid versionId, SaveCqQuestionDraftRequest request, CancellationToken cancellationToken = default)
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

            if (context.Item.ContentType != ContentType.CqQuestion)
            {
                return ContentErrors.WrongContentType;
            }

            if (version.State != ContentVersionState.Draft)
            {
                return ContentErrors.VersionNotEditable;
            }

            var translations = ContentTranslations.Normalize(request.Translations);
            var question = Normalize(request.Difficulty, request.Tags, request.Parts);
            await items.ReplaceTranslationsAsync(version.Id, translations, context.Now, token);
            await cqQuestions.ReplaceAsync(version.Id, question, context.Now, token);
            auditLog.Record(ContentAudit.Version(ContentAuditEvents.DraftUpdated, context.Item, version.Id, version.Number, access.Role,
                Changes(null, translations, question)));
            return true;
        }, timeProvider, cancellationToken);
        return result.IsFailure ? result.Error! : await reads.DetailAsync(itemId, cancellationToken);
    }

    /// <summary>The normalized CQ of a request (the validators already rejected invalid ones); new part ids.</summary>
    internal static CqQuestionContent Normalize(string difficulty, IReadOnlyList<string> tags, IReadOnlyList<CqPartInput> parts)
    {
        if (!ContentWorkflowPolicy.TryParseDifficulty(difficulty, out var parsed))
        {
            throw new ArgumentException("Invalid difficulty.", nameof(difficulty));
        }

        return new CqQuestionContent(
            parsed,
            tags.Select(tag => QuestionRules.NormalizeTag(tag) ?? throw new ArgumentException("Invalid tag.", nameof(tags))).ToArray(),
            parts.Select(part => new CqPartContent(
                Guid.CreateVersion7(),
                CqRules.IsValidMarks(part.Marks) ? part.Marks : throw new ArgumentException("Invalid marks.", nameof(parts)),
                Texts(part.Prompts, CqRules.NormalizePrompt),
                Texts(part.ModelAnswers, CqRules.NormalizeModelAnswer),
                Texts(part.MarkingGuides, CqRules.NormalizeMarkingGuide))).ToArray());
    }

    private static QuestionText[] Texts(IReadOnlyList<QuestionTextInput> texts, Func<string?, string?> normalize) =>
        texts.Select(text => new QuestionText(text.LanguageCode, normalize(text.Text) ?? throw new ArgumentException("Invalid text.", nameof(texts))))
            .OrderBy(text => text.LanguageCode, StringComparer.Ordinal)
            .ToArray();

    /// <summary>What the audit event records: languages and the shape of the CQ, never a prompt, model answer or marking guide.</summary>
    private static Dictionary<string, object?> Changes(Guid? versionId, IEnumerable<TextNoteContent> translations, CqQuestionContent question)
    {
        var changes = new Dictionary<string, object?>
        {
            ["languages"] = ContentAudit.Languages(translations),
            ["difficulty"] = question.Difficulty.ToString(),
            ["tags"] = question.Tags.ToArray(),
            ["partCount"] = question.Parts.Count,
            ["totalMarks"] = question.TotalMarks,
        };
        if (versionId is not null)
        {
            changes["versionId"] = versionId;
        }

        return changes;
    }
}
