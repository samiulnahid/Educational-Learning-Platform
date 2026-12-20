using LearningPlatform.Application.Assessment;
using LearningPlatform.Application.Assessment.Progress;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Assessment;

/// <summary>
/// L7a reads (decision D6: EF Core, no tracking, projected; no Dapper). Every attempt read is filtered by the Student and
/// the classes the caller passes in (the Student's current approved classes) in SQL. Uses the existing indexes on
/// <c>quiz_attempts (student_id, quiz_id, submitted_at)</c>, <c>test_attempts (student_id)</c> and the class ids.
/// </summary>
internal sealed class StudentProgressReadQueries(AppDbContext db) : IStudentProgressReadQueries
{
    public async Task<IReadOnlyList<ProgressActivity>> ListPublishedQuizzesAsync(IReadOnlyCollection<Guid> classIds, CancellationToken cancellationToken = default)
    {
        var ids = Ids(classIds);
        if (ids.Length == 0)
        {
            return [];
        }

        var rows = await db.Set<Quiz>().AsNoTracking()
            .Where(quiz => ids.Contains(quiz.ClassId) && quiz.Status == QuizStatus.Published)
            .Select(quiz => new { quiz.Id, quiz.ClassId, quiz.AnchorKind, quiz.SubjectId, quiz.ChapterId, quiz.TopicId, quiz.SubtopicId })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new ProgressActivity(
            row.Id, row.ClassId, row.AnchorKind, AnchorOf(row.AnchorKind, row.ClassId, row.SubjectId, row.ChapterId, row.TopicId, row.SubtopicId))).ToArray();
    }

    /// <summary>
    /// One statement: the columns progress needs, with an <c>EXISTS</c> for a CQ question (the same item-type rule as
    /// <see cref="TestReads.WithContentAsync"/>) and the explicit release (at most one row per test). No texts or questions.
    /// </summary>
    public async Task<IReadOnlyList<ProgressTest>> ListPublishedTestsAsync(IReadOnlyCollection<Guid> classIds, CancellationToken cancellationToken = default)
    {
        var ids = Ids(classIds);
        if (ids.Length == 0)
        {
            return [];
        }

        var rows = await db.Set<Test>().AsNoTracking()
            .Where(test => ids.Contains(test.ClassId) && test.Status == QuizStatus.Published)
            .Select(test => new
            {
                test.Id,
                test.ClassId,
                test.AnchorKind,
                test.SubjectId,
                test.ChapterId,
                test.TopicId,
                test.SubtopicId,
                test.OpensAt,
                test.ClosesAt,
                HasCqQuestions = db.Set<TestQuestion>().Any(question => question.TestId == test.Id
                    && db.Set<ContentItem>().Any(item => item.Id == question.ItemId && item.ContentType == ContentType.CqQuestion)),
                ResultsReleasedAt = db.Set<TestResultRelease>().Where(release => release.TestId == test.Id)
                    .Select(release => (DateTimeOffset?)release.ReleasedAt).FirstOrDefault(),
            })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new ProgressTest(
            row.Id,
            row.ClassId,
            row.AnchorKind,
            AnchorOf(row.AnchorKind, row.ClassId, row.SubjectId, row.ChapterId, row.TopicId, row.SubtopicId),
            row.OpensAt,
            row.ClosesAt,
            row.HasCqQuestions,
            row.ResultsReleasedAt)).ToArray();
    }

    public async Task<AttemptHistoryPage> ListAttemptsAsync(
        Guid studentId, IReadOnlyCollection<Guid> classIds, AttemptKind? kind, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var ids = Ids(classIds);
        var empty = new AttemptHistoryPage([], 0, new Dictionary<Guid, QuizRow>(), new Dictionary<Guid, TestRow>());
        if (ids.Length == 0)
        {
            return empty;
        }

        var quizAttempts = db.Set<QuizAttempt>().AsNoTracking()
            .Where(attempt => attempt.StudentId == studentId && ids.Contains(attempt.ClassId) && kind != AttemptKind.Test);
        var testAttempts = db.Set<TestAttempt>().AsNoTracking()
            .Where(attempt => attempt.StudentId == studentId && ids.Contains(attempt.ClassId) && kind != AttemptKind.Quiz);
        var total = await quizAttempts.CountAsync(cancellationToken) + await testAttempts.CountAsync(cancellationToken);
        if (total == 0)
        {
            return empty;
        }

        // The page of keys over both kinds, ordered and paged in SQL (UNION ALL), then the rows of that page only.
        var keys = await quizAttempts.Select(attempt => new { IsTest = false, attempt.Id, attempt.StartedAt })
            .Concat(testAttempts.Select(attempt => new { IsTest = true, attempt.Id, attempt.StartedAt }))
            .OrderByDescending(key => key.StartedAt).ThenByDescending(key => key.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .ToListAsync(cancellationToken);
        var quizIds = keys.Where(key => !key.IsTest).Select(key => key.Id).ToArray();
        var testIds = keys.Where(key => key.IsTest).Select(key => key.Id).ToArray();

        var quizRows = await db.Set<QuizAttempt>().AsNoTracking()
            .Where(attempt => quizIds.Contains(attempt.Id))
            .Select(attempt => new AttemptHistoryRow(
                AttemptKind.Quiz, attempt.Id, attempt.QuizId, attempt.ClassId, attempt.Status.ToString(), attempt.Status == QuizAttemptStatus.Submitted,
                null, attempt.QuestionCount, attempt.CorrectCount, attempt.QuestionCount, 0, 0, attempt.StartedAt, attempt.SubmittedAt))
            .ToListAsync(cancellationToken);
        var testRows = await db.Set<TestAttempt>().AsNoTracking()
            .Where(attempt => testIds.Contains(attempt.Id))
            .Select(attempt => new
            {
                attempt.Id,
                attempt.TestId,
                attempt.ClassId,
                attempt.Status,
                attempt.AttemptNumber,
                attempt.QuestionCount,
                attempt.CorrectCount,
                attempt.StartedAt,
                attempt.FinishedAt,
            })
            .ToListAsync(cancellationToken);
        var mcqCounts = await db.Set<TestAttemptAnswer>().AsNoTracking()
            .Where(answer => testIds.Contains(answer.AttemptId) && answer.OptionOrder.Length > 0)
            .GroupBy(answer => answer.AttemptId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Key, row => row.Count, cancellationToken);
        var cqTotals = await db.Set<TestAttemptCqPart>().AsNoTracking()
            .Where(part => testIds.Contains(part.AttemptId))
            .GroupBy(part => part.AttemptId)
            .Select(group => new { group.Key, Marks = group.Sum(part => part.Marks ?? 0), MaxMarks = group.Sum(part => part.MaxMarks) })
            .ToDictionaryAsync(row => row.Key, row => (row.Marks, row.MaxMarks), cancellationToken);

        var rows = quizRows
            .Concat(testRows.Select(attempt =>
            {
                var (marks, maxMarks) = cqTotals.GetValueOrDefault(attempt.Id);
                return new AttemptHistoryRow(
                    AttemptKind.Test, attempt.Id, attempt.TestId, attempt.ClassId, attempt.Status.ToString(), attempt.Status != TestAttemptStatus.InProgress,
                    attempt.AttemptNumber, attempt.QuestionCount, attempt.CorrectCount, mcqCounts.GetValueOrDefault(attempt.Id), marks, maxMarks,
                    attempt.StartedAt, attempt.FinishedAt);
            }))
            .OrderByDescending(row => row.StartedAt).ThenByDescending(row => row.AttemptId)
            .ToArray();

        var quizActivityIds = rows.Where(row => row.Kind == AttemptKind.Quiz).Select(row => row.ActivityId).Distinct().ToArray();
        var testActivityIds = rows.Where(row => row.Kind == AttemptKind.Test).Select(row => row.ActivityId).Distinct().ToArray();
        var quizzes = await QuizReads.WithContentAsync(
            db, await db.Set<Quiz>().AsNoTracking().Where(quiz => quizActivityIds.Contains(quiz.Id)).ToListAsync(cancellationToken), cancellationToken);
        var tests = await TestReads.WithContentAsync(
            db, await db.Set<Test>().AsNoTracking().Where(test => testActivityIds.Contains(test.Id)).ToListAsync(cancellationToken), cancellationToken);
        return new AttemptHistoryPage(rows, total, quizzes.ToDictionary(quiz => quiz.Id), tests.ToDictionary(test => test.Id));
    }

    /// <summary>The anchor id from the anchor columns: the same rule as <see cref="Quiz.AnchorId"/> and <see cref="Test.AnchorId"/>.</summary>
    private static Guid AnchorOf(ContentAnchorKind kind, Guid classId, Guid? subjectId, Guid? chapterId, Guid? topicId, Guid? subtopicId) => kind switch
    {
        ContentAnchorKind.Class => classId,
        ContentAnchorKind.Subject => subjectId!.Value,
        ContentAnchorKind.Chapter => chapterId!.Value,
        ContentAnchorKind.Topic => topicId!.Value,
        _ => subtopicId!.Value,
    };

    private static Guid[] Ids(IReadOnlyCollection<Guid> classIds)
    {
        ArgumentNullException.ThrowIfNull(classIds);
        return classIds.ToArray();
    }
}
