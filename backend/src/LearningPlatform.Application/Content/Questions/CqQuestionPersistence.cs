using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Questions;

/// <summary>
/// The CQ part of a CqQuestion version (L6.2; Decision I3). Writes run inside <c>ITransactionRunner</c> after the class
/// lock and the item lock (the content lock protocol); the database lets CQ rows change only while their version is a
/// Draft of a CqQuestion item and refuses to submit an incomplete CQ, so a submitted version's model answers and marks
/// never change.
/// </summary>
public interface ICqQuestionRepository
{
    /// <summary>The CQ of one version (inside the write transaction); <c>null</c> when it has none.</summary>
    Task<CqQuestionContent?> GetAsync(Guid versionId, CancellationToken cancellationToken = default);

    /// <summary>Replaces the whole CQ of a Draft version (difficulty, tags, parts with their texts).</summary>
    Task ReplaceAsync(Guid versionId, CqQuestionContent question, DateTimeOffset at, CancellationToken cancellationToken = default);
}

/// <summary>The admin reads of CQ questions (no tracking). Only versions of CqQuestion items are returned.</summary>
public interface ICqQuestionReadQueries
{
    /// <summary>The CQs of the given versions, in one round of queries (versions without one are left out).</summary>
    Task<IReadOnlyDictionary<Guid, CqQuestionContent>> GetAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default);
}

/// <summary>One sub-question in display position (the list order); its id is new for every version.</summary>
public sealed record CqPartContent(
    Guid Id, int Marks, IReadOnlyList<QuestionText> Prompts, IReadOnlyList<QuestionText> ModelAnswers, IReadOnlyList<QuestionText> MarkingGuides);

public sealed record CqQuestionContent(QuestionDifficulty Difficulty, IReadOnlyList<string> Tags, IReadOnlyList<CqPartContent> Parts)
{
    public int TotalMarks => Parts.Sum(part => part.Marks);

    /// <summary>The same CQ with new part ids (a copy for a new version).</summary>
    public CqQuestionContent WithNewPartIds() =>
        this with { Parts = Parts.Select(part => part with { Id = Guid.CreateVersion7() }).ToArray() };

    /// <summary>
    /// Whether the CQ can be submitted with <paramref name="requiredLanguage"/> (L6.2): 1–10 sub-questions with valid
    /// marks, each with a prompt and a model answer in that language (the marking guide is optional). The database
    /// checks the same at submit.
    /// </summary>
    public bool IsCompleteIn(string requiredLanguage) =>
        Parts.Count is >= CqRules.MinParts and <= CqRules.MaxParts
        && Parts.All(part => CqRules.IsValidMarks(part.Marks)
            && part.Prompts.Any(text => text.LanguageCode == requiredLanguage)
            && part.ModelAnswers.Any(text => text.LanguageCode == requiredLanguage));
}
