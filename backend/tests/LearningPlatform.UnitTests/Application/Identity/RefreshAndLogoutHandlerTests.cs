using LearningPlatform.UnitTests.TestSupport;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Authentication.Logout;
using LearningPlatform.Application.Identity.Authentication.Refresh;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;

namespace LearningPlatform.UnitTests.Application.Identity;

public sealed class RefreshAndLogoutHandlerTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid SessionId = Guid.NewGuid();

    // ---- Refresh ----

    [Fact]
    public async Task Refresh_Rotated_ReturnsTheResult_WithoutAuditing()
    {
        var rotated = new SessionRefreshResult(SessionRefreshOutcome.Rotated, UserId, SessionId, SystemRoles.Student, RefreshToken: "new-token", ExpiresAt: DateTimeOffset.UtcNow);
        var (handler, audit, transactions) = Refresh(rotated);

        var result = await handler.HandleAsync("presented");

        Assert.Same(rotated, result.Value);
        Assert.Empty(audit.Events);
        Assert.Equal(1, transactions.Runs);
        Assert.DoesNotContain("new-token", rotated.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Refresh_InProgress_Returns409Code_WithoutAuditing()
    {
        var (handler, audit, _) = Refresh(new SessionRefreshResult(SessionRefreshOutcome.InProgress, UserId, SessionId));

        var result = await handler.HandleAsync("presented");

        Assert.Equal("auth.refresh_in_progress", result.Error!.Code);
        Assert.Empty(audit.Events);
    }

    [Fact]
    public async Task Refresh_Invalid_ReturnsSessionInvalid_WithoutAuditing()
    {
        var (handler, audit, _) = Refresh(new SessionRefreshResult(SessionRefreshOutcome.Invalid));

        Assert.Equal("auth.session_invalid", (await handler.HandleAsync("presented")).Error!.Code);
        Assert.Empty(audit.Events);
    }

    [Theory]
    [InlineData("outside_grace")]
    [InlineData("older_token")]
    public async Task Refresh_ReuseDetected_AuditsInTheSameTransaction_AndReturnsSessionInvalid(string kind)
    {
        var (handler, audit, transactions) = Refresh(new SessionRefreshResult(SessionRefreshOutcome.ReuseDetected, UserId, SessionId, ReuseKind: kind));

        var result = await handler.HandleAsync("presented-secret-value");

        Assert.Equal("auth.session_invalid", result.Error!.Code);
        var auditEvent = Assert.Single(audit.Events);
        Assert.Equal((AuthAuditEvents.RefreshTokenReused, AuditOutcome.Failure, UserId.ToString()), (auditEvent.Action, auditEvent.Outcome, auditEvent.EntityId));
        Assert.Equal(kind, auditEvent.Metadata!["reason"]);
        Assert.Equal(SessionId, auditEvent.Metadata["sessionId"]);
        Assert.True(transactions.AllInside);
        Assert.DoesNotContain("presented-secret-value", AuditRedactor.ToJson(auditEvent.Metadata), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Refresh_WithoutAToken_FailsWithoutATransaction(string? token)
    {
        var (handler, _, transactions) = Refresh(new SessionRefreshResult(SessionRefreshOutcome.Rotated));

        Assert.Equal("auth.session_invalid", (await handler.HandleAsync(token)).Error!.Code);
        Assert.Equal(0, transactions.Runs);
    }

    // ---- Logout ----

    [Fact]
    public async Task Logout_SignedIn_RevokesTheAccessTokenSession_AndTheSameUsersRefreshSession()
    {
        var refreshSession = Guid.NewGuid();
        var sessions = new FakeSessions(new SessionOwner(refreshSession, UserId));
        var (handler, audit) = Logout(sessions, new FakeUser(UserId, SessionId));

        var revoked = await handler.HandleAsync("refresh");

        Assert.Equal(2, revoked);
        // One call with both sessions (S1.8): the store locks them in the database's id order.
        Assert.Equal(new[] { SessionId, refreshSession }.Order(), Assert.Single(sessions.RevokeBatches).Order());
        Assert.Equal(new[] { SessionId, refreshSession }.Order(), sessions.Revoked.Order());
        Assert.All(audit.Events, e => Assert.Equal((AuthAuditEvents.SignedOut, AuditOutcome.Success, UserId), (e.Action, e.Outcome, e.ActorUserId)));
        Assert.Equal(2, audit.Events.Count);
        // One auth.sign_out per session actually ended, each naming its session.
        Assert.Equal(
            new[] { SessionId, refreshSession }.Order(),
            audit.Events.Select(e => (Guid)e.Metadata!["sessionId"]!).Order());
    }

    [Fact]
    public async Task Logout_SignedIn_NeverRevokesAnotherUsersRefreshSession()
    {
        var sessions = new FakeSessions(new SessionOwner(Guid.NewGuid(), Guid.NewGuid()));
        var (handler, audit) = Logout(sessions, new FakeUser(UserId, SessionId));

        Assert.Equal(1, await handler.HandleAsync("someone-elses-refresh-token"));
        Assert.Equal([SessionId], sessions.Revoked);
        Assert.Single(audit.Events);
    }

    [Fact]
    public async Task Logout_Anonymous_RevokesTheRefreshTokensSession()
    {
        var refreshSession = Guid.NewGuid();
        var sessions = new FakeSessions(new SessionOwner(refreshSession, UserId));
        var (handler, audit) = Logout(sessions, new FakeUser(null, null));

        Assert.Equal(1, await handler.HandleAsync("refresh"));
        Assert.Equal([refreshSession], sessions.Revoked);
        Assert.Equal(UserId.ToString(), Assert.Single(audit.Events).EntityId);
    }

    [Fact]
    public async Task Logout_NothingToRevoke_IsNotAnError_AndIsNotAudited()
    {
        var sessions = new FakeSessions(owner: null) { RevokeSucceeds = false };
        var (handler, audit) = Logout(sessions, new FakeUser(UserId, SessionId));

        Assert.Equal(0, await handler.HandleAsync(null));
        Assert.Empty(audit.Events);
    }

    // ---- Domain ----

    [Fact]
    public void Session_Extend_SlidesExpiry_OnlyWhileActive()
    {
        var now = new DateTimeOffset(2026, 11, 5, 10, 0, 0, TimeSpan.Zero);
        var session = new Session(UserId, new byte[TokenHash.Length], now, now.AddDays(14), null, null);

        session.Extend(now.AddDays(15), now.AddDays(1));

        Assert.Equal((now.AddDays(15), now.AddDays(1)), (session.ExpiresAt, session.LastSeenAt));
        Assert.Throws<ArgumentException>(() => session.Extend(now.AddDays(1), now.AddDays(2)));
        session.Revoke(now.AddDays(2), SessionRevocationReasons.Logout);
        Assert.Throws<InvalidOperationException>(() => session.Extend(now.AddDays(20), now.AddDays(3)));
    }

    [Fact]
    public void RefreshToken_IsReplacedOnce()
    {
        var token = new RefreshToken(SessionId, new byte[TokenHash.Length], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(14));

        token.MarkReplacedBy(Guid.NewGuid());

        Assert.Throws<InvalidOperationException>(() => token.MarkReplacedBy(Guid.NewGuid()));
        Assert.Throws<ArgumentException>(() => new RefreshToken(SessionId, new byte[TokenHash.Length], DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddDays(1)).MarkReplacedBy(Guid.Empty));
    }

    [Fact]
    public void RevocationReasons_FitTheColumn()
    {
        foreach (var reason in new[] { SessionRevocationReasons.Logout, SessionRevocationReasons.RefreshTokenReuse, SessionRevocationReasons.SecurityStampChanged, SessionRevocationReasons.AccountInactive })
        {
            Assert.InRange(reason.Length, 1, Session.RevokedReasonMaxLength);
        }
    }

    private static (RefreshSessionHandler, FakeAudit, FakeTransactionRunner) Refresh(SessionRefreshResult outcome)
    {
        var transactions = new FakeTransactionRunner();
        var audit = new FakeAudit(transactions);
        return (new RefreshSessionHandler(transactions, new FakeRefresher(outcome, transactions), audit), audit, transactions);
    }

    private static (LogoutHandler, FakeAudit) Logout(FakeSessions sessions, ICurrentUser user)
    {
        var transactions = new FakeTransactionRunner();
        var audit = new FakeAudit(transactions);
        return (new LogoutHandler(transactions, sessions, user, audit), audit);
    }

    private sealed class FakeRefresher(SessionRefreshResult outcome, FakeTransactionRunner transactions) : ISessionRefreshService
    {
        public Task<SessionRefreshResult> RefreshAsync(string? refreshToken, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            return Task.FromResult(outcome);
        }
    }

    private sealed class FakeAudit(FakeTransactionRunner transactions) : IAuditLog
    {
        public List<AuditEvent> Events { get; } = [];

        public void Record(AuditEvent auditEvent)
        {
            transactions.Stage(() => Events.Add(auditEvent));
        }
    }

    private sealed class FakeUser(Guid? userId, Guid? sessionId) : ICurrentUser
    {
        public Guid? UserId => userId;

        public Guid? SessionId => sessionId;

        public string? Role => userId is null ? null : SystemRoles.Student;

        public bool IsAuthenticated => userId is not null;
    }

    private sealed class FakeSessions(SessionOwner? owner) : ISessionStore
    {
        public List<Guid> Revoked { get; } = [];

        public bool RevokeSucceeds { get; init; } = true;

        public Task<SessionOwner?> FindSessionByRefreshTokenAsync(string? refreshToken, CancellationToken cancellationToken = default) =>
            Task.FromResult(refreshToken is null ? null : owner);

        /// <summary>The batches the handler handed to the store (one call, so the store can lock them in id order).</summary>
        public List<Guid[]> RevokeBatches { get; } = [];

        public Task<IReadOnlyList<SessionOwner>> RevokeManyAsync(IReadOnlyCollection<Guid> sessionIds, string reason, CancellationToken cancellationToken = default)
        {
            Assert.Equal(SessionRevocationReasons.Logout, reason);
            var batch = sessionIds.ToArray();
            RevokeBatches.Add(batch);
            if (!RevokeSucceeds)
            {
                return Task.FromResult<IReadOnlyList<SessionOwner>>([]);
            }

            Revoked.AddRange(batch);
            return Task.FromResult<IReadOnlyList<SessionOwner>>(
                batch.Select(id => new SessionOwner(id, id == owner?.SessionId ? owner.UserId : UserId)).ToList());
        }

        public Task<bool> RevokeAsync(Guid sessionId, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Logout revokes through RevokeManyAsync (S1.8: database lock order).");

        public Task<Guid> CreateAsync(NewSession session, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<string> AddRefreshTokenAsync(Guid sessionId, DateTimeOffset expiresAt, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int> RevokeAllForUserAsync(Guid userId, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> RevokeOwnedAsync(Guid userId, Guid sessionId, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<int> RevokeOthersAsync(Guid userId, Guid keepSessionId, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> LockActiveAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
