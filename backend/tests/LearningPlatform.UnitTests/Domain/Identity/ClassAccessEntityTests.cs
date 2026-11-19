using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Domain.Identity;

/// <summary>S4.1b: class assignments, approved Student class access and the primary class (S4-D3R, S4-D7, OB-1, OB-4).</summary>
public sealed class ClassAccessEntityTests
{
    private static readonly DateTimeOffset Approved = new(2026, 11, 19, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class7 = AcademicReferenceData.ClassId(7);
    private static readonly Guid SuperAdmin = Guid.NewGuid();

    [Theory]
    [MemberData(nameof(AssignableRoles))]
    public void UserClassAccess_ForAcademicAdminOrMarketing_KeepsItsValues(Guid roleId)
    {
        var userId = Guid.NewGuid();

        var access = new UserClassAccess(userId, roleId, Class6, SuperAdmin, Approved);

        Assert.Equal((userId, roleId, Class6, SuperAdmin, Approved), (access.UserId, access.RoleId, access.ClassId, access.GrantedBy, access.GrantedAt));
    }

    public static TheoryData<Guid> AssignableRoles() => new(SystemRoles.AcademicAdminId, SystemRoles.MarketingId);

    [Theory]
    [MemberData(nameof(NotAssignableRoles))]
    public void UserClassAccess_ForSuperAdminStudentOrUnknownRole_Throws(Guid roleId)
    {
        Assert.Throws<ArgumentException>(() => new UserClassAccess(Guid.NewGuid(), roleId, Class6, SuperAdmin, Approved));
    }

    public static TheoryData<Guid> NotAssignableRoles() => new(SystemRoles.SuperAdminId, SystemRoles.StudentId, Guid.NewGuid(), Guid.Empty);

    [Fact]
    public void UserClassAccess_WithoutUserClassOrGranter_Throws()
    {
        Assert.Throws<ArgumentException>(() => new UserClassAccess(Guid.Empty, SystemRoles.AcademicAdminId, Class6, SuperAdmin, Approved));
        Assert.Throws<ArgumentException>(() => new UserClassAccess(Guid.NewGuid(), SystemRoles.AcademicAdminId, Guid.Empty, SuperAdmin, Approved));
        Assert.Throws<ArgumentException>(() => new UserClassAccess(Guid.NewGuid(), SystemRoles.AcademicAdminId, Class6, Guid.Empty, Approved));
    }

    [Fact]
    public void StudentClassAccess_New_IsApproved_WithoutRevocation()
    {
        var student = Guid.NewGuid();

        var access = new StudentClassAccess(student, Class6, SuperAdmin, Approved);

        Assert.Equal(StudentClassAccessStatus.Approved, access.Status);
        Assert.True(access.IsApproved);
        Assert.Equal((student, Class6, SuperAdmin, Approved), (access.StudentUserId, access.ClassId, access.ApprovedBy, access.ApprovedAt));
        Assert.Null(access.RevokedBy);
        Assert.Null(access.RevokedAt);
    }

    [Fact]
    public void StudentClassAccess_WithoutStudentClassOrApprover_Throws()
    {
        Assert.Throws<ArgumentException>(() => new StudentClassAccess(Guid.Empty, Class6, SuperAdmin, Approved));
        Assert.Throws<ArgumentException>(() => new StudentClassAccess(Guid.NewGuid(), Guid.Empty, SuperAdmin, Approved));
        Assert.Throws<ArgumentException>(() => new StudentClassAccess(Guid.NewGuid(), Class6, Guid.Empty, Approved));
    }

    [Fact]
    public void StudentClassAccess_Revoke_RecordsWhoAndWhen_AndApproveReusesTheRow()
    {
        var access = new StudentClassAccess(Guid.NewGuid(), Class6, SuperAdmin, Approved);
        var otherAdmin = Guid.NewGuid();

        access.Revoke(otherAdmin, Approved.AddHours(1), profile: null);
        Assert.Equal(StudentClassAccessStatus.Revoked, access.Status);
        Assert.Equal((otherAdmin, Approved.AddHours(1)), (access.RevokedBy!.Value, access.RevokedAt!.Value));

        access.Approve(SuperAdmin, Approved.AddHours(2));
        Assert.Equal(StudentClassAccessStatus.Approved, access.Status);
        Assert.Equal((SuperAdmin, Approved.AddHours(2)), (access.ApprovedBy, access.ApprovedAt));
        Assert.Null(access.RevokedBy);
        Assert.Null(access.RevokedAt);
    }

    [Fact]
    public void StudentClassAccess_InvalidTransitions_Throw_AndChangeNothing()
    {
        var access = new StudentClassAccess(Guid.NewGuid(), Class6, SuperAdmin, Approved);

        Assert.Throws<InvalidOperationException>(() => access.Approve(SuperAdmin, Approved.AddHours(1)));
        Assert.Throws<ArgumentException>(() => access.Revoke(Guid.Empty, Approved.AddHours(1), null));
        Assert.Throws<ArgumentException>(() => access.Revoke(SuperAdmin, Approved.AddHours(-1), null));
        Assert.True(access.IsApproved);

        access.Revoke(SuperAdmin, Approved.AddHours(1), null);
        Assert.Throws<InvalidOperationException>(() => access.Revoke(SuperAdmin, Approved.AddHours(2), null));
        Assert.Throws<ArgumentException>(() => access.Approve(SuperAdmin, Approved));
        Assert.Throws<ArgumentException>(() => access.Approve(Guid.Empty, Approved.AddHours(2)));
        Assert.Equal(StudentClassAccessStatus.Revoked, access.Status);
    }

    [Fact]
    public void Profile_PrimaryClass_CanBeOneOfItsApprovedClasses_AndCleared()
    {
        var student = Guid.NewGuid();
        var profile = new StudentProfile(student, SuperAdmin);
        var access = new StudentClassAccess(student, Class7, SuperAdmin, Approved);

        Assert.Null(profile.PrimaryClassId);
        profile.SetPrimaryClass(access);
        Assert.Equal(Class7, profile.PrimaryClassId);

        profile.ClearPrimaryClass();
        Assert.Null(profile.PrimaryClassId);
    }

    [Fact]
    public void Profile_PrimaryClass_RevokedOrAnotherStudentsAccess_Throws()
    {
        var student = Guid.NewGuid();
        var profile = new StudentProfile(student, SuperAdmin);
        var revoked = new StudentClassAccess(student, Class6, SuperAdmin, Approved);
        revoked.Revoke(SuperAdmin, Approved.AddHours(1), profile);

        Assert.Throws<InvalidOperationException>(() => profile.SetPrimaryClass(revoked));
        Assert.Throws<ArgumentException>(() => profile.SetPrimaryClass(new StudentClassAccess(Guid.NewGuid(), Class6, SuperAdmin, Approved)));
        Assert.Null(profile.PrimaryClassId);
    }

    [Fact]
    public void Revoke_ThePrimaryClass_ClearsItInTheSameChange()
    {
        var student = Guid.NewGuid();
        var profile = new StudentProfile(student, SuperAdmin);
        var primary = new StudentClassAccess(student, Class6, SuperAdmin, Approved);
        var other = new StudentClassAccess(student, Class7, SuperAdmin, Approved);
        profile.SetPrimaryClass(primary);

        other.Revoke(SuperAdmin, Approved.AddHours(1), profile);
        Assert.Equal(Class6, profile.PrimaryClassId); // another class: the primary class stays

        primary.Revoke(SuperAdmin, Approved.AddHours(1), profile);
        Assert.Null(profile.PrimaryClassId);
    }

    [Fact]
    public void Revoke_WithAnotherStudentsProfile_Throws_AndChangesNothing()
    {
        var access = new StudentClassAccess(Guid.NewGuid(), Class6, SuperAdmin, Approved);

        Assert.Throws<ArgumentException>(() => access.Revoke(SuperAdmin, Approved.AddHours(1), new StudentProfile(Guid.NewGuid(), SuperAdmin)));
        Assert.True(access.IsApproved);
    }

    [Fact]
    public void DeclaredClass_IsIndependentOfApprovedAccessAndPrimaryClass()
    {
        var student = Guid.NewGuid();
        var profile = new StudentProfile(student, SuperAdmin);
        profile.DeclareClass(Class6);
        var access = new StudentClassAccess(student, Class7, SuperAdmin, Approved);

        profile.SetPrimaryClass(access);
        access.Revoke(SuperAdmin, Approved.AddHours(1), profile);

        Assert.Equal(Class6, profile.DeclaredClassId);
        Assert.Null(profile.PrimaryClassId);
    }
}
