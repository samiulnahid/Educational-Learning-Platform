using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Domain.Identity;

public sealed class IdentityEntityTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 0, 0, 0, TimeSpan.Zero);
    private static readonly byte[] ValidHash = new byte[TokenHash.Length];

    [Fact]
    public void SystemRoles_All_ContainsExactlyTheFourFixedRolesWithUniqueIds()
    {
        Assert.Equal(
            [SystemRoles.SuperAdmin, SystemRoles.AcademicAdmin, SystemRoles.Marketing, SystemRoles.Student],
            SystemRoles.All.Select(role => role.Name));
        Assert.Equal(4, SystemRoles.All.Select(role => role.Id).Distinct().Count());
        Assert.DoesNotContain(SystemRoles.All, role => role.Id == Guid.Empty);
    }

    [Fact]
    public void SystemRoles_Ids_AreStable()
    {
        Assert.Equal(new Guid("00000000-0000-7000-8000-000000000001"), SystemRoles.SuperAdminId);
        Assert.Equal(new Guid("00000000-0000-7000-8000-000000000004"), SystemRoles.StudentId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(33)]
    public void AccountToken_HashOfWrongLength_Throws(int length)
    {
        Assert.Throws<ArgumentException>(() =>
            new AccountToken(Guid.NewGuid(), AccountTokenPurpose.Invitation, new byte[length], Now, Now.AddDays(7)));
    }

    [Fact]
    public void AccountToken_ExpiryNotAfterCreation_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new AccountToken(Guid.NewGuid(), AccountTokenPurpose.PasswordReset, ValidHash, Now, Now));
    }

    [Fact]
    public void AccountToken_ValidValues_IsUnconsumedAndCopiesTheHash()
    {
        var hash = new byte[TokenHash.Length];
        var token = new AccountToken(Guid.NewGuid(), AccountTokenPurpose.PasswordReset, hash, Now, Now.AddHours(1));
        hash[0] = 0xFF;

        Assert.Null(token.ConsumedAt);
        Assert.Equal(0, token.TokenHash[0]);
    }

    [Fact]
    public void RefreshToken_WithoutSession_Throws()
    {
        Assert.Throws<ArgumentException>(() => new RefreshToken(Guid.Empty, ValidHash, Now, Now.AddDays(14)));
    }

    [Fact]
    public void Session_LongUserAgent_IsTruncatedAndLastSeenStartsAtCreation()
    {
        var session = new Session(Guid.NewGuid(), ValidHash, Now, Now.AddDays(14), "203.0.113.7", new string('a', 600));

        Assert.Equal(Session.UserAgentMaxLength, session.UserAgent!.Length);
        Assert.Equal(Now, session.LastSeenAt);
        Assert.Null(session.RevokedAt);
    }

    [Fact]
    public void StudentProfile_WithoutCreator_Throws()
    {
        Assert.Throws<ArgumentException>(() => new StudentProfile(Guid.NewGuid(), Guid.Empty));
    }

    [Fact]
    public void StudentProfile_New_HasNoDeclaredClass()
    {
        var profile = new StudentProfile(Guid.NewGuid(), Guid.NewGuid());

        Assert.Null(profile.DeclaredClassId);
    }

    [Fact]
    public void StudentProfile_DeclareClass_StoresTheClass_AndNullClearsIt()
    {
        var profile = new StudentProfile(Guid.NewGuid(), Guid.NewGuid());
        var classId = LearningPlatform.Domain.Academic.AcademicReferenceData.ClassId(8);

        profile.DeclareClass(classId);
        Assert.Equal(classId, profile.DeclaredClassId);

        profile.DeclareClass(null);
        Assert.Null(profile.DeclaredClassId);
    }

    [Fact]
    public void StudentProfile_DeclareClass_EmptyId_Throws_AndKeepsTheDeclaredClass()
    {
        var profile = new StudentProfile(Guid.NewGuid(), Guid.NewGuid());
        var classId = LearningPlatform.Domain.Academic.AcademicReferenceData.ClassId(8);
        profile.DeclareClass(classId);

        Assert.Throws<ArgumentException>(() => profile.DeclareClass(Guid.Empty));
        Assert.Equal(classId, profile.DeclaredClassId);
    }
}
