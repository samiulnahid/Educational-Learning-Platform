using FluentValidation;
using LearningPlatform.Application.Common.Paging;
using LearningPlatform.Contracts.StudentTools;
using LearningPlatform.Domain.StudentTools;

namespace LearningPlatform.Application.StudentTools;

/// <summary>The kind filter and path names of bookmarks.</summary>
internal static class BookmarkKinds
{
    /// <summary>The <c>kind</c> filter: exactly <c>Lesson</c>, <c>Quiz</c> or <c>Test</c> (case-sensitive), or none.</summary>
    public static bool TryParse(string? kind, out BookmarkTargetKind? parsed)
    {
        parsed = null;
        if (kind is null)
        {
            return true;
        }

        foreach (var value in Enum.GetValues<BookmarkTargetKind>())
        {
            if (string.Equals(kind, value.ToString(), StringComparison.Ordinal))
            {
                parsed = value;
                return true;
            }
        }

        return false;
    }
}

internal sealed class StudentBookmarkListRequestValidator : AbstractValidator<StudentBookmarkListRequest>
{
    public StudentBookmarkListRequestValidator()
    {
        RuleFor(request => request.ClassId).NotEqual(Guid.Empty);
        RuleFor(request => request.Kind).Must(kind => BookmarkKinds.TryParse(kind, out _));
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
    }
}

internal sealed class StudentNoteListRequestValidator : AbstractValidator<StudentNoteListRequest>
{
    public StudentNoteListRequestValidator()
    {
        RuleFor(request => request.ClassId).NotEqual(Guid.Empty);
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
    }
}

/// <summary>
/// A note's text: 1–5,000 characters of plain text after trimming and NFC normalization, no NUL. The message never
/// repeats the text (validation failures name the field only).
/// </summary>
internal sealed class SaveStudentNoteRequestValidator : AbstractValidator<SaveStudentNoteRequest>
{
    public SaveStudentNoteRequestValidator()
    {
        // The API shows the Bangla or English resource text of the error code; this English message is the fallback.
        RuleFor(request => request.Body).Must(body => StudentToolRules.NormalizeNote(body) is not null)
            .WithErrorCode(StudentToolErrorCodes.NoteTextInvalid)
            .WithMessage($"The note must have 1 to {StudentToolRules.NoteMaxLength} characters of text.");
        RuleFor(request => request.Version).GreaterThanOrEqualTo(1);
    }
}
