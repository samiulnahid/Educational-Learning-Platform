using LearningPlatform.Domain.Content;
using LearningPlatform.Domain.StudentTools;

namespace LearningPlatform.Application.StudentTools;

/// <summary>
/// L9a: the facts about bookmark and note targets the Student tools need, read in one statement per kind (decision I3:
/// purpose-built, no tracking). Nothing here decides access: <see cref="StudentToolTargets"/> applies the existing rules
/// (approved class, anchor visible now, entitlement or free preview).
/// </summary>
public interface IStudentToolTargetReads
{
    /// <summary>
    /// For each id that is an Active lesson (a TextNote or Video item) with a Published current version: its class, anchor,
    /// subject, preview designation, kind and the published version's titles. Missing ids are absent.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, ToolTargetRow>> GetLessonsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);

    /// <summary>For each id that is a Published practice quiz: its class, anchor, subject, preview designation and titles.</summary>
    Task<IReadOnlyDictionary<Guid, ToolTargetRow>> GetQuizzesAsync(IReadOnlyCollection<Guid> quizIds, CancellationToken cancellationToken = default);

    /// <summary>For each id that is a Published test: its class, anchor, subject, preview designation and titles.</summary>
    Task<IReadOnlyDictionary<Guid, ToolTargetRow>> GetTestsAsync(IReadOnlyCollection<Guid> testIds, CancellationToken cancellationToken = default);
}

/// <summary>A published target: <c>ContentType</c> and <c>LessonKind</c> for lessons only.</summary>
public sealed record ToolTargetRow(
    Guid Id,
    Guid ClassId,
    ContentAnchorKind AnchorKind,
    Guid AnchorId,
    Guid? SubjectId,
    bool IsPreview,
    ContentType? ContentType,
    TextNoteKind? LessonKind,
    IReadOnlyList<(string LanguageCode, string Title)> Titles);

/// <summary>
/// Bookmark writes, explicit SQL inside <c>ITransactionRunner</c>. The Student's bookmark writes serialize on a
/// transaction-scoped lock, so the per-Student limit holds under concurrency (the database checks it too).
/// </summary>
public interface IBookmarkRepository
{
    /// <summary>Waits for, then holds until the transaction ends, the Student's Student-tools lock.</summary>
    Task LockStudentAsync(Guid studentId, CancellationToken cancellationToken = default);

    Task<int> CountAsync(Guid studentId, CancellationToken cancellationToken = default);

    /// <summary>Inserts the bookmark unless the Student already has one of the target (then <c>false</c>, nothing written).</summary>
    Task<bool> TryInsertAsync(NewBookmark bookmark, CancellationToken cancellationToken = default);

    /// <summary>Deletes the Student's bookmark of the target; <c>false</c> when there was none.</summary>
    Task<bool> DeleteAsync(Guid studentId, BookmarkTargetKind kind, Guid targetId, CancellationToken cancellationToken = default);

    /// <summary>Deletes the Student's own bookmark with this id (another Student's is untouched); <c>false</c> when there was none.</summary>
    Task<bool> DeleteByIdAsync(Guid studentId, Guid bookmarkId, CancellationToken cancellationToken = default);
}

public sealed record NewBookmark(Guid Id, Guid StudentId, BookmarkTargetKind Kind, Guid TargetId, Guid ClassId, DateTimeOffset CreatedAt);

public interface IBookmarkReadQueries
{
    Task<BookmarkRow?> FindAsync(Guid studentId, BookmarkTargetKind kind, Guid targetId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The Student's bookmarks in the given classes (<see langword="null"/>: every bookmark they hold, whatever its class),
    /// optionally one kind, newest first, paged in SQL.
    /// </summary>
    Task<(IReadOnlyList<BookmarkRow> Items, int TotalCount)> ListAsync(
        Guid studentId, IReadOnlyCollection<Guid>? classIds, BookmarkTargetKind? kind, int page, int pageSize, CancellationToken cancellationToken = default);
}

public sealed record BookmarkRow(Guid Id, BookmarkTargetKind Kind, Guid TargetId, Guid ClassId, DateTimeOffset CreatedAt);

/// <summary>
/// Note writes, explicit SQL inside <c>ITransactionRunner</c>, serialized per Student like bookmarks. The text is a
/// parameter only: never logged or audited.
/// </summary>
public interface INoteRepository
{
    Task LockStudentAsync(Guid studentId, CancellationToken cancellationToken = default);

    Task<int> CountAsync(Guid studentId, CancellationToken cancellationToken = default);

    /// <summary>Inserts the note at version 1 unless the Student already has one on the lesson (then <c>false</c>).</summary>
    Task<bool> TryInsertAsync(NewStudentNote note, CancellationToken cancellationToken = default);

    /// <summary>Replaces the text when the stored version is <paramref name="expectedVersion"/> (then version + 1); <c>false</c> otherwise.</summary>
    Task<bool> TryUpdateAsync(Guid studentId, Guid itemId, string body, int expectedVersion, DateTimeOffset updatedAt, CancellationToken cancellationToken = default);

    /// <summary>Deletes the Student's note on the lesson for good; <c>false</c> when there was none.</summary>
    Task<bool> DeleteAsync(Guid studentId, Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Deletes the Student's own note with this id for good (another Student's is untouched); <c>false</c> when there was none.</summary>
    Task<bool> DeleteByIdAsync(Guid studentId, Guid noteId, CancellationToken cancellationToken = default);
}

public sealed record NewStudentNote(Guid Id, Guid StudentId, Guid ItemId, Guid ClassId, string Body, DateTimeOffset At);

public interface INoteReadQueries
{
    /// <summary>
    /// The Student's note on the lesson, if any. Its text is read only when its class is one of
    /// <paramref name="readableClassIds"/>; otherwise <see cref="NoteRow.Body"/> is <see langword="null"/>, never loaded from
    /// the database (pass none when only the note's existence, class or version is needed).
    /// </summary>
    Task<NoteRow?> GetAsync(Guid studentId, Guid itemId, IReadOnlyCollection<Guid> readableClassIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// The Student's notes in the given classes (<see langword="null"/>: every note they hold, whatever its class), last
    /// changed first, paged in SQL. The text is read only for notes of <paramref name="readableClassIds"/> (the approved
    /// classes); any other row's <see cref="NoteRow.Body"/> is <see langword="null"/>, never loaded from the database.
    /// </summary>
    Task<(IReadOnlyList<NoteRow> Items, int TotalCount)> ListAsync(
        Guid studentId, IReadOnlyCollection<Guid>? classIds, IReadOnlyCollection<Guid> readableClassIds, int page, int pageSize,
        CancellationToken cancellationToken = default);
}

/// <summary>A stored note. <see cref="Body"/> is <see langword="null"/> when its class was not among the readable classes asked for.</summary>
public sealed record NoteRow(Guid Id, Guid ItemId, Guid ClassId, string? Body, int Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
