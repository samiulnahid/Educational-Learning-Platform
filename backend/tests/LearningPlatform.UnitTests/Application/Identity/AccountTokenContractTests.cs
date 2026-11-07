using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Email;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Application.Identity;

/// <summary>S1.4c: the Application-level token, transaction-outcome and email contracts.</summary>
public sealed class AccountTokenContractTests
{
    private const string TokenValue = "c2VjcmV0LXRva2VuLXZhbHVlLWZvci11bml0LXRlc3Rz";

    [Fact]
    public void TransactionOutcome_CommitAndRollback_CarryTheValueAndTheDecision()
    {
        var commit = TransactionOutcome<int>.Commit(7);
        var rollback = TransactionOutcome<string>.Rollback("kept");

        Assert.True(commit.ShouldCommit);
        Assert.Equal(7, commit.Value);
        Assert.False(rollback.ShouldCommit);
        Assert.Equal("kept", rollback.Value);
    }

    [Fact]
    public void IssuedAccountToken_ToString_HidesTheValue()
    {
        var expiresAt = new DateTimeOffset(2026, 11, 5, 10, 0, 0, TimeSpan.Zero);
        var issued = new IssuedAccountToken(TokenValue, expiresAt, 2);

        var printed = issued.ToString();

        Assert.DoesNotContain(TokenValue, printed, StringComparison.Ordinal);
        Assert.Contains("[redacted]", printed, StringComparison.Ordinal);
        Assert.Contains("SupersededCount = 2", printed, StringComparison.Ordinal);
    }

    [Fact]
    public void EmailMessage_ToString_HidesTheBodiesAndTheFullAddress()
    {
        var message = new EmailMessage("ada.lovelace@example.com", "Ada", "Reset", "link #token=" + TokenValue, "<a href=\"#token=" + TokenValue + "\">x</a>");

        var printed = message.ToString();

        Assert.DoesNotContain(TokenValue, printed, StringComparison.Ordinal);
        Assert.DoesNotContain("ada.lovelace", printed, StringComparison.Ordinal);
        Assert.Contains("a***@example.com", printed, StringComparison.Ordinal);
    }

    [Fact]
    public void AccountTokenSettings_LifetimeOf_ReturnsEachPurposesLifetime()
    {
        var settings = new AccountTokenSettings(TimeSpan.FromMinutes(60), TimeSpan.FromDays(7), TimeSpan.FromHours(24));

        Assert.Equal(TimeSpan.FromMinutes(60), settings.LifetimeOf(AccountTokenPurpose.PasswordReset));
        Assert.Equal(TimeSpan.FromDays(7), settings.LifetimeOf(AccountTokenPurpose.Invitation));
        Assert.Equal(TimeSpan.FromHours(24), settings.LifetimeOf(AccountTokenPurpose.EmailVerification));
        Assert.Throws<ArgumentOutOfRangeException>(() => settings.LifetimeOf((AccountTokenPurpose)99));
    }
}
