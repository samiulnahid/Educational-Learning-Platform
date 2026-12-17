using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Assessment.Attempts;
using LearningPlatform.Application.Assessment.Quizzes;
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

namespace LearningPlatform.Application.Assessment.Tests;

/// <summary>
/// L6.1 timed and scheduled MCQ tests, admin side (owner decisions of 2026-12-15). Writes need <c>exam.manage</c> (the
/// preview designation <c>content.preview</c>; both checked by the API); reads need either. Every test is in the
/// caller's class scope or answered as not found.
/// <para>
/// A test is a fixed list of question items chosen by its author while it is a Draft. Publishing is the review step:
/// another <c>exam.manage</c> holder, never the author (SuperAdmin included; the database checks it). It needs a
/// publishable anchor, a title in the platform default language, a window that has not closed, and every question
/// published, visible at or below the anchor and reserved for tests; it then pins each question's current published
/// version. Unpublishing is possible only before any Student attempt (so the pinned versions of a test with attempts never
/// change); archiving is final. Reserving a question keeps it out of practice quizzes; it cannot be released while a
/// published test whose window has not closed uses it. Every change is audited in the same transaction.
/// </para>
/// <para>
/// L6.3 (L6-D16, L6-D17, L6-D20): a test may also hold CQ items, mixed with MCQs (CQs are never in practice quizzes, so
/// they need no reservation). The results of a test with CQs are released only by an explicit release (exam.manage) once
/// its window has closed and every CQ answer is graded; an MCQ-only test keeps releasing at its close.
/// </para>
/// </summary>
public sealed class TestHandlers(
    ITransactionRunner transactions,
    ITestRepository tests,
    ITestReadQueries reads,
    IAcademicAnchors anchors,
    ContentAccess access,
    ILocalizationSettingsReader localization,
    IAuditLog auditLog,
    TimeProvider timeProvider,
    TestAttemptFinisher finisher)
{
    public async Task<Result<PagedResponse<TestResponse>>> ListAsync(TestListRequest request, CancellationToken cancellationToken = default)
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
        var responses = await ToResponsesAsync(rows, cancellationToken);
        return new PagedResponse<TestResponse>(responses, request.Page, request.PageSize, total);
    }

    public async Task<Result<TestResponse>> GetAsync(Guid testId, CancellationToken cancellationToken = default)
    {
        if (!CanRead)
        {
            return ContentErrors.Forbidden;
        }

        var classId = await tests.LocateAsync(testId, cancellationToken);
        return classId is null || !await access.CanAccessClassAsync(classId.Value, cancellationToken)
            ? AssessmentErrors.TestNotFound
            : await DetailAsync(testId, cancellationToken);
    }

    /// <summary>The published MCQ (with their reservation) and CQ questions at or below an anchor of the caller's scope (exam.manage).</summary>
    public async Task<Result<IReadOnlyList<TestQuestionCandidateResponse>>> CandidatesAsync(TestQuestionCandidateListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ContentWorkflowPolicy.TryParseAnchorKind(request.AnchorKind, out var anchorKind);
        var anchorId = request.AnchorId!.Value;
        if (await anchors.LocateAsync(ContentWorkflowPolicy.NodeKindOf(anchorKind), anchorId, cancellationToken) is not { } location
            || !await access.CanAccessClassAsync(location.ClassId, cancellationToken))
        {
            return ContentErrors.AnchorNotFound;
        }

        var language = (await localization.GetAsync(cancellationToken)).DefaultLanguage;
        var candidates = await reads.GetCandidatesAsync(location.ClassId, anchorKind, anchorId, cancellationToken);
        return candidates
            .Select(candidate => new TestQuestionCandidateResponse(
                candidate.ItemId, candidate.VersionId, TitleOf(candidate.Titles, language), candidate.Difficulty.ToString(), candidate.IsReserved,
                candidate.ContentType.ToString()))
            .ToArray();
    }

    /// <summary>A Draft test anchored to an L1 node or a Class of the caller's scope (the anchor need not be published yet).</summary>
    public async Task<Result<TestResponse>> CreateAsync(CreateTestRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ContentWorkflowPolicy.TryParseAnchorKind(request.AnchorKind, out var anchorKind);
        var nodeKind = ContentWorkflowPolicy.NodeKindOf(anchorKind);
        var location = await anchors.LocateAsync(nodeKind, request.AnchorId, cancellationToken);
        if (location is null || !await access.CanAccessClassAsync(location.ClassId, cancellationToken))
        {
            return ContentErrors.AnchorNotFound;
        }

        var texts = QuizHandlers.NormalizeTexts(request.Translations);
        var settings = new TestSettings(request.DurationMinutes, request.OpensAt.ToUniversalTime(), request.ClosesAt.ToUniversalTime(), request.MaxAttempts);
        var created = await transactions.ExecuteWithOutcomeAsync<Result<Guid>>(async token =>
        {
            if (!await anchors.LockClassAsync(location.ClassId, token)
                || await anchors.LocateAsync(nodeKind, request.AnchorId, token) is not { } current
                || current.ClassId != location.ClassId)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(ContentErrors.AnchorNotFound);
            }

            if (!await AreQuestionsOfClassAsync(request.QuestionItemIds, location.ClassId, token))
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AssessmentErrors.TestQuestionInvalid);
            }

            var now = timeProvider.GetUtcNow();
            var test = new NewTest(Guid.CreateVersion7(), location.ClassId, anchorKind, request.AnchorId, access.UserId, now);
            await tests.InsertAsync(test, settings, token);
            await tests.ReplaceContentAsync(test.Id, texts, settings, request.QuestionItemIds, now, token);
            auditLog.Record(Audit(AssessmentAuditEvents.TestCreated, AssessmentAuditEvents.EntityTest, test.Id, test.ClassId, anchorKind, test.AnchorId,
                ContentChanges(texts, settings, request.QuestionItemIds)));
            return TransactionOutcome<Result<Guid>>.Commit(test.Id);
        }, cancellationToken);
        return created.IsFailure ? created.Error! : await DetailAsync(created.Value, cancellationToken);
    }

    public Task<Result<TestResponse>> UpdateAsync(Guid testId, UpdateTestRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync(testId, request.Version, TestActor.Author, async (test, now, token) =>
        {
            if (test.Status != QuizStatus.Draft)
            {
                return test.Status == QuizStatus.Archived ? AssessmentErrors.TestArchived : AssessmentErrors.TestNotEditable;
            }

            if (!await AreQuestionsOfClassAsync(request.QuestionItemIds, test.ClassId, token))
            {
                return AssessmentErrors.TestQuestionInvalid;
            }

            var texts = QuizHandlers.NormalizeTexts(request.Translations);
            var settings = new TestSettings(request.DurationMinutes, request.OpensAt.ToUniversalTime(), request.ClosesAt.ToUniversalTime(), request.MaxAttempts);
            await tests.ReplaceContentAsync(test.Id, texts, settings, request.QuestionItemIds, now, token);
            auditLog.Record(Audit(AssessmentAuditEvents.TestUpdated, test, ContentChanges(texts, settings, request.QuestionItemIds)));
            return true;
        }, cancellationToken);
    }

    public Task<Result<TestResponse>> PublishAsync(Guid testId, TestActionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync(testId, request.Version, TestActor.Reviewer, async (test, now, token) =>
        {
            if (test.Status != QuizStatus.Draft)
            {
                return test.Status == QuizStatus.Archived ? AssessmentErrors.TestArchived : AssessmentErrors.TestInvalidTransition;
            }

            switch (await anchors.CheckPublishableAsync(ContentWorkflowPolicy.NodeKindOf(test.AnchorKind), test.AnchorId, token))
            {
                case AnchorPublishability.NotFound:
                    return ContentErrors.AnchorNotFound;
                case AnchorPublishability.EditionNotActive:
                    return ContentErrors.AnchorEditionNotActive;
                case AnchorPublishability.NotPublished:
                    return ContentErrors.AnchorNotPublished;
            }

            var required = (await localization.GetAsync(token)).DefaultLanguage;
            if (!test.Texts.Any(text => text.LanguageCode == required))
            {
                return AssessmentErrors.TestTitleRequiredLanguage;
            }

            if (now >= test.Settings.ClosesAt)
            {
                return AssessmentErrors.TestWindowPassed;
            }

            var itemIds = test.Questions.Select(question => question.ItemId).ToArray();
            if (itemIds.Length == 0)
            {
                return AssessmentErrors.TestQuestionUnavailable;
            }

            // The pool rules of the anchor: published, the item's own anchor chain visible, at or below the test's anchor.
            var visible = (await reads.GetCandidatesAsync(test.ClassId, test.AnchorKind, test.AnchorId, token)).Select(candidate => candidate.ItemId).ToHashSet();
            if (!itemIds.All(visible.Contains))
            {
                return AssessmentErrors.TestQuestionUnavailable;
            }

            // FOR SHARE on the reservations (a release waits) and on the versions (a withdrawal or supersede waits). L6.3: only
            // the MCQs need a reservation (CQs are never offered in practice quizzes).
            var mcqIds = test.Questions.Where(question => question.ContentType == ContentType.McqQuestion).Select(question => question.ItemId).ToArray();
            var reserved = await tests.LockReservedAsync(mcqIds, token);
            if (!mcqIds.All(reserved.Contains))
            {
                return AssessmentErrors.TestQuestionNotReserved;
            }

            var versions = await tests.LockPublishedVersionsAsync(itemIds, token);
            if (!itemIds.All(versions.ContainsKey))
            {
                return AssessmentErrors.TestQuestionUnavailable;
            }

            await tests.PinAsync(test.Id, test.Questions.ToDictionary(question => question.Position, question => versions[question.ItemId]), token);
            await tests.PublishAsync(test.Id, access.UserId, now, token);
            auditLog.Record(Audit(AssessmentAuditEvents.TestPublished, test, new Dictionary<string, object?>
            {
                ["questionCount"] = itemIds.Length,
                ["authorId"] = test.CreatedBy,
                ["opensAt"] = test.Settings.OpensAt,
                ["closesAt"] = test.Settings.ClosesAt,
                ["durationMinutes"] = test.Settings.DurationMinutes,
                ["maxAttempts"] = test.Settings.MaxAttempts,
            }));
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Back to Draft, only while no Student has started it: the pinned versions, the preview designation and the publisher
    /// are cleared (a republish pins again and needs a new reviewer; the cleared publisher is kept in this audit event).
    /// </summary>
    public Task<Result<TestResponse>> UnpublishAsync(Guid testId, TestActionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync(testId, request.Version, TestActor.Any, async (test, now, token) =>
        {
            if (test.Status != QuizStatus.Published)
            {
                return test.Status == QuizStatus.Archived ? AssessmentErrors.TestArchived : AssessmentErrors.TestInvalidTransition;
            }

            // The test row is locked FOR UPDATE, and every start takes it FOR SHARE first: no attempt can appear meanwhile.
            if (await tests.CountAttemptsAsync(test.Id, token) > 0)
            {
                return AssessmentErrors.TestHasAttempts;
            }

            await tests.UnpublishAsync(test.Id, now, token);
            auditLog.Record(Audit(AssessmentAuditEvents.TestUnpublished, test,
                new Dictionary<string, object?> { ["previewCleared"] = test.IsPreview, ["publisherCleared"] = test.PublishedBy }));
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Final: the test is no longer offered or edited (an attempt in progress can no longer be continued); its publisher
    /// is cleared (kept in this audit event); its pinned questions, attempts and results stay.
    /// </summary>
    public Task<Result<TestResponse>> ArchiveAsync(Guid testId, TestActionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync(testId, request.Version, TestActor.Any, async (test, now, token) =>
        {
            if (test.Status == QuizStatus.Archived)
            {
                return AssessmentErrors.TestArchived;
            }

            await tests.ArchiveAsync(test.Id, test.Status, now, token);
            auditLog.Record(Audit(AssessmentAuditEvents.TestArchived, test,
                new Dictionary<string, object?> { ["from"] = test.Status.ToString(), ["previewCleared"] = test.IsPreview, ["publisherCleared"] = test.PublishedBy }));
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Sets or clears the free-preview designation (<c>content.preview</c>): setting needs a Published test; clearing works
    /// in any state but Archived. The same value again changes and audits nothing.
    /// </summary>
    public Task<Result<TestResponse>> SetPreviewAsync(Guid testId, SetTestPreviewRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return RunAsync(testId, request.Version, TestActor.Any, async (test, now, token) =>
        {
            if (test.Status == QuizStatus.Archived)
            {
                return AssessmentErrors.TestArchived;
            }

            if (request.Preview == test.IsPreview)
            {
                return true;
            }

            if (request.Preview && test.Status != QuizStatus.Published)
            {
                return AssessmentErrors.TestPreviewNotPublished;
            }

            await tests.SetPreviewAsync(test.Id, request.Preview, token);
            auditLog.Record(Audit(request.Preview ? AssessmentAuditEvents.TestPreviewSet : AssessmentAuditEvents.TestPreviewCleared, test,
                new Dictionary<string, object?> { ["preview"] = request.Preview }));
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// L6.3: releases the results of a test with CQs (exam.manage; final): only once its window has closed and every CQ
    /// answer of every attempt is graded. Expired attempts are finished first. An MCQ-only test needs no release (<c>422
    /// assessment.test.release_not_needed</c>): its results are released at its close.
    /// </summary>
    public async Task<Result<TestResponse>> ReleaseResultsAsync(Guid testId, TestActionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var classId = await tests.LocateAsync(testId, cancellationToken);
        if (classId is null || !await access.CanAccessClassAsync(classId.Value, cancellationToken))
        {
            return AssessmentErrors.TestNotFound;
        }

        // Attempts past their deadline (every attempt, once the window has closed) are finished first, each on its own.
        await finisher.FinishExpiredOfTestAsync(testId, cancellationToken);
        return await RunAsync(testId, request.Version, TestActor.Any, async (test, now, token) =>
        {
            if (!test.HasCqQuestions)
            {
                return AssessmentErrors.TestReleaseNotNeeded;
            }

            if (test.ResultsReleasedAt is not null)
            {
                return AssessmentErrors.TestAlreadyReleased;
            }

            var blockers = await tests.CountReleaseBlockersAsync(test.Id, token);
            if (now < test.Settings.ClosesAt || blockers.InProgress > 0)
            {
                return AssessmentErrors.TestReleaseWindowOpen;
            }

            if (blockers.Ungraded > 0)
            {
                return AssessmentErrors.TestReleaseUngraded;
            }

            await tests.InsertReleaseAsync(test.Id, access.UserId, now, token);
            auditLog.Record(Audit(AssessmentAuditEvents.TestResultsReleased, test, new Dictionary<string, object?> { ["attemptCount"] = blockers.Attempts }));
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// Reserves an MCQ question of the caller's scope for tests (no longer offered in practice quizzes) or releases it.
    /// A release is refused while a published test whose window has not closed uses the question. The same value again
    /// changes and audits nothing.
    /// </summary>
    public async Task<Result<QuestionReservationResponse>> SetReservationAsync(Guid itemId, SetQuestionReservationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var items = await reads.GetItemsAsync([itemId], cancellationToken);
        if (!items.TryGetValue(itemId, out var item) || !await access.CanAccessClassAsync(item.ClassId, cancellationToken))
        {
            return ContentErrors.ItemNotFound;
        }

        if (!item.IsActiveMcqQuestion)
        {
            return AssessmentErrors.ReservationNotAQuestion;
        }

        var result = await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async token =>
        {
            if (!await anchors.LockClassAsync(item.ClassId, token))
            {
                return TransactionOutcome<Result<bool>>.Rollback(ContentErrors.ItemNotFound);
            }

            var current = await tests.LockReservationAsync(itemId, token) ?? false;
            if (current == request.Reserved)
            {
                return TransactionOutcome<Result<bool>>.Commit(current);
            }

            var now = timeProvider.GetUtcNow();
            if (!request.Reserved && await tests.IsUsedByOpenTestAsync(itemId, now, token))
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.ReservationInUse);
            }

            await tests.SetReservationAsync(itemId, request.Reserved, access.UserId, now, token);
            auditLog.Record(new AuditEvent(request.Reserved ? AssessmentAuditEvents.QuestionReserved : AssessmentAuditEvents.QuestionReleased, AuditOutcome.Success)
            {
                ActorRole = access.Role,
                EntityType = AssessmentAuditEvents.EntityQuestionReservation,
                EntityId = itemId.ToString(),
                Metadata = new Dictionary<string, object?> { ["classId"] = item.ClassId },
                Changes = new Dictionary<string, object?> { ["reserved"] = request.Reserved },
            });
            return TransactionOutcome<Result<bool>>.Commit(request.Reserved);
        }, cancellationToken);
        return result.IsFailure ? result.Error! : new QuestionReservationResponse(itemId, result.Value);
    }

    // ---- Shared ----

    private bool CanRead => access.Has(Permissions.ExamManage) || access.Has(Permissions.ContentPreview);

    /// <summary>Every item is an active McqQuestion or (L6.3) CqQuestion of the class (the database checks the same on insert).</summary>
    private async Task<bool> AreQuestionsOfClassAsync(IReadOnlyList<Guid> itemIds, Guid classId, CancellationToken cancellationToken)
    {
        var items = await reads.GetItemsAsync(itemIds, cancellationToken);
        return itemIds.All(id => items.TryGetValue(id, out var item) && item.ClassId == classId && item.IsActiveQuestion);
    }

    /// <summary>
    /// The write path of every change to an existing test: locate without a lock (out of scope: 404), then one
    /// transaction with the class lock first and the test row lock second; the actor rule and then the token are checked
    /// on the locked row.
    /// </summary>
    private async Task<Result<TestResponse>> RunAsync(
        Guid testId, string? version, TestActor actor, Func<TestRow, DateTimeOffset, CancellationToken, Task<Result<bool>>> change, CancellationToken cancellationToken)
    {
        var classId = await tests.LocateAsync(testId, cancellationToken);
        if (classId is null || !await access.CanAccessClassAsync(classId.Value, cancellationToken))
        {
            return AssessmentErrors.TestNotFound;
        }

        var result = await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async token =>
        {
            if (!await anchors.LockClassAsync(classId.Value, token) || await tests.LockAsync(testId, shared: false, token) is not { } test)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.TestNotFound);
            }

            if (actor == TestActor.Author && test.CreatedBy != access.UserId)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.TestAuthorOnly);
            }

            if (actor == TestActor.Reviewer && !ContentWorkflowPolicy.IsIndependent(access.UserId, test.CreatedBy))
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.TestSelfPublishForbidden);
            }

            if (!ContentVersionToken.Matches(version, test.Version))
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.TestVersionConflict);
            }

            var outcome = await change(test, timeProvider.GetUtcNow(), token);
            return outcome.IsFailure ? TransactionOutcome<Result<bool>>.Rollback(outcome) : TransactionOutcome<Result<bool>>.Commit(outcome);
        }, cancellationToken);
        return result.IsFailure ? result.Error! : await DetailAsync(testId, cancellationToken);
    }

    private async Task<Result<TestResponse>> DetailAsync(Guid testId, CancellationToken cancellationToken) =>
        await reads.GetAsync(testId, cancellationToken) is { } test
            ? (await ToResponsesAsync([test], cancellationToken))[0]
            : AssessmentErrors.TestNotFound;

    private async Task<TestResponse[]> ToResponsesAsync(IReadOnlyList<TestRow> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return [];
        }

        var language = (await localization.GetAsync(cancellationToken)).DefaultLanguage;
        var items = await reads.GetItemsAsync(rows.SelectMany(row => row.Questions).Select(question => question.ItemId).Distinct().ToArray(), cancellationToken);
        var attempts = await reads.CountAttemptsAsync(rows.Select(row => row.Id).ToArray(), cancellationToken);
        return rows.Select(test => new TestResponse(
            test.Id,
            test.ClassId,
            test.AnchorKind.ToString(),
            test.AnchorId,
            test.Status.ToString(),
            test.IsPreview,
            test.Texts.Select(text => new QuizTranslationResponse(text.LanguageCode, text.Title, text.Description)).ToArray(),
            test.Settings.DurationMinutes,
            test.Settings.OpensAt,
            test.Settings.ClosesAt,
            test.Settings.MaxAttempts,
            test.Questions.Select(question =>
            {
                var item = items.GetValueOrDefault(question.ItemId);
                return new TestQuestionResponse(
                    question.Position,
                    question.ItemId,
                    question.VersionId,
                    item?.PublishedVersionId,
                    item is null ? null : TitleOf(item.Titles, language),
                    item?.Difficulty?.ToString(),
                    item?.IsReserved ?? false,
                    question.ContentType.ToString());
            }).ToArray(),
            test.Questions.Count,
            attempts.GetValueOrDefault(test.Id),
            test.CreatedBy,
            test.CreatedAt,
            test.PublishedAt,
            test.PublishedBy,
            ContentVersionToken.Format(test.Version),
            test.HasCqQuestions,
            test.ResultsReleasedAt)).ToArray();
    }

    /// <summary>The title in the platform default language, else the first by language code.</summary>
    private static string? TitleOf(IReadOnlyList<(string LanguageCode, string Title)> titles, string language) =>
        titles.Where(title => title.LanguageCode == language).Select(title => title.Title).FirstOrDefault()
        ?? titles.OrderBy(title => title.LanguageCode, StringComparer.Ordinal).Select(title => title.Title).FirstOrDefault();

    private static Dictionary<string, object?> ContentChanges(IReadOnlyList<QuizText> texts, TestSettings settings, IReadOnlyList<Guid> itemIds) => new()
    {
        ["languages"] = texts.Select(text => text.LanguageCode).ToArray(),
        ["durationMinutes"] = settings.DurationMinutes,
        ["opensAt"] = settings.OpensAt,
        ["closesAt"] = settings.ClosesAt,
        ["maxAttempts"] = settings.MaxAttempts,
        ["questionCount"] = itemIds.Count,
    };

    private AuditEvent Audit(string action, TestRow test, IReadOnlyDictionary<string, object?>? changes = null) =>
        Audit(action, AssessmentAuditEvents.EntityTest, test.Id, test.ClassId, test.AnchorKind, test.AnchorId, changes);

    private AuditEvent Audit(string action, string entityType, Guid id, Guid classId, ContentAnchorKind anchorKind, Guid anchorId, IReadOnlyDictionary<string, object?>? changes) =>
        new(action, AuditOutcome.Success)
        {
            ActorRole = access.Role,
            EntityType = entityType,
            EntityId = id.ToString(),
            Metadata = new Dictionary<string, object?>
            {
                ["classId"] = classId,
                ["anchorKind"] = anchorKind.ToString(),
                ["anchorId"] = anchorId,
            },
            Changes = changes,
        };
}

/// <summary>Who may make a change: the test's author (Draft edits), a reviewer who is not its author (publish), or any holder of the action's permission.</summary>
internal enum TestActor
{
    Any,
    Author,
    Reviewer,
}
