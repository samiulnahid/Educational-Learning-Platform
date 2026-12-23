using LearningPlatform.Application.Assessment;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Assessment;

/// <summary>
/// The test writes (L6.1) as explicit SQL in the caller's transaction. Every statement names the state it expects; a
/// statement that matches no row means the lock protocol was not followed, so it throws and the transaction rolls back.
/// </summary>
internal sealed class TestRepository(AppDbContext db) : ITestRepository
{
    public async Task<Guid?> LocateAsync(Guid testId, CancellationToken cancellationToken = default) =>
        await db.Set<Test>().AsNoTracking().Where(test => test.Id == testId).Select(test => (Guid?)test.ClassId).SingleOrDefaultAsync(cancellationToken);

    public async Task<TestRow?> LockAsync(Guid testId, bool shared, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        var locked = shared
            ? await db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM assessment.tests WHERE id = {testId} FOR SHARE").ToListAsync(cancellationToken)
            : await db.Database.SqlQuery<Guid>($"SELECT id AS \"Value\" FROM assessment.tests WHERE id = {testId} FOR UPDATE").ToListAsync(cancellationToken);
        return locked.Count == 1 ? await TestReads.GetAsync(db, testId, cancellationToken) : null;
    }

    public async Task InsertAsync(NewTest test, TestSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(test);
        ArgumentNullException.ThrowIfNull(settings);
        Sql.RequireTransaction(db);
        Guid? subject = test.AnchorKind == ContentAnchorKind.Subject ? test.AnchorId : null;
        Guid? chapter = test.AnchorKind == ContentAnchorKind.Chapter ? test.AnchorId : null;
        Guid? topic = test.AnchorKind == ContentAnchorKind.Topic ? test.AnchorId : null;
        Guid? subtopic = test.AnchorKind == ContentAnchorKind.Subtopic ? test.AnchorId : null;
        await Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assessment.tests (id, class_id, anchor_kind, subject_id, chapter_id, topic_id, subtopic_id, status,
                                          duration_minutes, opens_at, closes_at, max_attempts, created_by, created_at)
            VALUES ({test.Id}, {test.ClassId}, {test.AnchorKind.ToString()}, {subject}, {chapter}, {topic}, {subtopic}, {nameof(QuizStatus.Draft)},
                    {settings.DurationMinutes}, {settings.OpensAt}, {settings.ClosesAt}, {settings.MaxAttempts}, {test.CreatedBy}, {test.CreatedAt})
            """, cancellationToken), "insert test");
    }

    public async Task ReplaceContentAsync(
        Guid testId, IReadOnlyList<QuizText> texts, TestSettings settings, IReadOnlyList<Guid> itemIds, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(texts);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(itemIds);
        Sql.RequireTransaction(db);
        await db.Database.ExecuteSqlAsync($"DELETE FROM assessment.test_translations WHERE test_id = {testId}", cancellationToken);
        await db.Database.ExecuteSqlAsync($"DELETE FROM assessment.test_questions WHERE test_id = {testId}", cancellationToken);
        foreach (var text in texts)
        {
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO assessment.test_translations (test_id, language_code, title, description) VALUES ({testId}, {text.LanguageCode}, {text.Title}, {text.Description})",
                cancellationToken);
        }

        for (var index = 0; index < itemIds.Count; index++)
        {
            await db.Database.ExecuteSqlAsync(
                $"INSERT INTO assessment.test_questions (test_id, position, item_id) VALUES ({testId}, {index + 1}, {itemIds[index]})",
                cancellationToken);
        }

        // The test row is rewritten (settings and xmin token; a later change with the old token is refused).
        await Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            UPDATE assessment.tests SET duration_minutes = {settings.DurationMinutes}, opens_at = {settings.OpensAt}, closes_at = {settings.ClosesAt},
                   max_attempts = {settings.MaxAttempts}, updated_at = {at}
            WHERE id = {testId} AND status = 'Draft'
            """, cancellationToken), "update test");
    }

    public async Task PinAsync(Guid testId, IReadOnlyDictionary<int, Guid> versions, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(versions);
        Sql.RequireTransaction(db);
        foreach (var (position, versionId) in versions)
        {
            await Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
                $"UPDATE assessment.test_questions SET version_id = {versionId} WHERE test_id = {testId} AND position = {position}",
                cancellationToken), "pin test question");
        }
    }

    public Task PublishAsync(Guid testId, Guid publishedBy, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"UPDATE assessment.tests SET status = 'Published', published_at = {at}, published_by = {publishedBy}, updated_at = {at} WHERE id = {testId} AND status = 'Draft'",
            cancellationToken), "publish test");
    }

    public async Task UnpublishAsync(Guid testId, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        await Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"UPDATE assessment.tests SET status = 'Draft', is_preview = false, published_by = NULL, updated_at = {at} WHERE id = {testId} AND status = 'Published'",
            cancellationToken), "unpublish test");
        // Back in Draft: the pins are released (a republish pins the then-current versions).
        await db.Database.ExecuteSqlAsync($"UPDATE assessment.test_questions SET version_id = NULL WHERE test_id = {testId}", cancellationToken);
    }

    public Task ArchiveAsync(Guid testId, QuizStatus from, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        var fromName = from.ToString();
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"UPDATE assessment.tests SET status = 'Archived', archived_at = {at}, is_preview = false, published_by = NULL, updated_at = {at} WHERE id = {testId} AND status = {fromName}",
            cancellationToken), "archive test");
    }

    public Task SetPreviewAsync(Guid testId, bool preview, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"UPDATE assessment.tests SET is_preview = {preview} WHERE id = {testId} AND status <> 'Archived'", cancellationToken), "set test preview");
    }

    public Task<int> CountAttemptsAsync(Guid testId, CancellationToken cancellationToken = default) =>
        db.Set<TestAttempt>().AsNoTracking().CountAsync(attempt => attempt.TestId == testId, cancellationToken);

    public async Task<IReadOnlySet<Guid>> LockReservedAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        Sql.RequireTransaction(db);
        var ids = itemIds.ToArray();
        var reserved = await db.Database
            .SqlQuery<Guid>($"SELECT item_id AS \"Value\" FROM assessment.reserved_questions WHERE item_id = ANY ({ids}) AND is_reserved ORDER BY item_id FOR SHARE")
            .ToListAsync(cancellationToken);
        return reserved.ToHashSet();
    }

    public async Task<IReadOnlyDictionary<Guid, Guid>> LockPublishedVersionsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        Sql.RequireTransaction(db);
        var ids = itemIds.ToArray();
        var rows = await db.Database.SqlQuery<ItemVersion>(
            $"""
            SELECT v.item_id, v.id AS version_id
            FROM content.versions v JOIN content.items i ON i.id = v.item_id AND i.published_version_id = v.id
            WHERE v.item_id = ANY ({ids}) AND v.state = 'Published' AND i.status = 'Active' AND i.content_type IN ('McqQuestion', 'CqQuestion')
            ORDER BY v.id
            FOR SHARE OF v
            """).ToListAsync(cancellationToken);
        return rows.ToDictionary(row => row.ItemId, row => row.VersionId);
    }

    public async Task<bool?> LockReservationAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        var rows = await db.Database
            .SqlQuery<bool>($"SELECT is_reserved AS \"Value\" FROM assessment.reserved_questions WHERE item_id = {itemId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        return rows.Count == 1 ? rows[0] : null;
    }

    public Task SetReservationAsync(Guid itemId, bool reserved, Guid changedBy, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO assessment.reserved_questions (item_id, is_reserved, changed_by, changed_at) VALUES ({itemId}, {reserved}, {changedBy}, {at})
            ON CONFLICT (item_id) DO UPDATE SET is_reserved = EXCLUDED.is_reserved, changed_by = EXCLUDED.changed_by, changed_at = EXCLUDED.changed_at
            """, cancellationToken), "set reservation");
    }

    public async Task<bool> IsUsedByOpenTestAsync(Guid itemId, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        await db.Set<TestQuestion>().AsNoTracking()
            .Join(db.Set<Test>().AsNoTracking(), question => question.TestId, test => test.Id, (question, test) => new { question.ItemId, test.Status, test.ClosesAt })
            .AnyAsync(row => row.ItemId == itemId && row.Status == QuizStatus.Published && row.ClosesAt > at, cancellationToken);

    public async Task<(int InProgress, int Ungraded, int Attempts)> CountReleaseBlockersAsync(Guid testId, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        var attempts = await db.Set<TestAttempt>().AsNoTracking().Where(attempt => attempt.TestId == testId)
            .GroupBy(attempt => attempt.Status == TestAttemptStatus.InProgress)
            .Select(group => new { InProgress = group.Key, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var ungraded = await db.Set<TestAttemptCqPart>().AsNoTracking()
            .Join(db.Set<TestAttempt>().AsNoTracking(), part => part.AttemptId, attempt => attempt.Id, (part, attempt) => new { attempt.TestId, part.Marks })
            .CountAsync(row => row.TestId == testId && row.Marks == null, cancellationToken);
        return (attempts.Where(row => row.InProgress).Sum(row => row.Count), ungraded, attempts.Sum(row => row.Count));
    }

    public Task InsertReleaseAsync(Guid testId, Guid releasedBy, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        Sql.RequireTransaction(db);
        return Sql.ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"INSERT INTO assessment.test_result_releases (test_id, released_by, released_at) VALUES ({testId}, {releasedBy}, {at})",
            cancellationToken), "release test results");
    }

    /// <summary>The columns use the snake_case naming convention of the model.</summary>
    private sealed class ItemVersion
    {
        public Guid ItemId { get; init; }

        public Guid VersionId { get; init; }
    }
}

/// <summary>Test reads (no tracking), the question items of tests and the candidates of an anchor.</summary>
internal sealed class TestReadQueries(AppDbContext db) : ITestReadQueries
{
    public Task<TestRow?> GetAsync(Guid testId, CancellationToken cancellationToken = default) => TestReads.GetAsync(db, testId, cancellationToken);

    public async Task<(IReadOnlyList<TestRow> Items, int TotalCount)> ListAsync(
        ContentAnchorKind anchorKind, Guid anchorId, bool publishedOnly, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var tests = anchorKind switch
        {
            ContentAnchorKind.Class => db.Set<Test>().AsNoTracking().Where(test => test.AnchorKind == ContentAnchorKind.Class && test.ClassId == anchorId),
            ContentAnchorKind.Subject => db.Set<Test>().AsNoTracking().Where(test => test.AnchorKind == ContentAnchorKind.Subject && test.SubjectId == anchorId),
            ContentAnchorKind.Chapter => db.Set<Test>().AsNoTracking().Where(test => test.AnchorKind == ContentAnchorKind.Chapter && test.ChapterId == anchorId),
            ContentAnchorKind.Topic => db.Set<Test>().AsNoTracking().Where(test => test.AnchorKind == ContentAnchorKind.Topic && test.TopicId == anchorId),
            _ => db.Set<Test>().AsNoTracking().Where(test => test.AnchorKind == ContentAnchorKind.Subtopic && test.SubtopicId == anchorId),
        };
        if (publishedOnly)
        {
            tests = tests.Where(test => test.Status == QuizStatus.Published);
        }

        var total = await tests.CountAsync(cancellationToken);
        var ordered = publishedOnly
            ? tests.OrderBy(test => test.OpensAt).ThenBy(test => test.Id)
            : tests.OrderByDescending(test => test.CreatedAt).ThenByDescending(test => test.Id);
        var rows = await ordered.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);
        return (await TestReads.WithContentAsync(db, rows, cancellationToken), total);
    }

    public async Task<IReadOnlyList<TestRow>> ListUpcomingAsync(
        IReadOnlyCollection<Guid> classIds, DateTimeOffset now, DateTimeOffset until, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(classIds);
        var ids = classIds.ToArray();
        if (ids.Length == 0)
        {
            return [];
        }

        var rows = await db.Set<Test>().AsNoTracking()
            .Where(test => ids.Contains(test.ClassId) && test.Status == QuizStatus.Published && test.OpensAt <= until && test.ClosesAt > now)
            .OrderBy(test => test.OpensAt).ThenBy(test => test.Id)
            .ToListAsync(cancellationToken);
        return await TestReads.WithContentAsync(db, rows, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, TestItemInfo>> GetItemsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        if (itemIds.Count == 0)
        {
            return new Dictionary<Guid, TestItemInfo>();
        }

        var ids = itemIds.ToArray();
        var items = await db.Database.SqlQuery<ItemRow>(
            $"""
            SELECT i.id AS item_id, i.class_id, (i.status = 'Active' AND i.content_type = 'McqQuestion') AS is_active_mcq,
                   (i.status = 'Active' AND i.content_type = 'CqQuestion') AS is_active_cq,
                   v.id AS published_version_id, d.difficulty, COALESCE(r.is_reserved, false) AS is_reserved
            FROM content.items i
            LEFT JOIN content.versions v ON v.id = i.published_version_id AND v.state = 'Published'
            LEFT JOIN content.question_details d ON d.version_id = v.id
            LEFT JOIN assessment.reserved_questions r ON r.item_id = i.id
            WHERE i.id = ANY ({ids})
            """).ToListAsync(cancellationToken);
        var titles = await TitlesAsync(items.Where(item => item.PublishedVersionId is not null).Select(item => item.PublishedVersionId!.Value).ToArray(), cancellationToken);
        return items.ToDictionary(item => item.ItemId, item => new TestItemInfo(
            item.ItemId,
            item.ClassId,
            item.IsActiveMcq,
            item.PublishedVersionId,
            item.Difficulty is null ? null : Enum.Parse<QuestionDifficulty>(item.Difficulty),
            item.PublishedVersionId is { } version ? titles[version].ToArray() : [],
            item.IsReserved,
            item.IsActiveCq));
    }

    public async Task<IReadOnlyList<TestCandidate>> GetCandidatesAsync(Guid classId, ContentAnchorKind anchorKind, Guid anchorId, CancellationToken cancellationToken = default)
    {
        var subtree = anchorKind switch
        {
            ContentAnchorKind.Class => " AND i.class_id = {1}",
            ContentAnchorKind.Subject => " AND s.id = {1}",
            ContentAnchorKind.Chapter => " AND c.id = {1}",
            ContentAnchorKind.Topic => " AND t.id = {1}",
            _ => " AND st.id = {1}",
        };
        // L6.3: the same visibility rules for CQs (only constant SQL text is composed; every value is a parameter).
        var cqPool = QuizReadQueries.PoolSql.Replace("i.content_type = 'McqQuestion'", "i.content_type = 'CqQuestion'", StringComparison.Ordinal);
#pragma warning disable EF1002, EF1003
        var rows = await db.Database.SqlQueryRaw<CandidateRow>(
            "SELECT pool.item_id, pool.version_id, pool.difficulty, COALESCE(r.is_reserved, false) AS is_reserved, 'McqQuestion' AS content_type FROM ("
            + QuizReadQueries.PoolSql + subtree
            + ") AS pool LEFT JOIN assessment.reserved_questions r ON r.item_id = pool.item_id"
            + " UNION ALL SELECT pool.item_id, pool.version_id, pool.difficulty, false AS is_reserved, 'CqQuestion' AS content_type FROM ("
            + cqPool + subtree
            + ") AS pool ORDER BY item_id",
            classId, anchorId).ToListAsync(cancellationToken);
#pragma warning restore EF1002, EF1003
        var titles = await TitlesAsync(rows.Select(row => row.VersionId).ToArray(), cancellationToken);
        return rows.Select(row => new TestCandidate(
            row.ItemId, row.VersionId, Enum.Parse<QuestionDifficulty>(row.Difficulty), row.IsReserved, titles[row.VersionId].ToArray(),
            Enum.Parse<ContentType>(row.ContentType))).ToArray();
    }

    public async Task<IReadOnlyDictionary<Guid, int>> CountAttemptsAsync(IReadOnlyCollection<Guid> testIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(testIds);
        var ids = testIds.ToArray();
        return await db.Set<TestAttempt>().AsNoTracking()
            .Where(attempt => ids.Contains(attempt.TestId))
            .GroupBy(attempt => attempt.TestId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Key, row => row.Count, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetExpiredInProgressAsync(Guid testId, DateTimeOffset now, CancellationToken cancellationToken = default) =>
        await db.Set<TestAttempt>().AsNoTracking()
            .Where(attempt => attempt.TestId == testId && attempt.Status == TestAttemptStatus.InProgress && attempt.DeadlineAt <= now)
            .OrderBy(attempt => attempt.Id)
            .Select(attempt => attempt.Id)
            .ToListAsync(cancellationToken);

    private async Task<ILookup<Guid, (string LanguageCode, string Title)>> TitlesAsync(Guid[] versionIds, CancellationToken cancellationToken)
    {
        if (versionIds.Length == 0)
        {
            return Array.Empty<(Guid, (string, string))>().ToLookup(row => row.Item1, row => row.Item2);
        }

        var rows = await db.Database.SqlQuery<TitleRow>(
            $"SELECT version_id, language_code, title FROM content.text_note_translations WHERE version_id = ANY ({versionIds})").ToListAsync(cancellationToken);
        return rows.ToLookup(row => row.VersionId, row => (row.LanguageCode, row.Title));
    }

    private sealed class ItemRow
    {
        public Guid ItemId { get; init; }

        public Guid ClassId { get; init; }

        public bool IsActiveMcq { get; init; }

        public bool IsActiveCq { get; init; }

        public Guid? PublishedVersionId { get; init; }

        public string? Difficulty { get; init; }

        public bool IsReserved { get; init; }
    }

    private sealed class CandidateRow
    {
        public Guid ItemId { get; init; }

        public Guid VersionId { get; init; }

        public string Difficulty { get; init; } = string.Empty;

        public bool IsReserved { get; init; }

        public string ContentType { get; init; } = string.Empty;
    }

    private sealed class TitleRow
    {
        public Guid VersionId { get; init; }

        public string LanguageCode { get; init; } = string.Empty;

        public string Title { get; init; } = string.Empty;
    }
}

internal static class TestReads
{
    public static async Task<TestRow?> GetAsync(AppDbContext db, Guid testId, CancellationToken cancellationToken)
    {
        var test = await db.Set<Test>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == testId, cancellationToken);
        return test is null ? null : (await WithContentAsync(db, [test], cancellationToken))[0];
    }

    public static async Task<IReadOnlyList<TestRow>> WithContentAsync(AppDbContext db, IReadOnlyList<Test> tests, CancellationToken cancellationToken)
    {
        if (tests.Count == 0)
        {
            return [];
        }

        var ids = tests.Select(test => test.Id).ToArray();
        var texts = (await db.Set<TestTranslation>().AsNoTracking().Where(text => ids.Contains(text.TestId)).ToListAsync(cancellationToken))
            .ToLookup(text => text.TestId);
        // L6.3: each question with its item's type (MCQ or CQ), and the explicit release of tests with CQs.
        var questions = (await db.Set<TestQuestion>().AsNoTracking().Where(question => ids.Contains(question.TestId))
                .Join(db.Set<ContentItem>().AsNoTracking(), question => question.ItemId, item => item.Id, (question, item) => new { Question = question, item.ContentType })
                .ToListAsync(cancellationToken))
            .ToLookup(row => row.Question.TestId);
        var releases = await db.Set<TestResultRelease>().AsNoTracking().Where(release => ids.Contains(release.TestId))
            .ToDictionaryAsync(release => release.TestId, release => release.ReleasedAt, cancellationToken);
        return tests.Select(test => new TestRow(
            test.Id,
            test.ClassId,
            test.AnchorKind,
            test.AnchorId,
            test.Status,
            test.IsPreview,
            new TestSettings(test.DurationMinutes, test.OpensAt, test.ClosesAt, test.MaxAttempts),
            test.CreatedBy,
            test.CreatedAt,
            test.PublishedAt,
            test.PublishedBy,
            test.Version,
            texts[test.Id].OrderBy(text => text.LanguageCode, StringComparer.Ordinal)
                .Select(text => new QuizText(text.LanguageCode, text.Title, text.Description)).ToArray(),
            questions[test.Id].OrderBy(row => row.Question.Position)
                .Select(row => new TestQuestionRow(row.Question.Position, row.Question.ItemId, row.Question.VersionId, row.ContentType)).ToArray(),
            releases.TryGetValue(test.Id, out var releasedAt) ? releasedAt : null)).ToArray();
    }
}

/// <summary>The shared statement checks of the assessment writes.</summary>
internal static class Sql
{
    public static async Task ExpectOneAsync(Task<int> statement, string what)
    {
        var rows = await statement;
        if (rows != 1)
        {
            throw new InvalidOperationException($"Assessment write '{what}' changed {rows} rows instead of one; the lock protocol was not followed.");
        }
    }

    public static void RequireTransaction(AppDbContext db)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Assessment writes must run inside ITransactionRunner.");
        }
    }
}
