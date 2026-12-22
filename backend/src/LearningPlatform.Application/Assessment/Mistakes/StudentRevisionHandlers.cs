using System.Globalization;
using System.Security.Cryptography;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Assessment.Attempts;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Application.Subscription;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Domain.Assessment;

namespace LearningPlatform.Application.Assessment.Mistakes;

/// <summary>
/// L8a revision practice (owner decisions 5–7, 2026-12-20): the Student practises their own open MCQ mistakes of one
/// approved class, graded like a practice quiz. Only mistakes that can be practised now are picked
/// (<see cref="MistakeAvailability"/>: still the Published version in the class's practice pool, never reserved for
/// tests, and an active entitlement or the free-preview exception). Its answers then count like any other: a correct one
/// resolves the mistake, a wrong one keeps it open (decision 3). No spaced scheduling (decision 8).
/// <para>
/// The lifecycle follows a practice quiz attempt: the questions (the exact mistaken versions) and their shuffled option
/// order are fixed at the start, under <c>FOR SHARE</c> locks of the versions; one InProgress revision per Student and
/// class (starting again resumes it, with the same access check as reading it); nothing reveals the key before
/// submission; submission grades every question once on the server under the attempt's row lock, and a submitted
/// revision is final. An InProgress revision needs the same
/// access as starting; a submitted one only the approved class (the Student's own result).
/// </para>
/// </summary>
public sealed class StudentRevisionHandlers(
    StudentClassScope studentScope,
    ICurrentUser currentUser,
    IStudentMistakeReadQueries mistakes,
    IRevisionAttemptRepository attempts,
    IRevisionAttemptReadQueries attemptReads,
    IQuizAttemptRepository quizAttempts,
    IQuizReadQueries quizzes,
    IQuestionReadQueries questions,
    IContentReadQueries content,
    ISubscriptionEntitlements entitlements,
    StudentTestHandlers studentTests,
    ILocalizationSettingsReader localization,
    ITransactionRunner transactions,
    TimeProvider timeProvider)
{
    private Guid StudentId => currentUser.UserId ?? Guid.Empty;

    /// <summary>
    /// Starts revision practice of an approved class with up to <c>QuestionCount</c> open mistakes that can be practised
    /// now (random), or resumes the Student's InProgress revision of the class. <c>403 content.subscription_required</c>
    /// when open mistakes exist but every one needs a subscription; <c>422 assessment.revision.no_questions</c> when none
    /// can be practised.
    /// </summary>
    public async Task<Result<StudentRevisionAttemptResponse>> StartAsync(StartRevisionRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!(await studentScope.GetApprovedClassIdsAsync(cancellationToken)).Contains(request.ClassId))
        {
            return AcademicErrors.ClassNotFound;
        }

        if (await attemptReads.FindInProgressAsync(StudentId, request.ClassId, cancellationToken) is { } existing)
        {
            return await ResumeAsync(existing, cancellationToken);
        }

        await studentTests.FinishExpiredAttemptsAsync(cancellationToken);
        var open = (await mistakes.ListAsync(StudentId, [request.ClassId], timeProvider.GetUtcNow(), cancellationToken)).Where(row => row.IsOpen).ToArray();
        var pool = open.Length == 0 ? new Dictionary<Guid, Guid>() : await MistakeAvailability.PoolAsync(quizzes, request.ClassId, cancellationToken);
        var subscribed = open.Length > 0 && await entitlements.HasActiveEntitlementAsync(StudentId, request.ClassId, cancellationToken);
        var availability = open.Select(row => (Row: row, Availability: MistakeAvailability.Of(row, pool, subscribed))).ToArray();
        var candidates = availability.Where(pair => pair.Availability == RevisionAvailability.Available).Select(pair => pair.Row).ToArray();
        if (candidates.Length == 0)
        {
            return availability.Any(pair => pair.Availability == RevisionAvailability.Locked)
                ? Content.ContentErrors.SubscriptionRequired
                : AssessmentErrors.RevisionNoQuestions;
        }

        RandomNumberGenerator.Shuffle(candidates.AsSpan());
        var picked = candidates.Take(request.QuestionCount).ToArray();

        var started = await transactions.ExecuteWithOutcomeAsync<Result<Guid>>(async token =>
        {
            var versionIds = picked.Select(row => row.VersionId).ToArray();
            var stillPublished = await quizAttempts.LockPublishedVersionsAsync(versionIds, token);
            if (!versionIds.All(stillPublished.Contains))
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AssessmentErrors.RevisionQuestionsChanged);
            }

            var attempt = new NewRevisionAttempt(Guid.CreateVersion7(), StudentId, request.ClassId, picked.Length, timeProvider.GetUtcNow());
            if (!await attempts.TryInsertAsync(attempt, token))
            {
                // A concurrent start won: nothing was written here; that revision is resumed below.
                return TransactionOutcome<Result<Guid>>.Rollback(Guid.Empty);
            }

            var keyed = await questions.GetAsync(versionIds, token);
            for (var index = 0; index < picked.Length; index++)
            {
                await attempts.InsertQuestionAsync(attempt.Id, new NewAttemptQuestion(
                    index + 1, picked[index].ItemId, picked[index].VersionId, QuizSelection.ShuffleOptions(keyed[picked[index].VersionId])), token);
            }

            return TransactionOutcome<Result<Guid>>.Commit(attempt.Id);
        }, cancellationToken);

        if (started.IsFailure)
        {
            return started.Error!;
        }

        if (started.Value == Guid.Empty)
        {
            return await attemptReads.FindInProgressAsync(StudentId, request.ClassId, cancellationToken) is { } winner
                ? await ResumeAsync(winner, cancellationToken)
                : AssessmentErrors.RevisionQuestionsChanged;
        }

        return await AttemptAsync(started.Value, cancellationToken);
    }

    /// <summary>One of the Student's revision attempts: questions and options before submission; the answers, grades, key and explanations after.</summary>
    public async Task<Result<StudentRevisionAttemptResponse>> GetAttemptAsync(Guid attemptId, CancellationToken cancellationToken = default)
    {
        var current = await AccessibleAttemptAsync(attemptId, cancellationToken);
        return current.IsFailure ? current.Error! : await AttemptAsync(current.Value!, cancellationToken);
    }

    /// <summary>
    /// Submits every answer at once and grades the revision on the server (once: <c>409
    /// assessment.revision.already_submitted</c> afterwards). An unanswered question is incorrect.
    /// </summary>
    public async Task<Result<StudentRevisionAttemptResponse>> SubmitAsync(Guid attemptId, SubmitQuizAttemptRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var current = await AccessibleAttemptAsync(attemptId, cancellationToken);
        if (current.IsFailure)
        {
            return current.Error!;
        }

        if (current.Value!.Status == QuizAttemptStatus.InProgress)
        {
            // The questions and their keys never change, so the answers are checked before the transaction.
            var keys = await questions.GetAsync(current.Value.Questions.Select(question => question.VersionId).ToArray(), cancellationToken);
            if (StudentQuizHandlers.InvalidAnswers(AsQuizAttempt(current.Value), keys, request))
            {
                return AssessmentErrors.RevisionInvalidAnswer;
            }
        }

        var submitted = await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async token =>
        {
            if (await attempts.LockAsync(attemptId, StudentId, token) is not { } attempt)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.RevisionNotFound);
            }

            if (attempt.Status != QuizAttemptStatus.InProgress)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.RevisionAlreadySubmitted);
            }

            // The pinned versions are immutable (submitted content never changes), so their keys can be read here.
            var keyed = await questions.GetAsync(attempt.Questions.Select(question => question.VersionId).ToArray(), token);
            var answers = request.Answers.ToDictionary(answer => answer.Position, answer => answer.OptionIds ?? []);
            var correct = 0;
            foreach (var question in attempt.Questions)
            {
                var selected = answers.GetValueOrDefault(question.Position) ?? [];
                var isCorrect = QuizSelection.IsCorrect(keyed[question.VersionId], selected.ToArray());
                correct += isCorrect ? 1 : 0;
                await attempts.AnswerAsync(attempt.Id, question.Position, selected, isCorrect, token);
            }

            await attempts.SubmitAsync(attempt.Id, correct, timeProvider.GetUtcNow(), token);
            return TransactionOutcome<Result<bool>>.Commit(true);
        }, cancellationToken);
        if (submitted.IsFailure)
        {
            return submitted.Error!;
        }

        return await AttemptAsync(attemptId, cancellationToken);
    }

    /// <summary>
    /// The Student's revision attempt when they may see it now: 404 when it is not theirs or its class is no longer
    /// approved; an InProgress one also needs the start's access (an entitlement, or every question still from a free
    /// preview), else 403.
    /// </summary>
    private async Task<Result<RevisionAttemptRow>> AccessibleAttemptAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        if (await attemptReads.GetAsync(attemptId, StudentId, cancellationToken) is not { } attempt
            || !(await studentScope.GetApprovedClassIdsAsync(cancellationToken)).Contains(attempt.ClassId))
        {
            return AssessmentErrors.RevisionNotFound;
        }

        if (attempt.Status == QuizAttemptStatus.InProgress
            && !await entitlements.HasActiveEntitlementAsync(StudentId, attempt.ClassId, cancellationToken))
        {
            var preview = (await mistakes.ListAsync(StudentId, [attempt.ClassId], timeProvider.GetUtcNow(), cancellationToken))
                .Where(row => row.PreviewSourced).Select(row => row.VersionId).ToHashSet();
            if (!attempt.Questions.All(question => preview.Contains(question.VersionId)))
            {
                return Content.ContentErrors.SubscriptionRequired;
            }
        }

        return attempt;
    }

    /// <summary>
    /// Resumes the Student's InProgress revision of the class only with the same access a GET of it needs (an entitlement,
    /// or every question still from a free preview), else 403: starting again never bypasses that check.
    /// </summary>
    private async Task<Result<StudentRevisionAttemptResponse>> ResumeAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        var current = await AccessibleAttemptAsync(attemptId, cancellationToken);
        return current.IsFailure ? current.Error! : await AttemptAsync(current.Value!, cancellationToken);
    }

    private static AttemptRow AsQuizAttempt(RevisionAttemptRow attempt) =>
        new(attempt.Id, Guid.Empty, attempt.StudentId, attempt.ClassId, attempt.Status, attempt.QuestionCount, attempt.CorrectCount,
            attempt.StartedAt, attempt.SubmittedAt, attempt.Questions);

    private async Task<Result<StudentRevisionAttemptResponse>> AttemptAsync(Guid attemptId, CancellationToken cancellationToken) =>
        await attemptReads.GetAsync(attemptId, StudentId, cancellationToken) is { } attempt
            ? await AttemptAsync(attempt, cancellationToken)
            : AssessmentErrors.RevisionNotFound;

    private async Task<Result<StudentRevisionAttemptResponse>> AttemptAsync(RevisionAttemptRow attempt, CancellationToken cancellationToken)
    {
        var languages = (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, (await localization.GetAsync(cancellationToken)).DefaultLanguage);
        var submitted = attempt.Status == QuizAttemptStatus.Submitted;
        var items = await AttemptQuestionView.BuildAsync(attempt.Questions, submitted, content, questions, languages, cancellationToken);
        return new StudentRevisionAttemptResponse(
            attempt.Id, attempt.ClassId, StudentAcademicText.GradeOf(attempt.ClassId), attempt.Status.ToString(), attempt.StartedAt, attempt.SubmittedAt,
            attempt.QuestionCount, submitted ? attempt.CorrectCount : null, items);
    }
}
