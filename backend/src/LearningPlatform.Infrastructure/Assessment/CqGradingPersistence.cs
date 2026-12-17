using LearningPlatform.Application.Assessment;
using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Assessment;

/// <summary>
/// L6.3: the Student-safe CQ reads. Parts and prompts only (<c>content.cq_parts</c>, <c>content.cq_part_prompts</c>);
/// model answers only through <c>assessment.released_cq_model_answers</c>, which returns them for the Student's own
/// finished attempt once the results are released and never returns a marking guide. Nothing here reads
/// <c>content.cq_part_answers</c> directly.
/// </summary>
internal sealed class CqTestReads(AppDbContext db) : ICqTestReads
{
    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<CqStudentPart>>> GetPartsAsync(
        IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        if (versionIds.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<CqStudentPart>>();
        }

        var ids = versionIds.Distinct().ToArray();
        var parts = await db.Set<CqPart>().AsNoTracking().Where(part => ids.Contains(part.VersionId)).ToListAsync(cancellationToken);
        var prompts = (await db.Set<CqPartPrompt>().AsNoTracking().Where(text => ids.Contains(text.VersionId)).ToListAsync(cancellationToken))
            .ToLookup(text => text.PartId);
        return parts.GroupBy(part => part.VersionId).ToDictionary(
            group => group.Key,
            group => (IReadOnlyList<CqStudentPart>)group.OrderBy(part => part.Position)
                .Select(part => new CqStudentPart(
                    part.Id,
                    part.Position,
                    part.Marks,
                    prompts[part.Id].OrderBy(text => text.LanguageCode, StringComparer.Ordinal).Select(text => new QuestionText(text.LanguageCode, text.Text)).ToArray()))
                .ToArray());
    }

    public async Task<ILookup<Guid, QuestionText>> GetReleasedModelAnswersAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default)
    {
        var rows = await db.Database.SqlQuery<ModelAnswerRow>(
            $"SELECT part_id, language_code, model_answer FROM assessment.released_cq_model_answers({attemptId}, {studentId})")
            .ToListAsync(cancellationToken);
        return rows.ToLookup(row => row.PartId, row => new QuestionText(row.LanguageCode, row.ModelAnswer));
    }

    /// <summary>The columns use the snake_case naming convention of the model.</summary>
    private sealed class ModelAnswerRow
    {
        public Guid PartId { get; init; }

        public string LanguageCode { get; init; } = string.Empty;

        public string ModelAnswer { get; init; } = string.Empty;
    }
}

/// <summary>
/// L6.3 grading writes as explicit SQL in the caller's transaction. The test row is locked first (<c>FOR SHARE</c>), so a
/// concurrent release (<c>FOR UPDATE</c>) either waits for this grading or is seen by its release check, which then answers
/// <c>422</c> instead of the database refusing the write; then the attempt row (<c>FOR UPDATE</c>), so two graders of one
/// attempt serialize. The order test then attempt never inverts (Student paths lock only the attempt). The database checks
/// the grader, the CQ author, the attempt's state and the release again.
/// </summary>
internal sealed class GradingRepository(AppDbContext db) : IGradingRepository
{
    public async Task<GraderRow?> LockGraderAsync(Guid attemptId, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        await db.Database.SqlQuery<Guid>(
            $"SELECT t.id AS \"Value\" FROM assessment.tests t JOIN assessment.test_attempts a ON a.test_id = t.id WHERE a.id = {attemptId} FOR SHARE OF t")
            .ToListAsync(cancellationToken);
        await db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM assessment.test_attempts WHERE id = {attemptId} FOR UPDATE").ToListAsync(cancellationToken);
        var grader = await db.Set<TestAttemptGrader>().AsNoTracking().SingleOrDefaultAsync(row => row.AttemptId == attemptId, cancellationToken);
        return grader is null ? null : new GraderRow(grader.GraderId, grader.Version);
    }

    public Task SetGraderAsync(Guid attemptId, Guid? graderId, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assessment.test_attempt_graders (attempt_id, grader_id, changed_at) VALUES ({attemptId}, {graderId}, {at})
            ON CONFLICT (attempt_id) DO UPDATE SET grader_id = EXCLUDED.grader_id, changed_at = EXCLUDED.changed_at
            """, cancellationToken), "set test attempt grader");
    }

    public Task GradeAsync(Guid attemptId, Guid partId, int marks, string? comment, Guid gradedBy, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            UPDATE assessment.test_attempt_cq_parts SET marks = {marks}, comment = {comment}, graded_by = {gradedBy}, graded_at = {at}
            WHERE attempt_id = {attemptId} AND part_id = {partId}
            """, cancellationToken), "grade test CQ part");
    }
}

/// <summary>L6.3 grading reads (no tracking); no row carries the Student's identity.</summary>
internal sealed class GradingReadQueries(AppDbContext db) : IGradingReadQueries
{
    public async Task<(Guid TestId, Guid ClassId)?> LocateAttemptAsync(Guid attemptId, CancellationToken cancellationToken = default)
    {
        var row = await db.Set<TestAttempt>().AsNoTracking().Where(attempt => attempt.Id == attemptId)
            .Select(attempt => new { attempt.TestId, attempt.ClassId }).SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : (row.TestId, row.ClassId);
    }

    public async Task<GradingAttemptRow?> GetAttemptAsync(Guid attemptId, CancellationToken cancellationToken = default)
    {
        var attempt = await db.Set<TestAttempt>().AsNoTracking().Where(row => row.Id == attemptId)
            .Select(row => new { row.Id, row.TestId, row.ClassId, row.Status, row.FinishedAt }).SingleOrDefaultAsync(cancellationToken);
        if (attempt is null)
        {
            return null;
        }

        var answers = await db.Set<TestAttemptAnswer>().AsNoTracking().Where(answer => answer.AttemptId == attemptId).OrderBy(answer => answer.Position)
            .ToListAsync(cancellationToken);
        var grader = await db.Set<TestAttemptGrader>().AsNoTracking().Where(row => row.AttemptId == attemptId)
            .Select(row => row.GraderId).SingleOrDefaultAsync(cancellationToken);
        return new GradingAttemptRow(
            attempt.Id,
            attempt.TestId,
            attempt.ClassId,
            attempt.Status,
            attempt.FinishedAt,
            grader,
            answers.Select(answer => new TestAttemptAnswerRow(
                answer.Position, answer.QuestionPosition, answer.VersionId, answer.OptionOrder, answer.SelectedOptionIds, answer.IsCorrect)).ToArray(),
            await TestAttemptReads.PartsAsync(db, attemptId, cancellationToken));
    }

    public async Task<IReadOnlyList<GradingAttemptSummaryRow>> ListAttemptsAsync(Guid testId, CancellationToken cancellationToken = default)
    {
        var attempts = await db.Set<TestAttempt>().AsNoTracking()
            .Where(attempt => attempt.TestId == testId && attempt.Status != TestAttemptStatus.InProgress)
            .Select(attempt => new { attempt.Id, attempt.Status, attempt.FinishedAt })
            .ToListAsync(cancellationToken);
        var ids = attempts.Select(attempt => attempt.Id).ToArray();
        var parts = await db.Set<TestAttemptCqPart>().AsNoTracking()
            .Where(part => ids.Contains(part.AttemptId))
            .GroupBy(part => part.AttemptId)
            .Select(group => new
            {
                group.Key,
                Count = group.Count(),
                Graded = group.Count(part => part.Marks != null),
                Marks = group.Sum(part => part.Marks ?? 0),
                MaxMarks = group.Sum(part => part.MaxMarks),
            })
            .ToDictionaryAsync(row => row.Key, cancellationToken);
        var graders = await db.Set<TestAttemptGrader>().AsNoTracking().Where(row => ids.Contains(row.AttemptId))
            .ToDictionaryAsync(row => row.AttemptId, row => row.GraderId, cancellationToken);
        return attempts
            .Where(attempt => parts.ContainsKey(attempt.Id))
            .OrderBy(attempt => attempt.FinishedAt).ThenBy(attempt => attempt.Id)
            .Select(attempt =>
            {
                var totals = parts[attempt.Id];
                return new GradingAttemptSummaryRow(
                    attempt.Id, attempt.Status, attempt.FinishedAt, graders.GetValueOrDefault(attempt.Id), totals.Count, totals.Graded, totals.Marks, totals.MaxMarks);
            })
            .ToArray();
    }

    public async Task<IReadOnlySet<Guid>> GetCqAuthorsAsync(Guid attemptId, CancellationToken cancellationToken = default) =>
        (await db.Set<TestAttemptCqPart>().AsNoTracking().Where(part => part.AttemptId == attemptId)
            .Join(db.Set<ContentVersion>().AsNoTracking(), part => part.VersionId, version => version.Id, (part, version) => version.AuthorId)
            .Distinct()
            .ToListAsync(cancellationToken))
        .ToHashSet();

    public async Task<DateTimeOffset?> GetReleasedAtAsync(Guid testId, CancellationToken cancellationToken = default) =>
        await db.Set<TestResultRelease>().AsNoTracking().Where(release => release.TestId == testId)
            .Select(release => (DateTimeOffset?)release.ReleasedAt).SingleOrDefaultAsync(cancellationToken);
}
