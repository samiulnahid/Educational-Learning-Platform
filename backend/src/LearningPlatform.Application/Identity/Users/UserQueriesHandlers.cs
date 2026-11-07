using System.Text;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Paging;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Users;

/// <summary>
/// Which accounts a caller may see in user management (approved S1.5 decision 9). In S1 only SuperAdmin sees
/// accounts, and it sees all of them. Any other role, even one holding <c>users.read</c> later (S2), sees none
/// until its scope rules (marketing S3, classes S4) are approved: an empty list and <c>404</c> for details, so
/// nothing about other accounts is revealed.
/// </summary>
public static class UserVisibility
{
    public static bool SeesAllAccounts(string? callerRole) => callerRole == SystemRoles.SuperAdmin;
}

/// <summary><c>GET /api/v1/users</c> (S1.5a): the paged user list for the caller's visibility. Not audited (reads are not).</summary>
public sealed class ListUsersHandler(IUserReadQueries queries, ICurrentUser currentUser)
{
    public async Task<PagedResponse<UserSummaryResponse>> HandleAsync(UserListRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (!UserVisibility.SeesAllAccounts(currentUser.Role))
        {
            return new PagedResponse<UserSummaryResponse>([], request.Page, request.PageSize, 0);
        }

        // The validator already accepted the request; parsing again only yields the typed values.
        SortExpression.TryParse(request.Sort ?? UserSortFields.Default, UserSortFields.All, out var sort);
        var search = string.IsNullOrWhiteSpace(request.Search) ? null : request.Search.Trim().Normalize(NormalizationForm.FormC);

        return await queries.ListAsync(
            new UserListCriteria(
                request.Page,
                request.PageSize,
                sort,
                search,
                request.Role is null ? null : SystemRoles.All.Single(role => role.Name == request.Role).Id,
                request.Status is null ? null : Enum.Parse<AccountStatus>(request.Status),
                request.InvitationPending),
            cancellationToken);
    }
}

/// <summary><c>GET /api/v1/users/{id}</c> (S1.5a): one account's details, or <c>404 identity.user.not_found</c>.</summary>
public sealed class GetUserHandler(IUserReadQueries queries, ICurrentUser currentUser, TimeProvider timeProvider)
{
    public static readonly Error NotFound = Error.NotFound(IdentityErrorCodes.UserNotFound, "The user was not found.");

    public async Task<Result<UserDetailResponse>> HandleAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        if (!UserVisibility.SeesAllAccounts(currentUser.Role))
        {
            return NotFound;
        }

        var user = await queries.GetAsync(userId, timeProvider.GetUtcNow(), cancellationToken);
        return user is null ? NotFound : user;
    }
}
