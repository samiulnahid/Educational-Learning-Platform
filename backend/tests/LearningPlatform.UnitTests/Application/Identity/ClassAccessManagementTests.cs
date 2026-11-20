using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Identity.ClassAccess;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.UnitTests.TestSupport;

namespace LearningPlatform.UnitTests.Application.Identity;

/// <summary>
/// S4.3: class-access management (<see cref="ReplaceUserClassAccessHandler"/>, <see cref="GetUserClassAccessHandler"/>,
/// the request validator) and the Student fields of <c>/me</c> (<see cref="StudentClassAccessReader"/>), with fakes.
/// </summary>
public sealed class ClassAccessManagementTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid ActorId = Guid.NewGuid();
    private static readonly Guid TargetId = Guid.NewGuid();
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class7 = AcademicReferenceData.ClassId(7);
    private static readonly Guid Class8 = AcademicReferenceData.ClassId(8);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);

    // ---- the request -------------------------------------------------------------------------------------------

    public static TheoryData<Guid[]?, bool> Bodies() => new()
    {
        { null, false },
        { [], true },
        { [Class9, Class6], true },
        { AcademicReferenceData.Classes.Select(schoolClass => schoolClass.Id).ToArray(), true },
        { [.. AcademicReferenceData.Classes.Select(schoolClass => schoolClass.Id), Class6], false }, // more than there are classes
        { [Class6, Class6], false },
        { [Guid.Empty], false },
        { [Guid.NewGuid()], false }, // not a canonical class
    };

    [Theory]
    [MemberData(nameof(Bodies))]
    public void Validator_AcceptsOnlyAListOfDistinctCanonicalClasses(Guid[]? classIds, bool valid)
    {
        Assert.Equal(valid, new ReplaceClassAccessRequestValidator().Validate(new ReplaceClassAccessRequest(classIds)).IsValid);
    }

    // ---- who may manage ----------------------------------------------------------------------------------------

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    [InlineData(null)]
    public async Task Replace_ByAnyoneButSuperAdmin_IsForbidden_WithoutATransaction(string? callerRole)
    {
        var f = new Fixture(callerRole) { Target = new ClassAccessTarget(TargetId, SystemRoles.AcademicAdminId) };

        var result = await f.Replace(Class6);

        Assert.Equal(("auth.forbidden", ErrorType.Forbidden), (result.Error!.Code, result.Error.Type));
        Assert.Equal(0, f.Transactions.Runs);
        f.AssertNothingWritten();
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    [InlineData(null)]
    public async Task Get_ByAnyoneButSuperAdmin_IsForbidden_WithoutARead(string? callerRole)
    {
        var reads = new FakeManagementReads { Stored = new StoredClassAccess(SystemRoles.AcademicAdminId, [Class6]) };

        var result = await new GetUserClassAccessHandler(reads, new FakeCaller(callerRole)).HandleAsync(TargetId);

        Assert.Equal("auth.forbidden", result.Error!.Code);
        Assert.Equal(0, reads.Calls);
    }

    // ---- the target --------------------------------------------------------------------------------------------

    [Fact]
    public async Task Replace_AnUnknownOrDeletedAccount_Is404_AndRollsBack()
    {
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = null };

        var result = await f.Replace(Class6);

        Assert.Equal(("identity.user.not_found", ErrorType.NotFound), (result.Error!.Code, result.Error.Type));
        Assert.Equal((0, 1), (f.Transactions.Commits, f.Transactions.Rollbacks));
        f.AssertNothingWritten();
    }

    [Fact]
    public async Task Replace_ASuperAdminAccount_IncludingTheCallersOwn_Is422_AndRollsBack()
    {
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = new ClassAccessTarget(ActorId, SystemRoles.SuperAdminId) };

        var result = await f.Replace(Class6);

        Assert.Equal(("identity.class_access.superadmin_implicit", ErrorType.BusinessRule), (result.Error!.Code, result.Error.Type));
        Assert.Equal(1, f.Transactions.Rollbacks);
        f.AssertNothingWritten();
    }

    [Fact]
    public void CheckTargetRole_OnlyAcademicAdminMarketingAndStudentAreEligible()
    {
        Assert.Equal(ClassAccessErrors.SuperAdminImplicit, ClassAccessManagement.CheckTargetRole(SystemRoles.SuperAdminId));
        Assert.Null(ClassAccessManagement.CheckTargetRole(SystemRoles.AcademicAdminId));
        Assert.Null(ClassAccessManagement.CheckTargetRole(SystemRoles.MarketingId));
        Assert.Null(ClassAccessManagement.CheckTargetRole(SystemRoles.StudentId));
        Assert.Equal(ClassAccessErrors.RoleNotEligible, ClassAccessManagement.CheckTargetRole(Guid.NewGuid()));
    }

    [Fact]
    public async Task Replace_CalledDirectlyWithAnUnknownClass_IsAValidationError_WithoutATransaction()
    {
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = new ClassAccessTarget(TargetId, SystemRoles.AcademicAdminId) };

        var result = await f.Replace(Guid.NewGuid());

        Assert.Equal(("validation.failed", ErrorType.Validation), (result.Error!.Code, result.Error.Type));
        Assert.Equal(0, f.Transactions.Runs);
    }

    // ---- AcademicAdmin and Marketing ---------------------------------------------------------------------------

    [Theory]
    [InlineData("00000000-0000-7000-8000-000000000002", SystemRoles.AcademicAdmin)]
    [InlineData("00000000-0000-7000-8000-000000000003", SystemRoles.Marketing)]
    public async Task Replace_Staff_AddsAndRemovesExactlyTheDifference_WithTheStoredRole_AndOneAuditEvent(string roleId, string roleName)
    {
        var role = Guid.Parse(roleId);
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = new ClassAccessTarget(TargetId, role) };
        f.Repository.Staff.Add(new UserClassAccess(TargetId, role, Class6, Guid.NewGuid(), Now.AddDays(-1)));
        f.Repository.Staff.Add(new UserClassAccess(TargetId, role, Class7, Guid.NewGuid(), Now.AddDays(-1)));

        var result = await f.Replace(Class9, Class7, Class8);

        Assert.Equal((TargetId, roleName), (result.Value.UserId, result.Value.Role));
        Assert.Equal([Class7, Class8, Class9], result.Value.ClassIds);
        Assert.Equal(1, f.Transactions.Commits);
        Assert.Equal([Class7, Class8, Class9], f.Repository.Staff.Select(row => row.ClassId).Order());
        Assert.All(f.Repository.Staff.Where(row => row.ClassId != Class7), row => Assert.Equal((role, ActorId, Now), (row.RoleId, row.GrantedBy, row.GrantedAt)));

        var audit = Assert.Single(f.Audit.Committed);
        Assert.Equal((ReplaceUserClassAccessHandler.StaffAuditAction, "user", TargetId.ToString(), SystemRoles.SuperAdmin),
            (audit.Action, audit.EntityType, audit.EntityId, audit.ActorRole));
        Assert.Equal(new[] { Class8.ToString(), Class9.ToString() }, (string[])audit.Changes!["added"]!);
        Assert.Equal(new[] { Class6.ToString() }, (string[])audit.Changes!["removed"]!);
        Assert.Equal(roleName, audit.Metadata!["role"]);
    }

    [Fact]
    public async Task Replace_Staff_TheSameSet_WritesNothing_AndRecordsNoAuditEvent()
    {
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = new ClassAccessTarget(TargetId, SystemRoles.AcademicAdminId) };
        f.Repository.Staff.Add(new UserClassAccess(TargetId, SystemRoles.AcademicAdminId, Class6, Guid.NewGuid(), Now.AddDays(-1)));

        var result = await f.Replace(Class6);

        Assert.Equal([Class6], result.Value.ClassIds);
        Assert.Equal((0, 1), (f.Transactions.Commits, f.Transactions.Rollbacks));
        Assert.Empty(f.Audit.Committed);
        Assert.Equal(0, f.Repository.Writes);
    }

    [Fact]
    public async Task Replace_Staff_AnEmptyList_RemovesEveryClass()
    {
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = new ClassAccessTarget(TargetId, SystemRoles.MarketingId) };
        f.Repository.Staff.Add(new UserClassAccess(TargetId, SystemRoles.MarketingId, Class6, Guid.NewGuid(), Now.AddDays(-1)));

        var result = await f.Replace();

        Assert.Empty(result.Value.ClassIds);
        Assert.Empty(f.Repository.Staff);
        Assert.Equal(new[] { Class6.ToString() }, (string[])Assert.Single(f.Audit.Committed).Changes!["removed"]!);
    }

    // ---- Students ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Replace_Student_ApprovesNewClasses_ReapprovesRevokedRows_AndRevokesRemovedOnes_KeepingEveryRow()
    {
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = new ClassAccessTarget(TargetId, SystemRoles.StudentId) };
        var approved = new StudentClassAccess(TargetId, Class6, Guid.NewGuid(), Now.AddDays(-2));
        var revoked = new StudentClassAccess(TargetId, Class7, Guid.NewGuid(), Now.AddDays(-3));
        revoked.Revoke(Guid.NewGuid(), Now.AddDays(-2), profile: null);
        f.Repository.Student.AddRange([approved, revoked]);

        var result = await f.Replace(Class7, Class9);

        Assert.Equal([Class7, Class9], result.Value.ClassIds);
        Assert.Equal(SystemRoles.Student, result.Value.Role);
        Assert.Equal((StudentClassAccessStatus.Revoked, ActorId, Now), (approved.Status, approved.RevokedBy, approved.RevokedAt!.Value));
        Assert.Equal((StudentClassAccessStatus.Approved, ActorId, Now), (revoked.Status, revoked.ApprovedBy, revoked.ApprovedAt)); // the same row, reused
        var added = Assert.Single(f.Repository.Student, row => row.ClassId == Class9);
        Assert.Equal((StudentClassAccessStatus.Approved, ActorId, Now), (added.Status, added.ApprovedBy, added.ApprovedAt));
        Assert.Equal(3, f.Repository.Student.Count);

        var audit = Assert.Single(f.Audit.Committed);
        Assert.Equal(ReplaceUserClassAccessHandler.StudentAuditAction, audit.Action);
        Assert.Equal(new[] { Class7.ToString(), Class9.ToString() }, (string[])audit.Changes!["approved"]!);
        Assert.Equal(new[] { Class6.ToString() }, (string[])audit.Changes!["revoked"]!);
        Assert.Equal((SystemRoles.Student, (object?)false), (audit.Metadata!["role"], audit.Metadata["primaryClassCleared"]));
    }

    [Fact]
    public async Task Replace_Student_RevokingThePrimaryClass_ClearsIt_InTheSameTransaction()
    {
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = new ClassAccessTarget(TargetId, SystemRoles.StudentId) };
        var primary = new StudentClassAccess(TargetId, Class6, Guid.NewGuid(), Now.AddDays(-2));
        var other = new StudentClassAccess(TargetId, Class7, Guid.NewGuid(), Now.AddDays(-2));
        f.Repository.Student.AddRange([primary, other]);
        f.Repository.Profile = new StudentProfile(TargetId, Guid.NewGuid());
        f.Repository.Profile.SetPrimaryClass(primary);

        await f.Replace(Class7);

        Assert.Null(f.Repository.Profile.PrimaryClassId);
        Assert.Equal(true, Assert.Single(f.Audit.Committed).Metadata!["primaryClassCleared"]);
    }

    [Fact]
    public async Task Replace_Student_RevokingAnotherClass_KeepsThePrimaryClass()
    {
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = new ClassAccessTarget(TargetId, SystemRoles.StudentId) };
        var primary = new StudentClassAccess(TargetId, Class6, Guid.NewGuid(), Now.AddDays(-2));
        f.Repository.Student.AddRange([primary, new StudentClassAccess(TargetId, Class7, Guid.NewGuid(), Now.AddDays(-2))]);
        f.Repository.Profile = new StudentProfile(TargetId, Guid.NewGuid());
        f.Repository.Profile.SetPrimaryClass(primary);

        await f.Replace(Class6);

        Assert.Equal(Class6, f.Repository.Profile.PrimaryClassId);
        Assert.Equal(false, Assert.Single(f.Audit.Committed).Metadata!["primaryClassCleared"]);
    }

    [Fact]
    public async Task Replace_Student_TheSameApprovedSet_WritesNothing_EvenWithRevokedRows()
    {
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = new ClassAccessTarget(TargetId, SystemRoles.StudentId) };
        var revoked = new StudentClassAccess(TargetId, Class7, Guid.NewGuid(), Now.AddDays(-3));
        revoked.Revoke(Guid.NewGuid(), Now.AddDays(-2), profile: null);
        f.Repository.Student.AddRange([new StudentClassAccess(TargetId, Class6, Guid.NewGuid(), Now.AddDays(-2)), revoked]);

        var result = await f.Replace(Class6);

        Assert.Equal([Class6], result.Value.ClassIds);
        Assert.Equal((0, 1), (f.Transactions.Commits, f.Transactions.Rollbacks));
        Assert.Empty(f.Audit.Committed);
        Assert.Equal(0, f.Repository.Writes);
        Assert.False(f.Repository.ProfileRead, "Without a revocation the profile is not needed.");
    }

    // ---- GET ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Get_ReturnsTheStoredClassesInGradeOrder_404ForAMissingAccount_And422ForSuperAdmin()
    {
        var caller = new FakeCaller(SystemRoles.SuperAdmin);

        var staff = await new GetUserClassAccessHandler(
            new FakeManagementReads { Stored = new StoredClassAccess(SystemRoles.MarketingId, [Class9, Class6]) }, caller).HandleAsync(TargetId);
        var missing = await new GetUserClassAccessHandler(new FakeManagementReads(), caller).HandleAsync(TargetId);
        var superAdmin = await new GetUserClassAccessHandler(
            new FakeManagementReads { Stored = new StoredClassAccess(SystemRoles.SuperAdminId, []) }, caller).HandleAsync(TargetId);

        Assert.Equal([Class6, Class9], staff.Value.ClassIds);
        Assert.Equal(SystemRoles.Marketing, staff.Value.Role);
        Assert.Equal("identity.user.not_found", missing.Error!.Code);
        Assert.Equal("identity.class_access.superadmin_implicit", superAdmin.Error!.Code);
    }

    // ---- the Student fields of /me (D-C) -----------------------------------------------------------------------

    [Theory]
    [InlineData(SystemRoles.SuperAdmin)]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData("student")] // role names are exact
    public async Task Reader_AnyoneButAStudent_GetsNull_WithoutAQuery(string role)
    {
        var reads = new FakeMeReads();

        Assert.Null(await new StudentClassAccessReader(reads, new FixedTime(Now)).GetAsync(TargetId, role));
        Assert.Equal(0, reads.Calls);
    }

    public static TheoryData<ClassAccessAccount> IneligibleStudents() => new()
    {
        new ClassAccessAccount(AccountStatus.Disabled, null, false, true, [Class6]),
        new ClassAccessAccount(AccountStatus.Suspended, null, false, true, [Class6]),
        new ClassAccessAccount(AccountStatus.Blocked, null, false, true, [Class6]),
        new ClassAccessAccount(AccountStatus.Active, null, false, false, [Class6]), // email not confirmed
        new ClassAccessAccount(AccountStatus.Active, null, true, true, [Class6]),
    };

    [Theory]
    [MemberData(nameof(IneligibleStudents))]
    public async Task Reader_AnIneligibleStudent_ShowsNoApprovedAndNoPrimaryClass_ButItsDeclaredClass(ClassAccessAccount account)
    {
        var reads = new FakeMeReads { Classes = new StudentClasses(account, Class7, Class6) };

        var classes = await new StudentClassAccessReader(reads, new FixedTime(Now)).GetAsync(TargetId, SystemRoles.Student);

        Assert.Equal(Class7, classes!.DeclaredClassId);
        Assert.Empty(classes.ApprovedClassIds);
        Assert.Null(classes.PrimaryClassId);
    }

    [Fact]
    public async Task Reader_NoStudentAccount_ShowsNoClass()
    {
        var reads = new FakeMeReads();

        var classes = await new StudentClassAccessReader(reads, new FixedTime(Now)).GetAsync(TargetId, SystemRoles.Student);

        Assert.Equal((null, null), (classes!.DeclaredClassId, classes.PrimaryClassId));
        Assert.Empty(classes.ApprovedClassIds);
    }

    [Fact]
    public async Task Reader_AStudentWithoutAProfile_HasNoDeclaredAndNoPrimaryClass()
    {
        var reads = new FakeMeReads { Classes = new StudentClasses(new ClassAccessAccount(AccountStatus.Active, null, false, true, [Class8]), null, null) };

        var classes = await new StudentClassAccessReader(reads, new FixedTime(Now)).GetAsync(TargetId, SystemRoles.Student);

        Assert.Equal((null, null), (classes!.DeclaredClassId, classes.PrimaryClassId));
        Assert.Equal([Class8], classes.ApprovedClassIds);
    }

    // ---- fakes -------------------------------------------------------------------------------------------------

    private sealed class Fixture(string? callerRole)
    {
        public FakeTransactionRunner Transactions { get; } = new();

        public ClassAccessTarget? Target { get; init; }

        public FakeRepository Repository => _repository ??= new FakeRepository(Transactions, Target);

        public FakeAudit Audit => _audit ??= new FakeAudit(Transactions);

        private FakeRepository? _repository;
        private FakeAudit? _audit;

        public Task<Result<UserClassAccessResponse>> Replace(params Guid[] classIds) =>
            new ReplaceUserClassAccessHandler(Transactions, Repository, Audit, new FakeCaller(callerRole), new FixedTime(Now))
                .HandleAsync(TargetId, new ReplaceClassAccessRequest(classIds));

        public void AssertNothingWritten()
        {
            Assert.Equal(0, Repository.Writes);
            Assert.Empty(Audit.Committed);
        }
    }

    private sealed class FakeRepository(FakeTransactionRunner transactions, ClassAccessTarget? target) : IClassAccessRepository
    {
        public List<UserClassAccess> Staff { get; } = [];

        public List<StudentClassAccess> Student { get; } = [];

        public StudentProfile? Profile { get; set; }

        public bool ProfileRead { get; private set; }

        /// <summary>Staged adds and removals (Approve/Revoke change the tracked rows themselves).</summary>
        public int Writes { get; private set; }

        public Task<ClassAccessTarget?> LockTargetAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            return Task.FromResult(target); // what the database holds for the requested account
        }

        public Task<IReadOnlyList<UserClassAccess>> GetStaffAssignmentsAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            return Task.FromResult<IReadOnlyList<UserClassAccess>>(Staff.ToArray());
        }

        public void AddStaffAssignment(UserClassAccess assignment) => Stage(() => Staff.Add(assignment));

        public void RemoveStaffAssignment(UserClassAccess assignment) => Stage(() => Staff.Remove(assignment));

        public Task<IReadOnlyList<StudentClassAccess>> GetStudentAccessAsync(Guid studentUserId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            return Task.FromResult<IReadOnlyList<StudentClassAccess>>(Student.ToArray());
        }

        public Task<StudentProfile?> GetStudentProfileAsync(Guid studentUserId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            ProfileRead = true;
            return Task.FromResult(Profile);
        }

        public void AddStudentAccess(StudentClassAccess access) => Stage(() => Student.Add(access));

        private void Stage(Action apply)
        {
            Writes++;
            transactions.Stage(apply);
        }
    }

    private sealed class FakeAudit(FakeTransactionRunner transactions) : IAuditLog
    {
        public List<AuditEvent> Committed { get; } = [];

        public void Record(AuditEvent auditEvent) => transactions.Stage(() => Committed.Add(auditEvent));
    }

    private sealed class FakeCaller(string? role) : ICurrentUser
    {
        public Guid? UserId => role is null ? null : ActorId;

        public Guid? SessionId => role is null ? null : Guid.NewGuid();

        public string? Role => role;

        public bool IsAuthenticated => role is not null;
    }

    private sealed class FakeManagementReads : IClassAccessManagementReadQueries
    {
        public StoredClassAccess? Stored { get; init; }

        public int Calls { get; private set; }

        public Task<StoredClassAccess?> GetStoredAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(Stored);
        }

        public Task<StudentClasses?> GetStudentClassesAsync(Guid studentUserId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeMeReads : IClassAccessManagementReadQueries
    {
        public StudentClasses? Classes { get; init; }

        public int Calls { get; private set; }

        public Task<StoredClassAccess?> GetStoredAsync(Guid userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<StudentClasses?> GetStudentClassesAsync(Guid studentUserId, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(Classes);
        }
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
