using System.Globalization;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.Common;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Assessment.Attempts;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content.Student;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;

namespace LearningPlatform.Application.Assessment.Progress;

/// <summary>
/// L7a "My results and progress" (owner decisions D1–D6, 2026-12-20): read-only views of the signed-in Student's own
/// practice-quiz and test results.
/// <list type="bullet">
/// <item><b>Scope:</b> the Student is the session's user; the classes are the Student's <b>current</b> approved classes,
/// resolved on every request and applied to every read (a class outside them is <c>404 academic.class.not_found</c>; the
/// history of a revoked class is not shown). No subscription entitlement is needed for these reads (D5); the attempt
/// detail endpoints keep their own checks.</item>
/// <item><b>Results:</b> the latest submitted quiz attempt and the latest finished test attempt count (D2); a test's
/// numbers appear only once its results are released, and MCQ counts and CQ marks are always separate (D3). Attempts past
/// their deadline are finished first (the same audited path as the test list), so they count.</item>
/// <item><b>Coverage:</b> only quizzes and tests on a visible anchor count (Published, Active edition, a translation in
/// the Student's chain, for the anchor and each ancestor); a test once its window has opened. Raw counts only (D4).</item>
/// <item><b>Never included:</b> question text, options, answer keys, explanations, model answers or grader comments.</item>
/// </list>
/// </summary>
public sealed class StudentProgressHandlers(
    StudentClassScope studentScope,
    ICurrentUser currentUser,
    IVisibleClassTreeReader tree,
    IStudentProgressReadQueries progress,
    IQuizAttemptReadQueries quizAttempts,
    ITestAttemptReadQueries testAttempts,
    StudentTestHandlers studentTests,
    AcademicLanguageContextProvider academicLanguages,
    ILocalizationSettingsReader localization,
    TimeProvider timeProvider)
{
    private Guid StudentId => currentUser.UserId ?? Guid.Empty;

    /// <summary><c>GET /me/progress</c>: the totals of every approved class in grade order (none: an empty list).</summary>
    public async Task<StudentProgressSummaryResponse> SummaryAsync(CancellationToken cancellationToken = default)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (approved.Count == 0)
        {
            return new StudentProgressSummaryResponse([]);
        }

        var calculators = await CalculateAsync(approved.ToArray(), approved, cancellationToken);
        return new StudentProgressSummaryResponse(calculators
            .Select(calculator => new StudentClassProgressSummaryResponse(
                calculator.Calculator.ClassId, StudentAcademicText.GradeOf(calculator.Calculator.ClassId), calculator.Calculator.Class.ToResponse()))
            .OrderBy(summary => summary.Grade)
            .ToArray());
    }

    /// <summary><c>GET /me/progress/classes/{classId}</c>: an approved class with its subjects, chapters and topics.</summary>
    public async Task<Result<StudentClassProgressResponse>> ClassAsync(Guid classId, CancellationToken cancellationToken = default)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (!approved.Contains(classId))
        {
            return AcademicErrors.ClassNotFound;
        }

        var (calculator, subjects, context) = (await CalculateAsync([classId], approved, cancellationToken)).Single();
        return new StudentClassProgressResponse(
            classId,
            StudentAcademicText.GradeOf(classId),
            calculator.Class.ToResponse(),
            subjects.Select(subject => new StudentSubjectProgressResponse(
                subject.Id,
                StudentAcademicText.Shown(subject.Texts, context, subject.EditionPrimaryLanguage),
                calculator.Node(subject.Id).ToResponse(),
                subject.Chapters.Select(chapter => new StudentChapterProgressResponse(
                    chapter.Id,
                    StudentAcademicText.Shown(chapter.Texts, context, subject.EditionPrimaryLanguage),
                    calculator.Node(chapter.Id).ToResponse(),
                    chapter.Topics.Select(topic => new StudentTopicProgressResponse(
                        topic.Id,
                        StudentAcademicText.Shown(topic.Texts, context, subject.EditionPrimaryLanguage),
                        calculator.Node(topic.Id).ToResponse())).ToArray())).ToArray())).ToArray());
    }

    /// <summary>
    /// <c>GET /me/attempts</c>: the Student's attempts in the approved classes (or one of them), newest first. A class
    /// outside them is <c>404 academic.class.not_found</c>. Scores only where results are available.
    /// </summary>
    public async Task<Result<PagedResponse<StudentAttemptHistoryItemResponse>>> HistoryAsync(
        StudentAttemptListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (request.ClassId is { } only && !approved.Contains(only))
        {
            return AcademicErrors.ClassNotFound;
        }

        if (approved.Count == 0)
        {
            return new PagedResponse<StudentAttemptHistoryItemResponse>([], request.Page, request.PageSize, 0);
        }

        await studentTests.FinishExpiredAttemptsAsync(cancellationToken);
        var classes = request.ClassId is { } classId ? new[] { classId } : approved.ToArray();
        var kind = StudentAttemptListRequestRules.ParseKind(request.Kind);
        var page = await progress.ListAttemptsAsync(StudentId, classes, kind, request.Page, request.PageSize, cancellationToken);
        var languages = (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, (await localization.GetAsync(cancellationToken)).DefaultLanguage);
        var now = timeProvider.GetUtcNow();
        return new PagedResponse<StudentAttemptHistoryItemResponse>(
            page.Items.Select(row => ToResponse(row, page, languages, now)).ToArray(), request.Page, request.PageSize, page.TotalCount);
    }

    internal static StudentAttemptHistoryItemResponse ToResponse(
        AttemptHistoryRow row, AttemptHistoryPage page, (string Interface, string Default) languages, DateTimeOffset now)
    {
        IReadOnlyList<QuizText> texts;
        bool available;
        var hasCq = false;
        if (row.Kind == AttemptKind.Quiz)
        {
            texts = page.Quizzes[row.ActivityId].Texts;
            available = row.Finished && row.CorrectCount is not null;
        }
        else
        {
            var test = page.Tests[row.ActivityId];
            texts = test.Texts;
            available = row.Finished && row.CorrectCount is not null && TestSchedule.ResultsReleased(test, now);
            hasCq = test.HasCqQuestions;
        }

        var title = StudentContentHandlers.Choose(texts.Select(text => (text.LanguageCode, text.Title)).ToArray(), languages);
        return new StudentAttemptHistoryItemResponse(
            row.Kind.ToString(),
            row.AttemptId,
            row.ActivityId,
            row.ClassId,
            title.Text,
            title.Language,
            title.Language != languages.Interface,
            row.Status,
            row.AttemptNumber,
            row.QuestionCount,
            row.StartedAt,
            row.FinishedAt,
            available,
            available ? row.CorrectCount : null,
            available ? row.McqQuestionCount : null,
            available && hasCq ? row.CqMarks : null,
            available && hasCq ? row.CqMaxMarks : null);
    }

    /// <summary>Finishes expired attempts, then reads the tree, the published items and the latest results of the classes.</summary>
    private async Task<IReadOnlyList<(StudentProgressCalculator Calculator, IReadOnlyList<VisibleTreeSubject> Subjects, AcademicLanguageContext Context)>> CalculateAsync(
        IReadOnlyCollection<Guid> classIds, IReadOnlyCollection<Guid> approved, CancellationToken cancellationToken)
    {
        await studentTests.FinishExpiredAttemptsAsync(cancellationToken);
        var context = await academicLanguages.GetAsync(cancellationToken);
        var requested = StudentAcademicText.RequestedLanguages(context);
        var quizzes = await progress.ListPublishedQuizzesAsync(classIds, cancellationToken);
        var tests = await progress.ListPublishedTestsAsync(classIds, cancellationToken);
        var quizStates = await quizAttempts.GetStatesAsync(StudentId, quizzes.Select(quiz => quiz.Id).ToArray(), cancellationToken);
        var testStates = await testAttempts.GetStatesAsync(StudentId, tests.Select(test => test.Id).ToArray(), cancellationToken);
        var now = timeProvider.GetUtcNow();

        var results = new List<(StudentProgressCalculator, IReadOnlyList<VisibleTreeSubject>, AcademicLanguageContext)>();
        foreach (var classId in classIds)
        {
            var subjects = await tree.GetVisibleTreeAsync(classId, approved, requested, cancellationToken);
            results.Add((StudentProgressCalculator.Calculate(classId, subjects, quizzes, quizStates, tests, testStates, now), subjects, context));
        }

        return results;
    }
}
