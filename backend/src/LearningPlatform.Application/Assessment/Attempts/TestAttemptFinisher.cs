using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Audit;

namespace LearningPlatform.Application.Assessment.Attempts;

/// <summary>
/// Finishes test attempts (L6.1; shared by the Student handlers and, L6.3, by grading and the release, which finish the
/// expired attempts of a test before they count them). Every MCQ question is graded once from its saved selection
/// (unanswered: incorrect); CQ questions are left to their grader (their parts keep the saved answers). The attempt is
/// Submitted now, or Expired at its deadline when that has passed. Audited with ids and counts only, never answers.
/// </summary>
public sealed class TestAttemptFinisher(
    ITestAttemptRepository attempts,
    ITestReadQueries tests,
    IQuestionReadQueries questions,
    ICurrentUser currentUser,
    ITransactionRunner transactions,
    IAuditLog auditLog,
    TimeProvider timeProvider)
{
    /// <summary>Finishes the locked InProgress attempt (inside the caller's transaction).</summary>
    public async Task FinishAsync(TestAttemptRow attempt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        var now = timeProvider.GetUtcNow();
        var expired = !TestSchedule.IsBeforeDeadline(attempt.DeadlineAt, now);
        var mcq = attempt.Answers.Where(answer => !answer.IsCq).ToArray();
        var keys = await questions.GetAsync(mcq.Select(answer => answer.VersionId).ToArray(), cancellationToken);
        var correct = 0;
        foreach (var answer in mcq)
        {
            var isCorrect = answer.SelectedOptionIds is { Count: > 0 } selected && QuizSelection.IsCorrect(keys[answer.VersionId], selected.ToArray());
            correct += isCorrect ? 1 : 0;
            await attempts.GradeAsync(attempt.Id, answer.Position, isCorrect, cancellationToken);
        }

        var status = expired ? TestAttemptStatus.Expired : TestAttemptStatus.Submitted;
        await attempts.FinishAsync(attempt.Id, status, correct, expired ? attempt.DeadlineAt : now, cancellationToken);
        var test = await tests.GetAsync(attempt.TestId, cancellationToken);
        var answeredCq = attempt.Parts.Where(part => part.AnswerText is not null).Select(part => part.Position).Distinct().Count();
        auditLog.Record(new AuditEvent(expired ? AssessmentAuditEvents.TestAttemptExpired : AssessmentAuditEvents.TestAttemptSubmitted, AuditOutcome.Success)
        {
            ActorRole = currentUser.Role,
            EntityType = AssessmentAuditEvents.EntityTestAttempt,
            EntityId = attempt.Id.ToString(),
            Metadata = new Dictionary<string, object?>
            {
                ["testId"] = attempt.TestId,
                ["classId"] = attempt.ClassId,
                ["attemptNumber"] = attempt.AttemptNumber,
                ["anchorKind"] = test?.AnchorKind.ToString(),
            },
            Changes = new Dictionary<string, object?>
            {
                ["answeredCount"] = mcq.Count(answer => answer.SelectedOptionIds is { Count: > 0 }) + answeredCq,
                ["questionCount"] = attempt.QuestionCount,
            },
        });
    }

    /// <summary>
    /// L6.3: finishes, each in its own transaction, every InProgress attempt of the test whose deadline has passed (any
    /// Student; an administrator's request). Idempotent under the attempt's row lock.
    /// </summary>
    public async Task FinishExpiredOfTestAsync(Guid testId, CancellationToken cancellationToken)
    {
        foreach (var attemptId in await tests.GetExpiredInProgressAsync(testId, timeProvider.GetUtcNow(), cancellationToken))
        {
            await transactions.ExecuteWithOutcomeAsync<bool>(async token =>
            {
                if (await attempts.LockAnyAsync(attemptId, token) is { Status: TestAttemptStatus.InProgress } attempt
                    && !TestSchedule.IsBeforeDeadline(attempt.DeadlineAt, timeProvider.GetUtcNow()))
                {
                    await FinishAsync(attempt, token);
                }

                return TransactionOutcome<bool>.Commit(true);
            }, cancellationToken);
        }
    }
}
