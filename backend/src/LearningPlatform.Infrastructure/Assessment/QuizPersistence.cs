using LearningPlatform.Application.Assessment;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Assessment;

/// <summary>
/// The quiz writes (L5) as explicit SQL in the caller's transaction. Every statement names the state it expects; a
/// statement that matches no row means the lock protocol was not followed, so it throws and the transaction rolls back.
/// </summary>
internal sealed class QuizRepository(AppDbContext db) : IQuizRepository
{
    public async Task<Guid?> LocateAsync(Guid quizId, CancellationToken cancellationToken = default) =>
        await db.Set<Quiz>().AsNoTracking().Where(quiz => quiz.Id == quizId).Select(quiz => (Guid?)quiz.ClassId).SingleOrDefaultAsync(cancellationToken);

    public async Task<QuizRow?> LockAsync(Guid quizId, bool shared, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var locked = shared
            ? await db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM assessment.quizzes WHERE id = {quizId} FOR SHARE").ToListAsync(cancellationToken)
            : await db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM assessment.quizzes WHERE id = {quizId} FOR UPDATE").ToListAsync(cancellationToken);
        return locked.Count == 1 ? await QuizReads.GetAsync(db, quizId, cancellationToken) : null;
    }

    public async Task InsertAsync(NewQuiz quiz, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(quiz);
        RequireTransaction();
        Guid? subject = quiz.AnchorKind == ContentAnchorKind.Subject ? quiz.AnchorId : null;
        Guid? chapter = quiz.AnchorKind == ContentAnchorKind.Chapter ? quiz.AnchorId : null;
        Guid? topic = quiz.AnchorKind == ContentAnchorKind.Topic ? quiz.AnchorId : null;
        Guid? subtopic = quiz.AnchorKind == ContentAnchorKind.Subtopic ? quiz.AnchorId : null;
        await ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assessment.quizzes (id, class_id, anchor_kind, subject_id, chapter_id, topic_id, subtopic_id, status, created_by, created_at)
            VALUES ({quiz.Id}, {quiz.ClassId}, {quiz.AnchorKind.ToString()}, {subject}, {chapter}, {topic}, {subtopic},
                    {nameof(QuizStatus.Draft)}, {quiz.CreatedBy}, {quiz.CreatedAt})
            """, cancellationToken), "insert quiz");
    }

    public async Task ReplaceContentAsync(Guid quizId, IReadOnlyList<QuizText> texts, IReadOnlyList<QuizRuleRow> rules, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(rules);
        RequireTransaction();
        await db.Database.ExecuteSqlAsync($"DELETE FROM assessment.quiz_translations WHERE quiz_id = {quizId}", cancellationToken);
        await db.Database.ExecuteSqlAsync($"DELETE FROM assessment.quiz_rules WHERE quiz_id = {quizId}", cancellationToken);
        foreach (var text in texts)
        {
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO assessment.quiz_translations (quiz_id, language_code, title, description) VALUES ({quizId}, {text.LanguageCode}, {text.Title}, {text.Description})",
                cancellationToken);
        }

        for (var index = 0; index < rules.Count; index++)
        {
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO assessment.quiz_rules (quiz_id, position, difficulty, question_count) VALUES ({quizId}, {index + 1}, {rules[index].Difficulty?.ToString()}, {rules[index].QuestionCount})",
                cancellationToken);
        }

        // The quiz row is rewritten so its xmin token moves (a later change with the old token is refused).
        await ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"UPDATE assessment.quizzes SET updated_at = {at} WHERE id = {quizId} AND status = 'Draft'", cancellationToken), "touch quiz");
    }

    public Task PublishAsync(Guid quizId, Guid publishedBy, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"UPDATE assessment.quizzes SET status = 'Published', published_at = {at}, published_by = {publishedBy}, updated_at = {at} WHERE id = {quizId} AND status = 'Draft'",
            cancellationToken), "publish quiz");
    }

    public async Task SetStatusAsync(Guid quizId, QuizStatus from, QuizStatus to, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var fromName = from.ToString();
        var task = to switch
        {
            QuizStatus.Published => throw new ArgumentException("Publishing records its reviewer: use PublishAsync.", nameof(to)),
            QuizStatus.Archived => db.Database.ExecuteSqlAsync(
                $"UPDATE assessment.quizzes SET status = 'Archived', archived_at = {at}, is_preview = false, published_by = NULL, updated_at = {at} WHERE id = {quizId} AND status = {fromName}",
                cancellationToken),
            _ => db.Database.ExecuteSqlAsync(
                $"UPDATE assessment.quizzes SET status = 'Draft', is_preview = false, published_by = NULL, updated_at = {at} WHERE id = {quizId} AND status = {fromName}",
                cancellationToken),
        };
        await ExpectOneAsync(task, "set quiz status");
    }

    public Task SetPreviewAsync(Guid quizId, bool preview, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        return ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"UPDATE assessment.quizzes SET is_preview = {preview} WHERE id = {quizId} AND status <> 'Archived'", cancellationToken), "set quiz preview");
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

/// <summary>Quiz reads (no tracking) and the question pool.</summary>
internal sealed class QuizReadQueries(AppDbContext db) : IQuizReadQueries
{
    // The visibility of a question's own anchor chain (every node Published and not deleted, edition Active) and the
    // subtree of the quiz anchor. Only constant SQL text is composed; every value is a parameter. Shared with the L6.1
    // test candidates (TestReadQueries).
    internal const string PoolSql =
        """
        SELECT i.id AS item_id, v.id AS version_id, d.difficulty
        FROM content.items i
        JOIN content.versions v ON v.id = i.published_version_id AND v.item_id = i.id AND v.state = 'Published'
        JOIN content.question_details d ON d.version_id = v.id
        LEFT JOIN academic.subtopics st ON st.id = i.subtopic_id
        LEFT JOIN academic.topics t ON t.id = COALESCE(i.topic_id, st.topic_id)
        LEFT JOIN academic.chapters c ON c.id = COALESCE(i.chapter_id, t.chapter_id)
        LEFT JOIN academic.subjects s ON s.id = COALESCE(i.subject_id, c.subject_id)
        LEFT JOIN academic.curriculum_editions e ON e.id = s.edition_id
        WHERE i.class_id = {0} AND i.status = 'Active' AND i.content_type = 'McqQuestion'
          AND (i.anchor_kind = 'Class'
               OR (s.id IS NOT NULL AND s.class_id = i.class_id AND NOT s.is_deleted AND s.status = 'Published' AND e.status = 'Active'))
          AND (i.anchor_kind NOT IN ('Chapter', 'Topic', 'Subtopic') OR (c.id IS NOT NULL AND NOT c.is_deleted AND c.status = 'Published'))
          AND (i.anchor_kind NOT IN ('Topic', 'Subtopic') OR (t.id IS NOT NULL AND NOT t.is_deleted AND t.status = 'Published'))
          AND (i.anchor_kind <> 'Subtopic' OR (st.id IS NOT NULL AND NOT st.is_deleted AND st.status = 'Published'))
        """;

    public Task<QuizRow?> GetAsync(Guid quizId, CancellationToken cancellationToken = default) => QuizReads.GetAsync(db, quizId, cancellationToken);

    public async Task<(IReadOnlyList<QuizRow> Items, int TotalCount)> ListAsync(
        ContentAnchorKind anchorKind, Guid anchorId, bool publishedOnly, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var quizzes = anchorKind switch
        {
            ContentAnchorKind.Class => db.Set<Quiz>().AsNoTracking().Where(quiz => quiz.AnchorKind == ContentAnchorKind.Class && quiz.ClassId == anchorId),
            ContentAnchorKind.Subject => db.Set<Quiz>().AsNoTracking().Where(quiz => quiz.AnchorKind == ContentAnchorKind.Subject && quiz.SubjectId == anchorId),
            ContentAnchorKind.Chapter => db.Set<Quiz>().AsNoTracking().Where(quiz => quiz.AnchorKind == ContentAnchorKind.Chapter && quiz.ChapterId == anchorId),
            ContentAnchorKind.Topic => db.Set<Quiz>().AsNoTracking().Where(quiz => quiz.AnchorKind == ContentAnchorKind.Topic && quiz.TopicId == anchorId),
            _ => db.Set<Quiz>().AsNoTracking().Where(quiz => quiz.AnchorKind == ContentAnchorKind.Subtopic && quiz.SubtopicId == anchorId),
        };
        if (publishedOnly)
        {
            quizzes = quizzes.Where(quiz => quiz.Status == QuizStatus.Published);
        }

        var total = await quizzes.CountAsync(cancellationToken);
        var ordered = publishedOnly
            ? quizzes.OrderBy(quiz => quiz.CreatedAt).ThenBy(quiz => quiz.Id)
            : quizzes.OrderByDescending(quiz => quiz.CreatedAt).ThenByDescending(quiz => quiz.Id);
        var rows = await ordered.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return (await QuizReads.WithContentAsync(db, rows, cancellationToken), total);
    }

    public async Task<IReadOnlyList<PoolQuestion>> GetPoolAsync(Guid classId, ContentAnchorKind anchorKind, Guid anchorId, CancellationToken cancellationToken = default)
    {
        var subtree = anchorKind switch
        {
            ContentAnchorKind.Class => " AND i.class_id = {1}",
            ContentAnchorKind.Subject => " AND s.id = {1}",
            ContentAnchorKind.Chapter => " AND c.id = {1}",
            ContentAnchorKind.Topic => " AND t.id = {1}",
            _ => " AND st.id = {1}",
        };
#pragma warning disable EF1002, EF1003
        // L6.1: a question reserved for tests is never offered in practice (the attempt trigger checks it again).
        const string notReserved = " AND NOT EXISTS (SELECT 1 FROM assessment.reserved_questions r WHERE r.item_id = i.id AND r.is_reserved)";
        var rows = await db.Database.SqlQueryRaw<PoolRow>(PoolSql + subtree + notReserved, classId, anchorId).ToListAsync(cancellationToken);
#pragma warning restore EF1002, EF1003
        return rows.Select(row => new PoolQuestion(row.ItemId, row.VersionId, Enum.Parse<QuestionDifficulty>(row.Difficulty))).ToArray();
    }

    /// <summary>The columns use the snake_case naming convention of the model.</summary>
    private sealed class PoolRow
    {
        public Guid ItemId { get; init; }

        public Guid VersionId { get; init; }

        public string Difficulty { get; init; } = string.Empty;
    }
}

internal static class QuizReads
{
    public static async Task<QuizRow?> GetAsync(AppDbContext db, Guid quizId, CancellationToken cancellationToken)
    {
        var quiz = await db.Set<Quiz>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == quizId, cancellationToken);
        return quiz is null ? null : (await WithContentAsync(db, [quiz], cancellationToken))[0];
    }

    public static async Task<IReadOnlyList<QuizRow>> WithContentAsync(AppDbContext db, IReadOnlyList<Quiz> quizzes, CancellationToken cancellationToken)
    {
        if (quizzes.Count == 0)
        {
            return [];
        }

        var ids = quizzes.Select(quiz => quiz.Id).ToArray();
        var texts = (await db.Set<QuizTranslation>().AsNoTracking().Where(text => ids.Contains(text.QuizId)).ToListAsync(cancellationToken))
            .ToLookup(text => text.QuizId);
        var rules = (await db.Set<QuizRule>().AsNoTracking().Where(rule => ids.Contains(rule.QuizId)).ToListAsync(cancellationToken))
            .ToLookup(rule => rule.QuizId);
        return quizzes.Select(quiz => new QuizRow(
            quiz.Id,
            quiz.ClassId,
            quiz.AnchorKind,
            quiz.AnchorId,
            quiz.Status,
            quiz.IsPreview,
            quiz.CreatedBy,
            quiz.CreatedAt,
            quiz.PublishedAt,
            quiz.PublishedBy,
            quiz.Version,
            texts[quiz.Id].OrderBy(text => text.LanguageCode, StringComparer.Ordinal)
                .Select(text => new QuizText(text.LanguageCode, text.Title, text.Description)).ToArray(),
            rules[quiz.Id].OrderBy(rule => rule.Position).Select(rule => new QuizRuleRow(rule.Difficulty, rule.QuestionCount)).ToArray())).ToArray();
    }
}
