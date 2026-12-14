using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Content.Questions;

/// <summary>
/// The question part of an McqQuestion version (L4; Decision I3). Writes run inside <c>ITransactionRunner</c> after the
/// class lock and the item lock (the content lock protocol); the database lets question rows change only while their
/// version is a Draft and refuses to submit an incomplete question, so a submitted version's answer key never changes.
/// </summary>
public interface IQuestionRepository
{
    /// <summary>The question of one version (inside the write transaction); <c>null</c> when it has none.</summary>
    Task<QuestionContent?> GetAsync(Guid versionId, CancellationToken cancellationToken = default);

    /// <summary>Replaces the whole question of a Draft version (difficulty, tags, options with their texts, explanations).</summary>
    Task ReplaceAsync(Guid versionId, QuestionContent question, DateTimeOffset at, CancellationToken cancellationToken = default);
}

/// <summary>The admin reads of the question bank (no tracking).</summary>
public interface IQuestionReadQueries
{
    /// <summary>The questions of the given versions, in one round of queries (versions without one are left out).</summary>
    Task<IReadOnlyDictionary<Guid, QuestionContent>> GetAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// OB-41: other Active questions of the class with a stem that matches one of <paramref name="stems"/> exactly
    /// (same language, same <see cref="QuestionRules.DuplicateKey"/>), among the versions <paramref name="viewerId"/>
    /// may see as an author (anything submitted, or their own Draft). At most 20; never merged.
    /// </summary>
    Task<IReadOnlyList<QuestionDuplicateRow>> FindDuplicatesAsync(
        Guid classId, Guid excludeItemId, IReadOnlyList<QuestionStemKey> stems, Guid viewerId, CancellationToken cancellationToken = default);
}

/// <summary>A text of an option or an explanation in one content language (normalized).</summary>
public sealed record QuestionText(string LanguageCode, string Text);

/// <summary>One option in display position (the list order); its id is new for every version.</summary>
public sealed record QuestionOptionContent(Guid Id, bool IsCorrect, IReadOnlyList<QuestionText> Texts);

public sealed record QuestionContent(
    QuestionDifficulty Difficulty, IReadOnlyList<string> Tags, IReadOnlyList<QuestionOptionContent> Options, IReadOnlyList<QuestionText> Explanations)
{
    /// <summary>The same question with new option ids (a copy for a new version).</summary>
    public QuestionContent WithNewOptionIds() =>
        this with { Options = Options.Select(option => option with { Id = Guid.CreateVersion7() }).ToArray() };

    /// <summary>
    /// Whether the question can be submitted with <paramref name="requiredLanguage"/> (L4): 2–8 options, at least one
    /// correct, every option with a text in that language. The database checks the same at submit.
    /// </summary>
    public bool IsCompleteIn(string requiredLanguage) =>
        Options.Count is >= QuestionRules.MinOptions and <= QuestionRules.MaxOptions
        && Options.Any(option => option.IsCorrect)
        && Options.All(option => option.Texts.Any(text => text.LanguageCode == requiredLanguage));
}

public sealed record QuestionStemKey(string LanguageCode, string Key);

public sealed record QuestionDuplicateRow(Guid ItemId, string LanguageCode, string? Title);
