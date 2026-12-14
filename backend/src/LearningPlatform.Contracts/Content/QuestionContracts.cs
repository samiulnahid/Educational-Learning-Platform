using System.Text.Json.Serialization;

namespace LearningPlatform.Contracts.Content;

// L4 question bank, admin API. An MCQ question is a content item of type McqQuestion: it follows the whole C0 workflow
// (versions, submit, independent review, approve and publish, withdraw, restore, archive: the generic
// /api/v1/content/items/... actions). Its translations are a short admin label (title) and the question stem (Markdown
// body). Difficulty: Easy | Medium | Hard. Tags: lower case words. Options: 2–8, at least one correct; a question with
// more than one correct option is answered by selecting exactly the correct ones.

/// <summary>One text of an option or an explanation in one content language.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record QuestionTextInput(string LanguageCode, string Text);

/// <summary>One answer option in display position (the list order), with its texts; <c>IsCorrect</c> marks the key.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record McqOptionInput([property: JsonRequired] bool IsCorrect, IReadOnlyList<QuestionTextInput> Texts);

/// <summary>A new McqQuestion item with its first Draft version, anchored to an L1 node or a Class.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateMcqQuestionRequest(
    string AnchorKind,
    Guid AnchorId,
    IReadOnlyList<TextNoteTranslationInput> Translations,
    string Difficulty,
    IReadOnlyList<string> Tags,
    IReadOnlyList<McqOptionInput> Options,
    IReadOnlyList<QuestionTextInput> Explanations);

/// <summary>Replaces the whole question of the caller's Draft (labels and stems, difficulty, tags, options, explanations). <c>Version</c> is the version's.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveMcqQuestionDraftRequest(
    string Version,
    IReadOnlyList<TextNoteTranslationInput> Translations,
    string Difficulty,
    IReadOnlyList<string> Tags,
    IReadOnlyList<McqOptionInput> Options,
    IReadOnlyList<QuestionTextInput> Explanations);

/// <summary>The question part of a version (admin only: it carries the answer key).</summary>
public sealed record McqQuestionResponse(
    string Difficulty,
    IReadOnlyList<string> Tags,
    IReadOnlyList<McqOptionResponse> Options,
    IReadOnlyList<QuestionTextResponse> Explanations);

public sealed record McqOptionResponse(Guid Id, int Position, bool IsCorrect, IReadOnlyList<QuestionTextResponse> Texts);

public sealed record QuestionTextResponse(string LanguageCode, string Text);

/// <summary>
/// OB-41: another question of the same class whose stem is exactly the same text (normalized: case, spacing, Unicode
/// form) in one language. A warning only; nothing is merged.
/// </summary>
public sealed record QuestionDuplicateResponse(Guid ItemId, string? Title, string LanguageCode);
