using LearningPlatform.Application.Common.Paging;
using LearningPlatform.Application.Identity.Users;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Identity.Users;

/// <summary>
/// <see cref="IUserReadQueries"/> with no-tracking EF Core queries projected to the response shape, so
/// password hashes, security stamps, concurrency stamps and lockout counters are never even read. Deleted
/// accounts are excluded. Search is a case-insensitive <c>ILIKE</c> substring match on the email and the full
/// name, with the wildcard characters of the search text escaped. Names sort with the database's collation
/// (ICU collation and trigram indexes are deferred, approved S1.5 decision 10).
/// </summary>
internal sealed class UserReadQueries(AppDbContext db) : IUserReadQueries
{
    private const string LikeEscape = "\\";

    public async Task<PagedResponse<UserSummaryResponse>> ListAsync(UserListCriteria criteria, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        var users = db.Users.AsNoTracking().Where(user => !user.IsDeleted);

        if (criteria.Search is { } search)
        {
            var pattern = "%" + EscapeLike(search) + "%";
            users = users.Where(user =>
                EF.Functions.ILike(user.Email!, pattern, LikeEscape) || EF.Functions.ILike(user.FullName, pattern, LikeEscape));
        }

        if (criteria.RoleId is { } roleId)
        {
            users = users.Where(user => user.RoleId == roleId);
        }

        if (criteria.Status is { } status)
        {
            users = users.Where(user => user.Status == status);
        }

        if (criteria.InvitationPending is { } pending)
        {
            users = pending
                ? users.Where(user => user.PasswordHash == null && !user.EmailConfirmed)
                : users.Where(user => user.PasswordHash != null || user.EmailConfirmed);
        }

        var total = await users.CountAsync(cancellationToken);
        var rows = await Sort(users, criteria.Sort)
            .Skip((criteria.Page - 1) * criteria.PageSize)
            .Take(criteria.PageSize)
            .Select(user => new
            {
                user.Id,
                Email = user.Email!,
                user.FullName,
                user.RoleId,
                user.Status,
                user.SuspendedUntil,
                user.EmailConfirmed,
                InvitationPending = user.PasswordHash == null && !user.EmailConfirmed,
                user.LastLoginAt,
                user.CreatedAt,
            })
            .ToListAsync(cancellationToken);

        var items = rows
            .Select(row => new UserSummaryResponse(
                row.Id,
                row.Email,
                row.FullName,
                RoleName(row.RoleId),
                row.Status.ToString(),
                row.SuspendedUntil,
                row.EmailConfirmed,
                row.InvitationPending,
                row.LastLoginAt,
                row.CreatedAt))
            .ToList();
        return new PagedResponse<UserSummaryResponse>(items, criteria.Page, criteria.PageSize, total);
    }

    public async Task<UserDetailResponse?> GetAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var row = await db.Users.AsNoTracking()
            .Where(user => user.Id == userId && !user.IsDeleted)
            .Select(user => new
            {
                user.Id,
                Email = user.Email!,
                user.FullName,
                user.RoleId,
                user.Status,
                user.StatusReason,
                user.StatusChangedAt,
                user.SuspendedUntil,
                user.EmailConfirmed,
                InvitationPending = user.PasswordHash == null && !user.EmailConfirmed,
                InvitationExpiresAt = db.Set<AccountToken>()
                    .Where(token => token.UserId == user.Id
                        && token.Purpose == AccountTokenPurpose.Invitation
                        && token.ConsumedAt == null
                        && token.ExpiresAt > now)
                    .Max(token => (DateTimeOffset?)token.ExpiresAt),
                user.PreferredLanguageCode,
                user.LockoutEnd,
                user.LastLoginAt,
                user.CreatedAt,
                user.CreatedBy,
            })
            .SingleOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new UserDetailResponse(
                row.Id,
                row.Email,
                row.FullName,
                RoleName(row.RoleId),
                row.Status.ToString(),
                row.StatusReason,
                row.StatusChangedAt,
                row.SuspendedUntil,
                row.EmailConfirmed,
                row.InvitationPending,
                row.InvitationExpiresAt,
                row.PreferredLanguageCode,
                row.LockoutEnd > now ? row.LockoutEnd : null,
                row.LastLoginAt,
                row.CreatedAt,
                row.CreatedBy);
    }

    /// <summary>The whitelisted keys in order, then the id, so pages are stable. Accounts that never signed in sort last either way.</summary>
    private static IOrderedQueryable<ApplicationUser> Sort(IQueryable<ApplicationUser> users, IReadOnlyList<SortKey> keys)
    {
        IOrderedQueryable<ApplicationUser>? ordered = null;
        foreach (var key in keys)
        {
            ordered = key.Field switch
            {
                UserSortFields.CreatedAt => Then(ordered, users, user => user.CreatedAt, key.Descending),
                UserSortFields.FullName => Then(ordered, users, user => user.FullName, key.Descending),
                UserSortFields.Email => Then(ordered, users, user => user.NormalizedEmail, key.Descending),
                UserSortFields.LastLoginAt => Then(
                    Then(ordered, users, user => user.LastLoginAt == null, descending: false),
                    users,
                    user => user.LastLoginAt,
                    key.Descending),
                _ => throw new ArgumentOutOfRangeException(nameof(keys), key.Field, "Not a whitelisted sort field."),
            };
        }

        return Then(ordered, users, user => user.Id, descending: false);
    }

    private static IOrderedQueryable<ApplicationUser> Then<TKey>(
        IOrderedQueryable<ApplicationUser>? ordered,
        IQueryable<ApplicationUser> source,
        System.Linq.Expressions.Expression<Func<ApplicationUser, TKey>> key,
        bool descending) => (ordered, descending) switch
        {
            (null, false) => source.OrderBy(key),
            (null, true) => source.OrderByDescending(key),
            (_, false) => ordered.ThenBy(key),
            (_, true) => ordered.ThenByDescending(key),
        };

    private static string EscapeLike(string value) =>
        value.Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
            .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
            .Replace("_", LikeEscape + "_", StringComparison.Ordinal);

    private static string RoleName(Guid roleId) => SystemRoles.All.Single(role => role.Id == roleId).Name;
}
