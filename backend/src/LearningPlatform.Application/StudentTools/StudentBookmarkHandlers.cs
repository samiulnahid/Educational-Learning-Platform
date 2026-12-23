using System.Globalization;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Assessment;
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
/// L9a bookmarks (owner decisions, 2026-12-22): the signed-in Student's bookmarks of lessons, practice quizzes and tests.
/// <list type="bullet">
/// <item><b>Scope:</b> the Student is the session's user; only the current approved classes count, resolved on every
/// request. A bookmark of a class no longer approved is not found by its target (<c>404</c>); the unfiltered list shows it
/// only as a bare Unavailable placeholder (no target, class or title), which its owner can remove by its id. It still
/// counts toward the limit.</item>
/// <item><b>Adding</b> needs the target visible in an approved class now (<see cref="StudentToolTargets"/>); a Locked
/// target may be bookmarked. Idempotent (one bookmark per Student and target); at most
/// <see cref="StudentToolRules.MaxBookmarksPerStudent"/> per Student, held under concurrency by a per-Student lock.</item>
/// <item><b>Listing</b> shows each target's state now; an Unavailable target keeps its bookmark but shows no title or other
/// content. Opening a target keeps every existing access check (a bookmark grants nothing).</item>
/// </list>
/// </summary>
public sealed class StudentBookmarkHandlers(
    StudentClassScope studentScope,
    ICurrentUser currentUser,
    StudentToolTargets targets,
    IBookmarkRepository bookmarks,
    IBookmarkReadQueries bookmarkReads,
    ILocalizationSettingsReader localization,
    ITransactionRunner transactions,
    TimeProvider timeProvider)
{
    private Guid StudentId => currentUser.UserId ?? Guid.Empty;

    /// <summary><c>PUT /me/bookmarks/{kind}/{targetId}</c>: adds the bookmark, or returns the existing one.</summary>
    public async Task<Result<StudentBookmarkResponse>> AddAsync(BookmarkTargetKind kind, Guid targetId, CancellationToken cancellationToken = default)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        var view = (await targets.ResolveAsync([(kind, targetId)], approved, cancellationToken))[(kind, targetId)];
        if (view.Row is not { } target)
        {
            return NotFound(kind);
        }

        var added = await transactions.ExecuteWithOutcomeAsync<Result<BookmarkRow>>(async token =>
        {
            await bookmarks.LockStudentAsync(StudentId, token);
            if (await bookmarkReads.FindAsync(StudentId, kind, targetId, token) is { } existing)
            {
                return TransactionOutcome<Result<BookmarkRow>>.Commit(existing);
            }

            if (await bookmarks.CountAsync(StudentId, token) >= StudentToolRules.MaxBookmarksPerStudent)
            {
                return TransactionOutcome<Result<BookmarkRow>>.Rollback(StudentToolErrors.BookmarkLimitReached);
            }

            // Under the Student's lock no other bookmark of the target can appear, so the insert always writes the row.
            var bookmark = new NewBookmark(Guid.CreateVersion7(), StudentId, kind, targetId, target.ClassId, timeProvider.GetUtcNow());
            if (!await bookmarks.TryInsertAsync(bookmark, token) || await bookmarkReads.FindAsync(StudentId, kind, targetId, token) is not { } row)
            {
                throw new InvalidOperationException("The bookmark was not written although the Student's lock was held.");
            }

            return TransactionOutcome<Result<BookmarkRow>>.Commit(row);
        }, cancellationToken);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        return ToResponse(added.Value!, view, await LanguagesAsync(cancellationToken));
    }

    /// <summary><c>DELETE /me/bookmarks/{kind}/{targetId}</c>: removes the bookmark (nothing to remove is success too).</summary>
    public async Task<Result<bool>> RemoveAsync(BookmarkTargetKind kind, Guid targetId, CancellationToken cancellationToken = default)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (await bookmarkReads.FindAsync(StudentId, kind, targetId, cancellationToken) is not { } existing)
        {
            return true;
        }

        if (!approved.Contains(existing.ClassId))
        {
            return NotFound(kind);
        }

        await transactions.ExecuteWithOutcomeAsync<bool>(async token =>
            TransactionOutcome<bool>.Commit(await bookmarks.DeleteAsync(StudentId, kind, targetId, token)), cancellationToken);
        return true;
    }

    /// <summary>
    /// <c>DELETE /me/bookmarks/{bookmarkId}</c>: removes the Student's own bookmark by its id, whatever its target's state or
    /// class (so a placeholder of a class no longer approved can be cleared). Only the Student's own row is ever deleted;
    /// nothing of the target is read. Nothing to remove, or another Student's id, is success too, so the answer reveals
    /// nothing.
    /// </summary>
    public async Task RemoveByIdAsync(Guid bookmarkId, CancellationToken cancellationToken = default) =>
        await transactions.ExecuteWithOutcomeAsync<bool>(async token =>
            TransactionOutcome<bool>.Commit(await bookmarks.DeleteByIdAsync(StudentId, bookmarkId, token)), cancellationToken);

    /// <summary><c>GET /me/bookmarks/{kind}/{targetId}</c>: whether the Student has bookmarked the target (in an approved class).</summary>
    public async Task<StudentBookmarkStatusResponse> StatusAsync(BookmarkTargetKind kind, Guid targetId, CancellationToken cancellationToken = default)
    {
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        return await bookmarkReads.FindAsync(StudentId, kind, targetId, cancellationToken) is { } existing && approved.Contains(existing.ClassId)
            ? new StudentBookmarkStatusResponse(true, existing.Id, existing.CreatedAt)
            : new StudentBookmarkStatusResponse(false, null, null);
    }

    /// <summary>
    /// <c>GET /me/bookmarks</c>: the Student's bookmarks, newest first, each with its target's state now. Without a class,
    /// every bookmark they hold (one of a class no longer approved as a bare Unavailable placeholder; its target is never
    /// read); with one, that approved class's (another class is <c>404 academic.class.not_found</c>).
    /// </summary>
    public async Task<Result<PagedResponse<StudentBookmarkResponse>>> ListAsync(StudentBookmarkListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var approved = await studentScope.GetApprovedClassIdsAsync(cancellationToken);
        if (request.ClassId is { } only && !approved.Contains(only))
        {
            return AcademicErrors.ClassNotFound;
        }

        BookmarkKinds.TryParse(request.Kind, out var kind);
        var classes = request.ClassId is { } classId ? new[] { classId } : null;
        var (rows, total) = await bookmarkReads.ListAsync(StudentId, classes, kind, request.Page, request.PageSize, cancellationToken);
        var visible = rows.Where(row => approved.Contains(row.ClassId)).Select(row => (row.Kind, row.TargetId)).ToArray();
        var views = await targets.ResolveAsync(visible, approved, cancellationToken);
        var languages = await LanguagesAsync(cancellationToken);
        return new PagedResponse<StudentBookmarkResponse>(
            rows.Select(row => approved.Contains(row.ClassId) ? ToResponse(row, views[(row.Kind, row.TargetId)], languages) : Placeholder(row)).ToArray(),
            request.Page,
            request.PageSize,
            total);
    }

    /// <summary>The not-found error of the target's own page, so a bookmark never reveals more than opening the target would.</summary>
    internal static Error NotFound(BookmarkTargetKind kind) => kind switch
    {
        BookmarkTargetKind.Lesson => ContentErrors.ItemNotFound,
        BookmarkTargetKind.Quiz => AssessmentErrors.QuizNotFound,
        _ => AssessmentErrors.TestNotFound,
    };

    /// <summary>A bookmark of a class no longer approved: only the Student's own facts (its id, kind and when it was made).</summary>
    internal static StudentBookmarkResponse Placeholder(BookmarkRow row) =>
        new(row.Id, row.Kind.ToString(), null, null, null, nameof(ToolTargetState.Unavailable), null, null, null, null, null, row.CreatedAt);

    internal static StudentBookmarkResponse ToResponse(BookmarkRow row, ToolTargetView view, (string Interface, string Default) languages)
    {
        if (view.Row is not { } target)
        {
            return new StudentBookmarkResponse(
                row.Id, row.Kind.ToString(), row.TargetId, row.ClassId, StudentAcademicText.GradeOf(row.ClassId), view.State.ToString(),
                null, null, null, null, null, row.CreatedAt);
        }

        var title = StudentContentHandlers.Choose(target.Titles, languages);
        return new StudentBookmarkResponse(
            row.Id,
            row.Kind.ToString(),
            row.TargetId,
            row.ClassId,
            StudentAcademicText.GradeOf(row.ClassId),
            view.State.ToString(),
            title.Text,
            title.Language,
            title.Language != languages.Interface,
            target.SubjectId,
            row.Kind == BookmarkTargetKind.Lesson ? LessonKindOf(target) : null,
            row.CreatedAt);
    }

    /// <summary>A lesson's kind as the Student lists show it: <c>Video</c> for a video lesson, else its text kind.</summary>
    internal static string LessonKindOf(ToolTargetRow target) =>
        target.ContentType == Domain.Content.ContentType.Video ? "Video" : (target.LessonKind ?? Domain.Content.TextNoteKind.Note).ToString();

    private async Task<(string Interface, string Default)> LanguagesAsync(CancellationToken cancellationToken) =>
        (CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, (await localization.GetAsync(cancellationToken)).DefaultLanguage);
}
