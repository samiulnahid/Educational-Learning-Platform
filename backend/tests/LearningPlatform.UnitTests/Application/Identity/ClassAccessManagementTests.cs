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
        var f = new Fixture(callerRole) { Target = Target(TargetId, SystemRoles.AcademicAdminId) };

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
        var reads = new FakeManagementReads { Stored = Stored(SystemRoles.AcademicAdminId, [Class6]) };

        var result = await new GetUserClassAccessHandler(reads, new FakeCaller(callerRole), new FixedTime(Now)).HandleAsync(TargetId);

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
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = Target(ActorId, SystemRoles.SuperAdminId) };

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
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = Target(TargetId, SystemRoles.AcademicAdminId) };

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
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = Target(TargetId, role) };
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
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = Target(TargetId, SystemRoles.AcademicAdminId) };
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
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = Target(TargetId, SystemRoles.MarketingId) };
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
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = Target(TargetId, SystemRoles.StudentId) };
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
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = Target(TargetId, SystemRoles.StudentId) };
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
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = Target(TargetId, SystemRoles.StudentId) };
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
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = Target(TargetId, SystemRoles.StudentId) };
        var revoked = new StudentClassAccess(TargetId, Class7, Guid.NewGuid(), Now.AddDays(-3));
        revoked.Revoke(Guid.NewGuid(), Now.AddDays(-2), profile: null);
        f.Repository.Student.AddRange([new StudentClassAccess(TargetId, Class6, Guid.NewGuid(), Now.AddDays(-2)), revoked]);

        var result = await f.Replace(Class6);

        Assert.Equal([Class6], result.Value.ClassIds);
        Assert.Equal((0, 1), (f.Transactions.Commits, f.Transactions.Rollbacks));
        Assert.Empty(f.Audit.Committed);
        Assert.Equal(0, f.Repository.Writes);
        Assert.True(f.Repository.ProfileRead, "The response shows the declared and primary class (S4.4, D-1).");
    }

    // ---- the response: effective classes and Student fields (S4.4, D-1, D-2) -----------------------------------

    public static TheoryData<AccountStatus, DateTimeOffset?, bool, bool> StaffStates() => new()
    {
        { AccountStatus.Active, null, true, true },
        { AccountStatus.Active, null, false, true }, // staff need no confirmed email (S4.2 staff rule unchanged)
        { AccountStatus.Suspended, null, true, false },
        { AccountStatus.Suspended, Now.AddMinutes(1), true, false },
        { AccountStatus.Suspended, Now.AddMinutes(-1), true, true }, // an ended suspension
        { AccountStatus.Blocked, null, true, false },
        { AccountStatus.Disabled, null, true, false },
    };

    [Theory]
    [MemberData(nameof(StaffStates))]
    public async Task Replace_Staff_ReportsTheEffectiveClasses_FromTheLockedAccountState_AndNoStudentFields(
        AccountStatus status, DateTimeOffset? suspendedUntil, bool emailConfirmed, bool effective)
    {
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = Target(TargetId, SystemRoles.AcademicAdminId, status, suspendedUntil, emailConfirmed) };

        var result = await f.Replace(Class9, Class6);

        Assert.Equal([Class6, Class9], result.Value.ClassIds); // stored either way (D-D)
        Assert.Equal(effective ? [Class6, Class9] : [], result.Value.EffectiveClassIds);
        Assert.Null(result.Value.Student);
    }

    [Theory]
    [InlineData(AccountStatus.Active, true, true)]
    [InlineData(AccountStatus.Active, false, false)] // a Student needs a confirmed email
    [InlineData(AccountStatus.Disabled, true, false)]
    public async Task Replace_Student_ReportsTheEffectiveClasses_AndTheStoredDeclaredAndPrimaryClass(AccountStatus status, bool emailConfirmed, bool effective)
    {
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = Target(TargetId, SystemRoles.StudentId, status, emailConfirmed: emailConfirmed) };
        var primary = new StudentClassAccess(TargetId, Class7, Guid.NewGuid(), Now.AddDays(-2));
        f.Repository.Student.Add(primary);
        f.Repository.Profile = new StudentProfile(TargetId, Guid.NewGuid());
        f.Repository.Profile.DeclareClass(Class6);
        f.Repository.Profile.SetPrimaryClass(primary);

        var result = await f.Replace(Class7, Class8);

        Assert.Equal([Class7, Class8], result.Value.ClassIds);
        Assert.Equal(effective ? [Class7, Class8] : [], result.Value.EffectiveClassIds);
        Assert.Equal(new StudentClassProfileResponse(Class6, Class7), result.Value.Student);
    }

    [Fact]
    public async Task Replace_Student_RevokingThePrimaryClass_ReportsItCleared_AndAStudentWithoutAProfileHasEmptyFields()
    {
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = Target(TargetId, SystemRoles.StudentId) };
        var primary = new StudentClassAccess(TargetId, Class6, Guid.NewGuid(), Now.AddDays(-2));
        f.Repository.Student.Add(primary);
        f.Repository.Profile = new StudentProfile(TargetId, Guid.NewGuid());
        f.Repository.Profile.SetPrimaryClass(primary);

        Assert.Equal(new StudentClassProfileResponse(null, null), (await f.Replace(Class7)).Value.Student);

        var withoutProfile = new Fixture(SystemRoles.SuperAdmin) { Target = Target(TargetId, SystemRoles.StudentId) };
        Assert.Equal(new StudentClassProfileResponse(null, null), (await withoutProfile.Replace(Class7)).Value.Student);
    }

    [Fact]
    public async Task Replace_ANoOp_StillReportsTheEffectiveClasses()
    {
        var f = new Fixture(SystemRoles.SuperAdmin) { Target = Target(TargetId, SystemRoles.MarketingId, AccountStatus.Blocked) };
        f.Repository.Staff.Add(new UserClassAccess(TargetId, SystemRoles.MarketingId, Class6, Guid.NewGuid(), Now.AddDays(-1)));

        var result = await f.Replace(Class6);

        Assert.Equal(0, f.Repository.Writes);
        Assert.Equal([Class6], result.Value.ClassIds);
        Assert.Empty(result.Value.EffectiveClassIds); // Blocked: stored, not effective
    }

    [Fact]
    public async Task Get_ReportsTheEffectiveClasses_AndTheStudentFields_OnlyForStudents()
    {
        var caller = new FakeCaller(SystemRoles.SuperAdmin);

        var unverified = await new GetUserClassAccessHandler(
            new FakeManagementReads { Stored = Stored(SystemRoles.StudentId, [Class7], emailConfirmed: false, declared: Class6, primary: Class7) },
            caller, new FixedTime(Now)).HandleAsync(TargetId);
        var verified = await new GetUserClassAccessHandler(
            new FakeManagementReads { Stored = Stored(SystemRoles.StudentId, [Class7], primary: Class7) }, caller, new FixedTime(Now)).HandleAsync(TargetId);
        var suspendedStaff = await new GetUserClassAccessHandler(
            new FakeManagementReads { Stored = Stored(SystemRoles.AcademicAdminId, [Class9], AccountStatus.Suspended) }, caller, new FixedTime(Now)).HandleAsync(TargetId);

        Assert.Equal([Class7], unverified.Value.ClassIds);
        Assert.Empty(unverified.Value.EffectiveClassIds);
        Assert.Equal(new StudentClassProfileResponse(Class6, Class7), unverified.Value.Student);
        Assert.Equal([Class7], verified.Value.EffectiveClassIds);
        Assert.Equal([Class9], suspendedStaff.Value.ClassIds);
        Assert.Empty(suspendedStaff.Value.EffectiveClassIds);
        Assert.Null(suspendedStaff.Value.Student);
    }

    // ---- GET ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Get_ReturnsTheStoredClassesInGradeOrder_404ForAMissingAccount_And422ForSuperAdmin()
    {
        var caller = new FakeCaller(SystemRoles.SuperAdmin);

        var staff = await new GetUserClassAccessHandler(
            new FakeManagementReads { Stored = Stored(SystemRoles.MarketingId, [Class9, Class6]) }, caller, new FixedTime(Now)).HandleAsync(TargetId);
        var missing = await new GetUserClassAccessHandler(new FakeManagementReads(), caller, new FixedTime(Now)).HandleAsync(TargetId);
        var superAdmin = await new GetUserClassAccessHandler(
            new FakeManagementReads { Stored = Stored(SystemRoles.SuperAdminId, []) }, caller, new FixedTime(Now)).HandleAsync(TargetId);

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

    private static ClassAccessTarget Target(
        Guid userId, Guid roleId, AccountStatus status = AccountStatus.Active, DateTimeOffset? suspendedUntil = null, bool emailConfirmed = true) =>
        new(userId, roleId, status, suspendedUntil, emailConfirmed);

    private static StoredClassAccess Stored(
        Guid roleId, Guid[] classIds, AccountStatus status = AccountStatus.Active, bool emailConfirmed = true, Guid? declared = null, Guid? primary = null) =>
        new(roleId, new ClassAccessAccount(status, null, false, emailConfirmed, classIds), declared, primary);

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
