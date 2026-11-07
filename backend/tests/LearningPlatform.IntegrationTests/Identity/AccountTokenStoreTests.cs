using System.Buffers.Text;
using System.Security.Cryptography;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Identity.AccountTokens;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Infrastructure;
using LearningPlatform.IntegrationTests.Security;
using Microsoft.Extensions.DependencyInjection;

namespace LearningPlatform.IntegrationTests.Identity;

/// <summary>Own container for the account-token tests.</summary>
public sealed class AccountTokenApiFactory : AuthApiFactory;

/// <summary>
/// S1.4c: <see cref="IAccountTokenStore"/> against a disposable database: hash-only storage, purpose
/// separation, superseding, atomic single use (also concurrently), expiry on the injected clock, and the
/// explicit commit/rollback of <see cref="ITransactionRunner.ExecuteWithOutcomeAsync{TResult}"/>.
/// No endpoint issues tokens yet (S1.4d/e); the tests use the store directly.
/// </summary>
public sealed class AccountTokenStoreTests(AccountTokenApiFactory factory) : IClassFixture<AccountTokenApiFactory>, IDisposable
{
    private readonly TestDatabase _db = new(factory.PostgresConnectionString);

    public void Dispose() => factory.Clock.Reset();

    [Fact]
    public async Task Issue_StoresOnlyTheSha256OfThe256BitValue()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var account = await TestAccounts.CreateAsync(factory);

        var issued = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

        Assert.Equal(43, issued.Value.Length);
        Assert.Equal(32, Base64Url.DecodeFromChars(issued.Value).Length);
        Assert.Equal(0, issued.SupersededCount);
        Assert.Equal(start.AddMinutes(60), issued.ExpiresAt);

        var row = _db.Rows($"SELECT encode(token_hash, 'hex'), purpose, created_at, expires_at, consumed_at IS NULL FROM identity.account_tokens WHERE user_id = '{account.Id}'").Single();
        Assert.Equal(HashHex(issued.Value), row[0]);
        Assert.Equal("PasswordReset", row[1]);
        Assert.Equal(start, DateTimeOffset.Parse(row[2], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(start.AddMinutes(60), DateTimeOffset.Parse(row[3], System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal("True", row[4]);

        // The raw value appears nowhere in the table.
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.account_tokens t WHERE row_to_json(t)::text LIKE '%{issued.Value}%' OR encode(token_hash, 'escape') LIKE '%{issued.Value}%'"));
        Assert.DoesNotContain(issued.Value, issued.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AccountTokenPurpose.PasswordReset, 60 * 60)]
    [InlineData(AccountTokenPurpose.Invitation, 7 * 24 * 60 * 60)]
    [InlineData(AccountTokenPurpose.EmailVerification, 24 * 60 * 60)]
    public async Task Issue_UsesTheApprovedLifetimeOfEachPurpose(AccountTokenPurpose purpose, int lifetimeSeconds)
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var account = await TestAccounts.CreateAsync(factory);

        var issued = await IssueAsync(account.Id, purpose);

        Assert.Equal(start.AddSeconds(lifetimeSeconds), issued.ExpiresAt);
    }

    [Fact]
    public async Task Consume_Once_ReturnsTheUser_AndASecondUseFails()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var issued = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

        Assert.Equal(account.Id, await ConsumeAsync(issued.Value, AccountTokenPurpose.PasswordReset));
        Assert.Null(await ConsumeAsync(issued.Value, AccountTokenPurpose.PasswordReset));
        Assert.Equal("False", _db.Single($"SELECT consumed_at IS NULL FROM identity.account_tokens WHERE user_id = '{account.Id}'"));
    }

    [Theory]
    [InlineData(AccountTokenPurpose.PasswordReset, AccountTokenPurpose.Invitation)]
    [InlineData(AccountTokenPurpose.Invitation, AccountTokenPurpose.PasswordReset)]
    [InlineData(AccountTokenPurpose.Invitation, AccountTokenPurpose.EmailVerification)]
    public async Task Consume_WithAnotherPurpose_FailsAndLeavesTheTokenUsable(AccountTokenPurpose issuedFor, AccountTokenPurpose presentedFor)
    {
        var account = await TestAccounts.CreateAsync(factory);
        var issued = await IssueAsync(account.Id, issuedFor);

        Assert.Null(await ConsumeAsync(issued.Value, presentedFor));
        Assert.Equal(account.Id, await ConsumeAsync(issued.Value, issuedFor));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=")] // padded
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA+")] // base64, not base64url
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAB")] // 43 chars, non-canonical last character
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA")] // well formed, unknown
    public async Task Consume_MalformedOrUnknown_ReturnsNull(string? token)
    {
        Assert.Null(await ConsumeAsync(token, AccountTokenPurpose.PasswordReset));
    }

    [Fact]
    public async Task Consume_UsesTheInjectedClock_ForExpiry()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var account = await TestAccounts.CreateAsync(factory);
        var first = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

        // Exactly at expiry the token no longer works (expires_at > now).
        factory.Clock.FreezeAt(start.AddMinutes(60));
        Assert.Null(await ConsumeAsync(first.Value, AccountTokenPurpose.PasswordReset));

        // One second before expiry it still works.
        factory.Clock.FreezeAt(start);
        var second = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);
        factory.Clock.FreezeAt(start.AddMinutes(60).AddSeconds(-1));
        Assert.Equal(account.Id, await ConsumeAsync(second.Value, AccountTokenPurpose.PasswordReset));
    }

    [Fact]
    public async Task Issue_SupersedesEarlierValidTokensOfTheSamePurposeOnly()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var account = await TestAccounts.CreateAsync(factory);
        var other = await TestAccounts.CreateAsync(factory);
        var firstReset = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);
        var invitation = await IssueAsync(account.Id, AccountTokenPurpose.Invitation);
        var otherUsersReset = await IssueAsync(other.Id, AccountTokenPurpose.PasswordReset);

        factory.Clock.FreezeAt(start.AddMinutes(5));
        var secondReset = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

        Assert.Equal(1, secondReset.SupersededCount);
        Assert.Equal(start.AddMinutes(5), _db.Instant($"SELECT consumed_at FROM identity.account_tokens WHERE encode(token_hash, 'hex') = '{HashHex(firstReset.Value)}'"));
        Assert.Null(await ConsumeAsync(firstReset.Value, AccountTokenPurpose.PasswordReset));
        Assert.Equal(account.Id, await ConsumeAsync(secondReset.Value, AccountTokenPurpose.PasswordReset));
        Assert.Equal(account.Id, await ConsumeAsync(invitation.Value, AccountTokenPurpose.Invitation));
        Assert.Equal(other.Id, await ConsumeAsync(otherUsersReset.Value, AccountTokenPurpose.PasswordReset));
    }

    [Fact]
    public async Task Issue_DoesNotCountExpiredOrConsumedTokensAsSuperseded()
    {
        var start = TestTimeProvider.WholeSecondNow();
        factory.Clock.FreezeAt(start);
        var account = await TestAccounts.CreateAsync(factory);
        var used = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);
        await ConsumeAsync(used.Value, AccountTokenPurpose.PasswordReset);
        await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

        factory.Clock.FreezeAt(start.AddHours(2));
        var fresh = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

        Assert.Equal(0, fresh.SupersededCount);
    }

    [Fact]
    public async Task Consume_Concurrently_ExactlyOneCallerSucceeds()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var issued = await IssueAsync(account.Id, AccountTokenPurpose.Invitation);

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => ConsumeAsync(issued.Value, AccountTokenPurpose.Invitation))));

        Assert.Single(results, id => id == account.Id);
        Assert.Equal(7, results.Count(id => id is null));
    }

    [Fact]
    public async Task Issue_Concurrently_LeavesExactlyOneUsableToken()
    {
        var account = await TestAccounts.CreateAsync(factory);

        var issued = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(() => IssueAsync(account.Id, AccountTokenPurpose.PasswordReset))));

        Assert.Equal("6", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}'"));
        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}' AND consumed_at IS NULL"));
        Assert.Equal(5, issued.Sum(token => token.SupersededCount));
        var usable = 0;
        foreach (var token in issued)
        {
            usable += await ConsumeAsync(token.Value, AccountTokenPurpose.PasswordReset) is null ? 0 : 1;
        }

        Assert.Equal(1, usable);
    }

    [Fact]
    public async Task IssueAndConsume_OutsideATransaction_AreRefused()
    {
        var account = await TestAccounts.CreateAsync(factory);
        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => store.IssueAsync(account.Id, AccountTokenPurpose.PasswordReset));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.ConsumeAsync("AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", AccountTokenPurpose.PasswordReset));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}'"));
    }

    [Fact]
    public async Task Rollback_DiscardsTheTokenAndItsAuditEvent_CommitKeepsBoth()
    {
        var account = await TestAccounts.CreateAsync(factory);

        var discarded = await IssueWithAuditAsync(account.Id, commit: false);

        Assert.Equal("0", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}'"));
        Assert.Equal("0", _db.Single($"SELECT count(*) FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'identity.test_token_issued'"));
        Assert.Null(await ConsumeAsync(discarded.Value, AccountTokenPurpose.PasswordReset));

        var kept = await IssueWithAuditAsync(account.Id, commit: true);

        Assert.Equal("1", _db.Single($"SELECT count(*) FROM identity.account_tokens WHERE user_id = '{account.Id}'"));
        var audit = _db.Single($"SELECT metadata::text FROM audit.audit_logs WHERE entity_id = '{account.Id}' AND action = 'identity.test_token_issued'");
        Assert.DoesNotContain(kept.Value, audit, StringComparison.Ordinal);
        Assert.Equal(account.Id, await ConsumeAsync(kept.Value, AccountTokenPurpose.PasswordReset));
    }

    [Fact]
    public async Task Rollback_AfterConsuming_LeavesTheTokenUsable()
    {
        var account = await TestAccounts.CreateAsync(factory);
        var issued = await IssueAsync(account.Id, AccountTokenPurpose.PasswordReset);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var store = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
            var consumed = await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteWithOutcomeAsync(async ct =>
                TransactionOutcome<Guid?>.Rollback(await store.ConsumeAsync(issued.Value, AccountTokenPurpose.PasswordReset, ct)));
            Assert.Equal(account.Id, consumed);
        }

        Assert.Equal("True", _db.Single($"SELECT consumed_at IS NULL FROM identity.account_tokens WHERE user_id = '{account.Id}'"));
        Assert.Equal(account.Id, await ConsumeAsync(issued.Value, AccountTokenPurpose.PasswordReset));
    }

    [Fact]
    public async Task ExecuteWithOutcome_InsideAnotherTransaction_IsRefused()
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var transactions = scope.ServiceProvider.GetRequiredService<ITransactionRunner>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => transactions.ExecuteAsync(_ =>
            transactions.ExecuteWithOutcomeAsync(_ => Task.FromResult(TransactionOutcome<int>.Commit(1)))));
    }

    private async Task<IssuedAccountToken> IssueAsync(Guid userId, AccountTokenPurpose purpose)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        return await scope.ServiceProvider.GetRequiredService<ITransactionRunner>()
            .ExecuteWithOutcomeAsync(async ct => TransactionOutcome<IssuedAccountToken>.Commit(await store.IssueAsync(userId, purpose, ct)));
    }

    private async Task<Guid?> ConsumeAsync(string? token, AccountTokenPurpose purpose)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        return await scope.ServiceProvider.GetRequiredService<ITransactionRunner>()
            .ExecuteWithOutcomeAsync(async ct => TransactionOutcome<Guid?>.Commit(await store.ConsumeAsync(token, purpose, ct)));
    }

    private async Task<IssuedAccountToken> IssueWithAuditAsync(Guid userId, bool commit)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var store = scope.ServiceProvider.GetRequiredService<IAccountTokenStore>();
        var audit = scope.ServiceProvider.GetRequiredService<IAuditLog>();
        return await scope.ServiceProvider.GetRequiredService<ITransactionRunner>().ExecuteWithOutcomeAsync(async ct =>
        {
            var issued = await store.IssueAsync(userId, AccountTokenPurpose.PasswordReset, ct);
            audit.Record(new AuditEvent("identity.test_token_issued", AuditOutcome.Success)
            {
                EntityType = "user",
                EntityId = userId.ToString(),
                Metadata = new Dictionary<string, object?> { ["superseded"] = issued.SupersededCount },
            });
            return commit ? TransactionOutcome<IssuedAccountToken>.Commit(issued) : TransactionOutcome<IssuedAccountToken>.Rollback(issued);
        });
    }

    private static string HashHex(string token) =>
        Convert.ToHexString(SHA256.HashData(Base64Url.DecodeFromChars(token))).ToLowerInvariant();
}
