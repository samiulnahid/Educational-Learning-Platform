using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Privacy;

namespace LearningPlatform.UnitTests.Application.Common;

public sealed class AuditEventAndPrivacyTests
{
    [Theory]
    [InlineData("identity.superadmin_bootstrapped")]
    [InlineData("auth.sign_in")]
    [InlineData("academic.class.created")]
    public void IsValidAction_DottedLowerCaseNames_ReturnsTrue(string action)
    {
        Assert.True(AuditEvent.IsValidAction(action));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("SignIn")]
    [InlineData("identity")]
    [InlineData("identity.")]
    [InlineData("Identity.SignIn")]
    [InlineData("identity sign in")]
    public void IsValidAction_OtherNames_ReturnsFalse(string? action)
    {
        Assert.False(AuditEvent.IsValidAction(action));
    }

    [Theory]
    [InlineData("admin@example.com", "a***@example.com")]
    [InlineData("  Ada@Example.org ", "A***@Example.org")]
    [InlineData("no-at-sign", "***")]
    [InlineData("@example.com", "***")]
    [InlineData("", "(none)")]
    [InlineData(null, "(none)")]
    public void Mask_Emails_HidesTheLocalPart(string? email, string expected)
    {
        Assert.Equal(expected, EmailMask.Mask(email));
    }
}
