using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Paging;
using LearningPlatform.Application.Identity;
using LearningPlatform.Application.Identity.Users;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Application.Identity;

/// <summary>S1.5a: sort parsing, the user-list query validation and the read handlers' visibility rule.</summary>
public sealed class UserQueriesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);

    // ---- Sort parsing -----------------------------------------------------------------------------------------

    [Fact]
    public void Sort_Null_IsEmpty()
    {
        Assert.True(SortExpression.TryParse(null, UserSortFields.All, out var keys));
        Assert.Empty(keys);
    }

    [Fact]
    public void Sort_SeveralFields_KeepTheirOrderAndDirection()
    {
        Assert.True(SortExpression.TryParse("-lastLoginAt,fullName,-email,createdAt", UserSortFields.All, out var keys));
        Assert.Equal(
            [new SortKey("lastLoginAt", true), new SortKey("fullName", false), new SortKey("email", true), new SortKey("createdAt", false)],
            keys);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-")]
    [InlineData(",")]
    [InlineData("email,")]
    [InlineData("password")]
    [InlineData("passwordHash")]
    [InlineData("securityStamp")]
    [InlineData("CreatedAt")]
    [InlineData(" email")]
    [InlineData("email,-email")]
    [InlineData("--email")]
    public void Sort_UnknownRepeatedOrMalformed_IsInvalid(string sort)
    {
        Assert.False(SortExpression.TryParse(sort, UserSortFields.All, out var keys));
        Assert.Empty(keys);
    }

    // ---- Validation -------------------------------------------------------------------------------------------

    [Fact]
    public void Validator_Defaults_AreValid()
    {
        Assert.True(Validator().Validate(new UserListRequest()).IsValid);
    }

    [Theory]
    [InlineData(nameof(UserListRequest.Page), 0)]
    [InlineData(nameof(UserListRequest.Page), PagingLimits.MaxPage + 1)]
    [InlineData(nameof(UserListRequest.PageSize), 0)]
    [InlineData(nameof(UserListRequest.PageSize), PagingLimits.MaxPageSize + 1)]
    public void Validator_PagingOutOfRange_IsInvalid(string property, int value)
    {
        var request = property == nameof(UserListRequest.Page) ? new UserListRequest { Page = value } : new UserListRequest { PageSize = value };

        var result = Validator().Validate(request);

        Assert.Contains(result.Errors, error => error.PropertyName == property);
    }

    [Fact]
    public void Validator_PagingAtTheLimits_IsValid()
    {
        Assert.True(Validator().Validate(new UserListRequest { Page = PagingLimits.MaxPage, PageSize = PagingLimits.MaxPageSize }).IsValid);
        Assert.True(Validator().Validate(new UserListRequest { Page = 1, PageSize = 1 }).IsValid);
    }

    [Theory]
    [InlineData(nameof(UserListRequest.Sort), "lockoutEnd")]
    [InlineData(nameof(UserListRequest.Role), "superadmin")]
    [InlineData(nameof(UserListRequest.Role), "Admin")]
    [InlineData(nameof(UserListRequest.Status), "active")]
    [InlineData(nameof(UserListRequest.Status), "Locked")]
    [InlineData(nameof(UserListRequest.Status), "Deleted")]
    public void Validator_UnknownValues_AreInvalid(string property, string value)
    {
        var request = property switch
        {
            nameof(UserListRequest.Sort) => new UserListRequest { Sort = value },
            nameof(UserListRequest.Role) => new UserListRequest { Role = value },
            _ => new UserListRequest { Status = value },
        };

        Assert.Contains(Validator().Validate(request).Errors, error => error.PropertyName == property);
    }

    [Fact]
    public void Validator_Search_AtMost100Characters()
    {
        Assert.True(Validator().Validate(new UserListRequest { Search = new string('a', 100) }).IsValid);
        Assert.Contains(Validator().Validate(new UserListRequest { Search = new string('a', 101) }).Errors, error => error.PropertyName == "Search");
    }

    [Fact]
    public void Validator_KnownRolesAndStatuses_AreValid()
    {
        Assert.All(SystemRoles.All, role => Assert.True(Validator().Validate(new UserListRequest { Role = role.Name }).IsValid));
        Assert.All(Enum.GetNames<AccountStatus>(), status => Assert.True(Validator().Validate(new UserListRequest { Status = status }).IsValid));
    }

    // ---- Handlers ---------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    [InlineData(null)]
    public async Task List_ForAnyoneButSuperAdmin_IsEmpty_AndNeverQueries(string? role)
    {
        var queries = new FakeQueries();

        var page = await new ListUsersHandler(queries, new Caller(role)).HandleAsync(new UserListRequest { Page = 2, PageSize = 5 });

        Assert.Equal((2, 5, 0, 0), (page.Page, page.PageSize, page.TotalCount, page.TotalPages));
        Assert.Empty(page.Items);
        Assert.Null(queries.LastCriteria);
    }

    [Fact]
    public async Task List_ForSuperAdmin_PassesTypedCriteria_WithTheDefaultSort()
    {
        var queries = new FakeQueries();

        await new ListUsersHandler(queries, new Caller(SystemRoles.SuperAdmin)).HandleAsync(new UserListRequest
        {
            Page = 3,
            PageSize = 50,
            Search = "  josé@Example ",
            Role = SystemRoles.AcademicAdmin,
            Status = nameof(AccountStatus.Suspended),
            InvitationPending = true,
        });

        var criteria = queries.LastCriteria!;
        Assert.Equal((3, 50), (criteria.Page, criteria.PageSize));
        Assert.Equal([new SortKey(UserSortFields.CreatedAt, true)], criteria.Sort);
        Assert.Equal("josé@Example", criteria.Search); // trimmed, NFC
        Assert.Equal((SystemRoles.AcademicAdminId, AccountStatus.Suspended, true), (criteria.RoleId, criteria.Status, criteria.InvitationPending));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task List_BlankSearch_MeansNoSearch(string? search)
    {
        var queries = new FakeQueries();

        await new ListUsersHandler(queries, new Caller(SystemRoles.SuperAdmin)).HandleAsync(new UserListRequest { Search = search, Sort = "fullName" });

        Assert.Null(queries.LastCriteria!.Search);
        Assert.Equal([new SortKey(UserSortFields.FullName, false)], queries.LastCriteria.Sort);
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    [InlineData(null)]
    public async Task Get_ForAnyoneButSuperAdmin_IsNotFound_AndNeverQueries(string? role)
    {
        var queries = new FakeQueries { Detail = Detail() };

        var result = await new GetUserHandler(queries, new Caller(role), new FixedTime()).HandleAsync(Guid.NewGuid());

        Assert.Equal(IdentityErrorCodes.UserNotFound, result.Error!.Code);
        Assert.Equal(0, queries.GetCalls);
    }

    [Fact]
    public async Task Get_ForSuperAdmin_ReturnsTheDetail_OrNotFound()
    {
        var detail = Detail();
        var found = new FakeQueries { Detail = detail };
        var missing = new FakeQueries();

        var ok = await new GetUserHandler(found, new Caller(SystemRoles.SuperAdmin), new FixedTime()).HandleAsync(detail.Id);
        var notFound = await new GetUserHandler(missing, new Caller(SystemRoles.SuperAdmin), new FixedTime()).HandleAsync(detail.Id);

        Assert.Same(detail, ok.Value);
        Assert.Equal(Now, found.LastNow);
        Assert.Same(GetUserHandler.NotFound, notFound.Error);
    }

    private static UserListRequestValidator Validator() => new();

    private static UserDetailResponse Detail() => new(
        Guid.NewGuid(), "ada@example.com", "Ada", SystemRoles.AcademicAdmin, "Active", null, null, null, true, false, null, null, null, null, Now, null);

    private sealed class FakeQueries : IUserReadQueries
    {
        public UserListCriteria? LastCriteria { get; private set; }

        public UserDetailResponse? Detail { get; init; }

        public int GetCalls { get; private set; }

        public DateTimeOffset? LastNow { get; private set; }

        public Task<PagedResponse<UserSummaryResponse>> ListAsync(UserListCriteria criteria, CancellationToken cancellationToken = default)
        {
            LastCriteria = criteria;
            return Task.FromResult(new PagedResponse<UserSummaryResponse>([], criteria.Page, criteria.PageSize, 0));
        }

        public Task<UserDetailResponse?> GetAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken = default)
        {
            GetCalls++;
            LastNow = now;
            return Task.FromResult(Detail?.Id == userId ? Detail : null);
        }
    }

    private sealed class Caller(string? role) : ICurrentUser
    {
        public Guid? UserId => role is null ? null : Guid.NewGuid();

        public Guid? SessionId => null;

        public string? Role => role;

        public bool IsAuthenticated => role is not null;
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
