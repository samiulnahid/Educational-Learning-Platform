using LearningPlatform.Application.Assessment;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Assessment;

/// <summary>
/// The attempt writes (L5) as explicit SQL in the caller's transaction. A start inserts with <c>ON CONFLICT DO
/// NOTHING</c> on the one-InProgress-per-Student-and-quiz index, so of two concurrent starts exactly one writes; a
/// submit runs under the attempt's row lock and the database lets each answer be written once, only while InProgress.
/// </summary>
internal sealed class QuizAttemptRepository(AppDbContext db) : IQuizAttemptRepository
{
    public async Task<IReadOnlySet<Guid>> LockPublishedVersionsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        RequireTransaction();
        var ids = versionIds.ToArray();
        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM content.versions WHERE id = ANY ({ids}) AND state = 'Published' ORDER BY id FOR SHARE")
            .ToListAsync(cancellationToken);
        return locked.ToHashSet();
    }

    public async Task<bool> TryInsertAsync(NewQuizAttempt attempt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        RequireTransaction();
        var rows = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assessment.quiz_attempts (id, quiz_id, student_id, class_id, status, question_count, started_at)
            VALUES ({attempt.Id}, {attempt.QuizId}, {attempt.StudentId}, {attempt.ClassId}, 'InProgress', {attempt.QuestionCount}, {attempt.StartedAt})
            ON CONFLICT (quiz_id, student_id) WHERE status = 'InProgress' DO NOTHING
            """, cancellationToken);
        return rows == 1;
    }

    public async Task InsertQuestionAsync(Guid attemptId, NewAttemptQuestion question, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        RequireTransaction();
        var order = question.OptionOrder.ToArray();
        await ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assessment.attempt_questions (attempt_id, position, item_id, version_id, option_order)
            VALUES ({attemptId}, {question.Position}, {question.ItemId}, {question.VersionId}, {order})
            """, cancellationToken), "insert attempt question");
    }

    public async Task<AttemptRow?> LockAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM assessment.quiz_attempts WHERE id = {attemptId} AND student_id = {studentId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return locked.Count == 1 ? await AttemptReads.GetAsync(db, attemptId, studentId, cancellationToken) : null;
    }

    public Task AnswerAsync(Guid attemptId, int position, IReadOnlyList<Guid> selectedOptionIds, bool isCorrect, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selectedOptionIds);
        RequireTransaction();
        var selected = selectedOptionIds.ToArray();
        return ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            UPDATE assessment.attempt_questions SET selected_option_ids = {selected}, is_correct = {isCorrect}
            WHERE attempt_id = {attemptId} AND position = {position} AND selected_option_ids IS NULL
            """, cancellationToken), "answer");
    }

    public Task SubmitAsync(Guid attemptId, int correctCount, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            UPDATE assessment.quiz_attempts SET status = 'Submitted', correct_count = {correctCount}, submitted_at = {at}
            WHERE id = {attemptId} AND status = 'InProgress'
            """, cancellationToken), "submit attempt");
    }

    private static async Task ExpectOneAsync(Task<int> statement, string what)
    {
        var rows = await statement;
        if (rows != 1)
        {
            throw new InvalidOperationException($"Assessment write '{what}' changed {rows} rows instead of one; the lock protocol was not followed.");
        }
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Assessment writes must run inside ITransactionRunner.");
        }
    }
}

/// <summary>Attempt reads (no tracking), always scoped to one Student.</summary>
internal sealed class QuizAttemptReadQueries(AppDbContext db) : IQuizAttemptReadQueries
{
    public async Task<Guid?> FindInProgressAsync(Guid quizId, Guid studentId, CancellationToken cancellationToken = default) =>
        await db.Set<QuizAttempt>().AsNoTracking()
            .Where(attempt => attempt.QuizId == quizId && attempt.StudentId == studentId && attempt.Status == QuizAttemptStatus.InProgress)
            .Select(attempt => (Guid?)attempt.Id)
            .SingleOrDefaultAsync(cancellationToken);

    public Task<AttemptRow?> GetAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default) =>
        AttemptReads.GetAsync(db, attemptId, studentId, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, StudentQuizState>> GetStatesAsync(
        Guid studentId, IReadOnlyCollection<Guid> quizIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(quizIds);
        if (quizIds.Count == 0)
        {
            return new Dictionary<Guid, StudentQuizState>();
        }

        var ids = quizIds.ToArray();
        var inProgress = await db.Set<QuizAttempt>().AsNoTracking()
            .Where(attempt => attempt.StudentId == studentId && ids.Contains(attempt.QuizId) && attempt.Status == QuizAttemptStatus.InProgress)
            .Select(attempt => new { attempt.QuizId, attempt.Id })
            .ToListAsync(cancellationToken);
        var submitted = await db.Set<QuizAttempt>().AsNoTracking()
            .Where(attempt => attempt.StudentId == studentId && ids.Contains(attempt.QuizId) && attempt.Status == QuizAttemptStatus.Submitted)
            .GroupBy(attempt => attempt.QuizId)
            .Select(group => group.OrderByDescending(attempt => attempt.SubmittedAt).ThenByDescending(attempt => attempt.Id)
                .Select(attempt => new { attempt.QuizId, attempt.Id, attempt.CorrectCount, attempt.QuestionCount, attempt.SubmittedAt })
                .First())
            .ToListAsync(cancellationToken);

        return ids.ToDictionary(
            id => id,
            id =>
            {
                var open = inProgress.FirstOrDefault(row => row.QuizId == id);
                var last = submitted.FirstOrDefault(row => row.QuizId == id);
                return new StudentQuizState(open?.Id, last?.Id, last?.CorrectCount, last?.QuestionCount, last?.SubmittedAt);
            });
    }
}

internal static class AttemptReads
{
    public static async Task<AttemptRow?> GetAsync(AppDbContext db, Guid attemptId, Guid studentId, CancellationToken cancellationToken)
    {
        var attempt = await db.Set<QuizAttempt>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == attemptId && row.StudentId == studentId, cancellationToken);
        if (attempt is null)
        {
            return null;
        }

        var questions = await db.Set<QuizAttemptQuestion>().AsNoTracking()
            .Where(question => question.AttemptId == attemptId)
            .OrderBy(question => question.Position)
            .ToListAsync(cancellationToken);
        return new AttemptRow(
            attempt.Id, attempt.QuizId, attempt.StudentId, attempt.ClassId, attempt.Status, attempt.QuestionCount, attempt.CorrectCount,
            attempt.StartedAt, attempt.SubmittedAt,
            questions.Select(question => new AttemptQuestionRow(
                question.Position, question.ItemId, question.VersionId, question.OptionOrder, question.SelectedOptionIds, question.IsCorrect)).ToArray());
    }
}
