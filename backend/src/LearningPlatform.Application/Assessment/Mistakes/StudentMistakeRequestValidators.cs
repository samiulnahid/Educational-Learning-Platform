using FluentValidation;
using LearningPlatform.Application.Common.Paging;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Domain.Assessment;

namespace LearningPlatform.Application.Assessment.Mistakes;

/// <summary>The status filter of the mistake log: exactly <c>Open</c> or <c>Resolved</c> (case-sensitive), or none.</summary>
internal static class StudentMistakeListRequestRules
{
    public const string Open = "Open";
    public const string Resolved = "Resolved";

    public static bool IsValidStatus(string? status) =>
        status is null || string.Equals(status, Open, StringComparison.Ordinal) || string.Equals(status, Resolved, StringComparison.Ordinal);
}

internal sealed class StudentMistakeListRequestValidator : AbstractValidator<StudentMistakeListRequest>
{
    public StudentMistakeListRequestValidator()
    {
        RuleFor(request => request.ClassId).NotNull().NotEqual(Guid.Empty);
        RuleFor(request => request.Status).Must(StudentMistakeListRequestRules.IsValidStatus);
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
    }
}

internal sealed class StartRevisionRequestValidator : AbstractValidator<StartRevisionRequest>
{
    public StartRevisionRequestValidator()
    {
        RuleFor(request => request.ClassId).NotEqual(Guid.Empty);
        RuleFor(request => request.QuestionCount).InclusiveBetween(1, RevisionRules.MaxQuestions);
    }
}
