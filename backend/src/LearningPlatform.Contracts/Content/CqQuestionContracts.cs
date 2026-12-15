using System.Text.Json.Serialization;

namespace LearningPlatform.Contracts.Content;

// L6.2 CQ authoring, admin API. A CQ (creative question) is a content item of type CqQuestion: it follows the whole C0
// workflow (versions, submit, independent review, approve and publish, withdraw, restore, archive: the generic
// /api/v1/content/items/... actions). Its translations are a short admin label (title) and the stem (Markdown body).
// Difficulty: Easy | Medium | Hard. Tags: lower case words. Parts: 1–10 sub-questions in display order, each with
// whole-number marks (1–20), prompts, model answers and optional marking guides. The model answers and marking guides
// are admin only: no Student endpoint ever returns a CQ.

/// <summary>One sub-question in display position (the list order).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CqPartInput(
    [property: JsonRequired] int Marks,
    IReadOnlyList<QuestionTextInput> Prompts,
    IReadOnlyList<QuestionTextInput> ModelAnswers,
    IReadOnlyList<QuestionTextInput> MarkingGuides);

/// <summary>A new CqQuestion item with its first Draft version, anchored to an L1 node or a Class.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateCqQuestionRequest(
    string AnchorKind,
    Guid AnchorId,
    IReadOnlyList<TextNoteTranslationInput> Translations,
    string Difficulty,
    IReadOnlyList<string> Tags,
    IReadOnlyList<CqPartInput> Parts);

/// <summary>Replaces the whole CQ of the caller's Draft (labels and stems, difficulty, tags, parts). <c>Version</c> is the version's.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveCqQuestionDraftRequest(
    string Version,
    IReadOnlyList<TextNoteTranslationInput> Translations,
    string Difficulty,
    IReadOnlyList<string> Tags,
    IReadOnlyList<CqPartInput> Parts);

/// <summary>The CQ part of a version (admin only: it carries the model answers and marking guides).</summary>
public sealed record CqQuestionResponse(
    string Difficulty,
    IReadOnlyList<string> Tags,
    int TotalMarks,
    IReadOnlyList<CqPartResponse> Parts);

public sealed record CqPartResponse(
    Guid Id,
    int Position,
    int Marks,
    IReadOnlyList<QuestionTextResponse> Prompts,
    IReadOnlyList<QuestionTextResponse> ModelAnswers,
    IReadOnlyList<QuestionTextResponse> MarkingGuides);
