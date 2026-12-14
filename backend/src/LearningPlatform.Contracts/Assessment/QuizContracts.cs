using System.Text.Json.Serialization;

namespace LearningPlatform.Contracts.Assessment;

// L5 practice quizzes. Admin API /api/v1/quizzes (quiz.manage; the preview designation needs content.preview) and the
// Student API /api/v1/me/quizzes and /api/v1/me/quiz-attempts (Student role only). Status Draft | Published | Archived;
// attempt status InProgress | Submitted; access Preview | Subscribed | Locked (C.2 rules); difficulty Easy | Medium |
// Hard, or null for any. Versions (concurrency tokens) are opaque strings. Request bodies accept exactly their fields.

// ---- Admin requests ----

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuizTranslationInput(string LanguageCode, string Title, string? Description);

/// <summary>One selection rule: <c>QuestionCount</c> published questions of a difficulty (any when null) at or below the anchor.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuizRuleInput(string? Difficulty, [property: JsonRequired] int QuestionCount);

/// <summary>A new Draft quiz anchored to an L1 node or a Class.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateQuizRequest(string AnchorKind, Guid AnchorId, IReadOnlyList<QuizTranslationInput> Translations, IReadOnlyList<QuizRuleInput> Rules);

/// <summary>Replaces the texts and rules of a Draft quiz. <c>Version</c> is the quiz's.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateQuizRequest(string Version, IReadOnlyList<QuizTranslationInput> Translations, IReadOnlyList<QuizRuleInput> Rules);

/// <summary>Publish, unpublish or archive. <c>Version</c> is the quiz's.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuizActionRequest(string Version);

/// <summary>Sets or clears the free-preview designation (content.preview). <c>Version</c> is the quiz's.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SetQuizPreviewRequest([property: JsonRequired] bool Preview, string Version);

/// <summary>The quizzes of one anchor, newest first.</summary>
public sealed record QuizListRequest
{
    public string? AnchorKind { get; set; }

    public Guid? AnchorId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

// ---- Admin responses ----

public sealed record QuizTranslationResponse(string LanguageCode, string Title, string? Description);

/// <summary>A rule with the number of published questions that match it now (<c>Available</c>).</summary>
public sealed record QuizRuleResponse(int Position, string? Difficulty, int QuestionCount, int Available);

/// <summary>
/// A quiz for administrators. <c>CreatedBy</c> is its author (the only one who edits its Draft); <c>PublishedBy</c> is
/// the different administrator who approved the current publication: set only while the quiz is Published.
/// </summary>
public sealed record QuizResponse(
    Guid Id,
    Guid ClassId,
    string AnchorKind,
    Guid AnchorId,
    string Status,
    bool IsPreview,
    IReadOnlyList<QuizTranslationResponse> Translations,
    IReadOnlyList<QuizRuleResponse> Rules,
    int QuestionCount,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset? PublishedAt,
    Guid? PublishedBy,
    string Version);

// ---- Student ----

/// <summary>The published quizzes of one visible anchor of an approved class, oldest first.</summary>
public sealed record StudentQuizListRequest
{
    public string? AnchorKind { get; set; }

    public Guid? AnchorId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>The Student's latest submitted result of a quiz.</summary>
public sealed record StudentQuizResultSummary(Guid AttemptId, int CorrectCount, int QuestionCount, DateTimeOffset SubmittedAt);

public sealed record StudentQuizResponse(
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
    Guid? InProgressAttemptId,
    StudentQuizResultSummary? LastResult);

/// <summary>One answer: the options selected for the question at <c>Position</c> (none for a skipped question).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuizAnswerInput([property: JsonRequired] int Position, IReadOnlyList<Guid> OptionIds);

/// <summary>Submits every answer at once; the attempt is graded and final.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SubmitQuizAttemptRequest(IReadOnlyList<QuizAnswerInput> Answers);

public sealed record StudentQuizOptionResponse(Guid Id, string Text);

/// <summary>
/// One question of an attempt in its shown language, options in this attempt's order. <c>SelectMultiple</c> says whether
/// more than one option is correct (so the Student may select several), never which. The selected options, the grade,
/// the correct options and the explanation are filled only once the attempt is submitted.
/// </summary>
public sealed record StudentQuizQuestionResponse(
    int Position,
    string Stem,
    string Language,
    bool IsFallback,
    bool SelectMultiple,
    IReadOnlyList<StudentQuizOptionResponse> Options,
    IReadOnlyList<Guid>? SelectedOptionIds,
    bool? IsCorrect,
    IReadOnlyList<Guid>? CorrectOptionIds,
    string? Explanation);

public sealed record StudentQuizAttemptResponse(
    Guid Id,
    Guid QuizId,
    string QuizTitle,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? SubmittedAt,
    int QuestionCount,
    int? CorrectCount,
    IReadOnlyList<StudentQuizQuestionResponse> Questions);
