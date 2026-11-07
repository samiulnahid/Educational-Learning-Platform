using FluentValidation;
using LearningPlatform.Application.Common.Paging;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Users;

/// <summary>
/// The user-list query (S1.5a): paging within the shared limits, whitelisted sort fields, a bounded search and
/// known role and status names (exact, as they appear in responses). Messages are FluentValidation's built-in,
/// localized texts and never echo the values.
/// </summary>
internal sealed class UserListRequestValidator : AbstractValidator<UserListRequest>
{
    public const int SearchMaxLength = 100;

    public UserListRequestValidator()
    {
        RuleFor(request => request.Page).InclusiveBetween(1, PagingLimits.MaxPage);
        RuleFor(request => request.PageSize).InclusiveBetween(1, PagingLimits.MaxPageSize);
        RuleFor(request => request.Sort).Must(sort => SortExpression.TryParse(sort, UserSortFields.All, out _));
        RuleFor(request => request.Search).MaximumLength(SearchMaxLength);
        RuleFor(request => request.Role)
            .Must(role => SystemRoles.All.Any(known => known.Name == role))
            .When(request => request.Role is not null);
        RuleFor(request => request.Status)
            .Must(status => Enum.GetNames<AccountStatus>().Contains(status, StringComparer.Ordinal))
            .When(request => request.Status is not null);
    }
}
