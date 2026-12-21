using LearningPlatform.Application.Assessment;
using LearningPlatform.Application.Assessment.Mistakes;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Assessment;

/// <summary>
/// L8a mistakes: one parameterized SQL statement (explicit SQL like the other assessment reads; no tracking, nothing
/// written). Every answer read is filtered by the Student and the classes the caller passes in (the Student's current
/// approved classes); uses the existing indexes on the attempts' Student ids and the answers' primary keys.
/// <list type="bullet">
/// <item><b>Answers:</b> graded MCQ answers of submitted quiz attempts, of finished test attempts whose results are
/// released at <c>now</c> (an explicit release, or the window's close for a test without CQ questions: the rule of
/// <c>TestSchedule.ResultsReleased</c>) and of submitted revision attempts. A CQ answer (no option order, no grade) is
/// never one. Unanswered questions were graded incorrect when the attempt was submitted or expired.</item>
/// <item><b>Per version:</b> the wrong answers' count, first and last time; open when the latest answer is wrong (an exact
/// tie counts as wrong); resolved at the first correct answer after the latest wrong one; the attempt of the latest wrong
/// answer; whether any answer came from a quiz or test that is a Published free preview now. The Published check is a
/// redundant safeguard: archiving or unpublishing clears the preview flag, and <c>ck_quizzes_preview_published</c> and
/// <c>ck_tests_preview_published</c> refuse it on any other status. Every step is per version and class.</item>
/// </list>
/// </summary>
internal sealed class StudentMistakeReadQueries(AppDbContext db) : IStudentMistakeReadQueries
{
    public async Task<IReadOnlyList<MistakeRow>> ListAsync(Guid studentId, IReadOnlyCollection<Guid> classIds, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(classIds);
        var ids = classIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return [];
        }

        var rows = await db.Database.SqlQuery<Row>(
            $"""
            WITH answers AS (
                SELECT q.version_id, q.item_id, a.class_id, a.submitted_at AS answered_at, q.is_correct, 'Quiz' AS kind, a.id AS attempt_id, (z.is_preview AND z.status = 'Published') AS is_preview
                FROM assessment.attempt_questions q
                JOIN assessment.quiz_attempts a ON a.id = q.attempt_id
                JOIN assessment.quizzes z ON z.id = a.quiz_id
                WHERE a.student_id = {studentId} AND a.status = 'Submitted' AND a.class_id = ANY ({ids}) AND q.is_correct IS NOT NULL
                UNION ALL
                SELECT ans.version_id, tq.item_id, a.class_id, a.finished_at, ans.is_correct, 'Test', a.id, (t.is_preview AND t.status = 'Published')
                FROM assessment.test_attempt_answers ans
                JOIN assessment.test_attempts a ON a.id = ans.attempt_id
                JOIN assessment.tests t ON t.id = a.test_id
                JOIN assessment.test_questions tq ON tq.test_id = ans.test_id AND tq.position = ans.question_position
                WHERE a.student_id = {studentId} AND a.status <> 'InProgress' AND a.finished_at IS NOT NULL AND a.class_id = ANY ({ids})
                  AND cardinality(ans.option_order) > 0 AND ans.is_correct IS NOT NULL
                  AND (EXISTS (SELECT 1 FROM assessment.test_result_releases r WHERE r.test_id = t.id)
                       OR (t.closes_at <= {now}
                           AND NOT EXISTS (SELECT 1 FROM assessment.test_questions cq JOIN content.items ci ON ci.id = cq.item_id
                                           WHERE cq.test_id = t.id AND ci.content_type = 'CqQuestion')))
                UNION ALL
                SELECT q.version_id, q.item_id, a.class_id, a.submitted_at, q.is_correct, 'Revision', a.id, false
                FROM assessment.revision_attempt_questions q
                JOIN assessment.revision_attempts a ON a.id = q.attempt_id
                WHERE a.student_id = {studentId} AND a.status = 'Submitted' AND a.class_id = ANY ({ids}) AND q.is_correct IS NOT NULL
            ),
            totals AS (
                SELECT version_id, item_id, class_id,
                       count(*) FILTER (WHERE NOT is_correct) AS wrong_count,
                       min(answered_at) FILTER (WHERE NOT is_correct) AS first_wrong_at,
                       max(answered_at) FILTER (WHERE NOT is_correct) AS last_wrong_at,
                       bool_or(is_preview) AS preview_sourced
                FROM answers
                GROUP BY version_id, item_id, class_id
                HAVING count(*) FILTER (WHERE NOT is_correct) > 0
            ),
            latest AS (
                SELECT DISTINCT ON (version_id, class_id) version_id, class_id, is_correct AS latest_correct
                FROM answers
                ORDER BY version_id, class_id, answered_at DESC, is_correct ASC
            ),
            last_wrong AS (
                SELECT DISTINCT ON (version_id, class_id) version_id, class_id, kind, attempt_id
                FROM answers
                WHERE NOT is_correct
                ORDER BY version_id, class_id, answered_at DESC, attempt_id DESC
            )
            SELECT t.version_id, t.item_id, t.class_id, t.wrong_count::int AS wrong_count, t.first_wrong_at, t.last_wrong_at,
                   NOT l.latest_correct AS is_open,
                   CASE WHEN l.latest_correct THEN (SELECT min(c.answered_at) FROM answers c
                                                    WHERE c.version_id = t.version_id AND c.class_id = t.class_id AND c.is_correct AND c.answered_at > t.last_wrong_at) END AS resolved_at,
                   w.kind AS last_wrong_kind, w.attempt_id AS last_wrong_attempt_id, t.preview_sourced
            FROM totals t
            JOIN latest l ON l.version_id = t.version_id AND l.class_id = t.class_id
            JOIN last_wrong w ON w.version_id = t.version_id AND w.class_id = t.class_id
            """).ToListAsync(cancellationToken);

        return rows.Select(row => new MistakeRow(
            row.VersionId,
            row.ItemId,
            row.ClassId,
            row.WrongCount,
            row.FirstWrongAt,
            row.LastWrongAt,
            row.IsOpen,
            row.ResolvedAt,
            Enum.Parse<MistakeSourceKind>(row.LastWrongKind),
            row.LastWrongAttemptId,
            row.PreviewSourced)).ToArray();
    }

    /// <summary>The columns use the snake_case naming convention of the model.</summary>
    private sealed class Row
    {
        public Guid VersionId { get; init; }

        public Guid ItemId { get; init; }

        public Guid ClassId { get; init; }

        public int WrongCount { get; init; }

        public DateTimeOffset FirstWrongAt { get; init; }

        public DateTimeOffset LastWrongAt { get; init; }

        public bool IsOpen { get; init; }

        public DateTimeOffset? ResolvedAt { get; init; }

        public string LastWrongKind { get; init; } = string.Empty;

        public Guid LastWrongAttemptId { get; init; }

        public bool PreviewSourced { get; init; }
    }
}

/// <summary>
/// The revision attempt writes (L8a) as explicit SQL in the caller's transaction, like the practice attempts: a start
/// inserts with <c>ON CONFLICT DO NOTHING</c> on the one-InProgress-per-Student-and-class index; a submit runs under the
/// attempt's row lock and the database lets each answer be written once, only while InProgress.
/// </summary>
internal sealed class RevisionAttemptRepository(AppDbContext db) : IRevisionAttemptRepository
{
    public async Task<bool> TryInsertAsync(NewRevisionAttempt attempt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        Sql.RequireTransaction(db);
        var rows = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assessment.revision_attempts (id, student_id, class_id, status, question_count, started_at)
            VALUES ({attempt.Id}, {attempt.StudentId}, {attempt.ClassId}, 'InProgress', {attempt.QuestionCount}, {attempt.StartedAt})
            ON CONFLICT (student_id, class_id) WHERE status = 'InProgress' DO NOTHING
            """, cancellationToken);
        return rows == 1;
    }

    public async Task InsertQuestionAsync(Guid attemptId, NewAttemptQuestion question, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(question);
        Sql.RequireTransaction(db);
        var order = question.OptionOrder.ToArray();
        await Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assessment.revision_attempt_questions (attempt_id, position, item_id, version_id, option_order)
            VALUES ({attemptId}, {question.Position}, {question.ItemId}, {question.VersionId}, {order})
            """, cancellationToken), "insert revision question");
    }

    public async Task<RevisionAttemptRow?> LockAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM assessment.revision_attempts WHERE id = {attemptId} AND student_id = {studentId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return locked.Count == 1 ? await RevisionReads.GetAsync(db, attemptId, studentId, cancellationToken) : null;
    }

    public Task AnswerAsync(Guid attemptId, int position, IReadOnlyList<Guid> selectedOptionIds, bool isCorrect, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(selectedOptionIds);
        Sql.RequireTransaction(db);
        var selected = selectedOptionIds.ToArray();
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            UPDATE assessment.revision_attempt_questions SET selected_option_ids = {selected}, is_correct = {isCorrect}
            WHERE attempt_id = {attemptId} AND position = {position} AND selected_option_ids IS NULL
            """, cancellationToken), "answer revision question");
    }

    public Task SubmitAsync(Guid attemptId, int correctCount, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            UPDATE assessment.revision_attempts SET status = 'Submitted', correct_count = {correctCount}, submitted_at = {at}
            WHERE id = {attemptId} AND status = 'InProgress'
            """, cancellationToken), "submit revision");
    }
}

/// <summary>Revision attempt reads (no tracking), always scoped to one Student.</summary>
internal sealed class RevisionAttemptReadQueries(AppDbContext db) : IRevisionAttemptReadQueries
{
    public async Task<Guid?> FindInProgressAsync(Guid studentId, Guid classId, CancellationToken cancellationToken = default) =>
        await db.Set<RevisionAttempt>().AsNoTracking()
            .Where(attempt => attempt.StudentId == studentId && attempt.ClassId == classId && attempt.Status == QuizAttemptStatus.InProgress)
            .Select(attempt => (Guid?)attempt.Id)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, Guid>> FindInProgressByClassAsync(Guid studentId, IReadOnlyCollection<Guid> classIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(classIds);
        var ids = classIds.ToArray();
        return await db.Set<RevisionAttempt>().AsNoTracking()
            .Where(attempt => attempt.StudentId == studentId && ids.Contains(attempt.ClassId) && attempt.Status == QuizAttemptStatus.InProgress)
            .ToDictionaryAsync(attempt => attempt.ClassId, attempt => attempt.Id, cancellationToken);
    }

    public Task<RevisionAttemptRow?> GetAsync(Guid attemptId, Guid studentId, CancellationToken cancellationToken = default) =>
        RevisionReads.GetAsync(db, attemptId, studentId, cancellationToken);
}

internal static class RevisionReads
{
    public static async Task<RevisionAttemptRow?> GetAsync(AppDbContext db, Guid attemptId, Guid studentId, CancellationToken cancellationToken)
    {
        var attempt = await db.Set<RevisionAttempt>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == attemptId && row.StudentId == studentId, cancellationToken);
        if (attempt is null)
        {
            return null;
        }

        var questions = await db.Set<RevisionAttemptQuestion>().AsNoTracking()
            .Where(question => question.AttemptId == attemptId)
            .OrderBy(question => question.Position)
            .ToListAsync(cancellationToken);
        return new RevisionAttemptRow(
            attempt.Id, attempt.StudentId, attempt.ClassId, attempt.Status, attempt.QuestionCount, attempt.CorrectCount, attempt.StartedAt, attempt.SubmittedAt,
            questions.Select(question => new AttemptQuestionRow(
                question.Position, question.ItemId, question.VersionId, question.OptionOrder, question.SelectedOptionIds, question.IsCorrect)).ToArray());
    }
}
