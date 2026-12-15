using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Content;

/// <summary>
/// The question part of an McqQuestion version (L4) as explicit SQL in the caller's transaction (the item is already
/// locked). A Draft's question is replaced whole: its rows are deleted (texts before options) and inserted again; the
/// database allows this only while the version is a Draft of an McqQuestion item.
/// </summary>
internal sealed class QuestionRepository(AppDbContext db) : IQuestionRepository
{
    public async Task<QuestionContent?> GetAsync(Guid versionId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return (await QuestionReads.LoadAsync(db, [versionId], cancellationToken)).GetValueOrDefault(versionId);
    }

    public async Task ReplaceAsync(Guid versionId, QuestionContent question, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        RequireTransaction();
        await db.Database.ExecuteSqlAsync($"DELETE FROM content.question_option_translations WHERE version_id = {versionId}", cancellationToken);
        await db.Database.ExecuteSqlAsync($"DELETE FROM content.question_options WHERE version_id = {versionId}", cancellationToken);
        await db.Database.ExecuteSqlAsync($"DELETE FROM content.question_explanations WHERE version_id = {versionId}", cancellationToken);

        var tags = question.Tags.ToArray();
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO content.question_details (version_id, difficulty, tags, created_at)
            VALUES ({versionId}, {question.Difficulty.ToString()}, {tags}, {at})
            ON CONFLICT (version_id) DO UPDATE SET difficulty = EXCLUDED.difficulty, tags = EXCLUDED.tags, updated_at = {at}
            """, cancellationToken);

        for (var index = 0; index < question.Options.Count; index++)
        {
            var option = question.Options[index];
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO content.question_options (id, version_id, position, is_correct) VALUES ({option.Id}, {versionId}, {index + 1}, {option.IsCorrect})",
                cancellationToken);
            foreach (var text in option.Texts)
            {
                await db.Database.ExecuteSqlAsync(
                    $"""
                    INSERT INTO content.question_option_translations (option_id, version_id, language_code, text)
                    VALUES ({option.Id}, {versionId}, {text.LanguageCode}, {text.Text})
                    """, cancellationToken);
            }
        }

        foreach (var text in question.Explanations)
        {
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO content.question_explanations (version_id, language_code, text) VALUES ({versionId}, {text.LanguageCode}, {text.Text})",
                cancellationToken);
        }
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Question writes must run inside ITransactionRunner.");
        }
    }
}

/// <summary>The admin reads of the question bank (no tracking).</summary>
internal sealed class QuestionReadQueries(AppDbContext db) : IQuestionReadQueries
{
    public Task<IReadOnlyDictionary<Guid, QuestionContent>> GetAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default) =>
        QuestionReads.LoadAsync(db, versionIds, cancellationToken);

    public async Task<IReadOnlyList<QuestionDuplicateRow>> FindDuplicatesAsync(
        Guid classId, Guid excludeItemId, IReadOnlyList<QuestionStemKey> stems, Guid viewerId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stems);
        if (stems.Count == 0)
        {
            return [];
        }

        var languages = stems.Select(stem => stem.LanguageCode).Distinct().ToArray();
        var keys = stems.Select(stem => stem.Key).Distinct().ToArray();
        // The SQL form of QuestionRules.DuplicateKey (NFC, lower case, whitespace collapsed, trimmed); the exact
        // (language, key) pairs are matched below.
        var rows = await db.Database.SqlQuery<DuplicateCandidate>(
            $"""
            SELECT i.id AS item_id, t.language_code, t.title,
                   btrim(regexp_replace(lower(normalize(t.body, NFC)), '\s+', ' ', 'g')) AS stem_key
            FROM content.items i
            JOIN content.versions v ON v.item_id = i.id
            JOIN content.text_note_translations t ON t.version_id = v.id
            WHERE i.class_id = {classId} AND i.id <> {excludeItemId} AND i.content_type = 'McqQuestion' AND i.status = 'Active'
              AND v.state IN ('Draft', 'Submitted', 'Published') AND (v.state <> 'Draft' OR v.author_id = {viewerId})
              AND t.language_code = ANY ({languages})
              AND btrim(regexp_replace(lower(normalize(t.body, NFC)), '\s+', ' ', 'g')) = ANY ({keys})
            ORDER BY i.created_at, i.id
            LIMIT 200
            """).ToListAsync(cancellationToken);
        var wanted = stems.Select(stem => (stem.LanguageCode, stem.Key)).ToHashSet();
        return rows
            .Where(row => wanted.Contains((row.LanguageCode, row.StemKey)))
            .DistinctBy(row => row.ItemId)
            .Take(20)
            .Select(row => new QuestionDuplicateRow(row.ItemId, row.LanguageCode, row.Title))
            .ToArray();
    }

    private sealed class DuplicateCandidate
    {
        public Guid ItemId { get; init; }

        public string LanguageCode { get; init; } = string.Empty;

        public string? Title { get; init; }

        public string StemKey { get; init; } = string.Empty;
    }
}

/// <summary>Loads the questions of several versions (only versions of McqQuestion items) in four queries.</summary>
internal static class QuestionReads
{
    /// <summary>
    /// The difficulty and tags of the given versions whose item is of <paramref name="contentType"/> (L6.2: MCQ and CQ
    /// questions share <c>content.question_details</c>, so each loader reads only its own type).
    /// </summary>
    public static Task<List<QuestionDetail>> DetailsOfAsync(AppDbContext db, Guid[] versionIds, ContentType contentType, CancellationToken cancellationToken) =>
        (from detail in db.Set<QuestionDetail>().AsNoTracking()
         join version in db.Set<ContentVersion>().AsNoTracking() on detail.VersionId equals version.Id
         join item in db.Set<ContentItem>().AsNoTracking() on version.ItemId equals item.Id
         where versionIds.Contains(detail.VersionId) && item.ContentType == contentType
         select detail).ToListAsync(cancellationToken);

    public static async Task<IReadOnlyDictionary<Guid, QuestionContent>> LoadAsync(AppDbContext db, IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        if (versionIds.Count == 0)
        {
            return new Dictionary<Guid, QuestionContent>();
        }

        var ids = versionIds.Distinct().ToArray();
        var details = await DetailsOfAsync(db, ids, ContentType.McqQuestion, cancellationToken);
        if (details.Count == 0)
        {
            return new Dictionary<Guid, QuestionContent>();
        }

        var options = (await db.Set<QuestionOption>().AsNoTracking().Where(option => ids.Contains(option.VersionId)).ToListAsync(cancellationToken))
            .ToLookup(option => option.VersionId);
        var optionTexts = (await db.Set<QuestionOptionTranslation>().AsNoTracking().Where(text => ids.Contains(text.VersionId)).ToListAsync(cancellationToken))
            .ToLookup(text => text.OptionId);
        var explanations = (await db.Set<QuestionExplanation>().AsNoTracking().Where(text => ids.Contains(text.VersionId)).ToListAsync(cancellationToken))
            .ToLookup(text => text.VersionId);

        return details.ToDictionary(
            detail => detail.VersionId,
            detail => new QuestionContent(
                detail.Difficulty,
                detail.Tags,
                options[detail.VersionId]
                    .OrderBy(option => option.Position)
                    .Select(option => new QuestionOptionContent(
                        option.Id,
                        option.IsCorrect,
                        optionTexts[option.Id].OrderBy(text => text.LanguageCode, StringComparer.Ordinal)
                            .Select(text => new QuestionText(text.LanguageCode, text.Text)).ToArray()))
                    .ToArray(),
                explanations[detail.VersionId].OrderBy(text => text.LanguageCode, StringComparer.Ordinal)
                    .Select(text => new QuestionText(text.LanguageCode, text.Text)).ToArray()));
    }
}
