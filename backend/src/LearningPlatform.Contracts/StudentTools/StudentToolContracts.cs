using System.Text.Json.Serialization;

namespace LearningPlatform.Contracts.StudentTools;

// L9a Student tools (owner decisions, 2026-12-22): the signed-in Student's own bookmarks and lesson notes in their
// currently approved classes. A bookmark is a pointer: opening its target keeps every existing access check. A target's
// state is Available (opens now), Locked (needs a subscription) or Unavailable (withdrawn, archived, hidden or no longer
// published); an Unavailable target shows nothing of itself (no title).

/// <summary>
/// <c>GET /me/bookmarks</c>: the Student's bookmarks, newest first: without <c>ClassId</c> every bookmark they hold (one of
/// a class no longer approved is a bare Unavailable placeholder, so it can still be removed), with it those of that
/// approved class. <c>Kind</c>: <c>Lesson</c>, <c>Quiz</c> or <c>Test</c> (all when empty).
/// </summary>
public sealed record StudentBookmarkListRequest
{
    public Guid? ClassId { get; set; }

    public string? Kind { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>
/// One bookmark. <c>Kind</c>: <c>Lesson</c>, <c>Quiz</c> or <c>Test</c>; <c>State</c>: <c>Available</c>, <c>Locked</c> or
/// <c>Unavailable</c>. <c>Title</c>, <c>Language</c>, <c>IsFallback</c>, <c>SubjectId</c> and <c>LessonKind</c> are
/// <c>null</c> for an Unavailable target. <c>TargetId</c>, <c>ClassId</c> and <c>Grade</c> are <c>null</c> too when the
/// bookmark's class is no longer approved: such a placeholder says nothing of its target or class and can only be removed
/// (<c>DELETE /me/bookmarks/{id}</c>). <c>SubjectId</c> is the target's subject (<c>null</c> for a class-wide quiz or
/// test); <c>LessonKind</c> is a lesson's kind (<c>Video</c> for a video lesson).
/// </summary>
public sealed record StudentBookmarkResponse(
    Guid Id,
    string Kind,
    Guid? TargetId,
    Guid? ClassId,
    short? Grade,
    string State,
    string? Title,
    string? Language,
    bool? IsFallback,
    Guid? SubjectId,
    string? LessonKind,
    DateTimeOffset CreatedAt);

/// <summary>Whether the Student has bookmarked one target (the bookmark toggle).</summary>
public sealed record StudentBookmarkStatusResponse(bool Bookmarked, Guid? BookmarkId, DateTimeOffset? CreatedAt);

/// <summary><c>GET /me/notes</c>: the Student's lesson notes in their approved classes (or one of them), last changed first.</summary>
public sealed record StudentNoteListRequest
{
    public Guid? ClassId { get; set; }

    public int Page { get; set; } = 1;

    public int PageSize { get; set; } = 20;
}

/// <summary>
/// <c>PUT /me/notes/{itemId}</c>: creates the Student's note on a lesson (<c>Version</c> omitted or <c>null</c>) or replaces
/// its text (<c>Version</c>: the version last read; a stale one is <c>409 student_tools.note.version_conflict</c>). Plain
/// text, trimmed and NFC-normalized, 1–5,000 characters.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SaveStudentNoteRequest([property: JsonRequired] string Body, int? Version);

/// <summary>
/// The Student's note on one lesson. <c>Id</c> is the note's own id (for <c>DELETE /me/notes/by-id/{id}</c>).
/// <c>LessonState</c>: <c>Available</c>, <c>Locked</c> or <c>Unavailable</c>; <c>LessonTitle</c>, <c>Language</c>,
/// <c>IsFallback</c> and <c>SubjectId</c> are <c>null</c> when the lesson is Unavailable. The body is the Student's own
/// plain text. <c>ItemId</c>, <c>ClassId</c>, <c>Grade</c>, <c>Body</c> and <c>Version</c> are <c>null</c> only in the
/// unfiltered list, for a note whose class is no longer approved: such a placeholder (<c>LessonState</c>
/// <c>Unavailable</c>) says nothing of its text, lesson or class and can only be deleted by its id.
/// </summary>
public sealed record StudentNoteResponse(
    Guid Id,
    Guid? ItemId,
    Guid? ClassId,
    short? Grade,
    string? Body,
    int? Version,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    string LessonState,
    string? LessonTitle,
    string? Language,
    bool? IsFallback,
    Guid? SubjectId);
