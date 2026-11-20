using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Application.Identity;

/// <summary>
/// S4.2: the class-scope rules (<see cref="ClassScopeRules"/>) and the real <see cref="ClassAccessService"/>, with a
/// fake read interface: every role and account state, fail-closed defaults, and one read per request.
/// </summary>
public sealed class ClassScopeTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 19, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class7 = AcademicReferenceData.ClassId(7);

    // ---- ClassScopeRules -----------------------------------------------------------------------------------------

    [Theory]
    [InlineData(SystemRoles.SuperAdmin, ClassScopeBasis.AllClasses)]
    [InlineData(SystemRoles.AcademicAdmin, ClassScopeBasis.StaffAssignments)]
    [InlineData(SystemRoles.Marketing, ClassScopeBasis.StaffAssignments)]
    [InlineData(SystemRoles.Student, ClassScopeBasis.ApprovedStudentAccess)]
    [InlineData("superadmin", ClassScopeBasis.None)] // role names are exact
    [InlineData("Teacher", ClassScopeBasis.None)]
    [InlineData("", ClassScopeBasis.None)]
    [InlineData(null, ClassScopeBasis.None)]
    public void BasisFor_EachRole_IsTheApprovedBasis_AndAnythingElseIsNone(string? role, ClassScopeBasis expected)
    {
        Assert.Equal(expected, ClassScopeRules.BasisFor(role));
    }

    [Fact]
    public void Resolve_AllClasses_IsEveryClass_WithoutAnAccount()
    {
        Assert.Same(ClassScope.All, ClassScopeRules.Resolve(ClassScopeBasis.AllClasses, account: null, Now));
    }

    [Theory]
    [InlineData(ClassScopeBasis.StaffAssignments)]
    [InlineData(ClassScopeBasis.ApprovedStudentAccess)]
    public void Resolve_AnUsableAccount_IsExactlyItsStoredClasses(ClassScopeBasis basis)
    {
        var scope = ClassScopeRules.Resolve(basis, Account(classIds: [Class6, Class7]), Now);

        Assert.False(scope.AllClasses);
        Assert.Equal([Class6, Class7], scope.ClassIds.Order());
        Assert.True(scope.Contains(Class6));
        Assert.False(scope.Contains(AcademicReferenceData.ClassId(8)));
    }

    public static TheoryData<ClassAccessAccount?> NotUsable() => new()
    {
        null, // not eligible in the read (or no such account)
        Account(isDeleted: true),
        Account(status: AccountStatus.Suspended, suspendedUntil: null), // open-ended suspension
        Account(status: AccountStatus.Suspended, suspendedUntil: Now.AddMinutes(1)),
        Account(status: AccountStatus.Blocked),
        Account(status: AccountStatus.Disabled),
        Account(classIds: []), // no stored class: default deny (S4-D4)
    };

    [Theory]
    [MemberData(nameof(NotUsable))]
    public void Resolve_AMissingDeletedInactiveOrEmptyAccount_IsNoClass(ClassAccessAccount? account)
    {
        Assert.Same(ClassScope.None, ClassScopeRules.Resolve(ClassScopeBasis.StaffAssignments, account, Now));
        Assert.Same(ClassScope.None, ClassScopeRules.Resolve(ClassScopeBasis.ApprovedStudentAccess, account, Now));
    }

    [Fact]
    public void Resolve_AnEndedSuspension_IsUsableAgain()
    {
        var account = Account(status: AccountStatus.Suspended, suspendedUntil: Now.AddMinutes(-1));

        Assert.True(ClassScopeRules.Resolve(ClassScopeBasis.StaffAssignments, account, Now).Contains(Class6));
    }

    [Fact]
    public void Resolve_AStudentWithoutAConfirmedEmail_IsNoClass_WhileStaffDoNotNeedIt()
    {
        var account = Account(emailConfirmed: false);

        Assert.Same(ClassScope.None, ClassScopeRules.Resolve(ClassScopeBasis.ApprovedStudentAccess, account, Now));
        Assert.True(ClassScopeRules.Resolve(ClassScopeBasis.StaffAssignments, account, Now).Contains(Class6));
    }

    [Fact]
    public void Resolve_NoneBasis_IsNoClass_EvenWithStoredClasses()
    {
        Assert.Same(ClassScope.None, ClassScopeRules.Resolve(ClassScopeBasis.None, Account(), Now));
    }

    // ---- ClassAccessService ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Service_WithoutAProfile_IsNoClass_AndReadsNothing()
    {
        var (service, reads) = Service(profile: null);

        Assert.Same(ClassScope.None, await service.GetScopeAsync());
        Assert.False(await service.CanAccessClassAsync(Class6));
        Assert.Equal(0, reads.Calls);
    }

    [Fact]
    public async Task Service_SuperAdmin_IsEveryClass_WithoutAQuery()
    {
        var (service, reads) = Service(Profile(SystemRoles.SuperAdmin));

        Assert.True((await service.GetScopeAsync()).AllClasses);
        Assert.True(await service.CanAccessClassAsync(Guid.NewGuid()));
        Assert.Equal(0, reads.Calls);
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin, "00000000-0000-7000-8000-000000000002")]
    [InlineData(SystemRoles.Marketing, "00000000-0000-7000-8000-000000000003")]
    public async Task Service_Staff_ReadsTheirAssignments_ForTheirOwnUserAndRole(string role, string roleId)
    {
        var profile = Profile(role);
        var (service, reads) = Service(profile, staff: Account(classIds: [Class7]));

        Assert.Equal([Class7], (await service.GetScopeAsync()).ClassIds);
        Assert.Equal([$"staff:{profile.UserId}:{roleId}"], reads.Log);
    }

    [Fact]
    public async Task Service_Student_ReadsItsApprovedAccess_ForItsOwnUser()
    {
        var profile = Profile(SystemRoles.Student);
        var (service, reads) = Service(profile, student: Account(classIds: [Class6]));

        Assert.True(await service.CanAccessClassAsync(Class6));
        Assert.False(await service.CanAccessClassAsync(Class7));
        Assert.Equal([$"student:{profile.UserId}"], reads.Log);
    }

    [Fact]
    public async Task Service_AnUnknownRole_IsNoClass_AndReadsNothing()
    {
        var (service, reads) = Service(Profile("Guest"), staff: Account(), student: Account());

        Assert.Same(ClassScope.None, await service.GetScopeAsync());
        Assert.Equal(0, reads.Calls);
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Student)]
    public async Task Service_ReadsOncePerRequest_HoweverOftenItIsAsked(string role)
    {
        var (service, reads) = Service(Profile(role), staff: Account(), student: Account());

        await service.GetScopeAsync();
        await service.CanAccessClassAsync(Class6);
        await service.CanAccessClassAsync(Class7);
        await service.GetScopeAsync();

        Assert.Equal(1, reads.Calls);
    }

    [Fact]
    public async Task Service_ANewRequest_ReadsAgain_SoChangesApplyFromTheNextRequest()
    {
        var profile = Profile(SystemRoles.AcademicAdmin);
        var reads = new FakeReads { Staff = Account(classIds: [Class6]) };
        var first = new ClassAccessService(new FakeProfile(profile), reads, new FixedTime(Now));
        Assert.True(await first.CanAccessClassAsync(Class6));

        reads.Staff = Account(classIds: []); // revoked between the requests
        Assert.True(await first.CanAccessClassAsync(Class6)); // the same request keeps its decision (S4-D8)
        var next = new ClassAccessService(new FakeProfile(profile), reads, new FixedTime(Now));

        Assert.False(await next.CanAccessClassAsync(Class6));
        Assert.Equal(2, reads.Calls);
    }

    [Fact]
    public async Task Service_AFailedRead_FailsTheCall_AndNoScopeIsKept()
    {
        var (service, reads) = Service(Profile(SystemRoles.AcademicAdmin), staff: Account(classIds: [Class6]));
        reads.FailNextRead = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CanAccessClassAsync(Class6)); // fails closed

        Assert.True(await service.CanAccessClassAsync(Class6)); // nothing was kept: the next ask reads again
        Assert.Equal(2, reads.Calls);
    }

    // ---- helpers ---------------------------------------------------------------------------------------------------

    private static ClassAccessAccount Account(
        AccountStatus status = AccountStatus.Active,
        DateTimeOffset? suspendedUntil = null,
        bool isDeleted = false,
        bool emailConfirmed = true,
        Guid[]? classIds = null) =>
        new(status, suspendedUntil, isDeleted, emailConfirmed, classIds ?? [Class6]);

    private static CurrentUserProfile Profile(string role) =>
        new(Guid.NewGuid(), Guid.NewGuid(), role, "user@example.com", "Test User", null, []);

    private static (ClassAccessService Service, FakeReads Reads) Service(
        CurrentUserProfile? profile, ClassAccessAccount? staff = null, ClassAccessAccount? student = null)
    {
        var reads = new FakeReads { Staff = staff, Student = student };
        return (new ClassAccessService(new FakeProfile(profile), reads, new FixedTime(Now)), reads);
    }

    private sealed class FakeProfile(CurrentUserProfile? profile) : ICurrentUserProfile
    {
        public CurrentUserProfile? Profile => profile;
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeReads : IClassAccessReadQueries
    {
        public ClassAccessAccount? Staff { get; set; }

        public ClassAccessAccount? Student { get; set; }

        public List<string> Log { get; } = [];

        public int Calls => Log.Count;

        /// <summary>When set, the next staff read fails (a database error), once.</summary>
        public bool FailNextRead { get; set; }

        public Task<ClassAccessAccount?> GetStaffAssignmentsAsync(Guid userId, Guid roleId, CancellationToken cancellationToken = default)
        {
            Log.Add($"staff:{userId}:{roleId}");
            if (FailNextRead)
            {
                FailNextRead = false;
                return Task.FromException<ClassAccessAccount?>(new InvalidOperationException("The database is unavailable."));
            }

            return Task.FromResult(Staff);
        }

        public Task<ClassAccessAccount?> GetApprovedStudentAccessAsync(Guid studentUserId, CancellationToken cancellationToken = default)
        {
            Log.Add($"student:{studentUserId}");
            return Task.FromResult(Student);
        }
    }
}
