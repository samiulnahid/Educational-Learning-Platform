using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Domain.Identity;

/// <summary>S2.1a: the <see cref="Permission"/> and <see cref="RolePermission"/> entities.</summary>
public sealed class PermissionEntityTests
{
    private static readonly Guid PermissionId = new("00000000-0000-7000-8000-000000000101");

    [Fact]
    public void Permission_WithoutId_Throws()
    {
        Assert.Throws<ArgumentException>(() => new Permission(Guid.Empty, "users.read", "users", true, "List users."));
    }

    [Theory]
    [InlineData("", "users", "List users.")]
    [InlineData("users.read", " ", "List users.")]
    [InlineData("users.read", "users", "")]
    public void Permission_WithBlankValues_Throws(string code, string group, string description)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Permission(PermissionId, code, group, true, description));
    }

    [Fact]
    public void Permission_WithTooLongValues_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new Permission(PermissionId, new string('a', Permission.CodeMaxLength + 1), "users", true, "List users."));
        Assert.Throws<ArgumentException>(() =>
            new Permission(PermissionId, "users.read", "users", true, new string('a', Permission.DescriptionMaxLength + 1)));
    }

    [Fact]
    public void RolePermission_AssignableRoles_AreExactlyAcademicAdminAndMarketing()
    {
        Assert.Equal([SystemRoles.AcademicAdminId, SystemRoles.MarketingId], RolePermission.AssignableRoleIds);
    }

    [Theory]
    [InlineData("00000000-0000-7000-8000-000000000002")] // AcademicAdmin
    [InlineData("00000000-0000-7000-8000-000000000003")] // Marketing
    public void RolePermission_ForAcademicAdminOrMarketing_IsCreated(string roleId)
    {
        var mapping = new RolePermission(new Guid(roleId), PermissionId);

        Assert.Equal((new Guid(roleId), PermissionId), (mapping.RoleId, mapping.PermissionId));
    }

    [Theory]
    [InlineData("00000000-0000-7000-8000-000000000001")] // SuperAdmin: implicit, never stored
    [InlineData("00000000-0000-7000-8000-000000000004")] // Student
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("00000000-0000-7000-8000-000000000999")]
    public void RolePermission_ForAnyOtherRole_Throws(string roleId)
    {
        Assert.Throws<ArgumentException>(() => new RolePermission(new Guid(roleId), PermissionId));
    }

    [Fact]
    public void RolePermission_WithoutPermission_Throws()
    {
        Assert.Throws<ArgumentException>(() => new RolePermission(SystemRoles.MarketingId, Guid.Empty));
    }
}
