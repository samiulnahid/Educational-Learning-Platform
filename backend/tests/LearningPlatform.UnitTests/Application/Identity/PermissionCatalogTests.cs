using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Application.Identity;

/// <summary>
/// S2.1a: the code-defined permission catalog with fixed ids and explicit delegability (N2, R1, R2, R7). The
/// database seed is checked against the same catalog by the integration tests.
/// </summary>
public sealed class PermissionCatalogTests
{
    [Fact]
    public void Catalog_HasOneEntryPerPermission_InTheOrderOfAll()
    {
        Assert.Equal(Permissions.All, Permissions.Catalog.Select(entry => entry.Code));
    }

    [Fact]
    public void All_IsTheS1Catalog_PlusTheTwoL1AcademicPermissions_PlusTheS4ClassAccessPermission_PlusTheThreeC0ContentPermissions_PlusTheC2PreviewPermission_PlusTheL5QuizPermission_PlusTheTwoL6ExamPermissions()
    {
        Assert.Equal(
            ["users.read", "users.invite", "users.manage-status", "roles.manage", "sessions.manage", "audit.read", "marketing.manage", "settings.manage",
                "academic.manage", "academic.publish", "users.manage-class-access", "content.author", "content.review", "content.withdraw", "content.preview",
                "quiz.manage", "exam.manage", "exam.grade"],
            Permissions.All);
    }

    [Fact]
    public void Catalog_Delegability_IsExactlyTheApprovedClassification()
    {
        var expected = new Dictionary<string, bool>
        {
            [Permissions.UsersRead] = true,
            [Permissions.UsersManageStatus] = true,
            [Permissions.MarketingManage] = true,
            [Permissions.AuditRead] = false, // R1: temporarily not delegable
            [Permissions.RolesManage] = false,
            [Permissions.SettingsManage] = false,
            [Permissions.SessionsManage] = false,
            [Permissions.UsersInvite] = false,
            [Permissions.AcademicManage] = true, // L1 (decision 6): delegable, no seeded mapping
            [Permissions.AcademicPublish] = true,
            [Permissions.UsersManageClassAccess] = false, // S4-D2: SuperAdmin only
            [Permissions.ContentAuthor] = true, // C0 (OB-36): delegable to AcademicAdmin
            [Permissions.ContentReview] = true,
            [Permissions.ContentWithdraw] = true, // C0 (OB-40)
            [Permissions.ContentPreview] = true, // C.2: delegable to AcademicAdmin
            [Permissions.QuizManage] = true, // L5: delegable to AcademicAdmin
            [Permissions.ExamManage] = true, // L6.1: delegable to AcademicAdmin
            [Permissions.ExamGrade] = true,
        };

        Assert.Equal(expected, Permissions.Catalog.ToDictionary(entry => entry.Code, entry => entry.IsDelegable));
    }

    [Fact]
    public void Catalog_DelegationPolicy_IsExactlyTheApprovedOb59Matrix()
    {
        // OB-59 (2026-11-19): users and academic permissions go to AcademicAdmin only, marketing permissions to
        // Marketing only; every SuperAdmin-only permission goes to nobody.
        var expected = new Dictionary<string, Guid[]>
        {
            [Permissions.UsersRead] = [SystemRoles.AcademicAdminId],
            [Permissions.UsersInvite] = [],
            [Permissions.UsersManageStatus] = [SystemRoles.AcademicAdminId],
            [Permissions.RolesManage] = [],
            [Permissions.SessionsManage] = [],
            [Permissions.AuditRead] = [],
            [Permissions.MarketingManage] = [SystemRoles.MarketingId],
            [Permissions.SettingsManage] = [],
            [Permissions.AcademicManage] = [SystemRoles.AcademicAdminId],
            [Permissions.AcademicPublish] = [SystemRoles.AcademicAdminId],
            [Permissions.UsersManageClassAccess] = [], // S4-D2, OB-2: SuperAdmin only
            [Permissions.ContentAuthor] = [SystemRoles.AcademicAdminId], // C0: content permissions to AcademicAdmin only
            [Permissions.ContentReview] = [SystemRoles.AcademicAdminId],
            [Permissions.ContentWithdraw] = [SystemRoles.AcademicAdminId],
            [Permissions.ContentPreview] = [SystemRoles.AcademicAdminId], // C.2
            [Permissions.QuizManage] = [SystemRoles.AcademicAdminId], // L5: AcademicAdmin only
            [Permissions.ExamManage] = [SystemRoles.AcademicAdminId], // L6.1: AcademicAdmin only
            [Permissions.ExamGrade] = [SystemRoles.AcademicAdminId],
        };

        Assert.Equal(expected.Keys, Permissions.Catalog.Select(entry => entry.Code));
        foreach (var entry in Permissions.Catalog)
        {
            Assert.Equal(expected[entry.Code], entry.DelegableTo);
            Assert.Equal(expected[entry.Code].Length > 0, entry.IsDelegable);
        }
    }

    [Fact]
    public void Catalog_AcademicPermissions_AreNeverDelegableToMarketing()
    {
        // OB-59: academic structure permissions and the C0 content permissions (author, review, withdraw: the content
        // group, with the C.2 preview permission) go to AcademicAdmin only.
        var academic = Permissions.Catalog.Where(entry => entry.Group is PermissionGroups.Academic or PermissionGroups.Content).ToArray();
        Assert.Equal(6, academic.Length);

        Assert.NotEmpty(academic);
        Assert.All(academic, entry => Assert.False(entry.IsDelegableTo(SystemRoles.MarketingId), entry.Code));
        Assert.All(academic, entry => Assert.True(entry.IsDelegableTo(SystemRoles.AcademicAdminId), entry.Code));
    }

    [Theory]
    [MemberData(nameof(EveryRole))]
    public void Catalog_ManageClassAccess_IsSuperAdminOnly_AndDelegableToNoRole(Guid roleId)
    {
        // S4-D2, OB-2, OB-59: no role but SuperAdmin (which holds every permission implicitly) can be granted it.
        var entry = Assert.Single(Permissions.Catalog, entry => entry.Code == Permissions.UsersManageClassAccess);

        Assert.Equal(new Guid("00000000-0000-7000-8000-000000000111"), entry.Id);
        Assert.Equal(PermissionGroups.Users, entry.Group);
        Assert.False(entry.IsDelegable);
        Assert.Empty(entry.DelegableTo);
        Assert.False(entry.IsDelegableTo(roleId));
        Assert.Equal(
            roleId == SystemRoles.SuperAdminId,
            RolePermissions.Resolve(SystemRoles.All.Single(role => role.Id == roleId).Name, [Permissions.UsersManageClassAccess])
                .Contains(Permissions.UsersManageClassAccess));
    }

    public static TheoryData<Guid> EveryRole() => new(SystemRoles.All.Select(role => role.Id));

    [Fact]
    public void Catalog_Marketing_MayReceiveOnlyMarketingPermissions()
    {
        // OB-59: Marketing keeps only its explicitly defined marketing-related permissions.
        var forMarketing = Permissions.Catalog.Where(entry => entry.IsDelegableTo(SystemRoles.MarketingId)).ToArray();

        Assert.Equal([Permissions.MarketingManage], forMarketing.Select(entry => entry.Code));
        Assert.All(forMarketing, entry => Assert.Equal(PermissionGroups.Marketing, entry.Group));
    }

    [Fact]
    public void Catalog_Ids_AreFixedAndUnique()
    {
        var expected = new Dictionary<string, Guid>
        {
            [Permissions.UsersRead] = new("00000000-0000-7000-8000-000000000101"),
            [Permissions.UsersInvite] = new("00000000-0000-7000-8000-000000000102"),
            [Permissions.UsersManageStatus] = new("00000000-0000-7000-8000-000000000103"),
            [Permissions.RolesManage] = new("00000000-0000-7000-8000-000000000104"),
            [Permissions.SessionsManage] = new("00000000-0000-7000-8000-000000000105"),
            [Permissions.AuditRead] = new("00000000-0000-7000-8000-000000000106"),
            [Permissions.MarketingManage] = new("00000000-0000-7000-8000-000000000107"),
            [Permissions.SettingsManage] = new("00000000-0000-7000-8000-000000000108"),
            [Permissions.AcademicManage] = new("00000000-0000-7000-8000-000000000109"),
            [Permissions.AcademicPublish] = new("00000000-0000-7000-8000-000000000110"),
            [Permissions.UsersManageClassAccess] = new("00000000-0000-7000-8000-000000000111"),
            [Permissions.ContentAuthor] = new("00000000-0000-7000-8000-000000000112"),
            [Permissions.ContentReview] = new("00000000-0000-7000-8000-000000000113"),
            [Permissions.ContentWithdraw] = new("00000000-0000-7000-8000-000000000114"),
            [Permissions.ContentPreview] = new("00000000-0000-7000-8000-000000000115"),
            [Permissions.QuizManage] = new("00000000-0000-7000-8000-000000000116"),
            [Permissions.ExamManage] = new("00000000-0000-7000-8000-000000000117"),
            [Permissions.ExamGrade] = new("00000000-0000-7000-8000-000000000118"),
        };

        Assert.Equal(expected, Permissions.Catalog.ToDictionary(entry => entry.Code, entry => entry.Id));
        Assert.Empty(Permissions.Catalog.Select(entry => entry.Id).Intersect(SystemRoles.All.Select(role => role.Id)));
    }

    [Fact]
    public void Catalog_Groups_AreTheApprovedGroups_AndMatchTheCodePrefix()
    {
        Assert.Equal(["users", "sessions", "roles", "audit", "marketing", "settings", "academic", "content", "quiz", "exam"], PermissionGroups.All);
        Assert.All(Permissions.Catalog, entry =>
        {
            Assert.Contains(entry.Group, PermissionGroups.All);
            Assert.StartsWith(entry.Group + ".", entry.Code, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Catalog_Descriptions_AreConciseTechnicalEnglish()
    {
        Assert.All(Permissions.Catalog, entry =>
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Description));
            Assert.True(entry.Description.Length <= Permission.DescriptionMaxLength);
            Assert.All(entry.Description, character => Assert.True(character < 128, $"non-ASCII text in {entry.Code}"));
            Assert.EndsWith(".", entry.Description, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void Catalog_Entries_AreValidDomainPermissions()
    {
        Assert.All(Permissions.Catalog, entry =>
        {
            var permission = new Permission(entry.Id, entry.Code, entry.Group, entry.IsDelegable, entry.Description);
            Assert.Equal((entry.Id, entry.Code, entry.IsDelegable), (permission.Id, permission.Code, permission.IsDelegable));
        });
    }

    [Fact]
    public void Factories_DeclareDelegabilityExplicitly()
    {
        var id = Guid.NewGuid();

        var delegable = PermissionDefinition.Delegable(id, "x.y", "x", "X.", SystemRoles.MarketingId, SystemRoles.AcademicAdminId);
        Assert.True(delegable.IsDelegable);
        Assert.Equal([SystemRoles.AcademicAdminId, SystemRoles.MarketingId], delegable.DelegableTo); // fixed role order

        var superAdminOnly = PermissionDefinition.SuperAdminOnly(id, "x.y", "x", "X.");
        Assert.False(superAdminOnly.IsDelegable);
        Assert.Empty(superAdminOnly.DelegableTo);
    }

    [Fact]
    public void Delegable_NeedsDistinctAssignableRoles()
    {
        var id = Guid.NewGuid();

        Assert.Throws<ArgumentException>(() => PermissionDefinition.Delegable(id, "x.y", "x", "X."));
        Assert.Throws<ArgumentException>(() => PermissionDefinition.Delegable(id, "x.y", "x", "X.", SystemRoles.AcademicAdminId, SystemRoles.AcademicAdminId));
        Assert.Throws<ArgumentException>(() => PermissionDefinition.Delegable(id, "x.y", "x", "X.", SystemRoles.SuperAdminId));
        Assert.Throws<ArgumentException>(() => PermissionDefinition.Delegable(id, "x.y", "x", "X.", SystemRoles.StudentId));
        Assert.Throws<ArgumentException>(() => PermissionDefinition.Delegable(id, "x.y", "x", "X.", Guid.NewGuid()));
    }

    // ---- S2.1b: RolePermissions.Resolve ----

    [Fact]
    public void Resolve_SuperAdmin_HoldsEveryPermission_WithoutStoredMappings()
    {
        Assert.Equal(Permissions.All, RolePermissions.Resolve(SystemRoles.SuperAdmin, []));
        Assert.Equal(Permissions.All, RolePermissions.Resolve(SystemRoles.SuperAdmin, [Permissions.UsersRead]));
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    public void Resolve_EmptyMappings_GrantNothing(string role)
    {
        Assert.Empty(RolePermissions.Resolve(role, []));
    }

    [Fact]
    public void Resolve_AcademicAdmin_StoredCodesDelegableToIt_AreGranted_InCatalogOrder()
    {
        Assert.Equal(
            [Permissions.UsersRead, Permissions.UsersManageStatus, Permissions.AcademicPublish],
            RolePermissions.Resolve(SystemRoles.AcademicAdmin,
                [Permissions.AcademicPublish, Permissions.UsersRead, Permissions.UsersManageStatus, Permissions.UsersRead]));
    }

    [Fact]
    public void Resolve_Marketing_StoredCodesDelegableToIt_AreGranted()
    {
        Assert.Equal([Permissions.MarketingManage], RolePermissions.Resolve(SystemRoles.Marketing, [Permissions.MarketingManage, Permissions.MarketingManage]));
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin, Permissions.UsersRead)]
    [InlineData(SystemRoles.Marketing, Permissions.MarketingManage)]
    public void Resolve_NonDelegableOrUnknownCodes_AreNeverGranted(string role, string eligible)
    {
        // The database cannot store them (N1); the resolution ignores them as a second line of defence.
        var granted = RolePermissions.Resolve(role,
        [
            Permissions.RolesManage, Permissions.SettingsManage, Permissions.SessionsManage, Permissions.UsersInvite,
            Permissions.AuditRead, "unknown.code", eligible,
        ]);

        Assert.Equal([eligible], granted);
    }

    [Theory]
    [InlineData(SystemRoles.Marketing, Permissions.AcademicManage)]
    [InlineData(SystemRoles.Marketing, Permissions.AcademicPublish)]
    [InlineData(SystemRoles.Marketing, Permissions.UsersRead)]
    [InlineData(SystemRoles.Marketing, Permissions.UsersManageStatus)]
    [InlineData(SystemRoles.AcademicAdmin, Permissions.MarketingManage)]
    public void Resolve_CodesNotDelegableToTheRole_AreNeverGranted(string role, string code)
    {
        // OB-59: the database cannot store them; the resolution ignores them as a second line of defence.
        Assert.Empty(RolePermissions.Resolve(role, [code]));
    }

    [Theory]
    [InlineData(SystemRoles.Student)]
    [InlineData("Unknown")]
    [InlineData("superadmin")]
    public void Resolve_OtherRoles_HoldNothing_EvenWithStoredCodes(string role)
    {
        Assert.Empty(RolePermissions.Resolve(role, [Permissions.UsersRead, Permissions.MarketingManage]));
    }
}
