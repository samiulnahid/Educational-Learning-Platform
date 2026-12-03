using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Application.Notification;
using LearningPlatform.Application.Notification.Dispatch;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Domain.Notification;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace LearningPlatform.IntegrationTests.Notification;

/// <summary>Own disposable database for the dispatcher's concurrency tests.</summary>
public sealed class OutboxDispatcherConcurrencyApiFactory : OutboxDispatcherApiFactory;

/// <summary>
/// G1 S2: the races of the final design assessment, with real parallel database connections (each actor in its own DI
/// scope, so its own connection and transaction) and deterministic barriers: a transaction is held open with a
/// <see cref="TaskCompletionSource"/>, and the other side's lock wait is observed in <c>pg_stat_activity</c>, never by
/// timing. Under PostgreSQL's READ COMMITTED, the newest token's message always survives and a stale worker never changes
/// a message after another actor has.
/// </summary>
public sealed class OutboxDispatcherConcurrencyTests : IClassFixture<OutboxDispatcherConcurrencyApiFactory>
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);
    private readonly OutboxDispatcherConcurrencyApiFactory _factory;
    private readonly TestDatabase _db;

    public OutboxDispatcherConcurrencyTests(OutboxDispatcherConcurrencyApiFactory factory)
    {
        _factory = factory;
        _db = new TestDatabase(factory.PostgresConnectionString);
        _db.Execute("DELETE FROM notification.outbox_messages");
    }

    /// <summary>Enqueue against a release, release first: the enqueue waits for the release, then cancels the released message.</summary>
    [Fact]
    public async Task EnqueueVersusRelease_ReleaseFirst_TheNewMessageWins()
    {
        var user = await NewUserAsync();
        var (old, _) = await IssueAndEnqueueAsync(user);
        var workerA = await ClaimAsync();
        var hold = Barrier();
        var released = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var release = Task.Run(() => InTransactionAsync(async (repository, ct) =>
        {
            released.SetResult(await repository.ReleaseAsync(workerA.Claim, giveBackAttempt: false, Now().AddMinutes(1), Now(), ct));
            await hold.Task.WaitAsync(Wait, ct);
            return true;
        }));
        Assert.True(await released.Task.WaitAsync(Wait));

        var enqueue = IssueAndEnqueueAsync(user);
        await LockWaiterAsync("notification.outbox_messages");
        Assert.False(enqueue.IsCompleted);

        hold.SetResult();
        await release.WaitAsync(Wait);
        var (newest, _) = await enqueue.WaitAsync(Wait);

        Assert.Equal("Cancelled|true|<null>|<null>", RowState(old));
        Assert.Equal("Pending|false|<null>|<null>", RowState(newest));
    }

    /// <summary>Enqueue against a release, enqueue first: the release waits, then matches nothing (its claim was cancelled).</summary>
    [Fact]
    public async Task EnqueueVersusRelease_EnqueueFirst_TheStaleReleaseChangesNothing()
    {
        var user = await NewUserAsync();
        var (old, _) = await IssueAndEnqueueAsync(user);
        var workerA = await ClaimAsync();
        var hold = Barrier();
        var enqueued = Barrier();

        var enqueue = Task.Run(async () =>
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(async ct =>
            {
                await IssueAndEnqueueInScopeAsync(scope.ServiceProvider, user, ct);
                enqueued.SetResult();
                await hold.Task.WaitAsync(Wait, ct);
            });
        });
        await enqueued.Task.WaitAsync(Wait);

        var release = InTransactionAsync((repository, ct) => repository.ReleaseAsync(workerA.Claim, giveBackAttempt: true, null, Now(), ct));
        await LockWaiterAsync("notification.outbox_messages");
        Assert.False(release.IsCompleted);

        hold.SetResult();
        await enqueue.WaitAsync(Wait);

        Assert.False(await release.WaitAsync(Wait));
        Assert.Equal("Cancelled|true|<null>|<null>", RowState(old));
        Assert.Equal("1", _db.Single(
            $"SELECT count(*) FROM notification.outbox_messages WHERE recipient_user_id = '{user}' AND status = 'Pending' AND protected_payload IS NOT NULL"));
    }

    /// <summary>
    /// The F-1 regression: old message O is claimed by A; a newer token's message N is enqueued and claimed by B; A's and
    /// B's provider calls both fail. With the brief's earlier rule, B's release would have cancelled N and kept O. Now
    /// the enqueue already cancelled O, A's release is fenced, and N alone is retried.
    /// </summary>
    [Fact]
    public async Task F1_BothClaimsFail_TheNewestMessageIsKept_AndTheOldOneStaysCancelled()
    {
        var user = await NewUserAsync();
        var (old, _) = await IssueAndEnqueueAsync(user);
        var workerA = await ClaimAsync();
        var (newest, _) = await IssueAndEnqueueAsync(user);
        var workerB = await ClaimAsync();
        Assert.Equal(newest, workerB.Claim.MessageId);

        // A and B release in parallel (their provider calls failed).
        var gate = Barrier();
        var releaseA = Task.Run(async () =>
        {
            await gate.Task;
            return await InTransactionAsync((repository, ct) => repository.ReleaseAsync(workerA.Claim, false, Now().AddMinutes(1), Now(), ct));
        });
        var releaseB = Task.Run(async () =>
        {
            await gate.Task;
            return await InTransactionAsync((repository, ct) => repository.ReleaseAsync(workerB.Claim, false, Now().AddMinutes(1), Now(), ct));
        });
        gate.SetResult();

        Assert.Equal(new[] { false, true }, await Task.WhenAll(releaseA, releaseB).WaitAsync(Wait));
        Assert.Equal("Cancelled|true|<null>|<null>", RowState(old));
        Assert.Equal("Pending|false|<null>|<null>", RowState(newest));
        Assert.False(await InTransactionAsync((repository, ct) => repository.MarkSentAsync(workerA.Claim, Now(), ct)));
    }

    /// <summary>A takeover against an enqueue: the enqueue waits for the takeover, then cancels the taken-over claim.</summary>
    [Fact]
    public async Task TakeoverVersusEnqueue_TheEnqueueCancelsTheTakenOverClaim()
    {
        var user = await NewUserAsync();
        var (old, _) = await IssueAndEnqueueAsync(user);
        var workerA = await ClaimAsync();
        ExpireLease(old);
        var hold = Barrier();
        var tookOver = new TaskCompletionSource<ClaimedOutboxMessage>(TaskCreationOptions.RunContinuationsAsynchronously);

        var takeover = Task.Run(() => InTransactionAsync(async (repository, ct) =>
        {
            tookOver.SetResult((await repository.ClaimNextAsync(Now(), OutboxDispatchSettings.Default.Lease, OutboxDispatchSettings.MaxAttempts, [], ct))!);
            await hold.Task.WaitAsync(Wait, ct);
            return true;
        }));
        var workerB = await tookOver.Task.WaitAsync(Wait);
        Assert.Equal(old, workerB.Claim.MessageId);

        var enqueue = IssueAndEnqueueAsync(user);
        await LockWaiterAsync("notification.outbox_messages");
        hold.SetResult();
        await takeover.WaitAsync(Wait);
        var (newest, _) = await enqueue.WaitAsync(Wait);

        Assert.Equal("Cancelled|true|<null>|<null>", RowState(old));
        Assert.Equal("Pending|false|<null>|<null>", RowState(newest));
        Assert.False(await InTransactionAsync((repository, ct) => repository.MarkSentAsync(workerB.Claim, Now(), ct)));
        Assert.False(await InTransactionAsync((repository, ct) => repository.MarkSentAsync(workerA.Claim, Now(), ct)));
    }

    /// <summary>The sweep against an enqueue: the enqueue waits for the sweep, then finds the message expired and inserts its own.</summary>
    [Fact]
    public async Task SweepVersusEnqueue_TheExpiredMessageStaysExpired_AndTheNewOneIsInserted()
    {
        var user = await NewUserAsync();
        var (old, _) = await IssueAndEnqueueAsync(user);
        MakeExpired(old);
        var hold = Barrier();
        var swept = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);

        var sweep = Task.Run(() => InTransactionAsync(async (repository, ct) =>
        {
            swept.SetResult(await repository.ExpireDueAsync(Now(), 100, ct));
            await hold.Task.WaitAsync(Wait, ct);
            return true;
        }));
        Assert.Equal(1, await swept.Task.WaitAsync(Wait));

        var enqueue = IssueAndEnqueueAsync(user);
        await LockWaiterAsync("notification.outbox_messages");
        hold.SetResult();
        await sweep.WaitAsync(Wait);
        var (newest, _) = await enqueue.WaitAsync(Wait);

        Assert.Equal("Expired|true|<null>|<null>", RowState(old));
        Assert.Equal("Pending|false|<null>|<null>", RowState(newest));
    }

    /// <summary>
    /// The sweep against a live completion: a worker is recording Sent (row locked) on a message whose lease and expiry
    /// have both passed. The sweep skips the locked row without waiting, the completion commits, and the message is Sent.
    /// </summary>
    [Fact]
    public async Task SweepVersusCompletion_TheSweepSkipsTheLockedRow_AndTheCompletionWins()
    {
        var user = await NewUserAsync();
        var (id, _) = await IssueAndEnqueueAsync(user);
        var worker = await ClaimAsync();
        MakeExpired(id);
        ExpireLease(id);
        var hold = Barrier();
        var marked = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var completion = Task.Run(() => InTransactionAsync(async (repository, ct) =>
        {
            marked.SetResult(await repository.MarkSentAsync(worker.Claim, Now(), ct));
            await hold.Task.WaitAsync(Wait, ct);
            return true;
        }));
        Assert.True(await marked.Task.WaitAsync(Wait));

        Assert.Equal(0, await InTransactionAsync((repository, ct) => repository.ExpireDueAsync(Now(), 100, ct)).WaitAsync(Wait));
        hold.SetResult();
        await completion.WaitAsync(Wait);

        Assert.Equal("Sent|true|<null>|<null>", RowState(id));
        Assert.Equal(0, await InTransactionAsync((repository, ct) => repository.ExpireDueAsync(Now(), 100, ct)));
    }

    /// <summary>A row locked by another transaction is skipped by the claim, which takes the next one without waiting.</summary>
    [Fact]
    public async Task AClaim_SkipsALockedRow_WithoutWaiting()
    {
        var (first, _) = await IssueAndEnqueueAsync(await NewUserAsync());
        var (second, _) = await IssueAndEnqueueAsync(await NewUserAsync());

        await using var connection = new NpgsqlConnection(_factory.PostgresConnectionString);
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using (var command = new NpgsqlCommand("SELECT id FROM notification.outbox_messages WHERE id = @id FOR UPDATE", connection, transaction))
        {
            command.Parameters.AddWithValue("id", first);
            await command.ExecuteScalarAsync();
        }

        var claimed = await ClaimAsync().WaitAsync(Wait);
        var none = await ClaimOrNullAsync().WaitAsync(Wait);

        Assert.Equal(second, claimed.Claim.MessageId);
        Assert.Null(none);
        await transaction.RollbackAsync();
        Assert.Equal(first, (await ClaimAsync()).Claim.MessageId);
    }

    /// <summary>Two dispatchers claiming in parallel never claim the same message, and together claim every one.</summary>
    [Fact]
    public async Task TwoParallelClaimers_NeverClaimTheSameMessage()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 8; i++)
        {
            ids.Add((await IssueAndEnqueueAsync(await NewUserAsync())).Id);
        }

        var gate = Barrier();
        async Task<List<Guid>> ClaimAllAsync()
        {
            await gate.Task;
            var mine = new List<Guid>();
            while (await ClaimOrNullAsync() is { } claimed)
            {
                mine.Add(claimed.Claim.MessageId);
            }

            return mine;
        }

        var a = Task.Run(ClaimAllAsync);
        var b = Task.Run(ClaimAllAsync);
        gate.SetResult();
        var results = await Task.WhenAll(a, b).WaitAsync(Wait);

        Assert.Empty(results[0].Intersect(results[1]));
        Assert.Equal(ids.Order(), results[0].Concat(results[1]).Order());
        Assert.Equal("8", _db.Single("SELECT count(*) FROM notification.outbox_messages WHERE status = 'Claimed' AND attempts = 1"));
    }

    // ------------------------------------------------------------ helpers

    private static TaskCompletionSource Barrier() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private DateTimeOffset Now() => _factory.Clock.GetUtcNow();

    private async Task<Guid> NewUserAsync() => (await TestAccounts.CreateAsync(_factory)).Id;

    private Task LockWaiterAsync(string fragment) =>
        new AcademicTestClient(_factory, _factory.PostgresConnectionString).WaitForLockWaiterAsync(fragment, Wait);

    private async Task<T> InTransactionAsync<T>(Func<IOutboxDispatchRepository, CancellationToken, Task<T>> operation)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IOutboxDispatchRepository>();
        return await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(ct => operation(repository, ct));
    }

    private async Task<ClaimedOutboxMessage> ClaimAsync() => Assert.IsType<ClaimedOutboxMessage>(await ClaimOrNullAsync());

    private Task<ClaimedOutboxMessage?> ClaimOrNullAsync() =>
        InTransactionAsync((repository, ct) => repository.ClaimNextAsync(Now(), OutboxDispatchSettings.Default.Lease, OutboxDispatchSettings.MaxAttempts, [], ct));

    private async Task<(Guid Id, string Token)> IssueAndEnqueueAsync(Guid userId)
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var token = await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteAsync(
            ct => IssueAndEnqueueInScopeAsync(scope.ServiceProvider, userId, ct));
        var id = Guid.Parse(_db.Single(
            $"SELECT id::text FROM notification.outbox_messages WHERE recipient_user_id = '{userId}' AND status = 'Pending' ORDER BY created_at DESC, id DESC LIMIT 1"));
        return (id, token);
    }

    private static async Task<string> IssueAndEnqueueInScopeAsync(IServiceProvider services, Guid userId, CancellationToken ct)
    {
        var issued = await services.GetRequiredService<IAccountTokenStore>().IssueAsync(userId, AccountTokenPurpose.PasswordReset, ct);
        await services.GetRequiredService<INotificationOutbox>().EnqueueAccountTokenEmailAsync(
            new AccountTokenEmail(OutboxMessageKind.PasswordReset, userId, issued.Value, issued.ExpiresAt), ct);
        return issued.Value;
    }

    private void ExpireLease(Guid id) => _db.Execute(
        $"UPDATE notification.outbox_messages SET lease_until = clock_timestamp() - interval '1 second' WHERE id = '{id}' AND status = 'Claimed'");

    /// <summary>Moves a message's whole life two hours into the past, so it expired an hour ago.</summary>
    private void MakeExpired(Guid id) => _db.Execute(
        "UPDATE notification.outbox_messages SET created_at = now() - interval '2 hours', status_changed_at = now() - interval '2 hours', " +
        $"next_attempt_at = now() - interval '2 hours', expires_at = now() - interval '1 hour' WHERE id = '{id}'");

    /// <summary>status | payload purged | lease | claim id.</summary>
    private string RowState(Guid id) => string.Join('|', Assert.Single(_db.Rows(
        "SELECT status, (protected_payload IS NULL)::text, CASE WHEN lease_until IS NULL THEN '<null>' ELSE 'set' END, " +
        $"CASE WHEN claim_id IS NULL THEN '<null>' ELSE 'set' END FROM notification.outbox_messages WHERE id = '{id}'")));
}
