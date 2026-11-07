using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Me.Sessions;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;
using LearningPlatform.UnitTests.TestSupport;

namespace LearningPlatform.UnitTests.Application.Identity;

/// <summary>S1.6a: the session self-service handlers (list, revoke one, revoke others) with commit/rollback-faithful fakes.</summary>
public sealed class MySessionsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid UserId = Guid.Parse("11111111-0000-4000-8000-000000000001");
    private static readonly Guid CurrentSession = Guid.Parse("22222222-0000-4000-8000-000000000002");
    private static readonly Guid OtherSession = Guid.Parse("33333333-0000-4000-8000-000000000003");

    // ---- List -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task List_NotSignedIn_IsUnauthenticated()
    {
        var result = await new ListMySessionsHandler(new FakeQueries(), new Caller(null, null), new FixedTime()).HandleAsync();

        Assert.Equal(ErrorCodes.Unauthenticated, result.Error!.Code);
    }

    [Fact]
    public async Task List_KeepsTheQueryOrder_MarksTheCurrentSession_AndAsksForTheCallersSessionsNow()
    {
        var queries = new FakeQueries
        {
            Sessions =
            [
                new ActiveSession(OtherSession, Now.AddDays(-2), Now.AddMinutes(-1), Now.AddDays(12), "203.0.113.9", "Firefox"),
                new ActiveSession(CurrentSession, Now.AddDays(-1), Now.AddMinutes(-5), Now.AddDays(13), "198.51.100.4", "Chrome"),
            ],
        };

        var result = await new ListMySessionsHandler(queries, new Caller(UserId, CurrentSession), new FixedTime()).HandleAsync();

        Assert.Equal(
            [
                new SessionResponse(OtherSession, Now.AddDays(-2), Now.AddMinutes(-1), Now.AddDays(12), "203.0.113.9", "Firefox", false),
                new SessionResponse(CurrentSession, Now.AddDays(-1), Now.AddMinutes(-5), Now.AddDays(13), "198.51.100.4", "Chrome", true),
            ],
            result.Value);
        Assert.Equal((UserId, Now), (queries.AskedFor, queries.AskedAt));
    }

    // ---- Revoke one -------------------------------------------------------------------------------------------

    [Fact]
    public async Task RevokeOne_NotSignedIn_IsUnauthenticated_WithoutATransaction()
    {
        var f = new Fixture(revokeSucceeds: true) { Caller = new Caller(null, null) };

        var result = await f.RevokeOne().HandleAsync(OtherSession);

        Assert.Equal(ErrorCodes.Unauthenticated, result.Error!.Code);
        Assert.Equal(0, f.Transactions.Runs);
    }

    [Fact]
    public async Task RevokeOne_NotOwnedUnknownOrInactive_IsNotFound_AndChangesNothing()
    {
        var f = new Fixture(revokeSucceeds: false);

        var result = await f.RevokeOne().HandleAsync(OtherSession);

        Assert.Equal((AuthErrorCodes.SessionNotFound, ErrorType.NotFound), (result.Error!.Code, result.Error.Type));
        Assert.Equal((UserId, OtherSession, SessionRevocationReasons.RevokedByUser), Assert.Single(f.Sessions.OwnedAttempts));
        Assert.Empty(f.Sessions.Revoked);
        Assert.Empty(f.Audit.Events);
        Assert.Equal((0, 1), (f.Transactions.Commits, f.Transactions.Rollbacks));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RevokeOne_OwnSession_RevokesIt_AuditsAtomically_AndReportsWhetherItWasTheCurrentOne(bool current)
    {
        var f = new Fixture(revokeSucceeds: true);
        var target = current ? CurrentSession : OtherSession;

        var result = await f.RevokeOne().HandleAsync(target);

        Assert.Equal(current, result.Value);
        Assert.Equal(target, Assert.Single(f.Sessions.Revoked));
        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal((AuthAuditEvents.SessionRevoked, AuditOutcome.Success, "user", UserId.ToString()), (audit.Action, audit.Outcome, audit.EntityType, audit.EntityId));
        Assert.Equal((target, current), ((Guid)audit.Metadata!["sessionId"]!, (bool)audit.Metadata["current"]!));
        Assert.Equal((1, 0), (f.Transactions.Commits, f.Transactions.Rollbacks));
        Assert.True(f.Transactions.AllInside);
    }

    // ---- Revoke others ----------------------------------------------------------------------------------------

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task RevokeOthers_KeepsTheCurrentSession_ReturnsTheCount_AndAuditsIt(int others)
    {
        var f = new Fixture(revokeSucceeds: true) { OthersToRevoke = others };

        var result = await f.RevokeOthers().HandleAsync();

        Assert.Equal(new RevokedSessionsResponse(others), result.Value);
        Assert.Equal((UserId, CurrentSession, SessionRevocationReasons.RevokedByUser), Assert.Single(f.Sessions.OthersCalls));
        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal((AuthAuditEvents.OtherSessionsRevoked, UserId.ToString()), (audit.Action, audit.EntityId));
        Assert.Equal((CurrentSession, others), ((Guid)audit.Metadata!["keptSessionId"]!, (int)audit.Metadata["revokedSessions"]!));
        Assert.Equal(1, f.Transactions.Commits);
    }

    [Fact]
    public async Task RevokeOthers_AFailure_RollsBackTheAudit()
    {
        var f = new Fixture(revokeSucceeds: true);
        f.Sessions.OthersFailure = new TimeoutException();

        await Assert.ThrowsAsync<TimeoutException>(() => f.RevokeOthers().HandleAsync());

        Assert.Empty(f.Audit.Events);
        Assert.Equal((0, 1), (f.Transactions.Commits, f.Transactions.Rollbacks));
    }

    [Fact]
    public async Task RevokeOthers_NotSignedIn_IsUnauthenticated()
    {
        var f = new Fixture(revokeSucceeds: true) { Caller = new Caller(UserId, null) };

        Assert.Equal(ErrorCodes.Unauthenticated, (await f.RevokeOthers().HandleAsync()).Error!.Code);
        Assert.Equal(0, f.Transactions.Runs);
    }

    // ---- Fakes ------------------------------------------------------------------------------------------------

    private sealed class Fixture(bool revokeSucceeds)
    {
        private FakeSessions? _sessions;
        private FakeAudit? _audit;

        public FakeTransactionRunner Transactions { get; } = new();

        public Caller Caller { get; init; } = new(UserId, CurrentSession);

        public int OthersToRevoke { get; init; } = 2;

        public FakeSessions Sessions => _sessions ??= new FakeSessions(Transactions, revokeSucceeds, OthersToRevoke);

        public FakeAudit Audit => _audit ??= new FakeAudit(Transactions);

        public RevokeMySessionHandler RevokeOne() => new(Transactions, Sessions, Audit, Caller);

        public RevokeOtherSessionsHandler RevokeOthers() => new(Transactions, Sessions, Audit, Caller);
    }

    private sealed class FakeSessions(FakeTransactionRunner transactions, bool revokeSucceeds, int others) : ISessionStore
    {
        public List<(Guid UserId, Guid SessionId, string Reason)> OwnedAttempts { get; } = [];

        public List<Guid> Revoked { get; } = [];

        public List<(Guid UserId, Guid Keep, string Reason)> OthersCalls { get; } = [];

        public Exception? OthersFailure { get; set; }

        public Task<bool> RevokeOwnedAsync(Guid userId, Guid sessionId, string reason, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            OwnedAttempts.Add((userId, sessionId, reason));
            if (revokeSucceeds)
            {
                transactions.Stage(() => Revoked.Add(sessionId));
            }

            return Task.FromResult(revokeSucceeds);
        }

        public Task<int> RevokeOthersAsync(Guid userId, Guid keepSessionId, string reason, CancellationToken cancellationToken = default)
        {
            if (OthersFailure is not null)
            {
                throw OthersFailure;
            }

            transactions.Touch();
            OthersCalls.Add((userId, keepSessionId, reason));
            return Task.FromResult(others);
        }

        public Task<Guid> CreateAsync(NewSession session, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<SessionOwner>> RevokeManyAsync(IReadOnlyCollection<Guid> sessionIds, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> RevokeAsync(Guid sessionId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int> RevokeAllForUserAsync(Guid userId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<string> AddRefreshTokenAsync(Guid sessionId, DateTimeOffset expiresAt, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<SessionOwner?> FindSessionByRefreshTokenAsync(string? refreshToken, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> LockActiveAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeAudit(FakeTransactionRunner transactions) : IAuditLog
    {
        public List<AuditEvent> Events { get; } = [];

        public void Record(AuditEvent auditEvent) => transactions.Stage(() => Events.Add(auditEvent));
    }

    private sealed class FakeQueries : ISessionReadQueries
    {
        public IReadOnlyList<ActiveSession> Sessions { get; init; } = [];

        public Guid? AskedFor { get; private set; }

        public DateTimeOffset? AskedAt { get; private set; }

        public Task<IReadOnlyList<ActiveSession>> ListActiveAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken = default)
        {
            (AskedFor, AskedAt) = (userId, now);
            return Task.FromResult(Sessions);
        }
    }

    private sealed class Caller(Guid? userId, Guid? sessionId) : ICurrentUser
    {
        public Guid? UserId => userId;

        public Guid? SessionId => sessionId;

        public string? Role => userId is null ? null : SystemRoles.Student;

        public bool IsAuthenticated => userId is not null;
    }

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
