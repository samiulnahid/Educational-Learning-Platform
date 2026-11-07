using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Common.Auditing;
using LearningPlatform.Application.Common.Results;
using LearningPlatform.Application.Identity;
using LearningPlatform.Application.Identity.Accounts;
using LearningPlatform.Application.Identity.Authentication;
using LearningPlatform.Application.Identity.Users.RevokeSessions;
using LearningPlatform.Contracts.Identity;
using LearningPlatform.Domain.Audit;
using LearningPlatform.Domain.Identity;
using LearningPlatform.UnitTests.TestSupport;

namespace LearningPlatform.UnitTests.Application.Identity;

/// <summary>
/// S1.6b: the admin session revocation handler with commit/rollback-faithful fakes. The fakes throw for any status
/// change or account-token method, so a call to one fails the test (the handler must touch sessions only).
/// </summary>
public sealed class RevokeUserSessionsTests
{
    private static readonly Guid CallerId = Guid.Parse("5a5a5a5a-0000-4000-8000-000000000001");
    private static readonly Guid TargetId = Guid.Parse("7b7b7b7b-0000-4000-8000-000000000002");

    [Theory]
    [InlineData(SystemRoles.AcademicAdmin)]
    [InlineData(SystemRoles.Marketing)]
    [InlineData(SystemRoles.Student)]
    public async Task ForAnyoneButSuperAdmin_IsNotFound_WithoutATransaction(string role)
    {
        var f = new Fixture(Target()) { CallerRole = role };

        var result = await f.Handler().HandleAsync(TargetId);

        Assert.Equal(IdentityErrorCodes.UserNotFound, result.Error!.Code);
        Assert.Equal(0, f.Transactions.Runs);
    }

    [Fact]
    public async Task OwnAccount_Is422_WithoutATransaction()
    {
        var f = new Fixture(Target() with { Id = CallerId });

        var result = await f.Handler().HandleAsync(CallerId);

        Assert.Equal((IdentityErrorCodes.UserSelfChangeForbidden, ErrorType.BusinessRule), (result.Error!.Code, result.Error.Type));
        Assert.Equal(0, f.Transactions.Runs);
    }

    [Fact]
    public async Task UnknownAccount_IsNotFound_AndRollsBack()
    {
        var f = new Fixture(account: null);

        var result = await f.Handler().HandleAsync(TargetId);

        Assert.Equal(IdentityErrorCodes.UserNotFound, result.Error!.Code);
        f.AssertNothingChanged();
    }

    [Theory]
    [InlineData(0, IdentityErrorCodes.UserLastSuperAdmin)]
    [InlineData(2, IdentityErrorCodes.UserSuperAdminProtected)]
    public async Task SuperAdminTarget_Is422_UnderTheRoleLock_AndRollsBack(int otherActiveSuperAdmins, string code)
    {
        var f = new Fixture(Target() with { RoleId = SystemRoles.SuperAdminId }) { OtherSuperAdmins = otherActiveSuperAdmins };

        var result = await f.Handler().HandleAsync(TargetId);

        Assert.Equal((code, ErrorType.BusinessRule), (result.Error!.Code, result.Error.Type));
        Assert.Equal(1, f.Accounts.RoleLocks);
        f.AssertNothingChanged();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task Success_RevokesEverySession_AsRevokedByAdmin_AuditsTheCount_AndCommits(int sessions)
    {
        var f = new Fixture(Target()) { SessionsToRevoke = sessions };

        var result = await f.Handler().HandleAsync(TargetId);

        Assert.Equal(new RevokedSessionsResponse(sessions), result.Value);
        Assert.Equal((TargetId, SessionRevocationReasons.RevokedByAdmin), Assert.Single(f.Sessions.RevokedAll));
        var audit = Assert.Single(f.Audit.Events);
        Assert.Equal(
            (RevokeUserSessionsHandler.AuditAction, AuditOutcome.Success, "user", TargetId.ToString(), SystemRoles.SuperAdmin),
            (audit.Action, audit.Outcome, audit.EntityType, audit.EntityId, audit.ActorRole));
        Assert.Equal(sessions, audit.Metadata!["revokedSessions"]);
        Assert.Single(audit.Metadata);
        Assert.Equal((1, 1, 0), (f.Transactions.Runs, f.Transactions.Commits, f.Transactions.Rollbacks));
        Assert.True(f.Transactions.AllInside);
    }

    [Theory]
    [InlineData(AccountStatus.Blocked)]
    [InlineData(AccountStatus.Suspended)]
    [InlineData(AccountStatus.Disabled)]
    public async Task AnyStatus_IsAccepted_AndLeftAsItIs(AccountStatus status)
    {
        var f = new Fixture(Target() with { Status = status });

        Assert.True((await f.Handler().HandleAsync(TargetId)).IsSuccess);
        Assert.Single(f.Sessions.RevokedAll);
    }

    [Fact]
    public async Task AFailureMidway_RollsBackTheRevocationAndTheAudit()
    {
        var f = new Fixture(Target());
        f.Sessions.Failure = new TimeoutException();

        await Assert.ThrowsAsync<TimeoutException>(() => f.Handler().HandleAsync(TargetId));

        f.AssertNothingChanged();
        Assert.Equal(1, f.Transactions.Rollbacks);
    }

    // ---- Fakes ------------------------------------------------------------------------------------------------

    private static StatusChangeAccount Target() => new(TargetId, SystemRoles.AcademicAdminId, AccountStatus.Active, null, null);

    private sealed class Fixture(StatusChangeAccount? account)
    {
        private FakeAccounts? _accounts;
        private FakeSessions? _sessions;
        private FakeAudit? _audit;

        public FakeTransactionRunner Transactions { get; } = new();

        public string? CallerRole { get; init; } = SystemRoles.SuperAdmin;

        public int OtherSuperAdmins { get; init; }

        public int SessionsToRevoke { get; init; } = 2;

        public FakeAccounts Accounts => _accounts ??= new FakeAccounts(Transactions, account, OtherSuperAdmins);

        public FakeSessions Sessions => _sessions ??= new FakeSessions(Transactions, SessionsToRevoke);

        public FakeAudit Audit => _audit ??= new FakeAudit(Transactions);

        public RevokeUserSessionsHandler Handler() => new(Transactions, Accounts, Sessions, Audit, new Caller(CallerRole));

        public void AssertNothingChanged()
        {
            Assert.Empty(Sessions.RevokedAll);
            Assert.Empty(Audit.Events);
            Assert.Equal(0, Transactions.Commits);
        }
    }

    private sealed class FakeAccounts(FakeTransactionRunner transactions, StatusChangeAccount? account, int otherSuperAdmins) : IUserAccountService
    {
        public int RoleLocks { get; private set; }

        public Task<StatusChangeAccount?> LockForStatusChangeAsync(Guid userId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            return Task.FromResult(account?.Id == userId ? account : null);
        }

        public Task<int> LockAndCountOtherActiveSuperAdminsAsync(Guid exceptUserId, CancellationToken cancellationToken = default)
        {
            transactions.Touch();
            RoleLocks++;
            return Task.FromResult(otherSuperAdmins);
        }

        public Task ChangeStatusAsync(Guid userId, AccountStatus status, string? reason, DateTimeOffset? suspendedUntil, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("A session revocation must not change the status.");

        public Task<bool> LockAndCheckSuperAdminExistsAsync(CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<Guid>> CreateWithPasswordAsync(NewUserAccount newAccount, string password, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> SetPreferredLanguageAsync(Guid userId, string? languageCode, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(string email, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<PasswordResetAccount?> LockForPasswordResetAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result> ResetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<Guid>> CreateInvitedAsync(NewUserAccount newAccount, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<InvitationAccount?> LockForInvitationAsync(Guid userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result> AcceptInvitationAsync(Guid userId, string password, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<PasswordChangeResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    private sealed class FakeSessions(FakeTransactionRunner transactions, int revoked) : ISessionStore
    {
        public List<(Guid UserId, string Reason)> RevokedAll { get; } = [];

        public Exception? Failure { get; set; }

        public Task<int> RevokeAllForUserAsync(Guid userId, string reason, CancellationToken cancellationToken = default)
        {
            if (Failure is not null)
            {
                throw Failure;
            }

            transactions.Stage(() => RevokedAll.Add((userId, reason)));
            return Task.FromResult(revoked);
        }

        public Task<Guid> CreateAsync(NewSession session, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IReadOnlyList<SessionOwner>> RevokeManyAsync(IReadOnlyCollection<Guid> sessionIds, string reason, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> RevokeAsync(Guid sessionId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<bool> RevokeOwnedAsync(Guid userId, Guid sessionId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<int> RevokeOthersAsync(Guid userId, Guid keepSessionId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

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

    private sealed class Caller(string? role) : ICurrentUser
    {
        public Guid? UserId => CallerId;

        public Guid? SessionId => Guid.Parse("9c9c9c9c-0000-4000-8000-000000000009");

        public string? Role => role;

        public bool IsAuthenticated => role is not null;
    }
}
