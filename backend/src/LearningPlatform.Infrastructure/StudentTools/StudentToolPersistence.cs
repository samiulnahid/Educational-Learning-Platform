using LearningPlatform.Application.StudentTools;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;
using LearningPlatform.Domain.StudentTools;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.StudentTools;

/// <summary>
/// L9a target facts: one projected, untracked query per kind plus one for the titles. The published conditions are the
/// same as the Student reads they mirror: a lesson as <c>ContentReadQueries.GetVisiblePublishedAsync</c> (an Active TextNote
/// or Video item whose pointer names its Published version; never a question), a quiz or test Published.
/// </summary>
internal sealed class StudentToolTargetReads(AppDbContext db) : IStudentToolTargetReads
{
    public async Task<IReadOnlyDictionary<Guid, ToolTargetRow>> GetLessonsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        var ids = Ids(itemIds);
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, ToolTargetRow>();
        }

        var rows = await (
            from item in db.Set<ContentItem>().AsNoTracking()
            join version in db.Set<ContentVersion>().AsNoTracking() on item.PublishedVersionId equals version.Id
            where ids.Contains(item.Id) && item.Status == ContentItemStatus.Active
                && (item.ContentType == ContentType.TextNote || item.ContentType == ContentType.Video)
                && version.ItemId == item.Id && version.State == ContentVersionState.Published
            select new
            {
                item.Id, item.ClassId, item.AnchorKind, item.SubjectId, item.ChapterId, item.TopicId, item.SubtopicId, item.ContentType, item.IsPreview,
                VersionId = version.Id, version.Kind,
            })
            .ToListAsync(cancellationToken);
        var versionIds = rows.Select(row => row.VersionId).ToArray();
        var titles = (await db.Set<TextNoteTranslation>().AsNoTracking()
                .Where(text => versionIds.Contains(text.VersionId))
                .Select(text => new { text.VersionId, text.LanguageCode, text.Title })
                .ToListAsync(cancellationToken))
            .ToLookup(text => text.VersionId);
        return rows.ToDictionary(
            row => row.Id,
            row => new ToolTargetRow(
                row.Id, row.ClassId, row.AnchorKind, AnchorOf(row.AnchorKind, row.ClassId, row.SubjectId, row.ChapterId, row.TopicId, row.SubtopicId),
                row.SubjectId, row.IsPreview, row.ContentType, row.Kind ?? TextNoteKind.Note,
                titles[row.VersionId].OrderBy(text => text.LanguageCode, StringComparer.Ordinal).Select(text => (text.LanguageCode, text.Title)).ToArray()));
    }

    public async Task<IReadOnlyDictionary<Guid, ToolTargetRow>> GetQuizzesAsync(IReadOnlyCollection<Guid> quizIds, CancellationToken cancellationToken = default)
    {
        var ids = Ids(quizIds);
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, ToolTargetRow>();
        }

        var rows = await db.Set<Quiz>().AsNoTracking()
            .Where(quiz => ids.Contains(quiz.Id) && quiz.Status == QuizStatus.Published)
            .Select(quiz => new { quiz.Id, quiz.ClassId, quiz.AnchorKind, quiz.SubjectId, quiz.ChapterId, quiz.TopicId, quiz.SubtopicId, quiz.IsPreview })
            .ToListAsync(cancellationToken);
        var found = rows.Select(row => row.Id).ToArray();
        var titles = (await db.Set<QuizTranslation>().AsNoTracking()
                .Where(text => found.Contains(text.QuizId))
                .Select(text => new { Id = text.QuizId, text.LanguageCode, text.Title })
                .ToListAsync(cancellationToken))
            .ToLookup(text => text.Id);
        return rows.ToDictionary(
            row => row.Id,
            row => new ToolTargetRow(
                row.Id, row.ClassId, row.AnchorKind, AnchorOf(row.AnchorKind, row.ClassId, row.SubjectId, row.ChapterId, row.TopicId, row.SubtopicId),
                row.SubjectId, row.IsPreview, null, null,
                titles[row.Id].OrderBy(text => text.LanguageCode, StringComparer.Ordinal).Select(text => (text.LanguageCode, text.Title)).ToArray()));
    }

    public async Task<IReadOnlyDictionary<Guid, ToolTargetRow>> GetTestsAsync(IReadOnlyCollection<Guid> testIds, CancellationToken cancellationToken = default)
    {
        var ids = Ids(testIds);
        if (ids.Length == 0)
        {
            return new Dictionary<Guid, ToolTargetRow>();
        }

        var rows = await db.Set<Test>().AsNoTracking()
            .Where(test => ids.Contains(test.Id) && test.Status == QuizStatus.Published)
            .Select(test => new { test.Id, test.ClassId, test.AnchorKind, test.SubjectId, test.ChapterId, test.TopicId, test.SubtopicId, test.IsPreview })
            .ToListAsync(cancellationToken);
        var found = rows.Select(row => row.Id).ToArray();
        var titles = (await db.Set<TestTranslation>().AsNoTracking()
                .Where(text => found.Contains(text.TestId))
                .Select(text => new { Id = text.TestId, text.LanguageCode, text.Title })
                .ToListAsync(cancellationToken))
            .ToLookup(text => text.Id);
        return rows.ToDictionary(
            row => row.Id,
            row => new ToolTargetRow(
                row.Id, row.ClassId, row.AnchorKind, AnchorOf(row.AnchorKind, row.ClassId, row.SubjectId, row.ChapterId, row.TopicId, row.SubtopicId),
                row.SubjectId, row.IsPreview, null, null,
                titles[row.Id].OrderBy(text => text.LanguageCode, StringComparer.Ordinal).Select(text => (text.LanguageCode, text.Title)).ToArray()));
    }

    /// <summary>The anchor id from the anchor columns (the rule of <c>Quiz.AnchorId</c>, <c>Test.AnchorId</c> and content items).</summary>
    private static Guid AnchorOf(ContentAnchorKind kind, Guid classId, Guid? subjectId, Guid? chapterId, Guid? topicId, Guid? subtopicId) => kind switch
    {
        ContentAnchorKind.Class => classId,
        ContentAnchorKind.Subject => subjectId!.Value,
        ContentAnchorKind.Chapter => chapterId!.Value,
        ContentAnchorKind.Topic => topicId!.Value,
        _ => subtopicId!.Value,
    };

    private static Guid[] Ids(IReadOnlyCollection<Guid> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return ids.Distinct().ToArray();
    }
}

/// <summary>
/// L9a bookmark writes: explicit SQL inside <c>ITransactionRunner</c> after the Student's lock. The target column is the
/// one of its kind (an exclusive arc of real foreign keys); the database checks the class and the limit again.
/// </summary>
internal sealed class BookmarkRepository(AppDbContext db) : IBookmarkRepository
{
    public Task LockStudentAsync(Guid studentId, CancellationToken cancellationToken = default) =>
        AdvisoryLocks.LockStudentToolsAsync(db, studentId, cancellationToken);

    public Task<int> CountAsync(Guid studentId, CancellationToken cancellationToken = default) =>
        db.Set<Bookmark>().AsNoTracking().CountAsync(bookmark => bookmark.StudentId == studentId, cancellationToken);

    public async Task<bool> TryInsertAsync(NewBookmark bookmark, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bookmark);
        StudentToolSql.RequireTransaction(db);
        var kind = bookmark.Kind.ToString();
        var lesson = bookmark.Kind == BookmarkTargetKind.Lesson ? bookmark.TargetId : (Guid?)null;
        var quiz = bookmark.Kind == BookmarkTargetKind.Quiz ? bookmark.TargetId : (Guid?)null;
        var test = bookmark.Kind == BookmarkTargetKind.Test ? bookmark.TargetId : (Guid?)null;
        var rows = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO student_tools.bookmarks (id, student_id, target_kind, content_item_id, quiz_id, test_id, class_id, created_at)
            VALUES ({bookmark.Id}, {bookmark.StudentId}, {kind}, {lesson}, {quiz}, {test}, {bookmark.ClassId}, {bookmark.CreatedAt})
            ON CONFLICT DO NOTHING
            """, cancellationToken);
        return rows == 1;
    }

    public async Task<bool> DeleteAsync(Guid studentId, BookmarkTargetKind kind, Guid targetId, CancellationToken cancellationToken = default)
    {
        StudentToolSql.RequireTransaction(db);
        var rows = kind switch
        {
            BookmarkTargetKind.Lesson => await db.Database.ExecuteSqlAsync(
                $"DELETE FROM student_tools.bookmarks WHERE student_id = {studentId} AND content_item_id = {targetId}", cancellationToken),
            BookmarkTargetKind.Quiz => await db.Database.ExecuteSqlAsync(
                $"DELETE FROM student_tools.bookmarks WHERE student_id = {studentId} AND quiz_id = {targetId}", cancellationToken),
            _ => await db.Database.ExecuteSqlAsync(
                $"DELETE FROM student_tools.bookmarks WHERE student_id = {studentId} AND test_id = {targetId}", cancellationToken),
        };
        return rows == 1;
    }

    public async Task<bool> DeleteByIdAsync(Guid studentId, Guid bookmarkId, CancellationToken cancellationToken = default)
    {
        StudentToolSql.RequireTransaction(db);
        return await db.Database.ExecuteSqlAsync(
            $"DELETE FROM student_tools.bookmarks WHERE id = {bookmarkId} AND student_id = {studentId}", cancellationToken) == 1;
    }
}

internal sealed class BookmarkReadQueries(AppDbContext db) : IBookmarkReadQueries
{
    public async Task<BookmarkRow?> FindAsync(Guid studentId, BookmarkTargetKind kind, Guid targetId, CancellationToken cancellationToken = default)
    {
        var bookmarks = db.Set<Bookmark>().AsNoTracking().Where(bookmark => bookmark.StudentId == studentId && bookmark.TargetKind == kind);
        bookmarks = kind switch
        {
            BookmarkTargetKind.Lesson => bookmarks.Where(bookmark => bookmark.ContentItemId == targetId),
            BookmarkTargetKind.Quiz => bookmarks.Where(bookmark => bookmark.QuizId == targetId),
            _ => bookmarks.Where(bookmark => bookmark.TestId == targetId),
        };
        var row = await bookmarks.Select(Projection).SingleOrDefaultAsync(cancellationToken);
        return row is null ? null : ToRow(row);
    }

    public async Task<(IReadOnlyList<BookmarkRow> Items, int TotalCount)> ListAsync(
        Guid studentId, IReadOnlyCollection<Guid>? classIds, BookmarkTargetKind? kind, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var bookmarks = db.Set<Bookmark>().AsNoTracking().Where(bookmark => bookmark.StudentId == studentId);
        if (classIds is not null)
        {
            var ids = classIds.ToArray();
            bookmarks = bookmarks.Where(bookmark => ids.Contains(bookmark.ClassId));
        }
        if (kind is { } only)
        {
            bookmarks = bookmarks.Where(bookmark => bookmark.TargetKind == only);
        }

        var total = await bookmarks.CountAsync(cancellationToken);
        var rows = await bookmarks
            .OrderByDescending(bookmark => bookmark.CreatedAt).ThenByDescending(bookmark => bookmark.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(Projection)
            .ToListAsync(cancellationToken);
        return (rows.Select(ToRow).ToArray(), total);
    }

    private static readonly System.Linq.Expressions.Expression<Func<Bookmark, Projected>> Projection = bookmark =>
        new Projected(bookmark.Id, bookmark.TargetKind, bookmark.ContentItemId, bookmark.QuizId, bookmark.TestId, bookmark.ClassId, bookmark.CreatedAt);

    private static BookmarkRow ToRow(Projected row) =>
        new(row.Id, row.Kind, (row.ContentItemId ?? row.QuizId ?? row.TestId)!.Value, row.ClassId, row.CreatedAt);

    private sealed record Projected(Guid Id, BookmarkTargetKind Kind, Guid? ContentItemId, Guid? QuizId, Guid? TestId, Guid ClassId, DateTimeOffset CreatedAt);
}

/// <summary>
/// L9a note writes: explicit SQL inside <c>ITransactionRunner</c> after the Student's lock. The text is only ever a
/// parameter (never composed into SQL text or logged); the database checks its length and the version step.
/// </summary>
internal sealed class NoteRepository(AppDbContext db) : INoteRepository
{
    public Task LockStudentAsync(Guid studentId, CancellationToken cancellationToken = default) =>
        AdvisoryLocks.LockStudentToolsAsync(db, studentId, cancellationToken);

    public Task<int> CountAsync(Guid studentId, CancellationToken cancellationToken = default) =>
        db.Set<StudentNote>().AsNoTracking().CountAsync(note => note.StudentId == studentId, cancellationToken);

    public async Task<bool> TryInsertAsync(NewStudentNote note, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(note);
        StudentToolSql.RequireTransaction(db);
        var rows = await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO student_tools.notes (id, student_id, content_item_id, class_id, body, version, created_at, updated_at)
            VALUES ({note.Id}, {note.StudentId}, {note.ItemId}, {note.ClassId}, {note.Body}, 1, {note.At}, {note.At})
            ON CONFLICT (student_id, content_item_id) DO NOTHING
            """, cancellationToken);
        return rows == 1;
    }

    public async Task<bool> TryUpdateAsync(
        Guid studentId, Guid itemId, string body, int expectedVersion, DateTimeOffset updatedAt, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        StudentToolSql.RequireTransaction(db);
        var rows = await db.Database.ExecuteSqlAsync(
            $"""
            UPDATE student_tools.notes SET body = {body}, version = version + 1, updated_at = {updatedAt}
            WHERE student_id = {studentId} AND content_item_id = {itemId} AND version = {expectedVersion}
            """, cancellationToken);
        return rows == 1;
    }

    public async Task<bool> DeleteAsync(Guid studentId, Guid itemId, CancellationToken cancellationToken = default)
    {
        StudentToolSql.RequireTransaction(db);
        var rows = await db.Database.ExecuteSqlAsync(
            $"DELETE FROM student_tools.notes WHERE student_id = {studentId} AND content_item_id = {itemId}", cancellationToken);
        return rows == 1;
    }

    public async Task<bool> DeleteByIdAsync(Guid studentId, Guid noteId, CancellationToken cancellationToken = default)
    {
        StudentToolSql.RequireTransaction(db);
        return await db.Database.ExecuteSqlAsync(
            $"DELETE FROM student_tools.notes WHERE id = {noteId} AND student_id = {studentId}", cancellationToken) == 1;
    }
}

internal sealed class NoteReadQueries(AppDbContext db) : INoteReadQueries
{
    public Task<NoteRow?> GetAsync(Guid studentId, Guid itemId, IReadOnlyCollection<Guid> readableClassIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(readableClassIds);
        var readable = readableClassIds.ToArray();
        // As in ListAsync: the text of a note outside the readable classes is never selected (a CASE in SQL).
        return db.Set<StudentNote>().AsNoTracking()
            .Where(note => note.StudentId == studentId && note.ContentItemId == itemId)
            .Select(note => new NoteRow(
                note.Id, note.ContentItemId, note.ClassId, readable.Contains(note.ClassId) ? note.Body : null, note.Version, note.CreatedAt, note.UpdatedAt))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<(IReadOnlyList<NoteRow> Items, int TotalCount)> ListAsync(
        Guid studentId, IReadOnlyCollection<Guid>? classIds, IReadOnlyCollection<Guid> readableClassIds, int page, int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(readableClassIds);
        var readable = readableClassIds.ToArray();
        var notes = db.Set<StudentNote>().AsNoTracking().Where(note => note.StudentId == studentId);
        if (classIds is not null)
        {
            var ids = classIds.ToArray();
            notes = notes.Where(note => ids.Contains(note.ClassId));
        }

        var total = await notes.CountAsync(cancellationToken);
        var rows = await notes
            .OrderByDescending(note => note.UpdatedAt).ThenByDescending(note => note.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            // The text of a note outside the readable classes is never selected (a CASE in SQL), so it is not loaded at all.
            .Select(note => new NoteRow(
                note.Id, note.ContentItemId, note.ClassId, readable.Contains(note.ClassId) ? note.Body : null, note.Version, note.CreatedAt, note.UpdatedAt))
            .ToListAsync(cancellationToken);
        return (rows, total);
    }
}

internal static class StudentToolSql
{
    public static void RequireTransaction(AppDbContext db)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Student tools writes must run inside ITransactionRunner.");
        }
    }
}
