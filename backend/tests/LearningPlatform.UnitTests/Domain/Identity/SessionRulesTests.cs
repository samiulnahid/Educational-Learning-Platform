using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Domain.Identity;

public sealed class SessionRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 8, 0, 0, TimeSpan.Zero);
    private static readonly byte[] StampHash = Enumerable.Range(1, TokenHash.Length).Select(i => (byte)i).ToArray();

    [Theory]
    [InlineData(0)]
    [InlineData(31)]
    [InlineData(33)]
    public void Session_StampHashOfWrongLength_Throws(int length)
    {
        Assert.Throws<ArgumentException>(() => new Session(Guid.NewGuid(), new byte[length], Now, Now.AddDays(14), null, null));
    }

    [Fact]
    public void Session_StoresACopyOfTheStampHash()
    {
        var hash = StampHash.ToArray();
        var session = new Session(Guid.NewGuid(), hash, Now, Now.AddDays(14), null, null);

        hash[0] ^= 0xFF;

        Assert.Equal(StampHash, session.SecurityStampHash);
    }

    [Fact]
    public void IsActiveAt_UntilExpiryOrRevocation()
    {
        var session = NewSession();

        Assert.True(session.IsActiveAt(Now));
        Assert.True(session.IsActiveAt(Now.AddDays(14).AddTicks(-1)));
        Assert.False(session.IsActiveAt(Now.AddDays(14)));

        session.Revoke(Now.AddMinutes(1), SessionRevocationReasons.SecurityStampMigration);

        Assert.False(session.IsActiveAt(Now.AddMinutes(2)));
    }

    [Fact]
    public void Revoke_Twice_KeepsTheFirstTimeAndReason()
    {
        var session = NewSession();

        Assert.True(session.Revoke(Now.AddMinutes(1), "first"));
        Assert.False(session.Revoke(Now.AddMinutes(2), "second"));

        Assert.Equal(Now.AddMinutes(1), session.RevokedAt);
        Assert.Equal("first", session.RevokedReason);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Revoke_WithoutReason_Throws(string reason)
    {
        Assert.Throws<ArgumentException>(() => NewSession().Revoke(Now, reason));
    }

    [Fact]
    public void Revoke_ReasonTooLong_Throws()
    {
        Assert.Throws<ArgumentException>(() => NewSession().Revoke(Now, new string('r', Session.RevokedReasonMaxLength + 1)));
    }

    [Fact]
    public void MigrationReason_FitsTheColumn()
    {
        Assert.True(SessionRevocationReasons.SecurityStampMigration.Length <= Session.RevokedReasonMaxLength);
    }

    [Theory]
    [InlineData(AccountStatus.Active, null, true)]
    [InlineData(AccountStatus.Suspended, null, false)]
    [InlineData(AccountStatus.Suspended, 60, false)]
    [InlineData(AccountStatus.Suspended, 0, true)]
    [InlineData(AccountStatus.Suspended, -60, true)]
    [InlineData(AccountStatus.Blocked, null, false)]
    [InlineData(AccountStatus.Blocked, -60, false)]
    [InlineData(AccountStatus.Disabled, null, false)]
    public void AccountAccess_FollowsTheStatusRules(AccountStatus status, int? suspendedForSeconds, bool expected)
    {
        DateTimeOffset? suspendedUntil = suspendedForSeconds is { } seconds ? Now.AddSeconds(seconds) : null;

        Assert.Equal(expected, AccountAccess.IsAllowed(status, suspendedUntil, Now));
    }

    private static Session NewSession() => new(Guid.NewGuid(), StampHash, Now, Now.AddDays(14), null, null);
}
