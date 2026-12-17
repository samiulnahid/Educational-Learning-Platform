using LearningPlatform.Application.Assessment.Attempts;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Audit;

namespace LearningPlatform.Application.Assessment.Grading;

/// <summary>
/// L6.3 manual grading of CQ answers in timed tests (owner decision L6-D13, 2026-12-15). Everything is in the caller's
/// class scope (outside it: not found) and blind: no response carries the Student's identity.
/// <list type="bullet">
/// <item>A test's grading queue (<c>exam.grade</c> or <c>exam.manage</c>): its finished attempts with CQs and their
/// progress; the expired attempts of the test are finished first.</item>
/// <item>One assigned grader per attempt: a holder of <c>exam.grade</c> claims a finished attempt with CQs; never the
/// author of one of its CQs. The grader (or an <c>exam.manage</c> holder) may unassign it. Only the assigned grader sees
/// the answers (with every model answer and marking guide) and grades them.</item>
/// <item>A grade is whole marks from 0 to the part's marks with an optional comment (at most 2,000 characters); it may be
/// changed until the test's results are released and is final afterwards.</item>
/// </list>
/// The database enforces the same rules (the assigned grader, the CQ author, the attempt's state, the release). Every
/// assignment and grade is audited in the same transaction with ids, positions and marks only, never answer or comment text.
/// </summary>
public sealed class CqGradingHandlers(
    ITransactionRunner transactions,
    IGradingRepository grading,
    IGradingReadQueries reads,
    ITestReadQueries tests,
    IContentReadQueries content,
    ICqQuestionReadQueries cqQuestions,
    ContentAccess access,
    TestAttemptFinisher finisher,
    IAuditLog auditLog,
    TimeProvider timeProvider)
{
    /// <summary>The grading queue of a test of the caller's scope (exam.grade or exam.manage).</summary>
    public async Task<Result<TestGradingResponse>> TestGradingAsync(Guid testId, CancellationToken cancellationToken = default)
    {
        if (!access.Has(Permissions.ExamGrade) && !access.Has(Permissions.ExamManage))
        {
            return ContentErrors.Forbidden;
        }

        if (await tests.GetAsync(testId, cancellationToken) is not { } test || !await access.CanAccessClassAsync(test.ClassId, cancellationToken))
        {
            return AssessmentErrors.TestNotFound;
        }

        // Attempts past their deadline are finished first (with their saved answers), so they can be graded.
        await finisher.FinishExpiredOfTestAsync(testId, cancellationToken);
        var attempts = await reads.ListAttemptsAsync(testId, cancellationToken);
        var releasedAt = await reads.GetReleasedAtAsync(testId, cancellationToken);
        var ungraded = attempts.Sum(attempt => attempt.PartCount - attempt.GradedCount);
        var now = timeProvider.GetUtcNow();
        return new TestGradingResponse(
            testId,
            test.HasCqQuestions,
            test.Settings.ClosesAt,
            releasedAt,
            attempts.Count,
            ungraded,
            test.HasCqQuestions && releasedAt is null && now >= test.Settings.ClosesAt && ungraded == 0,
            attempts.Select(attempt => new GradingAttemptSummaryResponse(
                attempt.AttemptId,
                attempt.Status.ToString(),
                attempt.FinishedAt,
                attempt.GraderId is not null,
                attempt.GraderId == access.UserId,
                attempt.PartCount,
                attempt.GradedCount,
                attempt.Marks,
                attempt.MaxMarks)).ToArray());
    }

    /// <summary>One attempt for its assigned grader (exam.grade): the CQ answers with every model answer and marking guide.</summary>
    public async Task<Result<GradingAttemptResponse>> GetAttemptAsync(Guid attemptId, CancellationToken cancellationToken = default)
    {
        var located = await LocateAsync(attemptId, cancellationToken);
        if (located.IsFailure)
        {
            return located.Error!;
        }

        return await ResponseAsync(attemptId, requireAssigned: true, cancellationToken);
    }

    /// <summary>
    /// Assigns the caller (exam.grade) as the grader of a finished attempt with CQs whose results are not released. Refused
    /// when another grader holds it (<c>409</c>) or the caller wrote one of its CQs (<c>422</c>); the caller again changes
    /// nothing.
    /// </summary>
    public async Task<Result<GradingAttemptResponse>> ClaimAsync(Guid attemptId, CancellationToken cancellationToken = default)
    {
        var located = await LocateAsync(attemptId, cancellationToken);
        if (located.IsFailure)
        {
            return located.Error!;
        }

        var result = await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async token =>
        {
            var current = await grading.LockGraderAsync(attemptId, token);
            var check = await CheckGradableAsync(attemptId, token);
            if (check.IsFailure)
            {
                return TransactionOutcome<Result<bool>>.Rollback(check.Error!);
            }

            if (current?.GraderId == access.UserId)
            {
                return TransactionOutcome<Result<bool>>.Commit(true);
            }

            if (current?.GraderId is not null)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.GradingAlreadyAssigned);
            }

            if ((await reads.GetCqAuthorsAsync(attemptId, token)).Contains(access.UserId))
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.GradingOwnCq);
            }

            await grading.SetGraderAsync(attemptId, access.UserId, timeProvider.GetUtcNow(), token);
            auditLog.Record(Audit(AssessmentAuditEvents.TestAttemptGraderAssigned, check.Value!, new Dictionary<string, object?> { ["graderId"] = access.UserId }));
            return TransactionOutcome<Result<bool>>.Commit(true);
        }, cancellationToken);
        return result.IsFailure ? result.Error! : await ResponseAsync(attemptId, requireAssigned: true, cancellationToken);
    }

    /// <summary>
    /// Unassigns the attempt's grader (the grader themselves, or an exam.manage holder) until the results are released;
    /// grades already given stay. Without a grader nothing changes.
    /// </summary>
    public async Task<Result<TestGradingResponse>> UnassignAsync(Guid attemptId, CancellationToken cancellationToken = default)
    {
        if (!access.Has(Permissions.ExamGrade) && !access.Has(Permissions.ExamManage))
        {
            return ContentErrors.Forbidden;
        }

        var located = await LocateInScopeAsync(attemptId, cancellationToken);
        if (located.IsFailure)
        {
            return located.Error!;
        }

        var result = await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async token =>
        {
            var current = await grading.LockGraderAsync(attemptId, token);
            if (current?.GraderId is not { } grader)
            {
                return TransactionOutcome<Result<bool>>.Commit(true);
            }

            if (grader != access.UserId && !access.Has(Permissions.ExamManage))
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.GradingNotAssigned);
            }

            var check = await CheckGradableAsync(attemptId, token);
            if (check.IsFailure)
            {
                return TransactionOutcome<Result<bool>>.Rollback(check.Error!);
            }

            await grading.SetGraderAsync(attemptId, null, timeProvider.GetUtcNow(), token);
            auditLog.Record(Audit(AssessmentAuditEvents.TestAttemptGraderUnassigned, check.Value!, new Dictionary<string, object?> { ["previousGraderId"] = grader }));
            return TransactionOutcome<Result<bool>>.Commit(true);
        }, cancellationToken);
        return result.IsFailure ? result.Error! : await TestGradingAsync(located.Value.TestId, cancellationToken);
    }

    /// <summary>
    /// Sets or changes the grade of one CQ part (the attempt's assigned grader): whole marks from 0 to the part's marks and
    /// an optional comment (at most 2,000 characters). Refused after the results are released.
    /// </summary>
    public async Task<Result<GradingAttemptResponse>> GradeAsync(Guid attemptId, Guid partId, GradeCqPartRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var located = await LocateAsync(attemptId, cancellationToken);
        if (located.IsFailure)
        {
            return located.Error!;
        }

        var comment = CqAnswerRules.NormalizeComment(request.Comment, out var invalidComment);
        if (invalidComment)
        {
            return AssessmentErrors.GradingInvalidGrade;
        }

        var result = await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async token =>
        {
            var current = await grading.LockGraderAsync(attemptId, token);
            var check = await CheckGradableAsync(attemptId, token);
            if (check.IsFailure)
            {
                return TransactionOutcome<Result<bool>>.Rollback(check.Error!);
            }

            if (current?.GraderId != access.UserId)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.GradingNotAssigned);
            }

            if ((await reads.GetCqAuthorsAsync(attemptId, token)).Contains(access.UserId))
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.GradingOwnCq);
            }

            var attempt = check.Value!;
            if (attempt.Parts.FirstOrDefault(part => part.PartId == partId) is not { } part || !CqAnswerRules.IsValidMarks(request.Marks, part.MaxMarks))
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.GradingInvalidGrade);
            }

            await grading.GradeAsync(attemptId, partId, request.Marks, comment, access.UserId, timeProvider.GetUtcNow(), token);
            auditLog.Record(Audit(AssessmentAuditEvents.CqPartGraded, attempt, new Dictionary<string, object?>
            {
                ["partId"] = partId,
                ["questionPosition"] = part.Position,
                ["partPosition"] = part.PartPosition,
                ["marks"] = request.Marks,
                ["maxMarks"] = part.MaxMarks,
                ["previousMarks"] = part.Marks,
                ["hasComment"] = comment is not null,
            }));
            return TransactionOutcome<Result<bool>>.Commit(true);
        }, cancellationToken);
        return result.IsFailure ? result.Error! : await ResponseAsync(attemptId, requireAssigned: true, cancellationToken);
    }

    // ---- Shared ----

    /// <summary>An attempt of the caller's scope, for a holder of exam.grade (otherwise 403; outside the scope 404).</summary>
    private async Task<Result<(Guid TestId, Guid ClassId)>> LocateAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        if (!access.Has(Permissions.ExamGrade))
        {
            return ContentErrors.Forbidden;
        }

        return await LocateInScopeAsync(attemptId, cancellationToken);
    }

    private async Task<Result<(Guid TestId, Guid ClassId)>> LocateInScopeAsync(Guid attemptId, CancellationToken cancellationToken) =>
        await reads.LocateAttemptAsync(attemptId, cancellationToken) is { } located && await access.CanAccessClassAsync(located.ClassId, cancellationToken)
            ? located
            : AssessmentErrors.TestAttemptNotFound;

    /// <summary>The locked attempt when it can be graded: finished, with CQs, its test's results not released.</summary>
    private async Task<Result<GradingAttemptRow>> CheckGradableAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        if (await reads.GetAttemptAsync(attemptId, cancellationToken) is not { } attempt)
        {
            return AssessmentErrors.TestAttemptNotFound;
        }

        if (attempt.Status == TestAttemptStatus.InProgress)
        {
            return AssessmentErrors.GradingAttemptNotFinished;
        }

        if (attempt.Parts.Count == 0)
        {
            return AssessmentErrors.GradingNoCq;
        }

        if (await reads.GetReleasedAtAsync(attempt.TestId, cancellationToken) is not null)
        {
            return AssessmentErrors.GradingReleased;
        }

        return attempt;
    }

    private async Task<Result<GradingAttemptResponse>> ResponseAsync(Guid attemptId, bool requireAssigned, CancellationToken cancellationToken)
    {
        if (await reads.GetAttemptAsync(attemptId, cancellationToken) is not { } attempt)
        {
            return AssessmentErrors.TestAttemptNotFound;
        }

        var mine = attempt.GraderId == access.UserId;
        if (requireAssigned && !mine)
        {
            return AssessmentErrors.GradingNotAssigned;
        }

        var cq = attempt.Answers.Where(answer => answer.IsCq).OrderBy(answer => answer.Position).ToArray();
        var versionIds = cq.Select(answer => answer.VersionId).Distinct().ToArray();
        var stimuli = (await content.GetTranslationsAsync(versionIds, cancellationToken)).ToLookup(text => text.VersionId, text => text.Text);
        var questions = await cqQuestions.GetAsync(versionIds, cancellationToken);
        var releasedAt = await reads.GetReleasedAtAsync(attempt.TestId, cancellationToken);
        return new GradingAttemptResponse(
            attempt.Id,
            attempt.TestId,
            attempt.Status.ToString(),
            attempt.FinishedAt,
            mine,
            releasedAt,
            attempt.Parts.Sum(part => part.Marks ?? 0),
            attempt.Parts.Sum(part => part.MaxMarks),
            cq.Select(answer =>
            {
                var question = questions.GetValueOrDefault(answer.VersionId);
                var parts = question?.Parts.ToDictionary(part => part.Id) ?? [];
                return new GradingQuestionResponse(
                    answer.Position,
                    answer.VersionId,
                    stimuli[answer.VersionId].OrderBy(text => text.LanguageCode, StringComparer.Ordinal)
                        .Select(text => new GradingStimulusResponse(text.LanguageCode, text.Title, text.Body)).ToArray(),
                    attempt.Parts.Where(part => part.Position == answer.Position).OrderBy(part => part.PartPosition).Select(part =>
                    {
                        var texts = parts.GetValueOrDefault(part.PartId);
                        return new GradingPartResponse(
                            part.PartId,
                            part.PartPosition,
                            part.MaxMarks,
                            Texts(texts?.Prompts),
                            Texts(texts?.ModelAnswers),
                            Texts(texts?.MarkingGuides),
                            part.AnswerText,
                            part.Marks,
                            part.Comment,
                            part.GradedAt);
                    }).ToArray());
            }).ToArray());
    }

    private static QuestionTextResponse[] Texts(IReadOnlyList<QuestionText>? texts) =>
        texts?.Select(text => new QuestionTextResponse(text.LanguageCode, text.Text)).ToArray() ?? [];

    private AuditEvent Audit(string action, GradingAttemptRow attempt, IReadOnlyDictionary<string, object?> changes) =>
        new(action, AuditOutcome.Success)
        {
            ActorRole = access.Role,
            EntityType = AssessmentAuditEvents.EntityTestAttempt,
            EntityId = attempt.Id.ToString(),
            Metadata = new Dictionary<string, object?> { ["testId"] = attempt.TestId, ["classId"] = attempt.ClassId },
            Changes = changes,
        };
}
