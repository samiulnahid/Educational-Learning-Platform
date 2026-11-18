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
    public void All_IsTheS1Catalog_PlusTheTwoL1AcademicPermissions()
    {
        Assert.Equal(
            ["users.read", "users.invite", "users.manage-status", "roles.manage", "sessions.manage", "audit.read", "marketing.manage", "settings.manage",
                "academic.manage", "academic.publish"],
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
        };

        Assert.Equal(expected, Permissions.Catalog.ToDictionary(entry => entry.Code, entry => entry.IsDelegable));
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
        };

        Assert.Equal(expected, Permissions.Catalog.ToDictionary(entry => entry.Code, entry => entry.Id));
        Assert.Empty(Permissions.Catalog.Select(entry => entry.Id).Intersect(SystemRoles.All.Select(role => role.Id)));
    }

    [Fact]
    public void Catalog_Groups_AreTheApprovedGroups_AndMatchTheCodePrefix()
    {
        Assert.Equal(["users", "sessions", "roles", "audit", "marketing", "settings", "academic"], PermissionGroups.All);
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

        Assert.True(PermissionDefinition.Delegable(id, "x.y", "x", "X.").IsDelegable);
        Assert.False(PermissionDefinition.SuperAdminOnly(id, "x.y", "x", "X.").IsDelegable);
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

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    public void Resolve_StoredDelegableCodes_AreGranted_InCatalogOrder(string role)
    {
        Assert.Equal(
            [Permissions.UsersRead, Permissions.UsersManageStatus, Permissions.MarketingManage],
            RolePermissions.Resolve(role, [Permissions.MarketingManage, Permissions.UsersRead, Permissions.UsersManageStatus, Permissions.UsersRead]));
    }

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    public void Resolve_NonDelegableOrUnknownCodes_AreNeverGranted(string role)
    {
        // The database cannot store them (N1); the resolution ignores them as a second line of defence.
        var granted = RolePermissions.Resolve(role,
        [
            Permissions.RolesManage, Permissions.SettingsManage, Permissions.SessionsManage, Permissions.UsersInvite,
            Permissions.AuditRead, "unknown.code", Permissions.UsersRead,
        ]);

        Assert.Equal([Permissions.UsersRead], granted);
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
