using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Notification;
using LearningPlatform.Domain.Notification;

namespace LearningPlatform.UnitTests.Application.Notification;

/// <summary>
/// G1 Email Outbox, S1: the enqueue order (lock the recipient through Identity's <see cref="IAccountRowLock"/>, read the
/// time, protect, cancel the earlier pending email, insert) and the redaction of the token in every record that carries it. Fakes only; the database behaviour is covered by the
/// integration tests.
/// </summary>
public sealed class NotificationOutboxTests
{
    private const string Token = "AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8"; // 43 base64url characters
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Enqueue_LocksTheRecipient_ProtectsTheToken_CancelsTheEarlierPending_ThenInserts()
    {
        var calls = new List<string>();
        var repository = new FakeRepository(calls);
        var protector = new FakeProtector(calls);
        var outbox = new NotificationOutbox(new FakeAccountLock(calls, recipientExists: true), repository, protector, new FixedTime(Now));
        var user = Guid.NewGuid();

        await outbox.EnqueueAccountTokenEmailAsync(new AccountTokenEmail(OutboxMessageKind.PasswordReset, user, Token, Now.AddHours(1)));

        Assert.Equal(["lock", "protect", "cancel", "add"], calls);
        Assert.Equal((OutboxMessageKind.PasswordReset, user, Token, Now.AddHours(1)), protector.Protected);
        var added = Assert.Single(repository.Added);
        Assert.Equal((OutboxMessageKind.PasswordReset, user, OutboxMessageStatus.Pending), (added.Kind, added.RecipientUserId, added.Status));
        Assert.Same(FakeProtector.Payload, added.ProtectedPayload);
        Assert.Equal((Now, Now.AddHours(1), Now), (added.CreatedAt, added.ExpiresAt, added.NextAttemptAt));
        Assert.Equal((user, OutboxMessageKind.PasswordReset, Now), repository.Cancelled);
    }

    [Fact]
    public async Task Enqueue_ForAnUnknownRecipient_Throws_AndNeitherProtectsNorWrites()
    {
        var calls = new List<string>();
        var outbox = new NotificationOutbox(
            new FakeAccountLock(calls, recipientExists: false), new FakeRepository(calls), new FakeProtector(calls), new FixedTime(Now));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            outbox.EnqueueAccountTokenEmailAsync(new AccountTokenEmail(OutboxMessageKind.Invitation, Guid.NewGuid(), Token, Now.AddDays(7))));

        Assert.Equal(["lock"], calls);
    }

    /// <summary>
    /// Review M1: the time is read only once the lock is held. A request that waited for the lock uses a time from after
    /// the wait (here the clock moves on while the lock is taken), never the time it started with.
    /// </summary>
    [Fact]
    public async Task Enqueue_ReadsTheTimeOnlyAfterTheRecipientIsLocked()
    {
        var calls = new List<string>();
        var clock = new FixedTime(Now);
        var later = Now.AddMinutes(5);
        var repository = new FakeRepository(calls);
        var accounts = new FakeAccountLock(calls, recipientExists: true, onLock: () => clock.Set(later));
        var outbox = new NotificationOutbox(accounts, repository, new FakeProtector(calls), clock);
        var user = Guid.NewGuid();

        await outbox.EnqueueAccountTokenEmailAsync(new AccountTokenEmail(OutboxMessageKind.PasswordReset, user, Token, Now.AddHours(1)));

        var added = Assert.Single(repository.Added);
        Assert.Equal((later, later, later), (added.CreatedAt, added.StatusChangedAt, added.NextAttemptAt));
        Assert.Equal((user, OutboxMessageKind.PasswordReset, later), repository.Cancelled);
    }

    [Fact]
    public void TheToken_NeverAppearsInToString()
    {
        var email = new AccountTokenEmail(OutboxMessageKind.Invitation, Guid.NewGuid(), Token, Now.AddDays(7));
        var valid = new TokenPayloadResult.Valid(Token);

        Assert.DoesNotContain(Token, email.ToString(), StringComparison.Ordinal);
        Assert.Contains("[redacted]", email.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(Token, valid.ToString(), StringComparison.Ordinal);
        Assert.Equal(Token, valid.Token);
        Assert.NotEqual(TokenPayloadResult.Expired, TokenPayloadResult.Invalid);
    }

    [Fact]
    public void FailureOutcomes_AreDistinctSingletons_WithoutAnyDetail()
    {
        TokenPayloadResult[] failures =
        [
            TokenPayloadResult.Expired,
            TokenPayloadResult.Invalid,
            TokenPayloadResult.KeyRingUnavailable,
            TokenPayloadResult.KeyUnavailable,
        ];

        Assert.Equal(failures.Length, failures.Distinct().Count());
        Assert.Same(TokenPayloadResult.KeyUnavailable, TokenPayloadResult.KeyUnavailable);
        Assert.Same(TokenPayloadResult.KeyRingUnavailable, TokenPayloadResult.KeyRingUnavailable);
        Assert.All(failures, failure =>
        {
            Assert.IsNotType<TokenPayloadResult.Valid>(failure);
            Assert.Matches(@"^\w+ \{ \}$", failure.ToString());
        });
    }

    private sealed class FakeAccountLock(List<string> calls, bool recipientExists, Action? onLock = null) : IAccountRowLock
    {
        public Task<bool> LockExistingAccountAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            calls.Add("lock");
            onLock?.Invoke();
            return Task.FromResult(recipientExists);
        }
    }

    private sealed class FakeRepository(List<string> calls) : IOutboxMessageRepository
    {
        public List<OutboxMessage> Added { get; } = [];

        public (Guid, OutboxMessageKind, DateTimeOffset)? Cancelled { get; private set; }

        public Task<int> CancelPendingAsync(Guid recipientUserId, OutboxMessageKind kind, DateTimeOffset at, CancellationToken cancellationToken = default)
        {
            calls.Add("cancel");
            Cancelled = (recipientUserId, kind, at);
            return Task.FromResult(1);
        }

        public Task AddAsync(OutboxMessage message, CancellationToken cancellationToken = default)
        {
            calls.Add("add");
            Added.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class FakeProtector(List<string> calls) : IAccountTokenPayloadProtector
    {
        public static readonly byte[] Payload = [9, 8, 7];

        public (OutboxMessageKind, Guid, string, DateTimeOffset)? Protected { get; private set; }

        public byte[] Protect(OutboxMessageKind kind, Guid recipientUserId, string token, DateTimeOffset notAfter)
        {
            calls.Add("protect");
            Protected = (kind, recipientUserId, token, notAfter);
            return Payload;
        }

        public TokenPayloadResult Unprotect(OutboxMessageKind kind, Guid expectedRecipientUserId, byte[] payload) =>
            throw new NotSupportedException();
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        private DateTimeOffset _now = now;

        public void Set(DateTimeOffset value) => _now = value;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
