using System.Text.Json.Serialization;
using LearningPlatform.Contracts.Content;

namespace LearningPlatform.Contracts.Assessment;

// L6.3 manual grading of CQ answers in timed tests (owner decisions L6-D13 and L6-D17, 2026-12-15). Admin API
// /api/v1/grading/... (exam.grade; the queue also exam.manage) and /api/v1/tests/{testId}/release-results (exam.manage).
// Blind: no response carries the Student's identity. One assigned grader per attempt; never the author of one of its CQs;
// whole marks from 0 to the part's marks, an optional comment (at most 2,000 characters); grades change until the
// results are released and are final afterwards.

/// <summary>A finished attempt in a test's grading queue (no Student identity).</summary>
public sealed record GradingAttemptSummaryResponse(
    Guid AttemptId,
    string Status,
    DateTimeOffset? FinishedAt,
    bool IsAssigned,
    bool IsAssignedToMe,
    int PartCount,
    int GradedCount,
    int Marks,
    int MaxMarks);

/// <summary>
/// The grading state of a test: its attempts' progress and whether its results can be released (a test with CQs, the
/// window closed, every CQ answer graded, not yet released).
/// </summary>
public sealed record TestGradingResponse(
    Guid TestId,
    bool HasCqQuestions,
    DateTimeOffset ClosesAt,
    DateTimeOffset? ResultsReleasedAt,
    int AttemptCount,
    int UngradedPartCount,
    bool CanRelease,
    IReadOnlyList<GradingAttemptSummaryResponse> Attempts);

/// <summary>One CQ part of an attempt for its grader: every language's prompt, model answer and marking guide, the Student's answer and the grade.</summary>
public sealed record GradingPartResponse(
    Guid PartId,
    int Position,
    int MaxMarks,
    IReadOnlyList<QuestionTextResponse> Prompts,
    IReadOnlyList<QuestionTextResponse> ModelAnswers,
    IReadOnlyList<QuestionTextResponse> MarkingGuides,
    string? Answer,
    int? Marks,
    string? Comment,
    DateTimeOffset? GradedAt);

/// <summary>A CQ question of an attempt: its stimulus in every language and its parts.</summary>
public sealed record GradingQuestionResponse(
    int Position,
    Guid VersionId,
    IReadOnlyList<GradingStimulusResponse> Stimuli,
    IReadOnlyList<GradingPartResponse> Parts);

public sealed record GradingStimulusResponse(string LanguageCode, string Label, string Stimulus);

/// <summary>One attempt for its assigned grader (no Student identity; MCQ questions are graded automatically and not shown).</summary>
public sealed record GradingAttemptResponse(
    Guid AttemptId,
    Guid TestId,
    string Status,
    DateTimeOffset? FinishedAt,
    bool IsAssignedToMe,
    DateTimeOffset? ResultsReleasedAt,
    int Marks,
    int MaxMarks,
    IReadOnlyList<GradingQuestionResponse> Questions);

/// <summary>Sets or changes the grade of one CQ part: whole marks from 0 to the part's marks and an optional comment.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GradeCqPartRequest([property: JsonRequired] int Marks, string? Comment);
