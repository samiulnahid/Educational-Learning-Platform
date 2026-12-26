using Asp.Versioning;
using LearningPlatform.API.Common;
using LearningPlatform.API.Common.Security.Authorization;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.StudentTools;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.StudentTools;
using LearningPlatform.Domain.StudentTools;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LearningPlatform.API.Controllers.V1.StudentTools;

/// <summary>
/// L9a Student tools (owner decisions, 2026-12-22): the signed-in Student's bookmarks and lesson notes. <b>Student role
/// only</b> (<c>StudentOnly</c>); the Student is always the session's user and only the current approved classes count
/// (another class, or a bookmark or note of a revoked one, is <c>404</c>; reading a note there is <c>204</c>, as when
/// there is none). A bookmark grants nothing: opening its target
/// keeps every existing access check; an Unavailable target shows no title. Notes are private plain text, never logged
/// or audited; no staff endpoint reads them. Never cached; writes need a frontend Origin and a CSRF token.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/me")]
[Authorize(Policy = AuthorizationPolicies.StudentOnly)]
public sealed class StudentToolsController : ApiControllerBase
{
    /// <summary>
    /// A path segment of a bookmark target: <c>lessons</c>, <c>quizzes</c> or <c>tests</c>. Route constraints ignore letter
    /// case, so <c>Lessons</c> matches too; <see cref="KindOf"/> maps it the same way and refuses anything else.
    /// </summary>
    private const string KindSegment = "{kind:regex(^(lessons|quizzes|tests)$)}";

    /// <summary>A note's request body: 5,000 characters of text at up to four UTF-8 bytes each, with JSON room.</summary>
    private const long NoteSaveMaxBytes = 64 * 1024;

    /// <summary>The Student's bookmarks in the approved classes (or one: <c>classId</c>), newest first; <c>kind</c>: <c>Lesson</c>, <c>Quiz</c> or <c>Test</c>.</summary>
    [HttpGet("bookmarks")]
    [ProducesResponseType<PagedResponse<StudentBookmarkResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<StudentBookmarkResponse>>> ListBookmarks(
        [FromQuery] StudentBookmarkListRequest request, [FromServices] StudentBookmarkHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ListAsync(request, cancellationToken));

    /// <summary>Whether the Student has bookmarked the lesson, quiz or test.</summary>
    [HttpGet("bookmarks/" + KindSegment + "/{targetId:guid}")]
    [ProducesResponseType<StudentBookmarkStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<StudentBookmarkStatusResponse>> BookmarkStatus(
        string kind, Guid targetId, [FromServices] StudentBookmarkHandlers handler, CancellationToken cancellationToken)
    {
        if (KindOf(kind) is not { } targetKind)
        {
            return UnknownKind();
        }

        Response.Headers.CacheControl = "no-store";
        return Ok(await handler.StatusAsync(targetKind, targetId, cancellationToken));
    }

    /// <summary>
    /// Bookmarks a lesson, quiz or test visible in an approved class (a Locked one too); idempotent. <c>404</c> (the
    /// target's own not-found code) when it is not visible; <c>422 student_tools.bookmark.limit_reached</c> at 1,000.
    /// </summary>
    [HttpPut("bookmarks/" + KindSegment + "/{targetId:guid}")]
    [ProducesResponseType<StudentBookmarkResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<StudentBookmarkResponse>> AddBookmark(
        string kind, Guid targetId, [FromServices] StudentBookmarkHandlers handler, CancellationToken cancellationToken)
    {
        if (KindOf(kind) is not { } targetKind)
        {
            return UnknownKind();
        }

        return Answer(await handler.AddAsync(targetKind, targetId, cancellationToken));
    }

    /// <summary>Removes the bookmark (removing one that does not exist succeeds too); <c>404</c> for a bookmark of a class no longer approved.</summary>
    [HttpDelete("bookmarks/" + KindSegment + "/{targetId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemoveBookmark(
        string kind, Guid targetId, [FromServices] StudentBookmarkHandlers handler, CancellationToken cancellationToken)
    {
        if (KindOf(kind) is not { } targetKind)
        {
            return UnknownKind();
        }

        return NoContentOr(await handler.RemoveAsync(targetKind, targetId, cancellationToken));
    }

    /// <summary>
    /// Removes one of the Student's own bookmarks by its id, whatever its target's state or class (a placeholder of a class
    /// no longer approved included). Nothing of the target is read or opened; nothing to remove, or another Student's id,
    /// is <c>204</c> too, so the answer reveals nothing.
    /// </summary>
    [HttpDelete("bookmarks/{bookmarkId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> RemoveBookmarkById(Guid bookmarkId, [FromServices] StudentBookmarkHandlers handler, CancellationToken cancellationToken)
    {
        await handler.RemoveByIdAsync(bookmarkId, cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return NoContent();
    }

    /// <summary>
    /// The Student's lesson notes, last changed first: every note they hold, or those of one approved class (<c>classId</c>).
    /// A note of a class no longer approved is a bare placeholder (no text, lesson or class) that can only be deleted by id.
    /// </summary>
    [HttpGet("notes")]
    [ProducesResponseType<PagedResponse<StudentNoteResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PagedResponse<StudentNoteResponse>>> ListNotes(
        [FromQuery] StudentNoteListRequest request, [FromServices] StudentNoteHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.ListAsync(request, cancellationToken));

    /// <summary>
    /// The Student's note on a lesson; <c>204</c> when they have none they may read (none at all, or one in a class no
    /// longer approved). Only the Student's own notes are consulted, so the answer says nothing about the lesson.
    /// </summary>
    [HttpGet("notes/{itemId:guid}")]
    [ProducesResponseType<StudentNoteResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<StudentNoteResponse>> GetNote(Guid itemId, [FromServices] StudentNoteHandlers handler, CancellationToken cancellationToken)
    {
        var note = await handler.GetAsync(itemId, cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return note is null ? NoContent() : Ok(note);
    }

    /// <summary>
    /// Creates the note on a lesson visible in an approved class (no <c>version</c>) or replaces its text (the version last
    /// read; <c>409 student_tools.note.version_conflict</c> when stale). Plain text, 1–5,000 characters.
    /// </summary>
    [HttpPut("notes/{itemId:guid}")]
    [RequestSizeLimit(NoteSaveMaxBytes)]
    [ProducesResponseType<StudentNoteResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status422UnprocessableEntity)]
    public async Task<ActionResult<StudentNoteResponse>> SaveNote(
        Guid itemId, SaveStudentNoteRequest request, [FromServices] StudentNoteHandlers handler, CancellationToken cancellationToken) =>
        Answer(await handler.SaveAsync(itemId, request, cancellationToken));

    /// <summary>Deletes the Student's note on a lesson for good.</summary>
    [HttpDelete("notes/{itemId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteNote(Guid itemId, [FromServices] StudentNoteHandlers handler, CancellationToken cancellationToken) =>
        NoContentOr(await handler.DeleteAsync(itemId, cancellationToken));

    /// <summary>
    /// Deletes one of the Student's own notes by its id for good, whatever its lesson's state or class (a placeholder of a
    /// class no longer approved included). Nothing of the lesson is read or opened; nothing to delete, or another Student's
    /// id, is <c>204</c> too, so the answer reveals nothing.
    /// </summary>
    [HttpDelete("notes/by-id/{noteId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> DeleteNoteById(Guid noteId, [FromServices] StudentNoteHandlers handler, CancellationToken cancellationToken)
    {
        await handler.DeleteByIdAsync(noteId, cancellationToken);
        Response.Headers.CacheControl = "no-store";
        return NoContent();
    }

    /// <summary>
    /// The kind a path segment names, in any letter case (as the route matches it); <c>null</c> for anything else, never
    /// a default kind.
    /// </summary>
    private static BookmarkTargetKind? KindOf(string kind) =>
        string.Equals(kind, "lessons", StringComparison.OrdinalIgnoreCase) ? BookmarkTargetKind.Lesson
        : string.Equals(kind, "quizzes", StringComparison.OrdinalIgnoreCase) ? BookmarkTargetKind.Quiz
        : string.Equals(kind, "tests", StringComparison.OrdinalIgnoreCase) ? BookmarkTargetKind.Test
        : null;

    /// <summary>A segment the route let through that names no kind: <c>404</c>, as for one the route refuses, and nothing is read or written.</summary>
    private NotFoundResult UnknownKind()
    {
        Response.Headers.CacheControl = "no-store";
        return NotFound();
    }

    private ActionResult<T> Answer<T>(Result<T> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : Ok(result.Value);
    }

    private IActionResult NoContentOr(Result<bool> result)
    {
        Response.Headers.CacheControl = "no-store";
        return result.IsFailure ? LocalizedProblem(result.Error!) : NoContent();
    }
}
