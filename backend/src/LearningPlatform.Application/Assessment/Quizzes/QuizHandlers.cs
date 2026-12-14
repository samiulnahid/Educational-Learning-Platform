using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Assessment.Quizzes;

/// <summary>
/// L5 practice quizzes, admin side (owner decisions of 2026-12-14). Writes need <c>quiz.manage</c> (the preview
/// designation <c>content.preview</c>; both checked by the API); reads need either. Every quiz is in the caller's class
/// scope or answered as not found. A quiz is rules, never a fixed list: each attempt picks its own questions from the
/// published pool at or below the anchor. Edits only while Draft and only by the quiz's author; publishing is the review
/// step: another <c>quiz.manage</c> holder, never the author (reviewer ≠ author for every role, SuperAdmin included, as
/// for content; <c>422 assessment.quiz.self_publish_forbidden</c>; the database checks it too). Publishing checks that the
/// anchor is publishable, that a title exists in the platform default language and that the pool can fill the rules now.
/// Unpublish returns it to Draft (its author edits it again; another reviewer republishes); Archived is final. Every
/// change takes the quiz's token and is audited in the same transaction.
/// </summary>
public sealed class QuizHandlers(
    ITransactionRunner transactions,
    IQuizRepository quizzes,
    IQuizReadQueries reads,
    IAcademicAnchors anchors,
    ContentAccess access,
    ILocalizationSettingsReader localization,
    IAuditLog auditLog,
    TimeProvider timeProvider)
{
    public async Task<Result<PagedResponse<QuizResponse>>> ListAsync(QuizListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!CanRead)
        {
            return ContentErrors.Forbidden;
        }

        ContentWorkflowPolicy.TryParseAnchorKind(request.AnchorKind, out var anchorKind);
        var anchorId = request.AnchorId!.Value;
        if (await anchors.LocateAsync(ContentWorkflowPolicy.NodeKindOf(anchorKind), anchorId, cancellationToken) is not { } location
            || !await access.CanAccessClassAsync(location.ClassId, cancellationToken))
        {
            return ContentErrors.AnchorNotFound;
        }

        var (rows, total) = await reads.ListAsync(anchorKind, anchorId, publishedOnly: false, request.Page, request.PageSize, cancellationToken);
        // Every quiz of one anchor has the same pool: read once.
        var pool = rows.Count == 0 ? [] : await reads.GetPoolAsync(location.ClassId, anchorKind, anchorId, cancellationToken);
        return new PagedResponse<QuizResponse>(rows.Select(row => ToResponse(row, pool)).ToArray(), request.Page, request.PageSize, total);
    }

    public async Task<Result<QuizResponse>> GetAsync(Guid quizId, CancellationToken cancellationToken = default)
    {
        if (!CanRead)
        {
            return ContentErrors.Forbidden;
        }

        var classId = await quizzes.LocateAsync(quizId, cancellationToken);
        return classId is null || !await access.CanAccessClassAsync(classId.Value, cancellationToken)
            ? AssessmentErrors.QuizNotFound
            : await DetailAsync(quizId, cancellationToken);
    }

    /// <summary>A Draft quiz anchored to an L1 node or a Class of the caller's scope (the anchor need not be published yet).</summary>
    public async Task<Result<QuizResponse>> CreateAsync(CreateQuizRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ContentWorkflowPolicy.TryParseAnchorKind(request.AnchorKind, out var anchorKind);
        var nodeKind = ContentWorkflowPolicy.NodeKindOf(anchorKind);
        var location = await anchors.LocateAsync(nodeKind, request.AnchorId, cancellationToken);
        if (location is null || !await access.CanAccessClassAsync(location.ClassId, cancellationToken))
        {
            return ContentErrors.AnchorNotFound;
        }

        var texts = NormalizeTexts(request.Translations);
        var rules = NormalizeRules(request.Rules);
        var created = await transactions.ExecuteWithOutcomeAsync<Result<Guid>>(async token =>
        {
            if (!await anchors.LockClassAsync(location.ClassId, token)
                || await anchors.LocateAsync(nodeKind, request.AnchorId, token) is not { } current
                || current.ClassId != location.ClassId)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(ContentErrors.AnchorNotFound);
            }

            var now = timeProvider.GetUtcNow();
            var quiz = new NewQuiz(Guid.CreateVersion7(), location.ClassId, anchorKind, request.AnchorId, access.UserId, now);
            await quizzes.InsertAsync(quiz, token);
            await quizzes.ReplaceContentAsync(quiz.Id, texts, rules, now, token);
            auditLog.Record(Audit(AssessmentAuditEvents.QuizCreated, quiz.Id, quiz.ClassId, anchorKind, quiz.AnchorId, ContentChanges(texts, rules)));
            return TransactionOutcome<Result<Guid>>.Commit(quiz.Id);
        }, cancellationToken);
        return created.IsFailure ? created.Error! : await DetailAsync(created.Value, cancellationToken);
    }

    public Task<Result<QuizResponse>> UpdateAsync(Guid quizId, UpdateQuizRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync(quizId, request.Version, QuizActor.Author, async (quiz, now, token) =>
        {
            if (quiz.Status != QuizStatus.Draft)
            {
                return quiz.Status == QuizStatus.Archived ? AssessmentErrors.QuizArchived : AssessmentErrors.QuizNotEditable;
            }

            var texts = NormalizeTexts(request.Translations);
            var rules = NormalizeRules(request.Rules);
            await quizzes.ReplaceContentAsync(quiz.Id, texts, rules, now, token);
            auditLog.Record(Audit(AssessmentAuditEvents.QuizUpdated, quiz, ContentChanges(texts, rules)));
            return true;
        }, cancellationToken);
    }

    public Task<Result<QuizResponse>> PublishAsync(Guid quizId, QuizActionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync(quizId, request.Version, QuizActor.Reviewer, async (quiz, now, token) =>
        {
            if (quiz.Status != QuizStatus.Draft)
            {
                return quiz.Status == QuizStatus.Archived ? AssessmentErrors.QuizArchived : AssessmentErrors.QuizInvalidTransition;
            }

            switch (await anchors.CheckPublishableAsync(ContentWorkflowPolicy.NodeKindOf(quiz.AnchorKind), quiz.AnchorId, token))
            {
                case AnchorPublishability.NotFound:
                    return ContentErrors.AnchorNotFound;
                case AnchorPublishability.EditionNotActive:
                    return ContentErrors.AnchorEditionNotActive;
                case AnchorPublishability.NotPublished:
                    return ContentErrors.AnchorNotPublished;
            }

            var required = (await localization.GetAsync(token)).DefaultLanguage;
            if (!quiz.Texts.Any(text => text.LanguageCode == required))
            {
                return AssessmentErrors.QuizTitleRequiredLanguage;
            }

            if (!QuizSelection.CanFill(quiz.Rules, await reads.GetPoolAsync(quiz.ClassId, quiz.AnchorKind, quiz.AnchorId, token)))
            {
                return AssessmentErrors.QuizNotEnoughQuestions;
            }

            await quizzes.PublishAsync(quiz.Id, access.UserId, now, token);
            auditLog.Record(Audit(AssessmentAuditEvents.QuizPublished, quiz,
                new Dictionary<string, object?> { ["questionCount"] = quiz.QuestionCount, ["authorId"] = quiz.CreatedBy }));
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Back to Draft: Students no longer see it, its preview designation and its publisher are cleared (a republish needs
    /// a new reviewer; the cleared publisher is kept in this audit event), submitted results stay.
    /// </summary>
    public Task<Result<QuizResponse>> UnpublishAsync(Guid quizId, QuizActionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync(quizId, request.Version, QuizActor.Any, async (quiz, now, token) =>
        {
            if (quiz.Status != QuizStatus.Published)
            {
                return quiz.Status == QuizStatus.Archived ? AssessmentErrors.QuizArchived : AssessmentErrors.QuizInvalidTransition;
            }

            await quizzes.SetStatusAsync(quiz.Id, QuizStatus.Published, QuizStatus.Draft, now, token);
            auditLog.Record(Audit(AssessmentAuditEvents.QuizUnpublished, quiz,
                new Dictionary<string, object?> { ["previewCleared"] = quiz.IsPreview, ["publisherCleared"] = quiz.PublishedBy }));
            return true;
        }, cancellationToken);
    }

    /// <summary>Final: the quiz is no longer offered or edited; its publisher is cleared (kept in this audit event); its attempts and results stay.</summary>
    public Task<Result<QuizResponse>> ArchiveAsync(Guid quizId, QuizActionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync(quizId, request.Version, QuizActor.Any, async (quiz, now, token) =>
        {
            if (quiz.Status == QuizStatus.Archived)
            {
                return AssessmentErrors.QuizArchived;
            }

            await quizzes.SetStatusAsync(quiz.Id, quiz.Status, QuizStatus.Archived, now, token);
            auditLog.Record(Audit(AssessmentAuditEvents.QuizArchived, quiz,
                new Dictionary<string, object?> { ["from"] = quiz.Status.ToString(), ["previewCleared"] = quiz.IsPreview, ["publisherCleared"] = quiz.PublishedBy }));
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Sets or clears the free-preview designation (<c>content.preview</c>): setting needs a Published quiz; clearing works
    /// in any state but Archived. The same value again changes and audits nothing.
    /// </summary>
    public Task<Result<QuizResponse>> SetPreviewAsync(Guid quizId, SetQuizPreviewRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync(quizId, request.Version, QuizActor.Any, async (quiz, now, token) =>
        {
            if (quiz.Status == QuizStatus.Archived)
            {
                return AssessmentErrors.QuizArchived;
            }

            if (request.Preview == quiz.IsPreview)
            {
                return true;
            }

            if (request.Preview && quiz.Status != QuizStatus.Published)
            {
                return AssessmentErrors.QuizPreviewNotPublished;
            }

            await quizzes.SetPreviewAsync(quiz.Id, request.Preview, token);
            auditLog.Record(Audit(request.Preview ? AssessmentAuditEvents.QuizPreviewSet : AssessmentAuditEvents.QuizPreviewCleared, quiz,
                new Dictionary<string, object?> { ["preview"] = request.Preview }));
            return true;
        }, cancellationToken);
    }

    // ---- Shared ----

    private bool CanRead => access.Has(Permissions.QuizManage) || access.Has(Permissions.ContentPreview);

    /// <summary>
    /// The write path of every change to an existing quiz: locate without a lock (out of scope: 404), then one
    /// transaction with the class lock first and the quiz row lock second; the actor rule and then the token are checked
    /// on the locked row.
    /// </summary>
    private async Task<Result<QuizResponse>> RunAsync(
        Guid quizId, string? version, QuizActor actor, Func<QuizRow, DateTimeOffset, CancellationToken, Task<Result<bool>>> change, CancellationToken cancellationToken)
    {
        var classId = await quizzes.LocateAsync(quizId, cancellationToken);
        if (classId is null || !await access.CanAccessClassAsync(classId.Value, cancellationToken))
        {
            return AssessmentErrors.QuizNotFound;
        }

        var result = await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async token =>
        {
            if (!await anchors.LockClassAsync(classId.Value, token) || await quizzes.LockAsync(quizId, shared: false, token) is not { } quiz)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.QuizNotFound);
            }

            // The same order as content versions: who may act first, then the token.
            if (actor == QuizActor.Author && quiz.CreatedBy != access.UserId)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.QuizAuthorOnly);
            }

            if (actor == QuizActor.Reviewer && !ContentWorkflowPolicy.IsIndependent(access.UserId, quiz.CreatedBy))
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.QuizSelfPublishForbidden);
            }

            if (!ContentVersionToken.Matches(version, quiz.Version))
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.QuizVersionConflict);
            }

            var outcome = await change(quiz, timeProvider.GetUtcNow(), token);
            return outcome.IsFailure ? TransactionOutcome<Result<bool>>.Rollback(outcome) : TransactionOutcome<Result<bool>>.Commit(outcome);
        }, cancellationToken);
        return result.IsFailure ? result.Error! : await DetailAsync(quizId, cancellationToken);
    }

    private async Task<Result<QuizResponse>> DetailAsync(Guid quizId, CancellationToken cancellationToken)
    {
        if (await reads.GetAsync(quizId, cancellationToken) is not { } quiz)
        {
            return AssessmentErrors.QuizNotFound;
        }

        var pool = await reads.GetPoolAsync(quiz.ClassId, quiz.AnchorKind, quiz.AnchorId, cancellationToken);
        return ToResponse(quiz, pool);
    }

    private static QuizResponse ToResponse(QuizRow quiz, IReadOnlyList<PoolQuestion> pool)
    {
        var available = QuizSelection.Available(quiz.Rules, pool);
        return new QuizResponse(
            quiz.Id,
            quiz.ClassId,
            quiz.AnchorKind.ToString(),
            quiz.AnchorId,
            quiz.Status.ToString(),
            quiz.IsPreview,
            quiz.Texts.Select(text => new QuizTranslationResponse(text.LanguageCode, text.Title, text.Description)).ToArray(),
            quiz.Rules.Select((rule, index) => new QuizRuleResponse(index + 1, rule.Difficulty?.ToString(), rule.QuestionCount, available[index])).ToArray(),
            quiz.QuestionCount,
            quiz.CreatedBy,
            quiz.CreatedAt,
            quiz.PublishedAt,
            quiz.PublishedBy,
            ContentVersionToken.Format(quiz.Version));
    }

    internal static QuizText[] NormalizeTexts(IReadOnlyList<QuizTranslationInput> translations) =>
        translations
            .Select(text => new QuizText(
                text.LanguageCode,
                QuizRules.NormalizeTitle(text.Title) ?? throw new ArgumentException("Invalid title.", nameof(translations)),
                QuizRules.NormalizeDescription(text.Description)))
            .OrderBy(text => text.LanguageCode, StringComparer.Ordinal)
            .ToArray();

    internal static QuizRuleRow[] NormalizeRules(IReadOnlyList<QuizRuleInput> rules) =>
        rules.Select(rule => new QuizRuleRow(
            rule.Difficulty is null ? null
                : ContentWorkflowPolicy.TryParseDifficulty(rule.Difficulty, out var difficulty) ? difficulty
                : throw new ArgumentException("Invalid difficulty.", nameof(rules)),
            rule.QuestionCount)).ToArray();

    private static Dictionary<string, object?> ContentChanges(IReadOnlyList<QuizText> texts, IReadOnlyList<QuizRuleRow> rules) => new()
    {
        ["languages"] = texts.Select(text => text.LanguageCode).ToArray(),
        ["rules"] = rules.Select(rule => $"{rule.Difficulty?.ToString() ?? "Any"}:{rule.QuestionCount}").ToArray(),
    };

    private AuditEvent Audit(string action, QuizRow quiz, IReadOnlyDictionary<string, object?>? changes = null) =>
        Audit(action, quiz.Id, quiz.ClassId, quiz.AnchorKind, quiz.AnchorId, changes);

    private AuditEvent Audit(string action, Guid quizId, Guid classId, ContentAnchorKind anchorKind, Guid anchorId, IReadOnlyDictionary<string, object?>? changes) =>
        new(action, AuditOutcome.Success)
        {
            ActorRole = access.Role,
            EntityType = AssessmentAuditEvents.EntityQuiz,
            EntityId = quizId.ToString(),
            Metadata = new Dictionary<string, object?>
            {
                ["classId"] = classId,
                ["anchorKind"] = anchorKind.ToString(),
                ["anchorId"] = anchorId,
            },
            Changes = changes,
        };
}

/// <summary>Who may make a change: the quiz's author (Draft edits), a reviewer who is not its author (publish), or any holder of the action's permission.</summary>
internal enum QuizActor
{
    Any,
    Author,
    Reviewer,
}
