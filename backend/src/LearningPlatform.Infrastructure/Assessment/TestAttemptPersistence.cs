using LearningPlatform.Application.Assessment;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Assessment;

/// <summary>
/// The test attempt writes (L6.1) as explicit SQL in the caller's transaction. A start inserts with <c>ON CONFLICT DO
/// NOTHING</c> on the attempt-number and one-InProgress indexes, so of two concurrent starts exactly one writes; saves,
/// grades and the finish run under the attempt's row lock and the database allows them only while it is InProgress.
/// </summary>
internal sealed class TestAttemptRepository(AppDbContext db) : ITestAttemptRepository
{
    public Task LockStartAsync(Guid testId, Guid studentId, CancellationToken cancellationToken = default) =>
        AdvisoryLocks.LockTestStartAsync(db, testId, studentId, cancellationToken);

    public async Task<bool> TryInsertAsync(NewTestAttempt attempt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        Sql.RequireTransaction(db);
        var rows = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assessment.test_attempts (id, test_id, student_id, class_id, attempt_number, status, question_count, started_at, deadline_at)
            VALUES ({attempt.Id}, {attempt.TestId}, {attempt.StudentId}, {attempt.ClassId}, {attempt.AttemptNumber}, 'InProgress',
                    {attempt.QuestionCount}, {attempt.StartedAt}, {attempt.DeadlineAt})
            ON CONFLICT DO NOTHING
            """, cancellationToken);
        return rows == 1;
    }

    public Task InsertAnswerAsync(Guid attemptId, Guid testId, NewTestAttemptAnswer answer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(answer);
        Sql.RequireTransaction(db);
        var order = answer.OptionOrder.ToArray();
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assessment.test_attempt_answers (attempt_id, position, test_id, question_position, version_id, option_order)
            VALUES ({attemptId}, {answer.Position}, {testId}, {answer.QuestionPosition}, {answer.VersionId}, {order})
            """, cancellationToken), "insert test attempt answer");
    }

    public Task InsertCqPartAsync(Guid attemptId, int position, Guid versionId, CqStudentPart part, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(part);
        Sql.RequireTransaction(db);
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assessment.test_attempt_cq_parts (attempt_id, position, part_id, version_id, part_position, max_marks)
            VALUES ({attemptId}, {position}, {part.PartId}, {versionId}, {part.Position}, {part.Marks})
            """, cancellationToken), "insert test attempt CQ part");
    }

    public async Task<TestAttemptRow?> LockAnyAsync(Guid attemptId, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        var students = await db.Database
            .SqlQuery<Guid>($"SELECT student_id AS \"Value\" FROM assessment.test_attempts WHERE id = {attemptId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return students.Count == 1 ? await TestAttemptReads.GetAsync(db, attemptId, students[0], cancellationToken) : null;
    }

    public Task SaveCqAnswerAsync(Guid attemptId, Guid partId, string? text, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        DateTimeOffset? answeredAt = text is null ? null : at;
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            UPDATE assessment.test_attempt_cq_parts SET answer_text = {text}, answered_at = {answeredAt}
            WHERE attempt_id = {attemptId} AND part_id = {partId} AND marks IS NULL
            """, cancellationToken), "save test CQ answer");
    }

    public async Task<TestAttemptRow?> LockAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM assessment.test_attempts WHERE id = {attemptId} AND student_id = {studentId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return locked.Count == 1 ? await TestAttemptReads.GetAsync(db, attemptId, studentId, cancellationToken) : null;
    }

    public Task SaveAnswerAsync(Guid attemptId, int position, IReadOnlyList<Guid> selectedOptionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selectedOptionIds);
        Sql.RequireTransaction(db);
        Guid[]? selected = selectedOptionIds.Count == 0 ? null : selectedOptionIds.ToArray();
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            UPDATE assessment.test_attempt_answers SET selected_option_ids = {selected}
            WHERE attempt_id = {attemptId} AND position = {position} AND is_correct IS NULL
            """, cancellationToken), "save test answer");
    }

    public Task GradeAsync(Guid attemptId, int position, bool isCorrect, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            UPDATE assessment.test_attempt_answers SET is_correct = {isCorrect}
            WHERE attempt_id = {attemptId} AND position = {position} AND is_correct IS NULL
            """, cancellationToken), "grade test answer");
    }

    public Task FinishAsync(Guid attemptId, TestAttemptStatus status, int correctCount, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        if (status == TestAttemptStatus.InProgress)
        {
            throw new ArgumentException("An attempt finishes as Submitted or Expired.", nameof(status));
        }

        var name = status.ToString();
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            UPDATE assessment.test_attempts SET status = {name}, correct_count = {correctCount}, finished_at = {at}
            WHERE id = {attemptId} AND status = 'InProgress'
            """, cancellationToken), "finish test attempt");
    }
}

/// <summary>Test attempt reads (no tracking), always scoped to one Student.</summary>
internal sealed class TestAttemptReadQueries(AppDbContext db) : ITestAttemptReadQueries
{
    public Task<TestAttemptRow?> GetAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default) =>
        TestAttemptReads.GetAsync(db, attemptId, studentId, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, StudentTestState>> GetStatesAsync(
        Guid studentId, IReadOnlyCollection<Guid> testIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(testIds);
        if (testIds.Count == 0)
        {
            return new Dictionary<Guid, StudentTestState>();
        }

        var ids = testIds.ToArray();
        var rows = await db.Set<TestAttempt>().AsNoTracking()
            .Where(attempt => attempt.StudentId == studentId && ids.Contains(attempt.TestId))
            .Select(attempt => new { attempt.TestId, attempt.Id, attempt.Status, attempt.DeadlineAt, attempt.CorrectCount, attempt.QuestionCount, attempt.FinishedAt })
            .ToListAsync(cancellationToken);
        var lasts = ids.ToDictionary(
            id => id,
            id => rows.Where(row => row.TestId == id && row.Status != TestAttemptStatus.InProgress)
                .OrderByDescending(row => row.FinishedAt).ThenByDescending(row => row.Id).FirstOrDefault());

        // L6.3: for each latest finished attempt, its MCQ count and its CQ marks (reported separately, L6-D19).
        var lastIds = lasts.Values.Where(row => row is not null).Select(row => row!.Id).ToArray();
        var mcqCounts = await db.Set<TestAttemptAnswer>().AsNoTracking()
            .Where(answer => lastIds.Contains(answer.AttemptId) && answer.OptionOrder.Length > 0)
            .GroupBy(answer => answer.AttemptId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Key, row => row.Count, cancellationToken);
        var cqTotals = await db.Set<TestAttemptCqPart>().AsNoTracking()
            .Where(part => lastIds.Contains(part.AttemptId))
            .GroupBy(part => part.AttemptId)
            .Select(group => new { group.Key, Marks = group.Sum(part => part.Marks ?? 0), MaxMarks = group.Sum(part => part.MaxMarks) })
            .ToDictionaryAsync(row => row.Key, cancellationToken);

        return ids.ToDictionary(
            id => id,
            id =>
            {
                var mine = rows.Where(row => row.TestId == id).ToArray();
                var open = mine.FirstOrDefault(row => row.Status == TestAttemptStatus.InProgress);
                var last = lasts[id];
                var totals = last is not null && cqTotals.TryGetValue(last.Id, out var found) ? found : null;
                return new StudentTestState(
                    mine.Length, open?.Id, open?.DeadlineAt, last?.Id, last?.CorrectCount, last?.QuestionCount, last?.FinishedAt,
                    last is not null ? mcqCounts.GetValueOrDefault(last.Id) : 0, totals?.Marks ?? 0, totals?.MaxMarks ?? 0);
            });
    }

    public async Task<IReadOnlyList<Guid>> GetExpiredInProgressAsync(Guid studentId, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        await db.Set<TestAttempt>().AsNoTracking()
            .Where(attempt => attempt.StudentId == studentId && attempt.Status == TestAttemptStatus.InProgress && attempt.DeadlineAt <= now)
            .OrderBy(attempt => attempt.Id)
            .Select(attempt => attempt.Id)
            .ToListAsync(cancellationToken);
}

internal static class TestAttemptReads
{
    public static async Task<TestAttemptRow?> GetAsync(AppDbContext db, Guid attemptId, Guid studentId, CancellationToken cancellationToken)
    {
        var attempt = await db.Set<TestAttempt>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == attemptId && row.StudentId == studentId, cancellationToken);
        if (attempt is null)
        {
            return null;
        }

        var answers = await db.Set<TestAttemptAnswer>().AsNoTracking()
            .Where(answer => answer.AttemptId == attemptId)
            .OrderBy(answer => answer.Position)
            .ToListAsync(cancellationToken);
        return new TestAttemptRow(
            attempt.Id, attempt.TestId, attempt.StudentId, attempt.ClassId, attempt.AttemptNumber, attempt.Status, attempt.QuestionCount, attempt.CorrectCount,
            attempt.StartedAt, attempt.DeadlineAt, attempt.FinishedAt,
            answers.Select(answer => new TestAttemptAnswerRow(
                answer.Position, answer.QuestionPosition, answer.VersionId, answer.OptionOrder, answer.SelectedOptionIds, answer.IsCorrect)).ToArray(),
            await PartsAsync(db, attemptId, cancellationToken));
    }

    /// <summary>L6.3: the CQ parts of an attempt (question position, then part position).</summary>
    public static async Task<IReadOnlyList<TestAttemptCqPartRow>> PartsAsync(AppDbContext db, Guid attemptId, CancellationToken cancellationToken) =>
        (await db.Set<TestAttemptCqPart>().AsNoTracking()
            .Where(part => part.AttemptId == attemptId)
            .OrderBy(part => part.Position).ThenBy(part => part.PartPosition)
            .ToListAsync(cancellationToken))
        .Select(part => new TestAttemptCqPartRow(
            part.Position, part.PartId, part.VersionId, part.PartPosition, part.MaxMarks, part.AnswerText, part.AnsweredAt,
            part.Marks, part.Comment, part.GradedBy, part.GradedAt))
        .ToArray();
}
