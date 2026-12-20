using System.Text.Json.Serialization;

namespace LearningPlatform.Contracts.Assessment;

// L8a My mistakes and revision practice (owner decisions 1–9, 2026-12-20). The signed-in Student's own MCQ mistakes in
// their currently approved classes, one per question version (decision 2): a wrong answer in a submitted practice quiz, a
// finished test whose results are released (decision 4: nothing of a test before), or a submitted revision. A mistake is
// resolved when a later attempt answers that version correctly, and open again after a later wrong answer (decision 3).
// MCQ only (decision 9); no spaced scheduling (decision 8).

/// <summary>
/// The mistakes of one approved class. <c>Open</c> and <c>Resolved</c>: mistakes by status; <c>Revisable</c>: open
/// mistakes that can be practised now (see <see cref="StudentMistakeResponse.Revision"/>);
/// <c>InProgressRevisionAttemptId</c>: the Student's unsubmitted revision of the class, if any.
/// </summary>
public sealed record StudentClassMistakeSummaryResponse(Guid ClassId, short Grade, int Open, int Resolved, int Revisable, Guid? InProgressRevisionAttemptId);

/// <summary><c>GET /me/mistakes/summary</c>: every approved class in grade order (none: an empty list).</summary>
public sealed record StudentMistakeSummaryResponse(IReadOnlyList<StudentClassMistakeSummaryResponse> Classes);

/// <summary>
/// <c>GET /me/mistakes</c>: the mistakes of one approved class, latest wrong answer first. <c>Status</c>: <c>Open</c> or
/// <c>Resolved</c> (both when empty).
/// </summary>
public sealed record StudentMistakeListRequest
{
    public Guid? ClassId { get; set; }

    public string? Status { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>
/// One mistake: a question version the Student answered wrongly. The stem is the Student's own question (shown like a
/// submitted attempt; never the options, the key or the explanation here). <c>Revision</c> (open mistakes only, else
/// <c>null</c>): <c>Available</c> (can be practised now), <c>Locked</c> (needs a subscription; not from a free preview),
/// <c>Updated</c> (the question has a newer version; the mistake stays as it was) or <c>Unavailable</c> (withdrawn,
/// hidden or reserved for tests). <c>LastWrongKind</c> (<c>Quiz</c>, <c>Test</c> or <c>Revision</c>) and
/// <c>LastWrongAttemptId</c> name the attempt of the latest wrong answer.
/// </summary>
public sealed record StudentMistakeResponse(
    Guid VersionId,
    Guid ItemId,
    Guid ClassId,
    string Status,
    int WrongCount,
    DateTimeOffset FirstWrongAt,
    DateTimeOffset LastWrongAt,
    DateTimeOffset? ResolvedAt,
    string Stem,
    string Language,
    bool IsFallback,
    string? Revision,
    string LastWrongKind,
    Guid LastWrongAttemptId);

/// <summary>
/// Starts revision practice of an approved class: up to <c>QuestionCount</c> (1–50) of the Student's open mistakes that
/// can be practised now, picked at random; resumes the Student's unsubmitted revision of the class instead when there is one.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record StartRevisionRequest([property: JsonRequired] Guid ClassId, [property: JsonRequired] int QuestionCount);

/// <summary>
/// A revision attempt, like a practice quiz attempt: questions and options before submission; the answers, grades, key and
/// explanations after (submitted with <see cref="SubmitQuizAttemptRequest"/>).
/// </summary>
public sealed record StudentRevisionAttemptResponse(
    Guid Id,
    Guid ClassId,
    short Grade,
    string Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? SubmittedAt,
    int QuestionCount,
    int? CorrectCount,
    IReadOnlyList<StudentQuizQuestionResponse> Questions);
