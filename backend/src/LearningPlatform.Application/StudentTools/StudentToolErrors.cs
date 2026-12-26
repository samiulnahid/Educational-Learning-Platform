using LearningPlatform.Application.Common.Results;
using LearningPlatform.Contracts.Common;

namespace LearningPlatform.Application.StudentTools;

/// <summary>The stable error codes of the Student tools (<c>student_tools.&lt;entity&gt;.&lt;reason&gt;</c>), localized in the API resources.</summary>
public static class StudentToolErrorCodes
{
    public const string BookmarkLimitReached = "student_tools.bookmark.limit_reached";
    public const string NoteNotFound = "student_tools.note.not_found";
    public const string NoteVersionConflict = "student_tools.note.version_conflict";
    public const string NoteLimitReached = "student_tools.note.limit_reached";

    /// <summary>
    /// The validation error code of an unacceptable note text (in the <c>errors</c> map of <c>400 validation.failed</c>);
    /// its Bangla and English message is the resource <c>validation.student_tools.note.invalid</c>.
    /// </summary>
    public const string NoteTextInvalid = "student_tools.note.invalid";
}

/// <summary>The expected failures of the Student tools; the messages are English fallbacks of the localized texts (never the note text).</summary>
public static class StudentToolErrors
{
    public static readonly Error BookmarkLimitReached = Error.BusinessRule(
        StudentToolErrorCodes.BookmarkLimitReached, "You have reached the limit of 1,000 bookmarks. Remove some before adding more.");

    public static readonly Error NoteNotFound = Error.NotFound(StudentToolErrorCodes.NoteNotFound, "The note was not found.");

    public static readonly Error NoteVersionConflict = Error.Conflict(
        StudentToolErrorCodes.NoteVersionConflict, "The note was changed in another window. Reload it and try again.");

    /// <summary>A note text the rules refuse (the validator reports it first; this is the handler's own guard).</summary>
    public static readonly Error NoteInvalid = Error.Validation(ErrorCodes.ValidationFailed, "The note must be 1–5,000 characters of plain text.");

    public static readonly Error NoteLimitReached = Error.BusinessRule(
        StudentToolErrorCodes.NoteLimitReached, "You have reached the limit of 1,000 notes. Delete some before adding more.");
}
