using System.Globalization;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Student;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.StudentTools;
using LearningPlatform.Domain.StudentTools;

namespace LearningPlatform.Application.StudentTools;

/// <summary>
/// L9a personal notes (owner decisions, 2026-12-22): one private plain-text note per Student and lesson.
/// <list type="bullet">
/// <item><b>Scope:</b> the Student is the session's user. Reading a note, and deleting it by its lesson, need its class to
/// be a current approved class (else <c>204</c> / <c>404 student_tools.note.not_found</c>); creating or changing it also
/// needs the lesson to be visible in an approved class now (else <c>404 content.item.not_found</c>; a Locked lesson may
/// have a note). The Student may always delete their own note by its id, whatever its class or lesson (owner decision,
/// 2026-12-23), and the unfiltered list shows a note of a class no longer approved as a bare placeholder (no text, lesson
/// or class), so it can be cleared; it still counts toward the limit.</item>
/// <item><b>Text:</b> trimmed, NFC-normalized plain text of 1–5,000 characters, never rendered as Markdown or HTML, never
/// logged, audited or reported; no staff path reads it.</item>
/// <item><b>Concurrency:</b> a change names the version it replaces (<c>409 student_tools.note.version_conflict</c> when
/// stale); at most <see cref="StudentToolRules.MaxNotesPerStudent"/> notes per Student, held by a per-Student lock;
/// deletion is permanent.</item>
/// <item><b>Listing</b> shows each lesson's state now; an Unavailable lesson's title is never shown.</item>
/// </list>
/// </summary>
public sealed class StudentNoteHandlers(
    StudentClassScope studentScope,
    ICurrentUser currentUser,
    StudentToolTargets targets,
    INoteRepository notes,
    INoteReadQueries noteReads,
    ILocalizationSettingsReader localization,
    ITransactionRunner transactions,
    TimeProvider timeProvider)
{
    private Guid StudentId => currentUser.UserId ?? Guid.Empty;

    /// <summary>
    /// <c>GET /me/notes/{itemId}</c>: the Student's note on the lesson, or <see langword="null"/> when they have none they
    /// may read (none at all, or one in a class no longer approved). Only the Student's own notes are consulted, so the
    /// answer says nothing about the lesson itself.
    /// </summary>
    public async Task<StudentNoteResponse?> GetAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        // The text is selected only for an approved class: a hidden note's text is never loaded.
        if (await noteReads.GetAsync(StudentId, itemId, approved, cancellationToken) is not { } note || !approved.Contains(note.ClassId))
        {
            return null;
        }

        var view = (await targets.ResolveAsync([(BookmarkTargetKind.Lesson, itemId)], approved, cancellationToken))[(BookmarkTargetKind.Lesson, itemId)];
        return ToResponse(note, view, await LanguagesAsync(cancellationToken));
    }

    /// <summary>
    /// <c>PUT /me/notes/{itemId}</c>: creates the note (no version) or replaces its text (the version last read). The lesson
    /// must be visible in an approved class now.
    /// </summary>
    public async Task<Result<StudentNoteResponse>> SaveAsync(Guid itemId, SaveStudentNoteRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        var view = (await targets.ResolveAsync([(BookmarkTargetKind.Lesson, itemId)], approved, cancellationToken))[(BookmarkTargetKind.Lesson, itemId)];
        if (view.Row is not { } lesson)
        {
            return ContentErrors.ItemNotFound;
        }

        // The validator has checked it; a null here would be a broken invariant, refused as invalid rather than stored.
        if (StudentToolRules.NormalizeNote(request.Body) is not { } body)
        {
            return StudentToolErrors.NoteInvalid;
        }

        var saved = await transactions.ExecuteWithOutcomeAsync<Result<bool>>(async token =>
        {
            await notes.LockStudentAsync(StudentId, token);
            var existing = await noteReads.GetAsync(StudentId, itemId, [], token); // its existence only: no text
            var now = timeProvider.GetUtcNow();
            if (request.Version is not { } expected)
            {
                if (existing is not null)
                {
                    return TransactionOutcome<Result<bool>>.Rollback(StudentToolErrors.NoteVersionConflict);
                }

                if (await notes.CountAsync(StudentId, token) >= StudentToolRules.MaxNotesPerStudent)
                {
                    return TransactionOutcome<Result<bool>>.Rollback(StudentToolErrors.NoteLimitReached);
                }

                return await notes.TryInsertAsync(new NewStudentNote(Guid.CreateVersion7(), StudentId, itemId, lesson.ClassId, body, now), token)
                    ? TransactionOutcome<Result<bool>>.Commit(true)
                    : TransactionOutcome<Result<bool>>.Rollback(StudentToolErrors.NoteVersionConflict);
            }

            if (existing is null)
            {
                return TransactionOutcome<Result<bool>>.Rollback(StudentToolErrors.NoteNotFound);
            }

            return await notes.TryUpdateAsync(StudentId, itemId, body, expected, now, token)
                ? TransactionOutcome<Result<bool>>.Commit(true)
                : TransactionOutcome<Result<bool>>.Rollback(StudentToolErrors.NoteVersionConflict);
        }, cancellationToken);
        if (saved.IsFailure)
        {
            return saved.Error!;
        }

        // The lesson was visible in its approved class for this request, and the text is the Student's own just saved.
        var note = await noteReads.GetAsync(StudentId, itemId, [lesson.ClassId], cancellationToken);
        return note is null ? StudentToolErrors.NoteNotFound : ToResponse(note, view, await LanguagesAsync(cancellationToken));
    }

    /// <summary><c>DELETE /me/notes/{itemId}</c>: deletes the Student's note for good.</summary>
    public async Task<Result<bool>> DeleteAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        // Deleting needs no text: it is never loaded, whatever the class.
        if (await noteReads.GetAsync(StudentId, itemId, [], cancellationToken) is not { } note || !approved.Contains(note.ClassId))
        {
            return StudentToolErrors.NoteNotFound;
        }

        var deleted = await transactions.ExecuteWithOutcomeAsync<bool>(async token =>
            TransactionOutcome<bool>.Commit(await notes.DeleteAsync(StudentId, itemId, token)), cancellationToken);
        return deleted ? true : StudentToolErrors.NoteNotFound;
    }

    /// <summary>
    /// <c>DELETE /me/notes/by-id/{noteId}</c>: deletes the Student's own note by its id for good, whatever its class or
    /// lesson (so a placeholder of a class no longer approved can be cleared). Only the Student's own row is ever deleted
    /// (the query itself names the session's Student); nothing of the lesson is read. Nothing to delete, or another
    /// Student's id, is success too, so the answer reveals nothing.
    /// </summary>
    public async Task DeleteByIdAsync(Guid noteId, CancellationToken cancellationToken = default) =>
        await transactions.ExecuteWithOutcomeAsync<bool>(async token =>
            TransactionOutcome<bool>.Commit(await notes.DeleteByIdAsync(StudentId, noteId, token)), cancellationToken);

    /// <summary>
    /// <c>GET /me/notes</c>: every note the Student holds (or those of one approved class: another class is <c>404
    /// academic.class.not_found</c>), last changed first, each with its lesson's state now. A note whose class is no longer
    /// approved is a <see cref="Placeholder"/>: its lesson is never resolved.
    /// </summary>
    public async Task<Result<PagedResponse<StudentNoteResponse>>> ListAsync(StudentNoteListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (request.ClassId is { } only && !approved.Contains(only))
        {
            return AcademicErrors.ClassNotFound;
        }

        var classes = request.ClassId is { } classId ? new[] { classId } : null;
        var (rows, total) = await noteReads.ListAsync(StudentId, classes, approved, request.Page, request.PageSize, cancellationToken);
        var visible = rows.Where(row => approved.Contains(row.ClassId)).Select(row => (BookmarkTargetKind.Lesson, row.ItemId)).ToArray();
        var views = await targets.ResolveAsync(visible, approved, cancellationToken);
        var languages = await LanguagesAsync(cancellationToken);
        return new PagedResponse<StudentNoteResponse>(
            rows.Select(row => approved.Contains(row.ClassId) ? ToResponse(row, views[(BookmarkTargetKind.Lesson, row.ItemId)], languages) : Placeholder(row)).ToArray(),
            request.Page,
            request.PageSize,
            total);
    }

    /// <summary>A note of a class no longer approved: its own id and times only; no text, version, lesson or class.</summary>
    internal static StudentNoteResponse Placeholder(NoteRow note) =>
        new(note.Id, null, null, null, null, null, note.CreatedAt, note.UpdatedAt, nameof(ToolTargetState.Unavailable), null, null, null, null);

    internal static StudentNoteResponse ToResponse(NoteRow note, ToolTargetView view, (string Interface, string Default) languages)
    {
        var grade = StudentAcademicText.GradeOf(note.ClassId);
        if (view.Row is not { } lesson)
        {
            return new StudentNoteResponse(
                note.Id, note.ItemId, note.ClassId, grade, note.Body, note.Version, note.CreatedAt, note.UpdatedAt, view.State.ToString(), null, null, null, null);
        }

        var title = StudentContentHandlers.Choose(lesson.Titles, languages);
        return new StudentNoteResponse(
            note.Id, note.ItemId, note.ClassId, grade, note.Body, note.Version, note.CreatedAt, note.UpdatedAt, view.State.ToString(),
            title.Text, title.Language, title.Language != languages.Interface, lesson.SubjectId);
    }

    private async Task<(string Interface, string Default)> LanguagesAsync(CancellationToken cancellationToken) =>
        (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, (await localization.GetAsync(cancellationToken)).DefaultLanguage);
}
