using LearningPlatform.Contracts.Academic;

namespace LearningPlatform.Contracts.Assessment;

// L7a Student results and progress (owner decisions D1–D6, 2026-12-20). Read-only, the signed-in Student's own data in
// their currently approved classes. Practice quizzes and tests only (D1); every amount is a raw count, never a
// percentage, a label or a threshold (D4); MCQ correct counts and CQ marks are always separate (D3); a test's numbers
// appear only once its results are released (an MCQ-only test when its window closes; a test with CQs by the explicit
// release, once every CQ answer is graded). No question text, option, answer key or explanation is ever included.

/// <summary>
/// Practice-quiz progress of one scope. <c>Available</c>: the published quizzes the Student can see now; <c>Attempted</c>:
/// those with at least one submitted attempt; <c>CorrectCount</c> of <c>QuestionCount</c>: summed over the latest submitted
/// attempt of each attempted quiz (D2).
/// </summary>
public sealed record StudentPracticeProgress(int Available, int Attempted, int CorrectCount, int QuestionCount);

/// <summary>
/// Test progress of one scope. <c>Available</c>: the published tests the Student can see whose window has opened;
/// <c>Attempted</c>: those with at least one finished attempt; <c>AwaitingResults</c>: attempted, results not released yet.
/// Over the latest finished attempt of each test whose results are released (D2): <c>McqCorrectCount</c> of
/// <c>McqQuestionCount</c> and, separately (D3), <c>CqMarks</c> of <c>CqMaxMarks</c>.
/// </summary>
public sealed record StudentTestProgress(
    int Available, int Attempted, int AwaitingResults, int McqCorrectCount, int McqQuestionCount, int CqMarks, int CqMaxMarks);

/// <summary>Practice and test progress of one scope, kept apart.</summary>
public sealed record StudentProgressTotals(StudentPracticeProgress Practice, StudentTestProgress Tests);

/// <summary>One approved class on the dashboard: its grade and its totals.</summary>
public sealed record StudentClassProgressSummaryResponse(Guid ClassId, short Grade, StudentProgressTotals Totals);

/// <summary><c>GET /me/progress</c>: every approved class of the Student in grade order (none: an empty list).</summary>
public sealed record StudentProgressSummaryResponse(IReadOnlyList<StudentClassProgressSummaryResponse> Classes);

/// <summary>A visible topic and its totals (its subtopics' quizzes and tests included).</summary>
public sealed record StudentTopicProgressResponse(Guid Id, StudentAcademicTextResponse Text, StudentProgressTotals Totals);

/// <summary>A visible chapter, its totals and its visible topics in display order.</summary>
public sealed record StudentChapterProgressResponse(
    Guid Id, StudentAcademicTextResponse Text, StudentProgressTotals Totals, IReadOnlyList<StudentTopicProgressResponse> Topics);

/// <summary>A visible subject, its totals and its visible chapters in display order.</summary>
public sealed record StudentSubjectProgressResponse(
    Guid Id, StudentAcademicTextResponse Text, StudentProgressTotals Totals, IReadOnlyList<StudentChapterProgressResponse> Chapters);

/// <summary>
/// <c>GET /me/progress/classes/{classId}</c>: an approved class, its totals (quizzes and tests anchored to the class
/// itself included) and its visible subjects in display order.
/// </summary>
public sealed record StudentClassProgressResponse(
    Guid ClassId, short Grade, StudentProgressTotals Totals, IReadOnlyList<StudentSubjectProgressResponse> Subjects);

/// <summary>
/// <c>GET /me/attempts</c>: the Student's attempts, newest first. <c>Kind</c>: <c>Quiz</c> or <c>Test</c> (both when
/// empty); <c>ClassId</c>: one approved class (all when empty).
/// </summary>
public sealed record StudentAttemptListRequest
{
    public string? Kind { get; set; }

    public Guid? ClassId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>
/// One attempt of the Student. <c>Kind</c>: <c>Quiz</c> or <c>Test</c>; <c>ActivityId</c>: the quiz or test;
/// <c>Title</c> in <c>Language</c> (a fallback when it is not the interface language); <c>Status</c>: <c>InProgress</c>,
/// <c>Submitted</c> or (a test at its deadline) <c>Expired</c>; <c>AttemptNumber</c> for a test. <c>ResultsAvailable</c>:
/// a submitted quiz, or a finished test whose results are released; only then <c>CorrectCount</c> of
/// <c>McqQuestionCount</c> and, for a test with CQs, <c>CqMarks</c> of <c>CqMaxMarks</c> (separately).
/// </summary>
public sealed record StudentAttemptHistoryItemResponse(
    string Kind,
    Guid AttemptId,
    Guid ActivityId,
    Guid ClassId,
    string Title,
    string Language,
    bool IsFallback,
    string Status,
    int? AttemptNumber,
    int QuestionCount,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    bool ResultsAvailable,
    int? CorrectCount,
    int? McqQuestionCount,
    int? CqMarks,
    int? CqMaxMarks);
