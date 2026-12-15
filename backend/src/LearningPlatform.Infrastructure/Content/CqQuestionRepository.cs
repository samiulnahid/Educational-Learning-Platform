using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Content;

/// <summary>
/// The CQ part of a CqQuestion version (L6.2) as explicit SQL in the caller's transaction (the item is already locked).
/// A Draft's CQ is replaced whole: its rows are deleted (texts before parts) and inserted again; the database allows this
/// only while the version is a Draft of a CqQuestion item. Difficulty and tags share <c>content.question_details</c>
/// with MCQ questions.
/// </summary>
internal sealed class CqQuestionRepository(AppDbContext db) : ICqQuestionRepository
{
    public async Task<CqQuestionContent?> GetAsync(Guid versionId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return (await CqQuestionReads.LoadAsync(db, [versionId], cancellationToken)).GetValueOrDefault(versionId);
    }

    public async Task ReplaceAsync(Guid versionId, CqQuestionContent question, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        RequireTransaction();
        await db.Database.ExecuteSqlAsync($"DELETE FROM content.cq_part_answers WHERE version_id = {versionId}", cancellationToken);
        await db.Database.ExecuteSqlAsync($"DELETE FROM content.cq_part_prompts WHERE version_id = {versionId}", cancellationToken);
        await db.Database.ExecuteSqlAsync($"DELETE FROM content.cq_parts WHERE version_id = {versionId}", cancellationToken);

        var tags = question.Tags.ToArray();
        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO content.question_details (version_id, difficulty, tags, created_at)
            VALUES ({versionId}, {question.Difficulty.ToString()}, {tags}, {at})
            ON CONFLICT (version_id) DO UPDATE SET difficulty = EXCLUDED.difficulty, tags = EXCLUDED.tags, updated_at = {at}
            """, cancellationToken);

        for (var index = 0; index < question.Parts.Count; index++)
        {
            var part = question.Parts[index];
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO content.cq_parts (id, version_id, position, marks) VALUES ({part.Id}, {versionId}, {index + 1}, {part.Marks})",
                cancellationToken);
            foreach (var text in part.Prompts)
            {
                await db.Database.ExecuteSqlAsync(
                    $"""
                    INSERT INTO content.cq_part_prompts (part_id, version_id, language_code, text)
                    VALUES ({part.Id}, {versionId}, {text.LanguageCode}, {text.Text})
                    """, cancellationToken);
            }

            // One answer row per language that has a model answer, a marking guide or both.
            var answers = part.ModelAnswers.ToDictionary(text => text.LanguageCode, text => text.Text, StringComparer.Ordinal);
            var guides = part.MarkingGuides.ToDictionary(text => text.LanguageCode, text => text.Text, StringComparer.Ordinal);
            foreach (var language in answers.Keys.Union(guides.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
            {
                var modelAnswer = answers.GetValueOrDefault(language);
                var markingGuide = guides.GetValueOrDefault(language);
                await db.Database.ExecuteSqlAsync(
                    $"""
                    INSERT INTO content.cq_part_answers (part_id, version_id, language_code, model_answer, marking_guide)
                    VALUES ({part.Id}, {versionId}, {language}, {modelAnswer}, {markingGuide})
                    """, cancellationToken);
            }
        }
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("CQ writes must run inside ITransactionRunner.");
        }
    }
}

/// <summary>The admin reads of CQ questions (no tracking).</summary>
internal sealed class CqQuestionReadQueries(AppDbContext db) : ICqQuestionReadQueries
{
    public Task<IReadOnlyDictionary<Guid, CqQuestionContent>> GetAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default) =>
        CqQuestionReads.LoadAsync(db, versionIds, cancellationToken);
}

/// <summary>Loads the CQs of several versions (only versions of CqQuestion items) in four queries.</summary>
internal static class CqQuestionReads
{
    public static async Task<IReadOnlyDictionary<Guid, CqQuestionContent>> LoadAsync(AppDbContext db, IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        if (versionIds.Count == 0)
        {
            return new Dictionary<Guid, CqQuestionContent>();
        }

        var ids = versionIds.Distinct().ToArray();
        var details = await QuestionReads.DetailsOfAsync(db, ids, ContentType.CqQuestion, cancellationToken);
        if (details.Count == 0)
        {
            return new Dictionary<Guid, CqQuestionContent>();
        }

        var parts = (await db.Set<CqPart>().AsNoTracking().Where(part => ids.Contains(part.VersionId)).ToListAsync(cancellationToken))
            .ToLookup(part => part.VersionId);
        var prompts = (await db.Set<CqPartPrompt>().AsNoTracking().Where(text => ids.Contains(text.VersionId)).ToListAsync(cancellationToken))
            .ToLookup(text => text.PartId);
        var answers = (await db.Set<CqPartAnswer>().AsNoTracking().Where(text => ids.Contains(text.VersionId)).ToListAsync(cancellationToken))
            .ToLookup(text => text.PartId);

        return details.ToDictionary(
            detail => detail.VersionId,
            detail => new CqQuestionContent(
                detail.Difficulty,
                detail.Tags,
                parts[detail.VersionId]
                    .OrderBy(part => part.Position)
                    .Select(part =>
                    {
                        var texts = answers[part.Id].OrderBy(text => text.LanguageCode, StringComparer.Ordinal).ToArray();
                        return new CqPartContent(
                            part.Id,
                            part.Marks,
                            prompts[part.Id].OrderBy(text => text.LanguageCode, StringComparer.Ordinal)
                                .Select(text => new QuestionText(text.LanguageCode, text.Text)).ToArray(),
                            texts.Where(text => text.ModelAnswer is not null).Select(text => new QuestionText(text.LanguageCode, text.ModelAnswer!)).ToArray(),
                            texts.Where(text => text.MarkingGuide is not null).Select(text => new QuestionText(text.LanguageCode, text.MarkingGuide!)).ToArray());
                    })
                    .ToArray()));
    }
}
