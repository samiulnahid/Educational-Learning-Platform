using LearningPlatform.Domain.Notification;

namespace LearningPlatform.UnitTests.Domain.Notification;

/// <summary>G1 Email Outbox, S1: a new outbox message and the values it refuses (backend-architecture.md §8.1).</summary>
public sealed class OutboxMessageTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ForAccountToken_IsPendingAndDueNow_WithNoAttemptsAndNoLease()
    {
        var user = Guid.NewGuid();
        var payload = new byte[] { 1, 2, 3 };

        var message = OutboxMessage.ForAccountToken(OutboxMessageKind.Invitation, user, payload, Now, Now.AddDays(7));

        Assert.NotEqual(Guid.Empty, message.Id);
        Assert.Equal((OutboxMessageKind.Invitation, user, OutboxMessageStatus.Pending), (message.Kind, message.RecipientUserId, message.Status));
        Assert.Same(payload, message.ProtectedPayload);
        Assert.Equal((Now, Now.AddDays(7)), (message.CreatedAt, message.ExpiresAt));
        Assert.Equal((Now, Now), (message.StatusChangedAt, message.NextAttemptAt));
        Assert.Equal(0, message.Attempts);
        Assert.Null(message.LeaseUntil);
    }

    [Fact]
    public void ForAccountToken_RefusesAnUnknownKind_AnEmptyRecipient_ABadPayload_OrNoFutureExpiry()
    {
        var user = Guid.NewGuid();
        byte[] payload = [1];

        Assert.Throws<ArgumentOutOfRangeException>(() => OutboxMessage.ForAccountToken((OutboxMessageKind)99, user, payload, Now, Now.AddHours(1)));
        Assert.Throws<ArgumentException>(() => OutboxMessage.ForAccountToken(OutboxMessageKind.PasswordReset, Guid.Empty, payload, Now, Now.AddHours(1)));
        Assert.Throws<ArgumentNullException>(() => OutboxMessage.ForAccountToken(OutboxMessageKind.PasswordReset, user, null!, Now, Now.AddHours(1)));
        Assert.Throws<ArgumentException>(() => OutboxMessage.ForAccountToken(OutboxMessageKind.PasswordReset, user, [], Now, Now.AddHours(1)));
        Assert.Throws<ArgumentException>(() => OutboxMessage.ForAccountToken(
            OutboxMessageKind.PasswordReset, user, new byte[OutboxMessage.MaxProtectedPayloadLength + 1], Now, Now.AddHours(1)));
        Assert.Throws<ArgumentException>(() => OutboxMessage.ForAccountToken(OutboxMessageKind.PasswordReset, user, payload, Now, Now));
        Assert.Throws<ArgumentException>(() => OutboxMessage.ForAccountToken(OutboxMessageKind.PasswordReset, user, payload, Now, Now.AddTicks(-1)));
    }

    [Fact]
    public void ForAccountToken_AcceptsThePayloadSizeLimit()
    {
        var message = OutboxMessage.ForAccountToken(
            OutboxMessageKind.PasswordReset, Guid.NewGuid(), new byte[OutboxMessage.MaxProtectedPayloadLength], Now, Now.AddHours(1));

        Assert.Equal(512, message.ProtectedPayload!.Length);
    }
}
