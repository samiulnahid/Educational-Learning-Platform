using LearningPlatform.Domain.Audit;

namespace LearningPlatform.UnitTests.Domain.Audit;

public sealed class AuditLogTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 0, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Constructor_MissingAction_Throws(string action)
    {
        Assert.ThrowsAny<ArgumentException>(() => new AuditLog(Now, action, AuditOutcome.Success));
    }

    [Fact]
    public void Constructor_ActionTooLong_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            new AuditLog(Now, new string('a', AuditLog.ActionMaxLength + 1), AuditOutcome.Failure));
    }

    [Fact]
    public void Constructor_ValidValues_SetsPropertiesAndTruncatesUserAgent()
    {
        var log = new AuditLog(Now, "auth.sign_in", AuditOutcome.Failure, userAgent: new string('x', 600));

        Assert.Equal(("auth.sign_in", AuditOutcome.Failure, Now), (log.Action, log.Outcome, log.OccurredAt));
        Assert.Equal(AuditLog.UserAgentMaxLength, log.UserAgent!.Length);
        Assert.NotEqual(Guid.Empty, log.Id);
    }
}
