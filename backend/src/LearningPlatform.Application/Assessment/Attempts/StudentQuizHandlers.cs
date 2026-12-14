using System.Globalization;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Application.Content.Student;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Application.Subscription;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Domain.Assessment;

namespace LearningPlatform.Application.Assessment.Attempts;

/// <summary>
/// L5 practice for Students (owner decisions of 2026-12-14). The same two independent checks as C.2 lessons: approved
/// class access (approved access, an active account, a confirmed email; resolved on every request), then an active
/// subscription entitlement, except for a quiz designated as a free preview. Until Subscription (milestone D) exists no
/// entitlement is ever active, so only preview quizzes can be taken. A quiz outside the approved classes, unpublished or
/// below a hidden anchor is answered as not found; an in-scope locked quiz is <c>403 content.subscription_required</c>.
/// <para>
/// An attempt fixes its questions (the exact published versions, OB-42) and their shuffled option order when it starts;
/// one InProgress attempt per Student and quiz (starting again resumes it). Nothing reveals the key before submission:
/// only whether a question takes several options. Submission grades every question once on the server, under the
/// attempt's row lock; a submitted attempt is final and is never re-graded (a corrected key is a new question version).
/// </para>
/// </summary>
public sealed class StudentQuizHandlers(
    StudentClassScope studentScope,
    ICurrentUser currentUser,
    IAcademicAnchors anchors,
    IQuizReadQueries quizzes,
    IQuizRepository quizWrites,
    IQuizAttemptRepository attempts,
    IQuizAttemptReadQueries attemptReads,
    IQuestionReadQueries questions,
    IContentReadQueries content,
    ISubscriptionEntitlements entitlements,
    ILocalizationSettingsReader localization,
    ITransactionRunner transactions,
    TimeProvider timeProvider)
{
    /// <summary>The published quizzes of one visible anchor of an approved class, oldest first, each with its access and the Student's progress.</summary>
    public async Task<Result<PagedResponse<StudentQuizResponse>>> ListAsync(StudentQuizListRequest request, CancellationToken cancellationToken = default)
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
        var (rows, total) = await quizzes.ListAsync(anchorKind, anchorId, publishedOnly: true, request.Page, request.PageSize, cancellationToken);
        var states = await attemptReads.GetStatesAsync(StudentId, rows.Select(row => row.Id).ToArray(), cancellationToken);
        return new PagedResponse<StudentQuizResponse>(
            rows.Select(row => ToResponse(row, StudentContentHandlers.AccessOf(subscribed, row.IsPreview), languages, states.GetValueOrDefault(row.Id))).ToArray(),
            request.Page,
            request.PageSize,
            total);
    }

    /// <summary>
    /// Starts an attempt, or resumes the Student's InProgress one. The questions are picked from the published pool now,
    /// locked <c>FOR SHARE</c> and checked still published before they are pinned (a concurrent withdrawal makes the start
    /// fail with <c>409 assessment.attempt.questions_changed</c>; nothing is written).
    /// </summary>
    public async Task<Result<StudentQuizAttemptResponse>> StartAsync(Guid quizId, CancellationToken cancellationToken = default)
    {
        var quiz = await AccessibleQuizAsync(quizId, cancellationToken);
        if (quiz.IsFailure)
        {
            return quiz.Error!;
        }

        if (await attemptReads.FindInProgressAsync(quizId, StudentId, cancellationToken) is { } existing)
        {
            return await AttemptAsync(existing, cancellationToken);
        }

        var started = await transactions.ExecuteWithOutcomeAsync<Result<Guid>>(async token =>
        {
            // FOR SHARE: an unpublish or archive (FOR UPDATE) waits for this start, or this start sees its result.
            if (await quizWrites.LockAsync(quizId, shared: true, token) is not { Status: QuizStatus.Published } locked)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AssessmentErrors.QuizNotFound);
            }

            var pool = await quizzes.GetPoolAsync(locked.ClassId, locked.AnchorKind, locked.AnchorId, token);
            if (QuizSelection.Select(locked.Rules, pool) is not { } picked)
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AssessmentErrors.QuizNotEnoughQuestions);
            }

            var versionIds = picked.Select(question => question.VersionId).ToArray();
            var stillPublished = await attempts.LockPublishedVersionsAsync(versionIds, token);
            if (!versionIds.All(stillPublished.Contains))
            {
                return TransactionOutcome<Result<Guid>>.Rollback(AssessmentErrors.AttemptQuestionsChanged);
            }

            var attempt = new NewQuizAttempt(Guid.CreateVersion7(), quizId, StudentId, locked.ClassId, picked.Length, timeProvider.GetUtcNow());
            if (!await attempts.TryInsertAsync(attempt, token))
            {
                // A concurrent start won: nothing was written here; that attempt is resumed below.
                return TransactionOutcome<Result<Guid>>.Rollback(Guid.Empty);
            }

            var content = await questions.GetAsync(versionIds, token);
            for (var index = 0; index < picked.Length; index++)
            {
                var question = content[picked[index].VersionId];
                await attempts.InsertQuestionAsync(attempt.Id, new NewAttemptQuestion(
                    index + 1, picked[index].ItemId, picked[index].VersionId, QuizSelection.ShuffleOptions(question)), token);
            }

            return TransactionOutcome<Result<Guid>>.Commit(attempt.Id);
        }, cancellationToken);

        if (started.IsFailure)
        {
            return started.Error!;
        }

        if (started.Value == Guid.Empty)
        {
            return await attemptReads.FindInProgressAsync(quizId, StudentId, cancellationToken) is { } winner
                ? await AttemptAsync(winner, cancellationToken)
                : AssessmentErrors.AttemptQuestionsChanged;
        }

        return await AttemptAsync(started.Value, cancellationToken);
    }

    /// <summary>
    /// One of the Student's attempts. An InProgress attempt needs the same access as starting (it shows the questions);
    /// a submitted one only the approved class (the Student's own results).
    /// </summary>
    public async Task<Result<StudentQuizAttemptResponse>> GetAttemptAsync(Guid attemptId, CancellationToken cancellationToken = default)
    {
        if (await attemptReads.GetAsync(attemptId, StudentId, cancellationToken) is not { } attempt)
        {
            return AssessmentErrors.AttemptNotFound;
        }

        if (attempt.Status == QuizAttemptStatus.InProgress)
        {
            var quiz = await AccessibleQuizAsync(attempt.QuizId, cancellationToken);
            if (quiz.IsFailure)
            {
                return quiz.Error == AssessmentErrors.QuizNotFound ? AssessmentErrors.AttemptNotFound : quiz.Error!;
            }
        }
        else if (!(await studentScope.GetApprovedClassIdsAsync(cancellationToken)).Contains(attempt.ClassId))
        {
            return AssessmentErrors.AttemptNotFound;
        }

        return await AttemptAsync(attempt, cancellationToken);
    }

    /// <summary>
    /// Submits every answer at once and grades the attempt on the server (once: <c>409
    /// assessment.attempt.already_submitted</c> afterwards). An unanswered question is incorrect. Every answer must name a
    /// question of the attempt and options of that question, each at most once; a single-answer question takes at most one.
    /// </summary>
    public async Task<Result<StudentQuizAttemptResponse>> SubmitAsync(Guid attemptId, SubmitQuizAttemptRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (await attemptReads.GetAsync(attemptId, StudentId, cancellationToken) is not { } current)
        {
            return AssessmentErrors.AttemptNotFound;
        }

        if (current.Status == QuizAttemptStatus.InProgress)
        {
            var quiz = await AccessibleQuizAsync(current.QuizId, cancellationToken);
            if (quiz.IsFailure)
            {
                return quiz.Error == AssessmentErrors.QuizNotFound ? AssessmentErrors.AttemptNotFound : quiz.Error!;
            }

            // The questions and their keys never change, so the answers are checked before the transaction.
            var keys = await questions.GetAsync(current.Questions.Select(question => question.VersionId).ToArray(), cancellationToken);
            if (InvalidAnswers(current, keys, request))
            {
                return AssessmentErrors.AttemptInvalidAnswer;
            }
        }

        var submitted = await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async token =>
        {
            if (await attempts.LockAsync(attemptId, StudentId, token) is not { } attempt)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.AttemptNotFound);
            }

            if (attempt.Status != QuizAttemptStatus.InProgress)
            {
                return TransactionOutcome<Result<bool>>.Rollback(AssessmentErrors.AttemptAlreadySubmitted);
            }

            // The pinned versions are immutable (submitted content never changes), so their keys can be read here.
            var content = await questions.GetAsync(attempt.Questions.Select(question => question.VersionId).ToArray(), token);
            var answers = request.Answers.ToDictionary(answer => answer.Position, answer => answer.OptionIds ?? []);
            var correct = 0;
            foreach (var question in attempt.Questions)
            {
                var selected = answers.GetValueOrDefault(question.Position) ?? [];
                var isCorrect = QuizSelection.IsCorrect(content[question.VersionId], selected.ToArray());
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
    /// Whether the answers do not fit the attempt: an unknown or repeated position; an option not of that question or
    /// repeated; more than one option for a single-answer question.
    /// </summary>
    internal static bool InvalidAnswers(AttemptRow attempt, IReadOnlyDictionary<Guid, QuestionContent> keys, SubmitQuizAttemptRequest request)
    {
        var byPosition = attempt.Questions.ToDictionary(question => question.Position);
        if (request.Answers.Select(answer => answer.Position).Distinct().Count() != request.Answers.Count)
        {
            return true;
        }

        foreach (var answer in request.Answers)
        {
            var options = answer.OptionIds ?? [];
            if (!byPosition.TryGetValue(answer.Position, out var question)
                || options.Distinct().Count() != options.Count
                || !options.All(question.OptionOrder.Contains)
                || (options.Count > 1 && !QuizSelection.SelectsMultiple(keys[question.VersionId])))
            {
                return true;
            }
        }

        return false;
    }

    // ---- Shared ----

    private Guid StudentId => currentUser.UserId ?? Guid.Empty;

    /// <summary>The quiz when the Student may take it now: 404 outside scope or not visible, 403 when locked.</summary>
    private async Task<Result<QuizRow>> AccessibleQuizAsync(Guid quizId, CancellationToken cancellationToken)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (approved.Count == 0
            || await quizzes.GetAsync(quizId, cancellationToken) is not { Status: QuizStatus.Published } quiz
            || !approved.Contains(quiz.ClassId)
            || await anchors.CheckPublishableAsync(ContentWorkflowPolicy.NodeKindOf(quiz.AnchorKind), quiz.AnchorId, cancellationToken) != AnchorPublishability.Publishable)
        {
            return AssessmentErrors.QuizNotFound;
        }

        var subscribed = await entitlements.HasActiveEntitlementAsync(StudentId, quiz.ClassId, cancellationToken);
        return StudentContentHandlers.AccessOf(subscribed, quiz.IsPreview) == StudentContentHandlers.AccessLocked
            ? ContentErrors.SubscriptionRequired
            : quiz;
    }

    private async Task<Result<StudentQuizAttemptResponse>> AttemptAsync(Guid attemptId, CancellationToken cancellationToken) =>
        await attemptReads.GetAsync(attemptId, StudentId, cancellationToken) is { } attempt
            ? await AttemptAsync(attempt, cancellationToken)
            : AssessmentErrors.AttemptNotFound;

    private async Task<Result<StudentQuizAttemptResponse>> AttemptAsync(AttemptRow attempt, CancellationToken cancellationToken)
    {
        var languages = await LanguagesAsync(cancellationToken);
        var quiz = await quizzes.GetAsync(attempt.QuizId, cancellationToken);
        var versionIds = attempt.Questions.Select(question => question.VersionId).ToArray();
        var stems = (await content.GetTranslationsAsync(versionIds, cancellationToken)).ToLookup(text => text.VersionId, text => text.Text);
        var keyed = await questions.GetAsync(versionIds, cancellationToken);
        var submitted = attempt.Status == QuizAttemptStatus.Submitted;

        var items = attempt.Questions.OrderBy(question => question.Position).Select(question =>
        {
            var data = keyed[question.VersionId];
            var stem = StudentContentHandlers.Choose(stems[question.VersionId].Select(text => (text.LanguageCode, text.Body)).ToArray(), languages);
            var options = data.Options.ToDictionary(option => option.Id);
            return new StudentQuizQuestionResponse(
                question.Position,
                stem.Text,
                stem.Language,
                stem.Language != languages.Interface,
                QuizSelection.SelectsMultiple(data),
                question.OptionOrder.Select(id => new StudentQuizOptionResponse(id, Text(options[id].Texts, stem.Language, languages) ?? string.Empty)).ToArray(),
                // Before submission: nothing about the answer key, the grade or the explanation.
                submitted ? question.SelectedOptionIds?.ToArray() ?? [] : null,
                submitted ? question.IsCorrect : null,
                submitted ? question.OptionOrder.Where(id => options[id].IsCorrect).ToArray() : null,
                submitted ? Text(data.Explanations, stem.Language, languages) : null);
        }).ToArray();

        var title = quiz is null ? string.Empty
            : StudentContentHandlers.Choose(quiz.Texts.Select(text => (text.LanguageCode, text.Title)).ToArray(), languages).Text;
        return new StudentQuizAttemptResponse(
            attempt.Id, attempt.QuizId, title, attempt.Status.ToString(), attempt.StartedAt, attempt.SubmittedAt, attempt.QuestionCount,
            submitted ? attempt.CorrectCount : null, items);
    }

    /// <summary>The text in the stem's language, else the interface language, else the platform default, else the first.</summary>
    private static string? Text(IReadOnlyList<QuestionText> texts, string preferred, (string Interface, string Default) languages) =>
        (texts.FirstOrDefault(text => text.LanguageCode == preferred)
            ?? texts.FirstOrDefault(text => text.LanguageCode == languages.Interface)
            ?? texts.FirstOrDefault(text => text.LanguageCode == languages.Default)
            ?? texts.OrderBy(text => text.LanguageCode, StringComparer.Ordinal).FirstOrDefault())?.Text;

    private static StudentQuizResponse ToResponse(QuizRow quiz, string access, (string Interface, string Default) languages, StudentQuizState? state)
    {
        var title = StudentContentHandlers.Choose(quiz.Texts.Select(text => (text.LanguageCode, text.Title)).ToArray(), languages);
        var description = quiz.Texts.First(text => text.LanguageCode == title.Language).Description;
        return new StudentQuizResponse(
            quiz.Id,
            quiz.AnchorKind.ToString(),
            quiz.AnchorId,
            quiz.ClassId,
            access,
            title.Text,
            description,
            title.Language,
            title.Language != languages.Interface,
            quiz.QuestionCount,
            state?.InProgressAttemptId,
            state is { LastAttemptId: { } id, LastCorrectCount: { } correct, LastQuestionCount: { } count, LastSubmittedAt: { } at }
                ? new StudentQuizResultSummary(id, correct, count, at)
                : null);
    }

    private async Task<(string Interface, string Default)> LanguagesAsync(CancellationToken cancellationToken) =>
        (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, (await localization.GetAsync(cancellationToken)).DefaultLanguage);
}
