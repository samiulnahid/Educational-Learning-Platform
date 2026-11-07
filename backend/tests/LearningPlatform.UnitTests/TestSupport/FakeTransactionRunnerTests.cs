using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.TestSupport;

/// <summary>
/// The unit-test transaction fake honors commit and rollback exactly like the real <c>TransactionRunner</c>
/// (S1.4c review fix): a rolled-back token and its audit event leave nothing behind.
/// </summary>
public sealed class FakeTransactionRunnerTests
{
    private static readonly Guid UserId = Guid.Parse("0b6f5c55-6f0e-4e42-9a51-1c2f2b0c7a11");

    [Fact]
    public async Task ExecuteWithOutcome_Commit_PersistsTheTokenAndItsAuditEvent()
    {
        var (transactions, tokens, audit) = Create();

        var issued = await transactions.ExecuteWithOutcomeAsync(async ct =>
            TransactionOutcome<IssuedAccountToken>.Commit(await IssueWithAuditAsync(tokens, audit, ct)));

        Assert.Equal(issued.Value, Assert.Single(tokens.Stored).Value);
        Assert.Equal("identity.test_token_issued", Assert.Single(audit.Events).Action);
        Assert.Equal((1, 1, 0), (transactions.Runs, transactions.Commits, transactions.Rollbacks));
        Assert.True(transactions.AllInside);
    }

    [Fact]
    public async Task ExecuteWithOutcome_Rollback_DiscardsTheTokenAndItsAuditEvent()
    {
        var (transactions, tokens, audit) = Create();

        var issued = await transactions.ExecuteWithOutcomeAsync(async ct =>
            TransactionOutcome<IssuedAccountToken>.Rollback(await IssueWithAuditAsync(tokens, audit, ct)));

        Assert.NotNull(issued); // the value still comes back to the caller
        Assert.Empty(tokens.Stored);
        Assert.Empty(audit.Events);
        Assert.Equal((1, 0, 1), (transactions.Runs, transactions.Commits, transactions.Rollbacks));
        Assert.False(transactions.Active);
    }

    [Fact]
    public async Task ExecuteWithOutcome_Exception_DiscardsEverything()
    {
        var (transactions, tokens, audit) = Create();

        await Assert.ThrowsAsync<TimeoutException>(() => transactions.ExecuteWithOutcomeAsync<int>(async ct =>
        {
            await IssueWithAuditAsync(tokens, audit, ct);
            throw new TimeoutException();
        }));

        Assert.Empty(tokens.Stored);
        Assert.Empty(audit.Events);
        Assert.Equal((0, 1), (transactions.Commits, transactions.Rollbacks));
    }

    [Fact]
    public async Task ExecuteWithOutcome_RollbackThenCommit_KeepsOnlyTheCommittedWork()
    {
        var (transactions, tokens, audit) = Create();

        await transactions.ExecuteWithOutcomeAsync(async ct =>
            TransactionOutcome<IssuedAccountToken>.Rollback(await IssueWithAuditAsync(tokens, audit, ct)));
        var kept = await transactions.ExecuteWithOutcomeAsync(async ct =>
            TransactionOutcome<IssuedAccountToken>.Commit(await IssueWithAuditAsync(tokens, audit, ct)));

        Assert.Equal(kept.Value, Assert.Single(tokens.Stored).Value);
        Assert.Single(audit.Events);
    }

    [Fact]
    public async Task ExecuteWithOutcome_InsideAnotherTransaction_IsRefused()
    {
        var transactions = new FakeTransactionRunner();

        await Assert.ThrowsAsync<InvalidOperationException>(() => transactions.ExecuteAsync(_ =>
            transactions.ExecuteWithOutcomeAsync(_ => Task.FromResult(TransactionOutcome<int>.Commit(1)))));
        Assert.Equal((1, 0, 1), (transactions.Runs, transactions.Commits, transactions.Rollbacks));
    }

    [Fact]
    public async Task Execute_Success_Commits_AndAnException_Discards()
    {
        var (transactions, _, audit) = Create();

        await transactions.ExecuteAsync(_ =>
        {
            audit.Record(new AuditEvent("identity.kept", AuditOutcome.Success));
            return Task.CompletedTask;
        });
        await Assert.ThrowsAsync<InvalidOperationException>(() => transactions.ExecuteAsync(_ =>
        {
            audit.Record(new AuditEvent("identity.discarded", AuditOutcome.Success));
            throw new InvalidOperationException();
        }));

        Assert.Equal("identity.kept", Assert.Single(audit.Events).Action);
        Assert.Equal((2, 1, 1), (transactions.Runs, transactions.Commits, transactions.Rollbacks));
    }

    [Fact]
    public async Task Execute_Nested_JoinsTheOuterTransaction()
    {
        var (transactions, _, audit) = Create();

        await transactions.ExecuteAsync(async _ =>
        {
            await transactions.ExecuteAsync(_ =>
            {
                audit.Record(new AuditEvent("identity.inner", AuditOutcome.Success));
                Assert.Empty(audit.Events); // not visible before the outer commit
                return Task.CompletedTask;
            });
            Assert.Empty(audit.Events);
        });

        Assert.Single(audit.Events);
        Assert.Equal((1, 1), (transactions.Runs, transactions.Commits));
    }

    [Fact]
    public void Stage_OutsideATransaction_IsNeverSaved_AndIsReported()
    {
        var (transactions, _, audit) = Create();

        audit.Record(new AuditEvent("identity.outside", AuditOutcome.Success));

        Assert.Empty(audit.Events);
        Assert.False(transactions.AllInside);
    }

    private static (FakeTransactionRunner Transactions, StagedTokenStore Tokens, StagedAuditLog Audit) Create()
    {
        var transactions = new FakeTransactionRunner();
        return (transactions, new StagedTokenStore(transactions), new StagedAuditLog(transactions));
    }

    private static async Task<IssuedAccountToken> IssueWithAuditAsync(StagedTokenStore tokens, StagedAuditLog audit, CancellationToken cancellationToken)
    {
        var issued = await tokens.IssueAsync(UserId, AccountTokenPurpose.PasswordReset, cancellationToken);
        audit.Record(new AuditEvent("identity.test_token_issued", AuditOutcome.Success) { EntityId = UserId.ToString() });
        return issued;
    }

    /// <summary>A token store whose writes go through the fake transaction.</summary>
    private sealed class StagedTokenStore(FakeTransactionRunner transactions) : IAccountTokenStore
    {
        public List<IssuedAccountToken> Stored { get; } = [];

        public Task<IssuedAccountToken> IssueAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken = default)
        {
            var issued = new IssuedAccountToken(Guid.NewGuid().ToString("N"), DateTimeOffset.UnixEpoch.AddHours(1), 0);
            transactions.Stage(() => Stored.Add(issued));
            return Task.FromResult(issued);
        }

        public Task<Guid?> ConsumeAsync(string? token, AccountTokenPurpose purpose, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> SupersedeAllAsync(Guid userId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> SupersedeAsync(Guid userId, AccountTokenPurpose purpose, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class StagedAuditLog(FakeTransactionRunner transactions) : IAuditLog
    {
        public List<AuditEvent> Events { get; } = [];

        public void Record(AuditEvent auditEvent) => transactions.Stage(() => Events.Add(auditEvent));
    }
}
