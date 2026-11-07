using LearningPlatform.Application.Common.Paging;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.Application.Identity.Users;

/// <summary>
/// Read-only user queries for user management (S1.5a). Implemented in Infrastructure with no-tracking,
/// projected EF Core queries. Deleted accounts are never returned. The projections contain no password,
/// token, hash, security stamp or lockout counter.
/// </summary>
public interface IUserReadQueries
{
    Task<PagedResponse<UserSummaryResponse>> ListAsync(UserListCriteria criteria, CancellationToken cancellationToken = default);

    /// <summary>The account's details, or <c>null</c> when it does not exist or was deleted.</summary>
    Task<UserDetailResponse?> GetAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken = default);
}

/// <summary>A validated list query.</summary>
/// <param name="Search">Trimmed, Unicode NFC, non-empty; matched as a case-insensitive substring of the email or full name.</param>
/// <param name="Sort">Whitelisted keys, never empty (the default is <c>-createdAt</c>); the id is always the final tie-breaker.</param>
public sealed record UserListCriteria(
    int Page,
    int PageSize,
    IReadOnlyList<SortKey> Sort,
    string? Search,
    Guid? RoleId,
    AccountStatus? Status,
    bool? InvitationPending);
