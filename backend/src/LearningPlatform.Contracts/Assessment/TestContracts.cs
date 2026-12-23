using System.Text.Json.Serialization;

namespace LearningPlatform.Contracts.Assessment;

// L6.1 timed and scheduled MCQ tests. Admin API /api/v1/tests (exam.manage; the preview designation needs
// content.preview) and the Student API /api/v1/me/tests and /api/v1/me/test-attempts (Student role only). Status Draft |
// Published | Archived; attempt status InProgress | Submitted | Expired; Student state Upcoming | Open | Closed; access
// Preview | Subscribed | Locked (C.2 rules). Every instant is UTC (ISO 8601). Versions are opaque strings. Request bodies
// accept exactly their fields.

// ---- Admin requests ----

/// <summary>
/// A new Draft test anchored to an L1 node or a Class: its texts, the duration of an attempt, the availability window
/// (<c>OpensAt</c> before <c>ClosesAt</c>), how many attempts a Student may make and the question items in order (MCQ
/// questions of the class; their published versions are pinned when the test is published).
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateTestRequest(
    string AnchorKind,
    Guid AnchorId,
    IReadOnlyList<QuizTranslationInput> Translations,
    [property: JsonRequired] int DurationMinutes,
    [property: JsonRequired] DateTimeOffset OpensAt,
    [property: JsonRequired] DateTimeOffset ClosesAt,
    [property: JsonRequired] int MaxAttempts,
    IReadOnlyList<Guid> QuestionItemIds);

/// <summary>Replaces everything editable of a Draft test. <c>Version</c> is the test's.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateTestRequest(
    string Version,
    IReadOnlyList<QuizTranslationInput> Translations,
    [property: JsonRequired] int DurationMinutes,
    [property: JsonRequired] DateTimeOffset OpensAt,
    [property: JsonRequired] DateTimeOffset ClosesAt,
    [property: JsonRequired] int MaxAttempts,
    IReadOnlyList<Guid> QuestionItemIds);

/// <summary>Publish, unpublish or archive. <c>Version</c> is the test's.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record TestActionRequest(string Version);

/// <summary>Sets or clears the free-preview designation (content.preview). <c>Version</c> is the test's.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetTestPreviewRequest([property: JsonRequired] bool Preview, string Version);

/// <summary>Reserves a question for tests (never offered in practice quizzes) or releases it.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetQuestionReservationRequest([property: JsonRequired] bool Reserved);

/// <summary>The tests of one anchor, newest first.</summary>
public sealed record TestListRequest
{
    public string? AnchorKind { get; set; }

    public Guid? AnchorId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>The published MCQ questions at or below an anchor that a test of it may use.</summary>
public sealed record TestQuestionCandidateListRequest
{
    public string? AnchorKind { get; set; }

    public Guid? AnchorId { get; set; }
}

// ---- Admin responses ----

/// <summary>
/// A question of a test. <c>VersionId</c> is the pinned version once the test is published; <c>PublishedVersionId</c> is
/// the item's current published version (<c>null</c> when it has none, so the test cannot be published).
/// </summary>
public sealed record TestQuestionResponse(
    int Position,
    Guid ItemId,
    Guid? VersionId,
    Guid? PublishedVersionId,
    string? Title,
    string? Difficulty,
    bool IsReserved,
    string ContentType = "McqQuestion");

/// <summary>
/// A test for administrators. <c>CreatedBy</c> is its author (the only one who edits its Draft); <c>PublishedBy</c> is
/// the different administrator who approved the current publication. <c>AttemptCount</c> counts every Student attempt.
/// </summary>
public sealed record TestResponse(
    Guid Id,
    Guid ClassId,
    string AnchorKind,
    Guid AnchorId,
    string Status,
    bool IsPreview,
    IReadOnlyList<QuizTranslationResponse> Translations,
    int DurationMinutes,
    DateTimeOffset OpensAt,
    DateTimeOffset ClosesAt,
    int MaxAttempts,
    IReadOnlyList<TestQuestionResponse> Questions,
    int QuestionCount,
    int AttemptCount,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt,
    Guid? PublishedBy,
    string Version,
    bool HasCqQuestions = false,
    DateTimeOffset? ResultsReleasedAt = null);

/// <summary>
/// A published question a test may use: an MCQ (with whether it is reserved for tests) or, L6.3, a CQ (never reserved:
/// CQs are never offered in practice quizzes).
/// </summary>
public sealed record TestQuestionCandidateResponse(Guid ItemId, Guid VersionId, string? Title, string Difficulty, bool IsReserved, string ContentType = "McqQuestion");

public sealed record QuestionReservationResponse(Guid ItemId, bool IsReserved);

// ---- Student ----

/// <summary>The published tests of one visible anchor of an approved class, by opening time.</summary>
public sealed record StudentTestListRequest
{
    public string? AnchorKind { get; set; }

    public Guid? AnchorId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>
/// L9a <c>GET /me/tests/upcoming</c>: the published tests on visible anchors of every approved class that are open now or
/// open within the next 14 days, by opening time (the same items as <see cref="StudentTestListRequest"/> lists per anchor).
/// </summary>
public sealed record StudentUpcomingTestListRequest
{
    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>
/// The Student's latest finished attempt of a test; given only once the results are released (MCQ-only tests: the window
/// closed; tests with CQs: the explicit release). MCQ results and CQ marks are reported separately (L6-D19):
/// <c>CorrectCount</c> of <c>McqQuestionCount</c>, and <c>CqMarks</c> of <c>CqMaxMarks</c> (null without CQs).
/// </summary>
public sealed record StudentTestResultSummary(
    Guid AttemptId, int CorrectCount, int QuestionCount, DateTimeOffset FinishedAt, int McqQuestionCount = 0, int? CqMarks = null, int? CqMaxMarks = null);

/// <summary>
/// A test for a Student. <c>State</c> is Upcoming before <c>OpensAt</c>, Open until <c>ClosesAt</c>, then Closed;
/// <c>ResultsReleased</c> is true from <c>ClosesAt</c> on. <c>ServerNow</c> is the server's clock (timers are display only).
/// </summary>
public sealed record StudentTestResponse(
    Guid Id,
    string AnchorKind,
    Guid AnchorId,
    Guid ClassId,
    string Access,
    string Title,
    string? Description,
    string Language,
    bool IsFallback,
    int QuestionCount,
    int DurationMinutes,
    DateTimeOffset OpensAt,
    DateTimeOffset ClosesAt,
    int MaxAttempts,
    int AttemptsUsed,
    string State,
    bool ResultsReleased,
    Guid? InProgressAttemptId,
    StudentTestResultSummary? LastResult,
    DateTimeOffset ServerNow,
    bool HasCqQuestions = false);

/// <summary>Saves (replaces) the selection of one question of an InProgress attempt; an empty list clears it.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveTestAnswerRequest(IReadOnlyList<Guid> OptionIds);

/// <summary>L6.3: saves (replaces) the typed answer of one CQ part (plain text, at most 5,000 characters); empty or null clears it.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveTestCqAnswerRequest(string? Text);

/// <summary>
/// L6.3: one CQ part of an attempt question. The prompt and marks always; the Student's answer always; the marks
/// awarded, the grader's comment and the model answer only once the results are released. A marking guide is never given.
/// </summary>
public sealed record StudentTestCqPartResponse(
    Guid PartId,
    int Position,
    int MaxMarks,
    string Prompt,
    string Language,
    bool IsFallback,
    string? Answer,
    int? Marks,
    string? Comment,
    string? ModelAnswer);

/// <summary>
/// One question of an attempt in its shown language, options in this attempt's order. While InProgress the saved
/// selection is shown; the grade, the correct options and the explanation only once the results are released.
/// </summary>
public sealed record StudentTestQuestionResponse(
    int Position,
    string Stem,
    string Language,
    bool IsFallback,
    bool SelectMultiple,
    IReadOnlyList<StudentQuizOptionResponse> Options,
    IReadOnlyList<Guid> SelectedOptionIds,
    bool? IsCorrect,
    IReadOnlyList<Guid>? CorrectOptionIds,
    string? Explanation,
    string ContentType = "McqQuestion",
    IReadOnlyList<StudentTestCqPartResponse>? CqParts = null);

/// <summary>
/// One of the Student's attempts. InProgress: the questions and saved selections, never the key. Finished before the
/// window closes: no questions and no score (<c>ResultsReleased</c> false, released at <c>ResultsAvailableAt</c>). After:
/// the score, grades, key and explanations.
/// </summary>
public sealed record StudentTestAttemptResponse(
    Guid Id,
    Guid TestId,
    string TestTitle,
    string Status,
    int AttemptNumber,
    DateTimeOffset StartedAt,
    DateTimeOffset DeadlineAt,
    DateTimeOffset? FinishedAt,
    DateTimeOffset ServerNow,
    int QuestionCount,
    DateTimeOffset ResultsAvailableAt,
    bool ResultsReleased,
    int? CorrectCount,
    IReadOnlyList<StudentTestQuestionResponse> Questions,
    bool HasCqQuestions = false,
    int McqQuestionCount = 0,
    int? CqMarks = null,
    int? CqMaxMarks = null);
