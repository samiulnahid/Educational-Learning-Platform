using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Identity.Roles;
using LearningPlatform.Application.Identity.Roles.UpdateRolePermissions;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;
using LearningPlatform.UnitTests.TestSupport;

namespace LearningPlatform.UnitTests.Application.Identity;

/// <summary>
/// S2.1c: the role permission handlers and the update validator, with commit/rollback-faithful fakes. Refusals
/// that need no database never open a transaction; a no-change update rolls back with no write and no audit (R4).
/// </summary>
public sealed class RolePermissionsHandlerTests
{
    private static readonly string[] Delegable = Permissions.Catalog.Where(e => e.IsDelegable).Select(e => e.Code).ToArray();

    // ---- Validator ---------------------------------------------------------------------------------------------

    public static TheoryData<string?[]?> InvalidLists() => new()
    {
        null,
        new[] { "users.unknown" },
        new[] { "USERS.READ" },
        new[] { "users.read " },
        new[] { "users.read", "users.read" },
        new[] { "" },
        new string?[] { null },
        Enumerable.Repeat(Permissions.UsersRead, Permissions.All.Count + 1).ToArray(),
    };

    [Theory]
    [MemberData(nameof(InvalidLists))]
    public void Validator_RefusesInvalidLists(string?[]? codes)
    {
        var result = Validator().Validate(new UpdateRolePermissionsRequest(codes!));

        Assert.False(result.IsValid);
        Assert.All(result.Errors, error => Assert.DoesNotContain("users.unknown", error.ErrorMessage, StringComparison.Ordinal));
    }

    [Fact]
    public void Validator_AcceptsEmpty_AnyKnownCodes_AndEverySuperAdminOnlyCode()
    {
        // Delegability is the handler's business rule (422), not validation (400).
        Assert.True(Validator().Validate(new UpdateRolePermissionsRequest([])).IsValid);
        Assert.True(Validator().Validate(new UpdateRolePermissionsRequest([.. Permissions.All])).IsValid);
        Assert.True(Validator().Validate(new UpdateRolePermissionsRequest([Permissions.MarketingManage, Permissions.UsersRead])).IsValid);
    }

    // ---- Refusals without a transaction ------------------------------------------------------------------------

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    [InlineData(null)]
    public async Task EveryHandler_ForAnyoneButSuperAdmin_IsForbidden_WithoutTouchingTheDatabase(string? role)
    {
        var f = new Fixture { CallerRole = role };

        var update = await f.Update().HandleAsync(SystemRoles.MarketingId, new UpdateRolePermissionsRequest([Permissions.UsersRead]));
        var roles = await new ListRolesHandler(f.Queries, f.Caller).HandleAsync();
        var permissions = await new ListPermissionsHandler(f.Queries, f.Caller).HandleAsync();

        foreach (var error in new[] { update.Error, roles.Error, permissions.Error })
        {
            Assert.Equal(("auth.forbidden", ErrorType.Forbidden), (error!.Code, error.Type));
        }

        Assert.Equal(0, f.Queries.Calls);
        f.AssertNoTransaction();
    }

    [Theory]
    [InlineData("8f8f8f8f-0000-4000-8000-000000000009", IdentityErrorCodes.RoleNotFound, ErrorType.NotFound)]
    [InlineData("00000000-0000-7000-8000-000000000001", IdentityErrorCodes.RoleSuperAdminProtected, ErrorType.BusinessRule)]
    [InlineData("00000000-0000-7000-8000-000000000004", IdentityErrorCodes.RoleNotEditable, ErrorType.BusinessRule)]
    public async Task UnknownSuperAdminOrStudentTarget_IsRefused_WithoutATransaction(string roleId, string code, ErrorType type)
    {
        var f = new Fixture();

        var result = await f.Update().HandleAsync(Guid.Parse(roleId), new UpdateRolePermissionsRequest([]));

        Assert.Equal((code, type), (result.Error!.Code, result.Error.Type));
        f.AssertNoTransaction();
    }

    [Theory]
    [InlineData(Permissions.UsersInvite)]
    [InlineData(Permissions.RolesManage)]
    [InlineData(Permissions.SessionsManage)]
    [InlineData(Permissions.AuditRead)]
    [InlineData(Permissions.SettingsManage)]
    [InlineData("users.unknown")]
    public async Task ANonDelegableOrUnknownCode_IsRefused_WithoutATransaction_EvenAmongDelegableOnes(string code)
    {
        var f = new Fixture();

        var result = await f.Update().HandleAsync(SystemRoles.AcademicAdminId, new UpdateRolePermissionsRequest([.. Delegable, code]));

        Assert.Equal((IdentityErrorCodes.RolePermissionNotDelegable, ErrorType.BusinessRule), (result.Error!.Code, result.Error.Type));
        f.AssertNoTransaction();
    }

    [Theory]
    [InlineData("00000000-0000-7000-8000-000000000002")]
    [InlineData("00000000-0000-7000-8000-000000000003")]
    public async Task ManageClassAccess_ForAcademicAdminOrMarketing_IsRefusedAsSuperAdminOnly_AloneOrAmongTheRolesOwnCodes(string roleId)
    {
        // S4.1b (S4-D2, OB-2, OB-59): users.manage-class-access is SuperAdmin-only, so no editable role can receive it.
        var role = Guid.Parse(roleId);
        var own = Permissions.Catalog.Where(entry => entry.IsDelegableTo(role)).Select(entry => entry.Code).ToArray();

        foreach (var codes in new string[][] { [Permissions.UsersManageClassAccess], [.. own, Permissions.UsersManageClassAccess] })
        {
            var f = new Fixture();

            var result = await f.Update().HandleAsync(role, new UpdateRolePermissionsRequest(codes));

            Assert.Equal((IdentityErrorCodes.RolePermissionNotDelegable, ErrorType.BusinessRule), (result.Error!.Code, result.Error.Type));
            f.AssertNoTransaction();
        }
    }

    [Theory]
    [InlineData("00000000-0000-7000-8000-000000000003", Permissions.AcademicManage)]
    [InlineData("00000000-0000-7000-8000-000000000003", Permissions.AcademicPublish)]
    [InlineData("00000000-0000-7000-8000-000000000003", Permissions.UsersRead)]
    [InlineData("00000000-0000-7000-8000-000000000003", Permissions.UsersManageStatus)]
    [InlineData("00000000-0000-7000-8000-000000000002", Permissions.MarketingManage)]
    public async Task ACodeNotDelegableToTheRole_IsRefused_WithoutATransaction(string roleId, string code)
    {
        // OB-59: per-role delegation policy (Marketing never gets academic or user permissions; AcademicAdmin never
        // gets marketing permissions).
        var f = new Fixture();

        var result = await f.Update().HandleAsync(Guid.Parse(roleId), new UpdateRolePermissionsRequest([code]));

        Assert.Equal((IdentityErrorCodes.RolePermissionNotDelegableToRole, ErrorType.BusinessRule), (result.Error!.Code, result.Error.Type));
        f.AssertNoTransaction();
    }

    // ---- Inside the transaction --------------------------------------------------------------------------------

    [Fact]
    public async Task RoleMissingFromTheDatabase_IsNotFound_AndRollsBack()
    {
        var f = new Fixture { RoleExists = false };

        var result = await f.Update().HandleAsync(SystemRoles.MarketingId, new UpdateRolePermissionsRequest([Permissions.MarketingManage]));

        Assert.Equal(IdentityErrorCodes.RoleNotFound, result.Error!.Code);
        Assert.Equal((1, 0, 1), (f.Transactions.Runs, f.Transactions.Commits, f.Transactions.Rollbacks));
        Assert.Empty(f.Audit.Committed);
    }

    [Fact]
    public async Task NoChange_RollsBack_WithoutAWriteOrAudit_AndReturnsTheCurrentSet()
    {
        var f = new Fixture();
        f.Mappings.Stored.UnionWith([Permissions.AcademicManage, Permissions.UsersRead]);

        var result = await f.Update().HandleAsync(SystemRoles.AcademicAdminId, new UpdateRolePermissionsRequest([Permissions.UsersRead, Permissions.AcademicManage]));

        Assert.Equal([Permissions.UsersRead, Permissions.AcademicManage], result.Value.Permissions);
        Assert.Equal((1, 0, 1), (f.Transactions.Runs, f.Transactions.Commits, f.Transactions.Rollbacks));
        Assert.Equal(0, f.Mappings.Writes);
        Assert.Empty(f.Audit.Committed);
        Assert.Equal(1, f.Mappings.Locks);
    }

    [Fact]
    public async Task Change_LocksFirst_StagesGrantsRemovalsAndAudit_AndCommitsThemTogether()
    {
        var f = new Fixture();
        f.Mappings.Stored.UnionWith([Permissions.UsersRead, Permissions.UsersManageStatus]);

        var result = await f.Update().HandleAsync(SystemRoles.AcademicAdminId, new UpdateRolePermissionsRequest([Permissions.AcademicManage, Permissions.UsersRead]));

        Assert.Equal((SystemRoles.AcademicAdminId, SystemRoles.AcademicAdmin, true), (result.Value.Id, result.Value.Name, result.Value.IsEditable));
        Assert.Equal([Permissions.UsersRead, Permissions.AcademicManage], result.Value.Permissions);
        Assert.Equal((1, 1, 0), (f.Transactions.Runs, f.Transactions.Commits, f.Transactions.Rollbacks));
        Assert.True(f.Transactions.AllInside);
        Assert.Equal(["lock", "read", "grant academic.manage", "revoke users.manage-status"], f.Mappings.Calls);
        Assert.Equal([Permissions.AcademicManage, Permissions.UsersRead], f.Mappings.Stored.Order(StringComparer.Ordinal));

        var audit = Assert.Single(f.Audit.Committed);
        Assert.Equal(("identity.role_permissions_changed", AuditOutcome.Success, "role", SystemRoles.AcademicAdminId.ToString(), SystemRoles.SuperAdmin),
            (audit.Action, audit.Outcome, audit.EntityType, audit.EntityId, audit.ActorRole));
        Assert.Equal([Permissions.AcademicManage], (string[])audit.Changes!["added"]!);
        Assert.Equal([Permissions.UsersManageStatus], (string[])audit.Changes!["removed"]!);
        Assert.Equal(SystemRoles.AcademicAdmin, audit.Metadata!["role"]);
    }

    [Fact]
    public async Task AFailureAfterStaging_CommitsNothing()
    {
        var f = new Fixture { FailOnAudit = true };
        f.Mappings.Stored.Add(Permissions.UsersRead);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            f.Update().HandleAsync(SystemRoles.AcademicAdminId, new UpdateRolePermissionsRequest([Permissions.AcademicManage])));

        Assert.Equal([Permissions.UsersRead], f.Mappings.Stored);
        Assert.Empty(f.Audit.Committed);
        Assert.Equal((0, 1), (f.Transactions.Commits, f.Transactions.Rollbacks));
    }

    [Fact]
    public void ToResponse_SuperAdminHoldsAll_StudentNone_AndOnlyAcademicAdminAndMarketingAreEditable()
    {
        var superAdmin = RoleManagement.ToResponse(SystemRoles.SuperAdminId, SystemRoles.SuperAdmin, []);
        var student = RoleManagement.ToResponse(SystemRoles.StudentId, SystemRoles.Student, [Permissions.UsersRead]);
        var academic = RoleManagement.ToResponse(SystemRoles.AcademicAdminId, SystemRoles.AcademicAdmin, [Permissions.UsersRead, Permissions.AuditRead]);

        Assert.False(superAdmin.IsEditable);
        Assert.Equal(Permissions.All, superAdmin.Permissions);
        Assert.False(student.IsEditable);
        Assert.Empty(student.Permissions);
        Assert.True(academic.IsEditable);
        Assert.Equal([Permissions.UsersRead], academic.Permissions); // a non-delegable stored code never counts
    }

    // ---- Fixture -----------------------------------------------------------------------------------------------

    private static UpdateRolePermissionsRequestValidator Validator() => new();

    private sealed class Fixture
    {
        public FakeTransactionRunner Transactions { get; } = new();

        public string? CallerRole { get; init; } = SystemRoles.SuperAdmin;

        public bool RoleExists { get; init; } = true;

        public bool FailOnAudit { get; init; }

        public FakeMappings Mappings => _mappings ??= new FakeMappings(Transactions, RoleExists);

        public FakeAudit Audit => _audit ??= new FakeAudit(Transactions, FailOnAudit);

        public FakeQueries Queries { get; } = new();

        public ICurrentUser Caller => new FakeCaller(CallerRole);

        private FakeMappings? _mappings;
        private FakeAudit? _audit;

        public UpdateRolePermissionsHandler Update() => new(Transactions, Mappings, Audit, Caller);

        public void AssertNoTransaction()
        {
            Assert.Equal(0, Transactions.Runs);
            Assert.Equal(0, Mappings.Locks);
            Assert.Empty(Audit.Committed);
        }
    }

    private sealed class FakeMappings(FakeTransactionRunner transactions, bool roleExists) : IRolePermissionRepository
    {
        public HashSet<string> Stored { get; } = new(StringComparer.Ordinal);

        public List<string> Calls { get; } = [];

        public int Locks { get; private set; }

        public int Writes { get; private set; }

        public Task<bool> LockRoleAsync(Guid roleId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            Locks++;
            Calls.Add("lock");
            return Task.FromResult(roleExists);
        }

        public Task<IReadOnlyList<string>> GetStoredCodesAsync(Guid roleId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            Calls.Add("read");
            return Task.FromResult<IReadOnlyList<string>>(Stored.ToArray());
        }

        public void Grant(Guid roleId, Guid permissionId)
        {
            var code = Code(permissionId);
            Writes++;
            Calls.Add("grant " + code);
            transactions.Stage(() => Stored.Add(code));
        }

        public void Revoke(Guid roleId, Guid permissionId)
        {
            var code = Code(permissionId);
            Writes++;
            Calls.Add("revoke " + code);
            transactions.Stage(() => Stored.Remove(code));
        }

        private static string Code(Guid permissionId) => Permissions.Catalog.Single(entry => entry.Id == permissionId).Code;
    }

    private sealed class FakeAudit(FakeTransactionRunner transactions, bool fail) : IAuditLog
    {
        public List<AuditEvent> Committed { get; } = [];

        public void Record(AuditEvent auditEvent)
        {
            if (fail)
            {
                throw new InvalidOperationException("audit failed");
            }

            transactions.Stage(() => Committed.Add(auditEvent));
        }
    }

    private sealed class FakeQueries : IRoleReadQueries
    {
        public int Calls { get; private set; }

        public Task<IReadOnlyList<RoleResponse>> ListRolesAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<RoleResponse>>([]);
        }

        public Task<IReadOnlyList<PermissionResponse>> ListPermissionsAsync(CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult<IReadOnlyList<PermissionResponse>>([]);
        }
    }

    private sealed class FakeCaller(string? role) : ICurrentUser
    {
        public Guid? UserId => role is null ? null : Guid.Parse("5a5a5a5a-0000-4000-8000-000000000001");

        public Guid? SessionId => null;

        public string? Role => role;

        public bool IsAuthenticated => role is not null;
    }
}
