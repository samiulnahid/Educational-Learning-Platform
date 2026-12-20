using FluentValidation;
using LearningPlatform.Application.Common.Paging;
using LearningPlatform.Contracts.Assessment;

namespace LearningPlatform.Application.Assessment.Progress;

/// <summary>The kind filter of the history: exactly <c>Quiz</c> or <c>Test</c> (case-sensitive), or none.</summary>
internal static class StudentAttemptListRequestRules
{
    public static bool IsValidKind(string? kind) =>
        kind is null || string.Equals(kind, nameof(AttemptKind.Quiz), StringComparison.Ordinal) || string.Equals(kind, nameof(AttemptKind.Test), StringComparison.Ordinal);

    public static AttemptKind? ParseKind(string? kind) => kind switch
    {
        nameof(AttemptKind.Quiz) => AttemptKind.Quiz,
        nameof(AttemptKind.Test) => AttemptKind.Test,
        _ => null,
    };
}

internal sealed class StudentAttemptListRequestValidator : AbstractValidator<StudentAttemptListRequest>
{
    public StudentAttemptListRequestValidator()
    {
        RuleFor(request => request.Kind).Must(StudentAttemptListRequestRules.IsValidKind);
        RuleFor(request => request.ClassId).NotEqual(Guid.Empty);
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
    }
}
