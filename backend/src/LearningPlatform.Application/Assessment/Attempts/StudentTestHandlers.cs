using System.Globalization;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Application.Content.Student;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Application.Subscription;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Assessment.Attempts;

/// <summary>
/// L6.1 timed tests for Students (owner decisions of 2026-12-15). Access as for quizzes and C.2 lessons: approved class
/// access first (resolved on every request), then an active subscription entitlement unless the test is a free preview
/// (until milestone D only preview tests can be taken). A test outside the approved classes, unpublished or below a hidden
/// anchor is answered as not found; an in-scope locked test is <c>403 content.subscription_required</c>.
/// <para>
/// The server's clock is the only authority. An attempt starts only while the window is open, at most the test's attempt
/// limit per Student and one at a time; its deadline is <c>min(start + duration, window close)</c> with no grace period.
/// Each question shows the test's pinned version with the questions and options shuffled per attempt. Answers are saved one
/// question at a time until the deadline; the attempt finishes when the Student submits it or, at the deadline, with the
/// saved answers (Expired; unanswered questions stay unanswered and are incorrect). An attempt past its deadline is finished
/// by the next request that touches it. Scores, grades, the answer key and explanations are released only once the window
/// has closed. Every start and finish is audited (ids and counts only, never answers).
/// </para>
/// <para>
/// L6.3 (L6-D12, L6-D16–L6-D20): a test may also hold CQs. Each CQ part takes a typed plain-text answer (at most 5,000
/// characters), autosaved one part at a time until the deadline; graders mark the parts after the attempt finishes. The
/// results of a test with CQs (MCQ results and CQ marks, reported separately) are released only by the explicit release
/// once every CQ answer is graded; model answers are shown after that release, through the database function that returns
/// only the Student's own; marking guides never. An MCQ-only test keeps the L6.1 release at the window's close.
/// </para>
/// </summary>
public sealed class StudentTestHandlers(
    StudentClassScope studentScope,
    ICurrentUser currentUser,
    IAcademicAnchors anchors,
    ITestReadQueries tests,
    ITestRepository testWrites,
    ITestAttemptRepository attempts,
    ITestAttemptReadQueries attemptReads,
    IQuestionReadQueries questions,
    IContentReadQueries content,
    ISubscriptionEntitlements entitlements,
    ILocalizationSettingsReader localization,
    ITransactionRunner transactions,
    IAuditLog auditLog,
    TimeProvider timeProvider,
    ICqTestReads cqReads,
    TestAttemptFinisher finisher)
{
    /// <summary>The published tests of one visible anchor of an approved class, by opening time, each with its state, access and the Student's attempts.</summary>
    public async Task<Result<PagedResponse<StudentTestResponse>>> ListAsync(StudentTestListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        ContentWorkflowPolicy.TryParseAnchorKind(request.AnchorKind, out var anchorKind);
        var anchorId = request.AnchorId!.Value;
        var nodeKind = ContentWorkflowPolicy.NodeKindOf(anchorKind);
        if (approved.Count == 0
            || await anchors.LocateAsync(nodeKind, anchorId, cancellationToken) is not { } location
            || !approved.Contains(location.ClassId)
            || await anchors.CheckPublishableAsync(nodeKind, anchorId, cancellationToken) != AnchorPublishability.Publishable)
        {
            return ContentErrors.AnchorNotFound;
        }

        var subscribed = await entitlements.HasActiveEntitlementAsync(StudentId, location.ClassId, cancellationToken);
        var languages = await LanguagesAsync(cancellationToken);
        var (rows, total) = await tests.ListAsync(anchorKind, anchorId, publishedOnly: true, request.Page, request.PageSize, cancellationToken);
        var ids = rows.Select(row => row.Id).ToArray();

        // Every attempt of this Student past its deadline is finished first, with its saved answers, so the counts and
        // results below are final. Any test: an archived one, one below a hidden anchor or of a class whose access was
        // revoked is never listed here, and its attempt would otherwise stay InProgress until it is opened again.
        await FinishExpiredAttemptsAsync(cancellationToken);
        var states = await attemptReads.GetStatesAsync(StudentId, ids, cancellationToken);
        var now = timeProvider.GetUtcNow();

        return new PagedResponse<StudentTestResponse>(
            rows.Select(row => ToResponse(row, StudentContentHandlers.AccessOf(subscribed, row.IsPreview), languages, states.GetValueOrDefault(row.Id), now)).ToArray(),
            request.Page,
            request.PageSize,
            total);
    }

    /// <summary>L9a: how far ahead <see cref="UpcomingAsync"/> looks (owner decision, 2026-12-22).</summary>
    public static readonly TimeSpan UpcomingWindow = TimeSpan.FromDays(14);

    /// <summary>
    /// L9a <c>GET /me/tests/upcoming</c>: the tests of every approved class that <see cref="ListAsync"/> would list on their
    /// anchor (Published, the anchor visible now) and that are open now or open within <see cref="UpcomingWindow"/>, by
    /// opening time, with the same state, access (<c>Locked</c> without an entitlement unless a free preview) and results
    /// rule. Never a question; results only once released (the same response as the anchor list).
    /// </summary>
    public async Task<PagedResponse<StudentTestResponse>> UpcomingAsync(StudentUpcomingTestListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (approved.Count == 0)
        {
            return new PagedResponse<StudentTestResponse>([], request.Page, request.PageSize, 0);
        }

        await FinishExpiredAttemptsAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        var candidates = await tests.ListUpcomingAsync(approved, now, now + UpcomingWindow, cancellationToken);

        // The anchor list's visibility rule, checked once per anchor.
        var visible = new Dictionary<(ContentAnchorKind, Guid), bool>();
        var listed = new List<TestRow>();
        foreach (var test in candidates)
        {
            var key = (test.AnchorKind, test.AnchorId);
            if (!visible.TryGetValue(key, out var isVisible))
            {
                isVisible = await anchors.CheckPublishableAsync(ContentWorkflowPolicy.NodeKindOf(test.AnchorKind), test.AnchorId, cancellationToken)
                    == AnchorPublishability.Publishable;
                visible[key] = isVisible;
            }

            if (isVisible)
            {
                listed.Add(test);
            }
        }

        var page = listed.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToArray();
        var subscribed = new Dictionary<Guid, bool>();
        foreach (var classId in page.Select(test => test.ClassId).Distinct())
        {
            subscribed[classId] = await entitlements.HasActiveEntitlementAsync(StudentId, classId, cancellationToken);
        }

        var states = await attemptReads.GetStatesAsync(StudentId, page.Select(test => test.Id).ToArray(), cancellationToken);
        var languages = await LanguagesAsync(cancellationToken);
        return new PagedResponse<StudentTestResponse>(
            page.Select(test => ToResponse(
                test, StudentContentHandlers.AccessOf(subscribed[test.ClassId], test.IsPreview), languages, states.GetValueOrDefault(test.Id), now)).ToArray(),
            request.Page,
            request.PageSize,
            listed.Count);
    }

    /// <summary>
    /// Starts an attempt, or resumes the Student's InProgress one. Refused before the window opens (<c>422
    /// assessment.test.not_open</c>), after it closes (<c>422 assessment.test.closed</c>), past the attempt limit (<c>422
    /// assessment.test.attempt_limit_reached</c>), or when a pinned question is no longer the published version (<c>409
    /// assessment.test.questions_changed</c>); nothing is written then.
    /// </summary>
    public async Task<Result<StudentTestAttemptResponse>> StartAsync(Guid testId, CancellationToken cancellationToken = default)
    {
        var accessible = await AccessibleTestAsync(testId, cancellationToken);
        if (accessible.IsFailure)
        {
            return accessible.Error!;
        }

        var started = await transactions.ExecuteWithOutcomeAsync<Result<Guid>>(async token =>
        {
            // The Student's starts on this test serialize (the second resumes the first's attempt), then FOR SHARE: an
            // unpublish or archive (FOR UPDATE) waits for this start, or this start sees its result.
            await attempts.LockStartAsync(testId, StudentId, token);
            if (await testWrites.LockAsync(testId, shared: true, token) is not { Status: QuizStatus.Published } test)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AssessmentErrors.TestNotFound);
            }

            var now = timeProvider.GetUtcNow();
            var state = (await attemptReads.GetStatesAsync(StudentId, [testId], token)).GetValueOrDefault(testId);
            if (state?.InProgressAttemptId is { } open)
            {
                if (TestSchedule.IsBeforeDeadline(state.InProgressDeadlineAt!.Value, now))
                {
                    return TransactionOutcome<Result<Guid>>.Commit(open);
                }

                // Past its deadline: finished with its saved answers, then a new attempt may start below.
                await FinishLockedAsync(open, token);
                state = (await attemptReads.GetStatesAsync(StudentId, [testId], token)).GetValueOrDefault(testId);
            }

            switch (TestSchedule.StateAt(test.Settings, now))
            {
                case TestWindowState.Upcoming:
                    return TransactionOutcome<Result<Guid>>.Rollback(AssessmentErrors.TestNotOpen);
                case TestWindowState.Closed:
                    return TransactionOutcome<Result<Guid>>.Rollback(AssessmentErrors.TestClosed);
            }

            var used = state?.AttemptsUsed ?? 0;
            if (used >= test.Settings.MaxAttempts)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AssessmentErrors.TestAttemptLimitReached);
            }

            // The pinned versions must still be the published ones (a withdrawn or corrected question is never shown).
            var current = await testWrites.LockPublishedVersionsAsync(test.Questions.Select(question => question.ItemId).ToArray(), token);
            if (!test.Questions.All(question => question.VersionId is { } pinned && current.TryGetValue(question.ItemId, out var published) && published == pinned))
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AssessmentErrors.TestQuestionsChanged);
            }

            var attempt = new NewTestAttempt(
                Guid.CreateVersion7(), testId, StudentId, test.ClassId, used + 1, test.Questions.Count, now, TestSchedule.DeadlineFor(test.Settings, now));
            if (!await attempts.TryInsertAsync(attempt, token))
            {
                // A concurrent start won: nothing was written here; that attempt is resumed below.
                return TransactionOutcome<Result<Guid>>.Rollback(Guid.Empty);
            }

            var pinned = test.Questions.ToDictionary(question => question.Position);
            var keys = await questions.GetAsync(
                pinned.Values.Where(question => question.ContentType == ContentType.McqQuestion).Select(question => question.VersionId!.Value).ToArray(), token);
            // L6.3: a CQ question has no options; its parts (positions and marks copied) take the Student's answers.
            var cqParts = await cqReads.GetPartsAsync(
                pinned.Values.Where(question => question.ContentType == ContentType.CqQuestion).Select(question => question.VersionId!.Value).ToArray(), token);
            var order = TestSchedule.ShuffledPositions(test.Questions.Count);
            for (var index = 0; index < order.Length; index++)
            {
                var question = pinned[order[index]];
                var versionId = question.VersionId!.Value;
                if (question.ContentType == ContentType.CqQuestion)
                {
                    await attempts.InsertAnswerAsync(attempt.Id, testId, new NewTestAttemptAnswer(index + 1, question.Position, versionId, []), token);
                    foreach (var part in cqParts[versionId])
                    {
                        await attempts.InsertCqPartAsync(attempt.Id, index + 1, versionId, part, token);
                    }

                    continue;
                }

                await attempts.InsertAnswerAsync(attempt.Id, testId, new NewTestAttemptAnswer(
                    index + 1, question.Position, versionId, QuizSelection.ShuffleOptions(keys[versionId])), token);
            }

            auditLog.Record(AttemptAudit(AssessmentAuditEvents.TestAttemptStarted, attempt.Id, test, attempt.AttemptNumber, new Dictionary<string, object?>
            {
                ["deadlineAt"] = attempt.DeadlineAt,
                ["questionCount"] = attempt.QuestionCount,
            }));
            return TransactionOutcome<Result<Guid>>.Commit(attempt.Id);
        }, cancellationToken);

        if (started.IsFailure)
        {
            return started.Error!;
        }

        if (started.Value == Guid.Empty)
        {
            var winner = (await attemptReads.GetStatesAsync(StudentId, [testId], cancellationToken)).GetValueOrDefault(testId)?.InProgressAttemptId;
            return winner is { } id ? await AttemptAsync(id, cancellationToken) : AssessmentErrors.TestAttemptLimitReached;
        }

        return await AttemptAsync(started.Value, cancellationToken);
    }

    /// <summary>
    /// One of the Student's attempts (finished first when its deadline has passed). An InProgress attempt needs the same
    /// access as starting; a finished one only the approved class (the Student's own results, released after the window).
    /// An attempt of a test that can no longer be taken (archived, hidden, locked) is refused until its deadline and then
    /// read as finished with its saved answers.
    /// </summary>
    public async Task<Result<StudentTestAttemptResponse>> GetAttemptAsync(Guid attemptId, CancellationToken cancellationToken = default)
    {
        var current = await OwnAttemptAsync(attemptId, cancellationToken);
        if (current.IsFailure)
        {
            return current.Error!;
        }

        if (current.Value!.Status == TestAttemptStatus.InProgress && !TestSchedule.IsBeforeDeadline(current.Value.DeadlineAt, timeProvider.GetUtcNow()))
        {
            await FinishExpiredAsync(attemptId, cancellationToken);
        }

        return await AttemptAsync(attemptId, cancellationToken);
    }

    /// <summary>
    /// Saves the selection of one question of an InProgress attempt before its deadline (an empty list clears it). At or
    /// after the deadline the attempt is finished with its saved answers instead and the call is <c>409
    /// assessment.test_attempt.finished</c>. A position or option not of the attempt, a repeated option or several
    /// options for a single-answer question is <c>400 assessment.test_attempt.invalid_answer</c>.
    /// </summary>
    public async Task<Result<StudentTestAttemptResponse>> SaveAnswerAsync(Guid attemptId, int position, SaveTestAnswerRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var current = await OwnAttemptAsync(attemptId, cancellationToken);
        if (current.IsFailure)
        {
            return current.Error!;
        }

        if (current.Value!.Status != TestAttemptStatus.InProgress)
        {
            return AssessmentErrors.TestAttemptFinished;
        }

        // The questions and their keys never change, so the answer is checked before the transaction.
        var selected = request.OptionIds ?? [];
        var answer = current.Value.Answers.FirstOrDefault(row => row.Position == position);
        if (answer is null
            || answer.IsCq
            || selected.Distinct().Count() != selected.Count
            || !selected.All(answer.OptionOrder.Contains)
            || (selected.Count > 1 && !QuizSelection.SelectsMultiple((await questions.GetAsync([answer.VersionId], cancellationToken))[answer.VersionId])))
        {
            return AssessmentErrors.TestAttemptInvalidAnswer;
        }

        var saved = await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async token =>
        {
            if (await attempts.LockAsync(attemptId, StudentId, token) is not { } attempt)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.TestAttemptNotFound);
            }

            if (attempt.Status != TestAttemptStatus.InProgress)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.TestAttemptFinished);
            }

            if (!TestSchedule.IsBeforeDeadline(attempt.DeadlineAt, timeProvider.GetUtcNow()))
            {
                // Too late: the attempt is finished with what was saved (committed), and this answer is not taken.
                await FinishAsync(attempt, token);
                return TransactionOutcome<Result<bool>>.Commit(false);
            }

            await attempts.SaveAnswerAsync(attempt.Id, position, selected, token);
            return TransactionOutcome<Result<bool>>.Commit(true);
        }, cancellationToken);

        if (saved.IsFailure)
        {
            return saved.Error!;
        }

        return saved.Value ? await AttemptAsync(attemptId, cancellationToken) : AssessmentErrors.TestAttemptFinished;
    }

    /// <summary>
    /// L6.3: saves the typed answer of one CQ part of an InProgress attempt before its deadline (plain text, at most 5,000
    /// characters after trimming; empty clears it). At or after the deadline the attempt is finished with its saved answers
    /// instead and the call is <c>409 assessment.test_attempt.finished</c>. A part not of the question at
    /// <paramref name="position"/>, or a text that is too long, is <c>400 assessment.test_attempt.invalid_cq_answer</c>.
    /// Never audited (answers are not recorded anywhere but the attempt).
    /// </summary>
    public async Task<Result<StudentTestAttemptResponse>> SaveCqAnswerAsync(
        Guid attemptId, int position, Guid partId, SaveTestCqAnswerRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var current = await OwnAttemptAsync(attemptId, cancellationToken);
        if (current.IsFailure)
        {
            return current.Error!;
        }

        if (current.Value!.Status != TestAttemptStatus.InProgress)
        {
            return AssessmentErrors.TestAttemptFinished;
        }

        var text = CqAnswerRules.NormalizeAnswer(request.Text, out var invalid);
        if (invalid || !current.Value.Parts.Any(part => part.Position == position && part.PartId == partId))
        {
            return AssessmentErrors.TestAttemptInvalidCqAnswer;
        }

        var saved = await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async token =>
        {
            if (await attempts.LockAsync(attemptId, StudentId, token) is not { } attempt)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.TestAttemptNotFound);
            }

            if (attempt.Status != TestAttemptStatus.InProgress)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.TestAttemptFinished);
            }

            var now = timeProvider.GetUtcNow();
            if (!TestSchedule.IsBeforeDeadline(attempt.DeadlineAt, now))
            {
                // Too late: the attempt is finished with what was saved (committed), and this answer is not taken.
                await finisher.FinishAsync(attempt, token);
                return TransactionOutcome<Result<bool>>.Commit(false);
            }

            await attempts.SaveCqAnswerAsync(attempt.Id, partId, text, now, token);
            return TransactionOutcome<Result<bool>>.Commit(true);
        }, cancellationToken);

        if (saved.IsFailure)
        {
            return saved.Error!;
        }

        return saved.Value ? await AttemptAsync(attemptId, cancellationToken) : AssessmentErrors.TestAttemptFinished;
    }

    /// <summary>
    /// Finishes the attempt now with its saved answers (Submitted; Expired when the deadline has already passed). A finished
    /// attempt is <c>409 assessment.test_attempt.finished</c>. The score is released only after the window closes.
    /// </summary>
    public async Task<Result<StudentTestAttemptResponse>> SubmitAsync(Guid attemptId, CancellationToken cancellationToken = default)
    {
        var current = await OwnAttemptAsync(attemptId, cancellationToken);
        if (current.IsFailure)
        {
            return current.Error!;
        }

        if (current.Value!.Status != TestAttemptStatus.InProgress)
        {
            return AssessmentErrors.TestAttemptFinished;
        }

        var submitted = await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async token =>
        {
            if (await attempts.LockAsync(attemptId, StudentId, token) is not { } attempt)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.TestAttemptNotFound);
            }

            if (attempt.Status != TestAttemptStatus.InProgress)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.TestAttemptFinished);
            }

            await FinishAsync(attempt, token);
            return TransactionOutcome<Result<bool>>.Commit(true);
        }, cancellationToken);

        return submitted.IsFailure ? submitted.Error! : await AttemptAsync(attemptId, cancellationToken);
    }

    // ---- Shared ----

    private Guid StudentId => currentUser.UserId ?? Guid.Empty;

    /// <summary>
    /// The Student's own attempt: not theirs or outside the approved classes is not found; an InProgress attempt also needs
    /// the test to be takeable (published, visible, not locked).
    /// <para>
    /// An attempt is never left InProgress past its deadline because it was refused: before a refusal (class access
    /// revoked, the test archived, its anchor hidden, its entitlement gone) an attempt whose deadline has passed is
    /// finished with its saved answers (Expired at its deadline; idempotent under the row lock; audited). Before its
    /// deadline nothing changes: the refusal stands, no answer is taken and the attempt ends at its original deadline
    /// (never more time). A finished attempt of an approved class is then read under the usual release rule; outside
    /// the approved classes it stays not found.
    /// </para>
    /// </summary>
    private async Task<Result<TestAttemptRow>> OwnAttemptAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        if (await attemptReads.GetAsync(attemptId, StudentId, cancellationToken) is not { } attempt)
        {
            return AssessmentErrors.TestAttemptNotFound;
        }

        if (!(await studentScope.GetApprovedClassIdsAsync(cancellationToken)).Contains(attempt.ClassId))
        {
            await FinishIfExpiredAsync(attempt, cancellationToken);
            return AssessmentErrors.TestAttemptNotFound;
        }

        if (attempt.Status == TestAttemptStatus.InProgress)
        {
            var test = await AccessibleTestAsync(attempt.TestId, cancellationToken);
            if (test.IsFailure)
            {
                if (await FinishIfExpiredAsync(attempt, cancellationToken) is { } finished)
                {
                    return finished;
                }

                return test.Error == AssessmentErrors.TestNotFound ? AssessmentErrors.TestAttemptNotFound : test.Error!;
            }
        }

        return attempt;
    }

    /// <summary>The attempt finished (and read again) when it is InProgress past its deadline; otherwise null and nothing changes.</summary>
    private async Task<TestAttemptRow?> FinishIfExpiredAsync(TestAttemptRow attempt, CancellationToken cancellationToken)
    {
        if (attempt.Status != TestAttemptStatus.InProgress || TestSchedule.IsBeforeDeadline(attempt.DeadlineAt, timeProvider.GetUtcNow()))
        {
            return null;
        }

        await FinishExpiredAsync(attempt.Id, cancellationToken);
        return await attemptReads.GetAsync(attempt.Id, StudentId, cancellationToken);
    }

    /// <summary>
    /// Finishes every InProgress attempt of the Student whose deadline has passed, on any test, each in its own transaction.
    /// Also called by the L7a progress reads, so an expired attempt counts as finished there too.
    /// </summary>
    internal async Task FinishExpiredAttemptsAsync(CancellationToken cancellationToken)
    {
        foreach (var attemptId in await attemptReads.GetExpiredInProgressAsync(StudentId, timeProvider.GetUtcNow(), cancellationToken))
        {
            await FinishExpiredAsync(attemptId, cancellationToken);
        }
    }

    /// <summary>The test when the Student may take it: 404 outside scope or not visible, 403 when locked.</summary>
    private async Task<Result<TestRow>> AccessibleTestAsync(Guid testId, CancellationToken cancellationToken)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (approved.Count == 0
            || await tests.GetAsync(testId, cancellationToken) is not { Status: QuizStatus.Published } test
            || !approved.Contains(test.ClassId)
            || await anchors.CheckPublishableAsync(ContentWorkflowPolicy.NodeKindOf(test.AnchorKind), test.AnchorId, cancellationToken) != AnchorPublishability.Publishable)
        {
            return AssessmentErrors.TestNotFound;
        }

        var subscribed = await entitlements.HasActiveEntitlementAsync(StudentId, test.ClassId, cancellationToken);
        return StudentContentHandlers.AccessOf(subscribed, test.IsPreview) == StudentContentHandlers.AccessLocked
            ? ContentErrors.SubscriptionRequired
            : test;
    }

    /// <summary>Finishes an attempt whose deadline has passed, in its own transaction (nothing when it is already finished).</summary>
    private Task FinishExpiredAsync(Guid attemptId, CancellationToken cancellationToken) =>
        transactions.ExecuteWithOutcomeAsync<bool>(async token =>
        {
            await FinishLockedAsync(attemptId, token);
            return TransactionOutcome<bool>.Commit(true);
        }, cancellationToken);

    private async Task FinishLockedAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        if (await attempts.LockAsync(attemptId, StudentId, cancellationToken) is { Status: TestAttemptStatus.InProgress } attempt
            && !TestSchedule.IsBeforeDeadline(attempt.DeadlineAt, timeProvider.GetUtcNow()))
        {
            await FinishAsync(attempt, cancellationToken);
        }
    }

    /// <summary>Finishes the locked attempt (MCQs graded from the saved selections; CQs left to their grader).</summary>
    private Task FinishAsync(TestAttemptRow attempt, CancellationToken cancellationToken) => finisher.FinishAsync(attempt, cancellationToken);

    private AuditEvent AttemptAudit(string action, Guid attemptId, TestRow test, int attemptNumber, IReadOnlyDictionary<string, object?> changes) =>
        new(action, AuditOutcome.Success)
        {
            ActorRole = currentUser.Role,
            EntityType = AssessmentAuditEvents.EntityTestAttempt,
            EntityId = attemptId.ToString(),
            Metadata = new Dictionary<string, object?>
            {
                ["testId"] = test.Id,
                ["classId"] = test.ClassId,
                ["attemptNumber"] = attemptNumber,
                ["anchorKind"] = test.AnchorKind.ToString(),
            },
            Changes = changes,
        };

    private async Task<Result<StudentTestAttemptResponse>> AttemptAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        if (await attemptReads.GetAsync(attemptId, StudentId, cancellationToken) is not { } attempt
            || await tests.GetAsync(attempt.TestId, cancellationToken) is not { } test)
        {
            return AssessmentErrors.TestAttemptNotFound;
        }

        var now = timeProvider.GetUtcNow();
        var languages = await LanguagesAsync(cancellationToken);
        var inProgress = attempt.Status == TestAttemptStatus.InProgress;
        var released = !inProgress && TestSchedule.ResultsReleased(test, now);
        var title = StudentContentHandlers.Choose(test.Texts.Select(text => (text.LanguageCode, text.Title)).ToArray(), languages).Text;

        // Finished but not yet released: nothing about the questions, the answers or the score.
        IReadOnlyList<StudentTestQuestionResponse> items = [];
        if (inProgress || released)
        {
            var versionIds = attempt.Answers.Select(answer => answer.VersionId).Distinct().ToArray();
            var stems = (await content.GetTranslationsAsync(versionIds, cancellationToken)).ToLookup(text => text.VersionId, text => text.Text);
            var keyed = await questions.GetAsync(attempt.Answers.Where(answer => !answer.IsCq).Select(answer => answer.VersionId).Distinct().ToArray(), cancellationToken);
            // L6.3: CQ prompts (never the answers table); model answers only after the release, through the database
            // function that returns the Student's own and never a marking guide.
            var cqVersionIds = attempt.Answers.Where(answer => answer.IsCq).Select(answer => answer.VersionId).Distinct().ToArray();
            var cqParts = cqVersionIds.Length == 0 ? new Dictionary<Guid, IReadOnlyList<CqStudentPart>>() : await cqReads.GetPartsAsync(cqVersionIds, cancellationToken);
            var modelAnswers = released && cqVersionIds.Length > 0
                ? await cqReads.GetReleasedModelAnswersAsync(attempt.Id, StudentId, cancellationToken)
                : Array.Empty<(Guid, QuestionText)>().ToLookup(row => row.Item1, row => row.Item2);
            items = attempt.Answers.OrderBy(answer => answer.Position).Select(answer =>
            {
                var stem = StudentContentHandlers.Choose(stems[answer.VersionId].Select(text => (text.LanguageCode, text.Body)).ToArray(), languages);
                if (answer.IsCq)
                {
                    return CqQuestionResponse(answer, attempt, cqParts, modelAnswers, stem, languages, released);
                }

                var data = keyed[answer.VersionId];
                var options = data.Options.ToDictionary(option => option.Id);
                return new StudentTestQuestionResponse(
                    answer.Position,
                    stem.Text,
                    stem.Language,
                    stem.Language != languages.Interface,
                    QuizSelection.SelectsMultiple(data),
                    answer.OptionOrder.Select(id => new StudentQuizOptionResponse(id, Text(options[id].Texts, stem.Language, languages) ?? string.Empty)).ToArray(),
                    answer.SelectedOptionIds?.ToArray() ?? [],
                    // Before the release: nothing about the answer key, the grade or the explanation.
                    released ? answer.IsCorrect : null,
                    released ? answer.OptionOrder.Where(id => options[id].IsCorrect).ToArray() : null,
                    released ? Text(data.Explanations, stem.Language, languages) : null);
            }).ToArray();
        }

        return new StudentTestAttemptResponse(
            attempt.Id,
            attempt.TestId,
            title,
            attempt.Status.ToString(),
            attempt.AttemptNumber,
            attempt.StartedAt,
            attempt.DeadlineAt,
            attempt.FinishedAt,
            now,
            attempt.QuestionCount,
            test.Settings.ClosesAt,
            released,
            released ? attempt.CorrectCount : null,
            items,
            test.HasCqQuestions,
            attempt.McqQuestionCount,
            released && test.HasCqQuestions ? attempt.CqTotals.Marks : null,
            test.HasCqQuestions ? attempt.CqTotals.MaxMarks : null);
    }

    /// <summary>L6.3: a CQ question of an attempt: prompts and the Student's answers; marks, comments and model answers once released.</summary>
    private static StudentTestQuestionResponse CqQuestionResponse(
        TestAttemptAnswerRow answer,
        TestAttemptRow attempt,
        IReadOnlyDictionary<Guid, IReadOnlyList<CqStudentPart>> cqParts,
        ILookup<Guid, QuestionText> modelAnswers,
        (string Language, string Text) stem,
        (string Interface, string Default) languages,
        bool released)
    {
        var prompts = cqParts.GetValueOrDefault(answer.VersionId)?.ToDictionary(part => part.PartId) ?? [];
        var parts = attempt.Parts.Where(part => part.Position == answer.Position).OrderBy(part => part.PartPosition).Select(part =>
        {
            var texts = prompts.TryGetValue(part.PartId, out var found) ? found.Prompts : [];
            var prompt = texts.FirstOrDefault(text => text.LanguageCode == stem.Language)
                ?? texts.FirstOrDefault(text => text.LanguageCode == languages.Interface)
                ?? texts.FirstOrDefault(text => text.LanguageCode == languages.Default)
                ?? texts.FirstOrDefault();
            return new StudentTestCqPartResponse(
                part.PartId,
                part.PartPosition,
                part.MaxMarks,
                prompt?.Text ?? string.Empty,
                prompt?.LanguageCode ?? stem.Language,
                prompt is not null && prompt.LanguageCode != languages.Interface,
                part.AnswerText,
                // Before the release: nothing about the grade, the comment or the model answer.
                released ? part.Marks : null,
                released ? part.Comment : null,
                released ? Text(modelAnswers[part.PartId].ToArray(), prompt?.LanguageCode ?? stem.Language, languages) : null);
        }).ToArray();
        return new StudentTestQuestionResponse(
            answer.Position,
            stem.Text,
            stem.Language,
            stem.Language != languages.Interface,
            false,
            [],
            [],
            null,
            null,
            null,
            nameof(ContentType.CqQuestion),
            parts);
    }

    /// <summary>The text in the stem's language, else the interface language, else the platform default, else the first.</summary>
    private static string? Text(IReadOnlyList<QuestionText> texts, string preferred, (string Interface, string Default) languages) =>
        (texts.FirstOrDefault(text => text.LanguageCode == preferred)
            ?? texts.FirstOrDefault(text => text.LanguageCode == languages.Interface)
            ?? texts.FirstOrDefault(text => text.LanguageCode == languages.Default)
            ?? texts.OrderBy(text => text.LanguageCode, StringComparer.Ordinal).FirstOrDefault())?.Text;

    private static StudentTestResponse ToResponse(TestRow test, string access, (string Interface, string Default) languages, StudentTestState? state, DateTimeOffset now)
    {
        var title = StudentContentHandlers.Choose(test.Texts.Select(text => (text.LanguageCode, text.Title)).ToArray(), languages);
        var description = test.Texts.First(text => text.LanguageCode == title.Language).Description;
        var released = TestSchedule.ResultsReleased(test, now);
        var openAttempt = state?.InProgressAttemptId is { } open && TestSchedule.IsBeforeDeadline(state.InProgressDeadlineAt!.Value, now) ? open : (Guid?)null;
        return new StudentTestResponse(
            test.Id,
            test.AnchorKind.ToString(),
            test.AnchorId,
            test.ClassId,
            access,
            title.Text,
            description,
            title.Language,
            title.Language != languages.Interface,
            test.Questions.Count,
            test.Settings.DurationMinutes,
            test.Settings.OpensAt,
            test.Settings.ClosesAt,
            test.Settings.MaxAttempts,
            state?.AttemptsUsed ?? 0,
            TestSchedule.StateAt(test.Settings, now).ToString(),
            released,
            openAttempt,
            released && state is { LastFinishedAttemptId: { } id, LastCorrectCount: { } correct, LastQuestionCount: { } count, LastFinishedAt: { } at }
                ? new StudentTestResultSummary(
                    id, correct, count, at, state.LastMcqQuestionCount,
                    test.HasCqQuestions ? state.LastCqMarks : null,
                    test.HasCqQuestions ? state.LastCqMaxMarks : null)
                : null,
            now,
            test.HasCqQuestions);
    }

    private async Task<(string Interface, string Default)> LanguagesAsync(CancellationToken cancellationToken) =>
        (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, (await localization.GetAsync(cancellationToken)).DefaultLanguage);
}
